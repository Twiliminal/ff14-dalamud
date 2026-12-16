import Foundation
import TartarusCore

struct Settings: Codable {
    var version = 1
    var keyboardRemap = false
    var stickSource = StickSource.right
    var stickOrientation = StickOrientation.local
    var profile: Profile

    init(output: JoystickConfig.Output = .arrows) {
        profile = Profile(name: output == .wasd ? "摇杆 WASD" : "摇杆方向键",
                          layers: ["base": [:]],
                          joystick: JoystickConfig(deadZone: 0.35, hysteresis: 0.09, output: output))
    }

    private enum CodingKeys: String, CodingKey {
        case version, keyboardRemap, stickSource, stickOrientation, profile
    }

    init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        version = try values.decode(Int.self, forKey: .version)
        keyboardRemap = try values.decodeIfPresent(Bool.self, forKey: .keyboardRemap) ?? false
        stickSource = try values.decodeIfPresent(StickSource.self, forKey: .stickSource) ?? .right
        stickOrientation = try values.decodeIfPresent(StickOrientation.self, forKey: .stickOrientation) ?? .local
        profile = try values.decode(Profile.self, forKey: .profile)
        try validate()
    }

    func validate() throws {
        guard version == 1 else { throw ToolError("配置格式版本应为 1。") }
        try profile.validate()
        for bindings in profile.layers.values {
            for source in bindings.keys {
                guard source.hasPrefix("key:") && Key(rawValue: String(source.dropFirst(4))) != nil else {
                    throw ToolError("无法识别来源 \(source)。使用 keys 命令查看 key: 名称。")
                }
                guard keyboardRemap else { throw ToolError("配置包含键盘绑定，请将 keyboardRemap 设为 true。") }
            }
        }
    }

    static func load(_ path: String) throws -> Self {
        try JSONDecoder().decode(Self.self, from: Data(contentsOf: file(path)))
    }

    func save(_ path: String, replace: Bool) throws {
        try validate()
        let file = Self.file(path)
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        var data = try encoder.encode(self)
        data.append(0x0a)
        if replace {
            try data.write(to: file, options: .atomic)
        } else {
            try data.write(to: file, options: .withoutOverwriting)
        }
    }

    private static func file(_ path: String) -> URL {
        URL(fileURLWithPath: NSString(string: path).expandingTildeInPath)
    }
}

struct ToolError: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}
