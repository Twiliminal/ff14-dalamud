import CryptoKit
import Foundation
import TartarusCore

enum KarabinerExport {
    private typealias Object = [String: Any]

    private struct LayerBinding {
        let events: [Object]
        let activation: (layer: String, variable: String)?
        var release: [Object] = []
    }

    static func data(for profile: Profile) throws -> Data {
        try profile.validate()
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.sortedKeys]
        let digest = SHA256.hash(data: try encoder.encode(profile))
            .prefix(8).map { String(format: "%02x", $0) }.joined()
        let prefix = "rz07_0552_\(digest)"
        let sequence = "\(prefix)_sequence"
        let layers = profile.layers.keys.sorted()
        let layerVariables = Dictionary(uniqueKeysWithValues: layers.enumerated().map {
            ($0.element, "\(prefix)_layer_\($0.offset)")
        })

        var bindings: [String: [Key: LayerBinding]] = [:]
        var activators: [String: Set<String>] = [:]
        var inputKeys: Set<Key> = []
        for layer in layers {
            for (source, binding) in profile.layers[layer, default: [:]].sorted(by: { $0.key < $1.key }) {
                guard source.hasPrefix("key:"), let key = Key(rawValue: String(source.dropFirst(4))) else {
                    throw ProfileError("Karabiner 无法识别键盘来源 \(source)。")
                }
                let item = try converted(binding, input: key, source: source, sourceLayer: layer,
                                         sequence: sequence, layerVariables: layerVariables)
                bindings[layer, default: [:]][key] = item
                if let activation = item.activation {
                    activators[activation.layer, default: []].insert(activation.variable)
                }
                inputKeys.insert(key)
            }
        }

        // Maximum live activation sequence across the owners is the layer's current priority.
        let priorities = activators.mapValues { owners in
            owners.sorted().reduce("") { expression, owner in
                expression.isEmpty ? owner : "max(\(expression), \(owner))"
            }
        }
        var manipulators: [Object] = []
        for key in inputKeys.sorted(by: { $0.hidUsage < $1.hidUsage }) {
            let candidates = layers.filter { bindings[$0]?[key] != nil && priorities[$0] != nil }
            for layer in candidates {
                guard let item = bindings[layer]?[key], let priority = priorities[layer] else { continue }
                let conditions = ["\(priority) > 0"] + candidates.compactMap { other in
                    guard other != layer, let otherPriority = priorities[other] else { return nil }
                    return "\(priority) > \(otherPriority)"
                }
                let expression = conditions.map { "(\($0))" }.joined(separator: " and ")
                manipulators.append(manipulator(input: key, binding: item, expression: expression))
            }
            if let base = bindings[profile.baseLayer]?[key] {
                manipulators.append(manipulator(input: key, binding: base, expression: nil))
            }
        }
        guard !manipulators.isEmpty else {
            throw ProfileError("配置没有可导出的键盘绑定。")
        }

        let title = "Razer Tartarus V2 Pro · \(profile.name)"
        let asset: Object = ["title": title, "rules": [["description": title, "manipulators": manipulators]]]
        var data = try JSONSerialization.data(withJSONObject: asset, options: [.prettyPrinted, .sortedKeys])
        data.append(0x0a)
        return data
    }

    private static func converted(
        _ binding: Binding,
        input: Key,
        source: String,
        sourceLayer: String,
        sequence: String,
        layerVariables: [String: String]
    ) throws -> LayerBinding {
        switch binding {
        case .key(let key):
            return LayerBinding(events: [keyEvent(key)], activation: nil)
        case .chord(let keys):
            let primary = keys.filter { $0.modifier == nil }
            guard primary.count <= 1, let key = primary.first ?? keys.last else {
                throw ProfileError("Karabiner 导出要求组合键只有一个普通键。请检查 \(sourceLayer) 层的 \(source)。")
            }
            let modifiers = keys.filter { $0 != key }.compactMap(modifierName)
            return LayerBinding(events: [keyEvent(key, modifiers: modifiers)], activation: nil)
        case .disabled:
            return LayerBinding(events: [["key_code": "vk_none"]], activation: nil)
        case .momentaryLayer(let target):
            guard let targetVariable = layerVariables[target] else {
                throw ProfileError("未知层 \(target)。")
            }
            let owner = "\(targetVariable)_hold_\(input.hidUsage)"
            return LayerBinding(events: [
                ["set_variable": ["name": owner, "expression": "\(sequence) + 1"]],
                advance(sequence)
            ], activation: (target, owner), release: [["set_variable": ["name": owner, "value": 0]]])
        case .toggleLayer(let target):
            guard let targetVariable = layerVariables[target] else {
                throw ProfileError("未知层 \(target)。")
            }
            let owner = "\(targetVariable)_toggle"
            return LayerBinding(events: [
                ["set_variable": ["name": owner, "expression": "if(\(owner) > 0, 0, \(sequence) + 1)"]],
                advance(sequence)
            ], activation: (target, owner))
        }
    }

    private static func advance(_ sequence: String) -> Object {
        ["set_variable": ["name": sequence, "expression": "\(sequence) + 1"]]
    }

    private static func keyEvent(_ key: Key, modifiers: [String] = []) -> Object {
        var event: Object = ["key_code": key.hidUsage]
        if !modifiers.isEmpty { event["modifiers"] = modifiers }
        return event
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

    private static func manipulator(input: Key, binding: LayerBinding, expression: String?) -> Object {
        var conditions: [Object] = [
            [
                "type": "device_if",
                "identifiers": [[
                    "vendor_id": 0x1532,
                    "product_id": 0x02EB,
                    "is_keyboard": true,
                    "is_pointing_device": false
                ]]
            ]
        ]
        if let expression {
            conditions.append(["type": "expression_if", "expression": expression])
        }
        var rule: Object = [
            "type": "basic",
            "from": ["key_code": input.hidUsage, "modifiers": ["optional": ["any"]]],
            "to": binding.events,
            "conditions": conditions
        ]
        if !binding.release.isEmpty { rule["to_after_key_up"] = binding.release }
        return rule
    }
}
