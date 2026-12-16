import Foundation
import IOKit
import IOKit.hid
import TartarusCore

/// RZ01-0360, 2.4 GHz receiver 1532:00B4. The protocol writes bank 1 and the firmware
/// updates active bank 0. Never issue a bank-0 write or switch receiver modes here.
/// https://github.com/Zer0codestuff/OpenNaga/blob/422d9c02d0e21bff377d83bf05c89b1dfe1ddde2/Documentation/onboard-verification-2026-09-11.md
enum NagaOnboard {
    enum Control: Int, CaseIterable, Identifiable, Sendable {
        case thumb1 = 1, thumb2, thumb3, thumb4, thumb5, thumb6, thumb7, thumb8, thumb9, thumb10, thumb11, thumb12
        case dpiUp, dpiDown, tiltLeft, tiltRight, wheelClick, leftClick, rightClick

        var id: Self { self }
        var hardwareID: UInt8 {
            switch self {
            case .dpiUp: 0x0b
            case .dpiDown: 0x0c
            case .tiltLeft: 0x34
            case .tiltRight: 0x35
            case .wheelClick: 3
            case .leftClick: 1
            case .rightClick: 2
            default: UInt8(0x3f + rawValue)
            }
        }

        var title: String {
            switch self {
            case .dpiUp: "DPI 加键"
            case .dpiDown: "DPI 减键"
            case .tiltLeft: "滚轮左倾"
            case .tiltRight: "滚轮右倾"
            case .wheelClick: "滚轮按下"
            case .leftClick: "左键"
            case .rightClick: "右键"
            default: "拇指键 \(rawValue)"
            }
        }
    }

    enum MouseAction: String, Equatable, CaseIterable, Identifiable, Sendable {
        case leftClick, rightClick, middleClick, back, forward
        case scrollUp, scrollDown, scrollLeft, scrollRight, dpiUp, dpiDown

        var id: Self { self }
        var title: String {
            switch self {
            case .leftClick: "左键"
            case .rightClick: "右键"
            case .middleClick: "鼠标中键"
            case .back: "鼠标键 4"
            case .forward: "鼠标键 5"
            case .scrollUp: "向上滚动"
            case .scrollDown: "向下滚动"
            case .scrollLeft: "向左滚动"
            case .scrollRight: "向右滚动"
            case .dpiUp: "提高 DPI 档位"
            case .dpiDown: "降低 DPI 档位"
            }
        }

        var bytes: [UInt8] {
            switch self {
            case .leftClick: [1, 1, 1, 0, 0, 0, 0]
            case .rightClick: [1, 1, 2, 0, 0, 0, 0]
            case .middleClick: [1, 1, 3, 0, 0, 0, 0]
            case .back: [1, 1, 4, 0, 0, 0, 0]
            case .forward: [1, 1, 5, 0, 0, 0, 0]
            case .scrollUp: [1, 1, 9, 0, 0, 0, 0]
            case .scrollDown: [1, 1, 10, 0, 0, 0, 0]
            case .scrollLeft: [0x0e, 3, 0x68, 0, 0x14, 0, 0]
            case .scrollRight: [0x0e, 3, 0x69, 0, 0x14, 0, 0]
            case .dpiUp: [6, 1, 1, 0, 0, 0, 0]
            case .dpiDown: [6, 1, 2, 0, 0, 0, 0]
            }
        }
    }

    enum Media: UInt8, CaseIterable, Identifiable, Sendable {
        case volumeUp = 0xe9, volumeDown = 0xea, mute = 0xe2
        case playPause = 0xcd, next = 0xb5, previous = 0xb6

        var id: Self { self }
        var title: String {
            switch self {
            case .volumeUp: "调高音量"
            case .volumeDown: "调低音量"
            case .mute: "静音"
            case .playPause: "播放／暂停"
            case .next: "下一曲"
            case .previous: "上一曲"
            }
        }
    }

    struct Modifiers: OptionSet, Equatable, Sendable {
        let rawValue: UInt8
        static let control = Self(rawValue: 1)
        static let shift = Self(rawValue: 2)
        static let option = Self(rawValue: 4)
        static let command = Self(rawValue: 8)
    }

    enum Action: Equatable, Sendable {
        case keyboard(Key, Modifiers)
        case mouse(MouseAction)
        case media(Media)
        case disabled

        func encode() throws -> [UInt8] {
            switch self {
            case .keyboard(let key, let modifiers):
                guard key.modifier == nil, let usage = UInt8(exactly: key.hidUsage),
                      modifiers.rawValue & 0xf0 == 0 else { throw Failure.unsupportedAssignment }
                return [2, 2, modifiers.rawValue, usage, 0, 0, 0]
            case .mouse(let action):
                return action.bytes
            case .media(let media):
                return [0x0a, 2, 0, media.rawValue, 0, 0, 0]
            case .disabled:
                return Array(repeating: 0, count: 7)
            }
        }

        init?(bytes: [UInt8]) {
            guard bytes.count == 7 else { return nil }
            if bytes.allSatisfy({ $0 == 0 }) { self = .disabled; return }
            if let mouse = MouseAction.allCases.first(where: { $0.bytes == bytes }) { self = .mouse(mouse); return }
            if let media = Media(rawValue: bytes[3]), bytes == [0x0a, 2, 0, media.rawValue, 0, 0, 0] { self = .media(media); return }
            guard bytes[0] == 2, (1...2).contains(bytes[1]), bytes[2] & 0xf0 == 0,
                  bytes[1] == 2 || bytes[2] == 0, bytes[4...6].allSatisfy({ $0 == 0 }),
                  let key = Key.fromHIDUsage(UInt16(bytes[3])), key.modifier == nil else { return nil }
            self = .keyboard(key, Modifiers(rawValue: bytes[2]))
        }
    }

    enum BackupState: Equatable, Sendable {
        case none, ready, interrupted
    }

    struct Snapshot: Equatable, Sendable {
        let receiver: String
        let functions: [UInt8: [UInt8]]
        let backup: BackupState

        func action(for control: Control) -> Action? {
            functions[control.hardwareID].flatMap(Action.init(bytes:))
        }
    }

    enum Failure: LocalizedError {
        case unknownReceiver, mode, unexpectedControls, bankMismatch, stale, unknownBackup
        case anotherReceiver, recoveryRequired, externalChange, protectedControl, unsupportedAssignment
        case readbackFailed, interrupted(String)

        var errorDescription: String? {
            switch self {
            case .unknownReceiver: "无法确认 2.4 GHz 接收器身份。"
            case .mode: "请将 Naga 恢复到正常 2.4 GHz 模式，再读取板载配置。"
            case .unexpectedControls: "接收器返回的按键清单与 Naga V2 HyperSpeed 不符。"
            case .bankMismatch: "鼠标当前配置与板载内容不同。写入前请重新连接并读取。"
            case .stale: "板载内容或接收器已变更，请重新读取后再编辑。"
            case .unknownBackup: "无法读取或验证现有板载备份。"
            case .anotherReceiver: "请接上创建板载备份时使用的接收器。"
            case .recoveryRequired: "上次写入未完成。请先恢复板载备份。"
            case .externalChange: "鼠标上有其他工具更改过的按键。恢复前请先核对这些改动。"
            case .protectedControl: "主左键保留为点击，不参与板载写入。"
            case .unsupportedAssignment: "这项设置无法写入鼠标板载。"
            case .readbackFailed: "鼠标读回的内容与要写入的设置不符。"
            case .interrupted(let detail): "板载写入未完整确认，原配置备份已保留。\(detail)"
            }
        }
    }

    typealias Request = NagaReceiverSettings.Request
    typealias Functions = [UInt8: [UInt8]]
    private static let protectedID = Control.leftClick.hardwareID
    private static let layout = Set(Control.allCases.map(\.hardwareID)).union([9, 10])

    struct Session {
        let receiver: String
        let exchange: (Request) throws -> [UInt8]

        fileprivate func verifyNormalMode() throws {
            let result = try exchange(Request(commandClass: 0, command: 0x84, data: [0, 0]))
            guard result == [0, 0] else { throw Failure.mode }
        }

        fileprivate func buttonIDs() throws -> [UInt8] {
            let reply = try exchange(Request(commandClass: 2, command: 0x84, data: Array(repeating: 0, count: 22)))
            let ids = Array(reply.dropFirst())
            guard reply.first == 21, ids.count == 21, Set(ids) == layout else { throw Failure.unexpectedControls }
            return ids.sorted()
        }

        fileprivate func assignment(bank: UInt8, id: UInt8) throws -> [UInt8] {
            let prefix = [bank, id]
            let result = try exchange(Request(commandClass: 2, command: 0x8c, data: prefix + Array(repeating: 0, count: 8),
                                              responsePrefix: prefix))
            guard result.count == 10, result.starts(with: prefix) else { throw Failure.readbackFailed }
            // The reply's third byte is metadata. Send layer 0 explicitly in requests.
            return Array(result.dropFirst(3))
        }

        fileprivate func tables(ids: [UInt8]) throws -> (stored: Functions, active: Functions) {
            var stored: Functions = [:]
            var active: Functions = [:]
            for id in ids {
                stored[id] = try assignment(bank: 1, id: id)
                active[id] = try assignment(bank: 0, id: id)
            }
            return (stored, active)
        }

        fileprivate func program(id: UInt8, function: [UInt8]) throws {
            guard layout.contains(id), id != protectedID, function.count == 7 else { throw Failure.protectedControl }
            _ = try exchange(Request(commandClass: 2, command: 0x0c, data: [1, id, 0] + function))
            guard try assignment(bank: 1, id: id) == function, try assignment(bank: 0, id: id) == function else {
                throw Failure.readbackFailed
            }
        }
    }

    struct Backup: Codable {
        let version: Int
        let receiver: String
        var original: Functions
        var programmed: Functions
        var pending: Functions?

        func check() throws {
            let ids = Set(original.keys)
            guard version == 1, !receiver.isEmpty, !ids.isEmpty, ids == Set(programmed.keys),
                  ids.isSubset(of: layout), !ids.contains(protectedID),
                  original.values.allSatisfy({ $0.count == 7 }), programmed.values.allSatisfy({ $0.count == 7 }) else {
                throw Failure.unknownBackup
            }
            if let pending {
                guard !pending.isEmpty, Set(pending.keys).isSubset(of: ids), pending.values.allSatisfy({ $0.count == 7 }) else {
                    throw Failure.unknownBackup
                }
            }
        }
    }

    static var backupURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/TartarusMac", isDirectory: true)
            .appendingPathComponent("Naga on-board backup.json")
    }

    static func read() async throws -> Snapshot {
        try await connected { try read(using: $0, backupURL: backupURL) }
    }

    static func save(_ changes: [Control: Action], against snapshot: Snapshot) async throws -> Snapshot {
        try await connected { try save(changes, against: snapshot, using: $0, backupURL: backupURL) }
    }

    static func restore() async throws -> Snapshot {
        try await connected { try restore(using: $0, backupURL: backupURL) }
    }

    static func read(using session: Session, backupURL: URL) throws -> Snapshot {
        try session.verifyNormalMode()
        let ids = try session.buttonIDs()
        let backup = try loadBackup(backupURL, receiver: session.receiver)
        let tables = try session.tables(ids: ids)
        let state: BackupState = backup.map { $0.pending == nil ? .ready : .interrupted } ?? .none
        return Snapshot(receiver: session.receiver, functions: tables.stored, backup: state)
    }

    static func save(_ changes: [Control: Action], against snapshot: Snapshot, using session: Session, backupURL: URL) throws -> Snapshot {
        guard snapshot.receiver == session.receiver else { throw Failure.stale }
        var requested: Functions = [:]
        for (control, action) in changes {
            guard control != .leftClick else { throw Failure.protectedControl }
            requested[control.hardwareID] = try action.encode()
        }

        try session.verifyNormalMode()
        let backup = try loadBackup(backupURL, receiver: session.receiver)
        guard backup?.pending == nil else { throw Failure.recoveryRequired }
        let ids = try session.buttonIDs()
        let before = try session.tables(ids: ids)
        guard before.stored == snapshot.functions else { throw Failure.stale }
        guard before.stored == before.active else { throw Failure.bankMismatch }
        if let backup {
            guard backup.programmed.allSatisfy({ before.stored[$0.key] == $0.value }) else { throw Failure.externalChange }
        }
        let changes = requested.filter { before.stored[$0.key] != $0.value }
        guard !changes.isEmpty else {
            return Snapshot(receiver: session.receiver, functions: before.stored, backup: backup == nil ? .none : .ready)
        }

        var journal = backup ?? Backup(version: 1, receiver: session.receiver, original: [:], programmed: [:], pending: nil)
        var previous: Functions = [:]
        for id in changes.keys {
            guard let prior = before.stored[id] else { throw Failure.unexpectedControls }
            previous[id] = prior
            if journal.original[id] == nil { journal.original[id] = prior }
        }
        journal.programmed.merge(changes) { _, replacement in replacement }
        journal.pending = previous
        try persist(journal, at: backupURL)
        do {
            let target = before.stored.merging(changes) { _, replacement in replacement }
            try program(changes, target: target, ids: ids, using: session)
            journal.pending = nil
            try persist(journal, at: backupURL)
            return Snapshot(receiver: session.receiver, functions: target, backup: .ready)
        } catch {
            throw Failure.interrupted(error.localizedDescription)
        }
    }

    static func restore(using session: Session, backupURL: URL) throws -> Snapshot {
        try session.verifyNormalMode()
        guard var journal = try loadBackup(backupURL, receiver: session.receiver) else { throw Failure.unknownBackup }
        let ids = try session.buttonIDs()
        let current = try session.tables(ids: ids)
        // Recovery can repair a tracked control whose stored write reached only one observed bank.
        // Disagreement on an unrelated control may indicate active editing in another tool.
        for id in ids {
            let acceptable = [journal.original[id], journal.programmed[id], journal.pending?[id]].compactMap { $0 }
            if acceptable.isEmpty {
                guard current.stored[id] == current.active[id] else { throw Failure.bankMismatch }
            } else {
                guard let stored = current.stored[id], let active = current.active[id],
                      acceptable.contains(stored), acceptable.contains(active) else { throw Failure.externalChange }
            }
        }
        let changes = journal.original.filter { current.stored[$0.key] != $0.value || current.active[$0.key] != $0.value }
        let target = current.stored.merging(journal.original) { _, original in original }
        if !changes.isEmpty {
            if journal.pending == nil { journal.pending = current.stored.filter { changes[$0.key] != nil } }
            try persist(journal, at: backupURL)
        }
        do {
            try program(changes, target: target, ids: ids, using: session)
            try FileManager.default.removeItem(at: backupURL)
            return Snapshot(receiver: session.receiver, functions: target, backup: .none)
        } catch {
            throw Failure.interrupted(error.localizedDescription)
        }
    }

    private static func program(_ changes: Functions, target: Functions, ids: [UInt8], using session: Session) throws {
        for id in changes.keys.sorted() {
            guard let function = changes[id] else { continue }
            try session.program(id: id, function: function)
        }
        let result = try session.tables(ids: ids)
        guard result.stored == target, result.active == target else { throw Failure.readbackFailed }
    }

    private static func loadBackup(_ url: URL, receiver: String) throws -> Backup? {
        guard FileManager.default.fileExists(atPath: url.path) else { return nil }
        guard let data = try? Data(contentsOf: url), data.count <= 64 * 1024,
              let backup = try? JSONDecoder().decode(Backup.self, from: data) else { throw Failure.unknownBackup }
        try backup.check()
        guard backup.receiver == receiver else { throw Failure.anotherReceiver }
        return backup
    }

    private static func persist(_ backup: Backup, at url: URL) throws {
        try backup.check()
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try JSONEncoder().encode(backup).write(to: url, options: .atomic)
        let journal = try FileHandle(forWritingTo: url)
        defer { try? journal.close() }
        try journal.synchronize()
    }

    private static func connected<Value: Sendable>(_ run: @escaping @Sendable (Session) throws -> Value) async throws -> Value {
        try await NagaReceiverSettings().access { device in
            let serial = IOHIDDeviceGetProperty(device, kIOHIDSerialNumberKey as CFString) as? String
            let location = IOHIDDeviceGetProperty(device, kIOHIDLocationIDKey as CFString) as? NSNumber
            let identity: String
            if let serial, !serial.isEmpty {
                identity = "1532:00b4:serial:\(serial)"
            } else if let location, location.uint32Value != 0 {
                identity = "1532:00b4:port:\(location.uint32Value)"
            } else {
                throw Failure.unknownReceiver
            }
            return try run(Session(receiver: identity) { try NagaReceiverSettings.exchange($0, on: device) })
        }
    }
}
