import CryptoKit
import Darwin
import Foundation
import TartarusCore

enum PeripheralKarabiner {
    struct Device: Hashable, Sendable {
        let name: String
        let vendorID: Int
        let productID: Int
        let isKeyboard: Bool?
        let isPointingDevice: Bool?

        private init(_ name: String, vendorID: Int, productID: Int, keyboard: Bool? = nil, pointing: Bool? = nil) {
            self.name = name
            self.vendorID = vendorID
            self.productID = productID
            isKeyboard = keyboard
            isPointingDevice = pointing
        }

        static let tartarus = Self("Tartarus V2 Pro", vendorID: 0x1532, productID: 0x02eb, keyboard: true, pointing: false)
        static let nagaBluetooth = Self("Naga V2 HyperSpeed 蓝牙", vendorID: 0x068e, productID: 0x00b5)
        static let nagaReceiver = Self("Naga V2 HyperSpeed 2.4 GHz", vendorID: 0x1532, productID: 0x00b4)

        fileprivate var identifier: String {
            String(format: "%04x_%04x", vendorID, productID)
        }

        fileprivate var karabinerIdentifiers: Object {
            var result: Object = ["vendor_id": vendorID, "product_id": productID]
            result["is_keyboard"] = isKeyboard
            result["is_pointing_device"] = isPointingDevice
            return result
        }

        fileprivate func matches(_ identifiers: Object) -> Bool {
            guard identifiers["vendor_id"] as? Int == vendorID,
                  identifiers["product_id"] as? Int == productID,
                  identifiers["is_virtual_device"] as? Bool != true else { return false }
            if let isKeyboard, (identifiers["is_keyboard"] as? Bool ?? false) != isKeyboard { return false }
            if let isPointingDevice, (identifiers["is_pointing_device"] as? Bool ?? false) != isPointingDevice { return false }
            return true
        }
    }

    enum Input: Hashable, Codable, Sendable {
        case key(Key)
        case pointingButton(Int)
        case consumer(Int)

        var label: String {
            switch self {
            case .key(let key): key.rawValue
            case .pointingButton(let button): "鼠标键 \(button)"
            case .consumer(let usage): String(format: "Consumer 0x%04X", usage)
            }
        }

        fileprivate var event: (kind: String, usage: Int) {
            switch self {
            case .key(let key): ("key_code", Int(key.hidUsage))
            case .pointingButton(let button): ("pointing_button", button)
            case .consumer(let usage): ("consumer_key_code", usage)
            }
        }
    }

    enum Output: Equatable, Codable, Sendable {
        case key(Key)
        case chord([Key])
        case pointingButton(Int)
        case consumer(Int)
        case scroll(vertical: Int, horizontal: Int)
        case holdLayer(String)
        case toggleLayer(String)
        case disabled
    }

    struct Binding: Equatable, Codable, Sendable {
        let input: Input
        let output: Output
        let layer: String

        init(input: Input, output: Output, layer: String = PeripheralKarabiner.baseLayer) {
            self.input = input
            self.output = output
            self.layer = layer
        }
    }

    struct Status: Equatable, Sendable {
        let profileName: String
        let bindings: [Binding]
        let isEnabled: Bool
        let requiresPointingDeviceEnable: Bool
        let isDeviceEnableManaged: Bool
        fileprivate let profileIndex: Int

        var requiresDeviceEnable: Bool { requiresPointingDeviceEnable }
    }

    private struct RuleMetadata: Codable {
        let version: Int
        let bindings: [Binding]
    }

    fileprivate typealias Object = [String: Any]
    static let baseLayer = "base"
    private static let lock = NSLock()
    private static let metadataKey = "tartarus_mac_peripheral"
    private static let enableMetadataKey = "tartarus_mac_enable"
    private static let identifierFlags = ["is_keyboard", "is_pointing_device", "is_game_pad", "is_consumer", "is_virtual_device"]

    static var configURL: URL {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let custom = ProcessInfo.processInfo.environment["XDG_CONFIG_HOME"]
        let configDirectory = custom.flatMap { $0.hasPrefix("/") ? URL(fileURLWithPath: $0, isDirectory: true) : nil }
            ?? home.appendingPathComponent(".config", isDirectory: true)
        return configDirectory.appendingPathComponent("karabiner/karabiner.json")
    }

    private static var cliURL: URL? {
        [
            "/Applications/Karabiner-Elements.app/Contents/Helpers/karabiner_cli",
            "/Library/Application Support/org.pqrs/Karabiner-Elements/bin/karabiner_cli"
        ].first(where: FileManager.default.isExecutableFile(atPath:)).map { URL(fileURLWithPath: $0) }
    }

    static var isInstalled: Bool { cliURL != nil }

    static func status(for device: Device, at url: URL = configURL) throws -> Status {
        let snapshot = try Snapshot(at: url)
        let managed = try snapshot.managedRule(for: device)
        let bindings = try managed.map { try decode(rule: $0, for: device) } ?? []
        let enabled = managed.map { ($0["enabled"] as? Bool) ?? true } ?? false
        let defaultPointingIgnore = snapshot.profile["ignore_pointing_device_events_by_default"] as? Bool ?? true
        let deviceEntries = snapshot.profile["devices"] as? [Object] ?? []
        let modelSettings = deviceEntries.filter {
            guard let ids = $0["identifiers"] as? Object else { return false }
            return device.matches(ids)
        }
        let pointerSettings = modelSettings.filter {
            ($0["identifiers"] as? Object)?["is_pointing_device"] as? Bool == true
        }
        let explicitIgnore = modelSettings.contains { $0["ignore"] as? Bool == true }
        let pointingIgnore = device.isPointingDevice != false
            && (pointerSettings.isEmpty ? defaultPointingIgnore : pointerSettings.contains {
                $0["ignore"] as? Bool ?? defaultPointingIgnore
            })
        let managesEnable = modelSettings.contains { $0[enableMetadataKey] != nil }
        return Status(profileName: snapshot.name, bindings: bindings, isEnabled: enabled,
                      requiresPointingDeviceEnable: explicitIgnore || pointingIgnore, isDeviceEnableManaged: managesEnable,
                      profileIndex: snapshot.selected)
    }

    static func apply(_ bindings: [Binding], for device: Device, expected: Status? = nil, at url: URL = configURL) throws {
        guard !bindings.isEmpty else {
            try remove(for: device, expected: expected, at: url)
            return
        }
        let rule = try makeRule(bindings, for: device)
        try update(at: url) { snapshot in
            let previous = try snapshot.managedRule(for: device)
            try snapshot.verify(expected, rule: previous, for: device)
            try snapshot.setRule(rule, for: device)
        }
    }

    static func remove(for device: Device, expected: Status? = nil, at url: URL = configURL) throws {
        try update(at: url) { snapshot in
            let previous = try snapshot.managedRule(for: device)
            try snapshot.verify(expected, rule: previous, for: device)
            try snapshot.setRule(nil, for: device)
        }
    }

    /// Only called by an explicit user action because Karabiner normally ignores mouse interfaces.
    static func enableDeviceEvents(for device: Device, expected: Status? = nil, at url: URL = configURL) throws {
        guard let cliURL else { throw Failure("找不到 Karabiner-Elements。请先安装并完成系统权限设置。") }
        let process = Process()
        process.executableURL = cliURL
        process.arguments = ["--list-connected-devices"]
        let output = Pipe()
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        try process.run()
        let data = output.fileHandleForReading.readDataToEndOfFile()
        process.waitUntilExit()
        guard process.terminationStatus == 0,
              let interfaces = try JSONSerialization.jsonObject(with: data) as? [Object] else {
            throw Failure("无法取得 Karabiner 设备清单。请确认其后台服务和输入权限已启用。")
        }
        let identifiers = interfaces.compactMap { item -> Object? in
            guard let ids = (item["device_identifiers"] ?? item["identifiers"]) as? Object, device.matches(ids),
                  identifierFlags.prefix(4).contains(where: { ids[$0] as? Bool == true }) else { return nil }
            return ids
        }
        guard !identifiers.isEmpty else {
            throw Failure("Karabiner 当前未识别 \(device.name)。请连接设备并在 Devices 页确认。")
        }
        try update(at: url) { snapshot in
            try snapshot.verify(expected, rule: snapshot.managedRule(for: device), for: device)
            try snapshot.enable(identifiers: identifiers)
        }
    }

    static func revertDeviceEvents(for device: Device, expected: Status? = nil, at url: URL = configURL) throws {
        try update(at: url) { snapshot in
            try snapshot.verify(expected, rule: snapshot.managedRule(for: device), for: device)
            try snapshot.revertEnable(for: device)
        }
    }

    /// Fixture and export entry point. The file can be linted without activating the rule.
    static func assetData(_ bindings: [Binding], for device: Device) throws -> Data {
        try serialize(["title": name(for: device), "rules": [makeRule(bindings, for: device)]])
    }

    private static func name(for device: Device) -> String {
        "TartarusMac · \(device.name) · \(device.identifier.uppercased())"
    }

    private static func makeRule(_ bindings: [Binding], for device: Device) throws -> Object {
        guard !bindings.isEmpty else { throw Failure("请添加至少一条改键。") }
        var rows: [Input: [String: Output]] = [:]
        var names = Set([baseLayer])
        for binding in bindings {
            try validateLayerName(binding.layer)
            try validate(binding.input, for: device)
            if rows[binding.input, default: [:]].updateValue(binding.output, forKey: binding.layer) != nil {
                throw Failure("\(binding.layer) 层已包含 \(binding.input.label)。")
            }
            names.insert(binding.layer)
            switch binding.output {
            case .holdLayer(let target), .toggleLayer(let target):
                try validateLayerName(target)
                names.insert(target)
            default:
                break
            }
        }
        let metadata = RuleMetadata(version: 1, bindings: bindings)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys]
        let metadataData = try encoder.encode(metadata)
        let digest = SHA256.hash(data: metadataData).prefix(8).map { String(format: "%02x", $0) }.joined()
        let prefix = "tartarus_\(device.identifier)_\(digest)"
        let sequence = "\(prefix)_sequence"
        let orderedNames = names.sorted()
        let layerIDs = Dictionary(uniqueKeysWithValues: orderedNames.enumerated().map {
            ($0.element, "\(prefix)_layer_\($0.offset)")
        })

        var actions: [Input: [String: Action]] = [:]
        var owners: [String: Set<String>] = [:]
        for binding in bindings {
            let action = try Action(binding.output, input: binding.input, sequence: sequence, layerIDs: layerIDs)
            actions[binding.input, default: [:]][binding.layer] = action
            if let layer = action.layer, let variable = action.variable {
                owners[layer, default: []].insert(variable)
            }
        }
        let activations = owners.mapValues { layerOwners in
            layerOwners.sorted().reduce("") { result, name in
                result.isEmpty ? name : "max(\(result), \(name))"
            }
        }
        let inputs = actions.keys.sorted {
            let a = $0.event
            let b = $1.event
            return a.kind == b.kind ? a.usage < b.usage : a.kind < b.kind
        }

        var manipulators: [Object] = []
        for input in inputs {
            let assignments = actions[input, default: [:]]
            let activeChoices = orderedNames.filter { assignments[$0] != nil && activations[$0] != nil }
            for layer in activeChoices {
                guard let action = assignments[layer], let active = activations[layer] else { continue }
                let conditions = ["(\(active) > 0)"] + activeChoices.compactMap { other in
                    guard other != layer, let competitor = activations[other] else { return nil }
                    return "(\(active) > \(competitor))"
                }
                manipulators.append(action.manipulator(input: input, device: device, expression: conditions.joined(separator: " and ")))
            }
            if let base = assignments[baseLayer] {
                manipulators.append(base.manipulator(input: input, device: device))
            }
        }
        guard !manipulators.isEmpty else {
            throw Failure("请在基础层配置改键，或从基础层设置分层按键。")
        }
        return [
            "description": name(for: device),
            "manipulators": manipulators,
            metadataKey: try JSONSerialization.jsonObject(with: metadataData)
        ]
    }

    private struct Action {
        let events: [Object]
        var release: [Object] = []
        var layer: String?
        var variable: String?

        init(_ output: Output, input: Input, sequence: String, layerIDs: [String: String]) throws {
            switch output {
            case .key(let key):
                events = [["key_code": Int(key.hidUsage)]]
            case .chord(let keys):
                let ordinary = keys.filter { $0.modifier == nil }
                guard keys.count > 1, Set(keys).count == keys.count,
                      ordinary.count <= 1, let primary = ordinary.first ?? keys.last else {
                    throw Failure("组合键可包含多个不同的修饰键，以及最多一个普通键。")
                }
                let modifiers = keys.filter { $0 != primary }.compactMap(PeripheralKarabiner.modifierName)
                events = [["key_code": Int(primary.hidUsage), "modifiers": modifiers]]
            case .pointingButton(let button):
                guard (1...32).contains(button) else { throw Failure("鼠标输出键位应在 1 至 32 之间。") }
                events = [["pointing_button": button]]
            case .consumer(let usage):
                guard (1...0xffff).contains(usage) else { throw Failure("Consumer 输出码超出范围。") }
                events = [["consumer_key_code": usage]]
            case .scroll(let vertical, let horizontal):
                guard (-1536...1536).contains(vertical), (-1536...1536).contains(horizontal),
                      vertical != 0 || horizontal != 0 else { throw Failure("滚动速度应为非零整数，范围为 -1536 至 1536。") }
                events = [["mouse_key": ["vertical_wheel": vertical, "horizontal_wheel": horizontal]]]
            case .disabled:
                events = [["key_code": "vk_none"]]
            case .holdLayer(let target):
                guard let layerID = layerIDs[target] else { throw Failure("分层不存在。") }
                let type = input.event.kind
                let usage = input.event.usage
                let owner = "\(layerID)_hold_\(type)_\(usage)"
                layer = target
                variable = owner
                events = [
                    ["set_variable": ["name": owner, "expression": "\(sequence) + 1"]],
                    ["set_variable": ["name": sequence, "expression": "\(sequence) + 1"]]
                ]
                release = [["set_variable": ["name": owner, "value": 0]]]
            case .toggleLayer(let target):
                guard let layerID = layerIDs[target] else { throw Failure("分层不存在。") }
                let owner = "\(layerID)_toggle"
                layer = target
                variable = owner
                events = [
                    ["set_variable": ["name": owner, "expression": "if(\(owner) > 0, 0, \(sequence) + 1)"]],
                    ["set_variable": ["name": sequence, "expression": "\(sequence) + 1"]]
                ]
            }
        }

        func manipulator(input: Input, device: Device, expression: String? = nil) -> Object {
            var conditions: [Object] = [["type": "device_if", "identifiers": [device.karabinerIdentifiers]]]
            if let expression { conditions.append(["type": "expression_if", "expression": expression]) }
            let event = input.event
            var result: Object = [
                "type": "basic",
                "from": [event.kind: event.usage, "modifiers": ["optional": ["any"]]],
                "to": events,
                "conditions": conditions
            ]
            if !release.isEmpty { result["to_after_key_up"] = release }
            return result
        }
    }

    private static func validate(_ input: Input, for device: Device) throws {
        switch input {
        case .key:
            break
        case .pointingButton(let button):
            guard (2...32).contains(button) else {
                throw Failure("鼠标输入键位可选 2 至 32，主键保留左击。")
            }
            guard device.isPointingDevice != false else { throw Failure("这台设备的改键范围为键盘接口。") }
        case .consumer(let usage):
            guard (1...0xffff).contains(usage) else { throw Failure("Consumer 输入码超出范围。") }
            guard device.isPointingDevice != false else { throw Failure("这台设备的改键范围为键盘接口。") }
        }
    }

    private static func validateLayerName(_ name: String) throws {
        guard !name.isEmpty, name.count <= 64, name.trimmingCharacters(in: .whitespacesAndNewlines) == name,
              name.rangeOfCharacter(from: .controlCharacters) == nil else {
            throw Failure("请输入最多 64 个字符的有效分层名称。")
        }
    }

    private static func modifierName(_ key: Key) -> String? {
        switch key {
        case .leftControl: "left_control"
        case .rightControl: "right_control"
        case .leftShift: "left_shift"
        case .rightShift: "right_shift"
        case .leftOption: "left_option"
        case .rightOption: "right_option"
        case .leftCommand: "left_command"
        case .rightCommand: "right_command"
        default: nil
        }
    }

    private static func decode(rule: Object, for device: Device) throws -> [Binding] {
        guard let metadata = rule[metadataKey] as? Object,
              let stored = try? JSONDecoder().decode(RuleMetadata.self, from: serialize(metadata)),
              stored.version == 1 else {
            throw Failure("现有同名规则缺少可识别的设置记录，请在 Karabiner 中检查。")
        }
        var saved = rule
        saved.removeValue(forKey: "enabled")
        guard try serialize(saved) == serialize(makeRule(stored.bindings, for: device)) else {
            throw Failure("这条规则已在 Karabiner 中改动，请在 Karabiner 中备份或移除后再应用。")
        }
        return stored.bindings
    }

    private struct Snapshot {
        let original: Data
        private var root: Object
        private var profiles: [Object]
        let selected: Int
        private(set) var changed = false

        init(at url: URL) throws {
            original = try read(at: url)
            guard let root = (try? JSONSerialization.jsonObject(with: original)) as? Object,
                  let profiles = root["profiles"] as? [Object], !profiles.isEmpty else {
                throw Failure("Karabiner 配置格式无法安全读取。请在 Karabiner 中保存配置后再试。")
            }
            self.root = root
            self.profiles = profiles
            selected = profiles.firstIndex { $0["selected"] as? Bool == true } ?? 0
        }

        var profile: Object { profiles[selected] }
        var name: String { profile["name"] as? String ?? "默认配置" }

        private func sectionAndRules() throws -> (Object, [Object]) {
            let storedSection = profile["complex_modifications"]
            if storedSection != nil, !(storedSection is Object) { throw Failure("复杂规则配置格式无效。") }
            let section = storedSection as? Object ?? [:]
            let storedRules = section["rules"]
            if storedRules != nil, !(storedRules is [Object]) { throw Failure("复杂规则列表格式无效。") }
            return (section, storedRules as? [Object] ?? [])
        }

        func managedRule(for device: Device) throws -> Object? {
            let (_, rules) = try sectionAndRules()
            let matches = rules.filter { $0["description"] as? String == PeripheralKarabiner.name(for: device) }
            guard matches.count <= 1 else { throw Failure("Karabiner 中存在多条同名规则，请在设置中检查。") }
            return matches.first
        }

        func verify(_ expected: Status?, rule: Object?, for device: Device) throws {
            let bindings = try rule.map { try decode(rule: $0, for: device) } ?? []
            if let expected {
                let enabled = rule.map { ($0["enabled"] as? Bool) ?? true } ?? false
                guard expected.profileIndex == selected, expected.profileName == name,
                      expected.bindings == bindings, expected.isEnabled == enabled else {
                    throw Failure("Karabiner 的当前配置或改键已发生变化，请刷新后重试。")
                }
            }
        }

        mutating func setRule(_ rule: Object?, for device: Device) throws {
            var (section, rules) = try sectionAndRules()
            if let index = rules.firstIndex(where: { $0["description"] as? String == PeripheralKarabiner.name(for: device) }) {
                if let rule {
                    guard try serialize(rules[index]) != serialize(rule) else { return }
                    rules[index] = rule
                } else {
                    rules.remove(at: index)
                }
            } else if let rule {
                rules.insert(rule, at: 0)
            } else {
                return
            }
            section["rules"] = rules
            profiles[selected]["complex_modifications"] = section
            changed = true
        }

        private func deviceEntries() throws -> [Object] {
            let stored = profile["devices"]
            if stored != nil, !(stored is [Object]) { throw Failure("Karabiner 的设备列表格式无效。") }
            return stored as? [Object] ?? []
        }

        mutating func enable(identifiers: [Object]) throws {
            var entries = try deviceEntries()
            for id in identifiers {
                if let index = entries.firstIndex(where: { deviceIdentifiersEqual($0["identifiers"] as? Object ?? [:], id) }) {
                    let explicitIgnore = entries[index]["ignore"] as? Bool
                    if entries[index]["ignore"] != nil, explicitIgnore == nil {
                        throw Failure("设备的改键开关格式无效。")
                    }
                    guard explicitIgnore ?? defaultIgnore(for: id) else { continue }
                    if let existing = entries[index][enableMetadataKey], !(existing is Object) {
                        throw Failure("设备的改键接管记录格式无效。")
                    }
                    entries[index][enableMetadataKey] = [
                        "version": 1, "created": false, "original_ignore": explicitIgnore.map { $0 as Any } ?? NSNull()
                    ]
                    entries[index]["ignore"] = false
                } else if defaultIgnore(for: id) {
                    entries.append([
                        "identifiers": id, "ignore": false,
                        enableMetadataKey: ["version": 1, "created": true, "original_ignore": NSNull()]
                    ])
                } else {
                    continue
                }
                changed = true
            }
            if changed { profiles[selected]["devices"] = entries }
        }

        mutating func revertEnable(for device: Device) throws {
            let entries = try deviceEntries()
            var restored: [Object] = []
            for var entry in entries {
                guard let id = entry["identifiers"] as? Object, device.matches(id),
                      let stored = entry[enableMetadataKey] else {
                    restored.append(entry)
                    continue
                }
                guard let marker = stored as? Object, marker["version"] as? Int == 1,
                      let created = marker["created"] as? Bool,
                      let original = marker["original_ignore"], original is NSNull || original is Bool else {
                    throw Failure("设备的改键接管记录格式无效，请在 Karabiner 的 Devices 页面恢复。")
                }
                if entry["ignore"] as? Bool == false {
                    entry["ignore"] = original as? Bool
                }
                entry.removeValue(forKey: enableMetadataKey)
                if !created || Set(entry.keys) != Set(["identifiers"]) {
                    restored.append(entry)
                }
                changed = true
            }
            if changed { profiles[selected]["devices"] = restored }
        }

        private func defaultIgnore(for identifiers: Object) -> Bool {
            if identifiers["is_game_pad"] as? Bool == true || identifiers["is_consumer"] as? Bool == true {
                return true
            }
            return identifiers["is_pointing_device"] as? Bool == true
                && (profile["ignore_pointing_device_events_by_default"] as? Bool ?? true)
        }

        mutating func encoded() throws -> Data {
            root["profiles"] = profiles
            return try serialize(root)
        }
    }

    private static func deviceIdentifiersEqual(_ left: Object, _ right: Object) -> Bool {
        left["vendor_id"] as? Int == right["vendor_id"] as? Int
            && left["product_id"] as? Int == right["product_id"] as? Int
            && (left["device_address"] as? String ?? "") == (right["device_address"] as? String ?? "")
            && identifierFlags.allSatisfy { (left[$0] as? Bool ?? false) == (right[$0] as? Bool ?? false) }
    }

    private static func serialize(_ object: Object) throws -> Data {
        var bytes = try JSONSerialization.data(withJSONObject: object, options: [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes])
        bytes.append(0x0a)
        return bytes
    }

    private static func read(at url: URL) throws -> Data {
        let attributes = try? url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey])
        guard attributes?.isSymbolicLink != true else {
            throw Failure("Karabiner 配置文件是符号链接。可在 Karabiner 设置中直接修改。")
        }
        guard attributes?.isRegularFile == true else {
            throw Failure("找不到 Karabiner 配置。请启动 Karabiner-Elements 并在设置中建立配置。")
        }
        return try Data(contentsOf: url)
    }

    private static func update(at url: URL, mutate: (inout Snapshot) throws -> Void) throws {
        try lock.withLock {
            var snapshot = try Snapshot(at: url)
            try mutate(&snapshot)
            guard snapshot.changed else { return }
            let replacement = try snapshot.encoded()
            try commit(replacement, old: snapshot.original, at: url)
        }
    }

    private static func commit(_ replacement: Data, old: Data, at url: URL) throws {
        let manager = FileManager.default
        let stage = url.deletingLastPathComponent().appendingPathComponent(".tartarus-save-\(UUID().uuidString).json")
        let attributes = try manager.attributesOfItem(atPath: url.path)
        var removeStage = true
        defer { if removeStage { try? manager.removeItem(at: stage) } }
        try replacement.write(to: stage, options: .withoutOverwriting)
        if let mode = attributes[.posixPermissions] {
            try manager.setAttributes([.posixPermissions: mode], ofItemAtPath: stage.path)
        }
        guard try read(at: url) == old else { throw Failure("Karabiner 配置刚被其他窗口更新，请刷新后重试。") }

        // Atomic exchange retains the overwritten revision for conflict detection and recovery.
        try exchange(stage, url)
        removeStage = false
        guard let previous = try? Data(contentsOf: stage) else {
            throw Failure("无法核对保存前的 Karabiner 配置。恢复副本位于 \(stage.path)。")
        }
        if previous != old {
            if (try? read(at: url)) == replacement, (try? exchange(stage, url)) != nil {
                removeStage = (try? Data(contentsOf: stage)) == replacement
            }
            let recovery = removeStage ? "" : "另一版本保存在 \(stage.path)。"
            throw Failure("Karabiner 配置同时发生了变更，请刷新后重试。\(recovery)")
        }
        removeStage = true
        guard (try? read(at: url)) == replacement else {
            throw Failure("Karabiner 的配置在保存后发生了变化，请刷新并核对当前设置。")
        }
    }

    private static func exchange(_ left: URL, _ right: URL) throws {
        let result = left.withUnsafeFileSystemRepresentation { leftPath in
            right.withUnsafeFileSystemRepresentation { rightPath in
                renameatx_np(AT_FDCWD, leftPath, AT_FDCWD, rightPath, UInt32(RENAME_SWAP))
            }
        }
        if result != 0 { throw POSIXError(POSIXErrorCode(rawValue: errno) ?? .EIO) }
    }

    private struct Failure: LocalizedError {
        let message: String
        init(_ message: String) { self.message = message }
        var errorDescription: String? { message }
    }
}
