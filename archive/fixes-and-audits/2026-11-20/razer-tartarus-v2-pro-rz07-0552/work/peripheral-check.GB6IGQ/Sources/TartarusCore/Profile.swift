import Foundation

/// Names refer to physical positions on the ANSI layout. macOS applies its active input source.
public enum Key: String, Codable, CaseIterable, Sendable {
    case a, b, c, d, e, f, g, h, i, j, k, l, m, n, o, p, q, r, s, t, u, v, w, x, y, z
    case digit0, digit1, digit2, digit3, digit4, digit5, digit6, digit7, digit8, digit9
    case returnKey, escape, backspace, tab, space
    case minus, equals, leftBracket, rightBracket, backslash, semicolon, quote, grave, comma, period, slash
    case capsLock
    case f1, f2, f3, f4, f5, f6, f7, f8, f9, f10, f11, f12, f13, f14, f15, f16, f17, f18, f19, f20
    case insert, home, pageUp, forwardDelete, end, pageDown
    case rightArrow, leftArrow, downArrow, upArrow
    case keypadClear, keypadDivide, keypadMultiply, keypadMinus, keypadPlus, keypadEnter
    case keypad0, keypad1, keypad2, keypad3, keypad4, keypad5, keypad6, keypad7, keypad8, keypad9
    case keypadDecimal, keypadEquals, menu
    case leftControl, leftShift, leftOption, leftCommand, rightControl, rightShift, rightOption, rightCommand

    public enum Modifier: Sendable {
        case control, shift, option, command
    }

    public var modifier: Modifier? {
        switch self {
        case .leftControl, .rightControl: .control
        case .leftShift, .rightShift: .shift
        case .leftOption, .rightOption: .option
        case .leftCommand, .rightCommand: .command
        default: nil
        }
    }

    public var virtualKeyCode: UInt16 { codes.virtual }
    public var hidUsage: UInt16 { codes.hid }

    public static func fromHIDUsage(_ usage: UInt16) -> Self? {
        byHIDUsage[usage]
    }

    private static let byHIDUsage = Dictionary(uniqueKeysWithValues: allCases.map { ($0.hidUsage, $0) })

    private var codes: (virtual: UInt16, hid: UInt16) {
        switch self {
        case .a: (0x00, 0x04)
        case .b: (0x0B, 0x05)
        case .c: (0x08, 0x06)
        case .d: (0x02, 0x07)
        case .e: (0x0E, 0x08)
        case .f: (0x03, 0x09)
        case .g: (0x05, 0x0A)
        case .h: (0x04, 0x0B)
        case .i: (0x22, 0x0C)
        case .j: (0x26, 0x0D)
        case .k: (0x28, 0x0E)
        case .l: (0x25, 0x0F)
        case .m: (0x2E, 0x10)
        case .n: (0x2D, 0x11)
        case .o: (0x1F, 0x12)
        case .p: (0x23, 0x13)
        case .q: (0x0C, 0x14)
        case .r: (0x0F, 0x15)
        case .s: (0x01, 0x16)
        case .t: (0x11, 0x17)
        case .u: (0x20, 0x18)
        case .v: (0x09, 0x19)
        case .w: (0x0D, 0x1A)
        case .x: (0x07, 0x1B)
        case .y: (0x10, 0x1C)
        case .z: (0x06, 0x1D)
        case .digit0: (0x1D, 0x27)
        case .digit1: (0x12, 0x1E)
        case .digit2: (0x13, 0x1F)
        case .digit3: (0x14, 0x20)
        case .digit4: (0x15, 0x21)
        case .digit5: (0x17, 0x22)
        case .digit6: (0x16, 0x23)
        case .digit7: (0x1A, 0x24)
        case .digit8: (0x1C, 0x25)
        case .digit9: (0x19, 0x26)
        case .returnKey: (0x24, 0x28)
        case .escape: (0x35, 0x29)
        case .backspace: (0x33, 0x2A)
        case .tab: (0x30, 0x2B)
        case .space: (0x31, 0x2C)
        case .minus: (0x1B, 0x2D)
        case .equals: (0x18, 0x2E)
        case .leftBracket: (0x21, 0x2F)
        case .rightBracket: (0x1E, 0x30)
        case .backslash: (0x2A, 0x31)
        case .semicolon: (0x29, 0x33)
        case .quote: (0x27, 0x34)
        case .grave: (0x32, 0x35)
        case .comma: (0x2B, 0x36)
        case .period: (0x2F, 0x37)
        case .slash: (0x2C, 0x38)
        case .capsLock: (0x39, 0x39)
        case .f1: (0x7A, 0x3A)
        case .f2: (0x78, 0x3B)
        case .f3: (0x63, 0x3C)
        case .f4: (0x76, 0x3D)
        case .f5: (0x60, 0x3E)
        case .f6: (0x61, 0x3F)
        case .f7: (0x62, 0x40)
        case .f8: (0x64, 0x41)
        case .f9: (0x65, 0x42)
        case .f10: (0x6D, 0x43)
        case .f11: (0x67, 0x44)
        case .f12: (0x6F, 0x45)
        case .f13: (0x69, 0x68)
        case .f14: (0x6B, 0x69)
        case .f15: (0x71, 0x6A)
        case .f16: (0x6A, 0x6B)
        case .f17: (0x40, 0x6C)
        case .f18: (0x4F, 0x6D)
        case .f19: (0x50, 0x6E)
        case .f20: (0x5A, 0x6F)
        case .insert: (0x72, 0x49)
        case .home: (0x73, 0x4A)
        case .pageUp: (0x74, 0x4B)
        case .forwardDelete: (0x75, 0x4C)
        case .end: (0x77, 0x4D)
        case .pageDown: (0x79, 0x4E)
        case .rightArrow: (0x7C, 0x4F)
        case .leftArrow: (0x7B, 0x50)
        case .downArrow: (0x7D, 0x51)
        case .upArrow: (0x7E, 0x52)
        case .keypadClear: (0x47, 0x53)
        case .keypadDivide: (0x4B, 0x54)
        case .keypadMultiply: (0x43, 0x55)
        case .keypadMinus: (0x4E, 0x56)
        case .keypadPlus: (0x45, 0x57)
        case .keypadEnter: (0x4C, 0x58)
        case .keypad0: (0x52, 0x62)
        case .keypad1: (0x53, 0x59)
        case .keypad2: (0x54, 0x5A)
        case .keypad3: (0x55, 0x5B)
        case .keypad4: (0x56, 0x5C)
        case .keypad5: (0x57, 0x5D)
        case .keypad6: (0x58, 0x5E)
        case .keypad7: (0x59, 0x5F)
        case .keypad8: (0x5B, 0x60)
        case .keypad9: (0x5C, 0x61)
        case .keypadDecimal: (0x41, 0x63)
        case .keypadEquals: (0x51, 0x67)
        case .menu: (0x6E, 0x65)
        case .leftControl: (0x3B, 0xE0)
        case .leftShift: (0x38, 0xE1)
        case .leftOption: (0x3A, 0xE2)
        case .leftCommand: (0x37, 0xE3)
        case .rightControl: (0x3E, 0xE4)
        case .rightShift: (0x3C, 0xE5)
        case .rightOption: (0x3D, 0xE6)
        case .rightCommand: (0x36, 0xE7)
        }
    }
}

public enum Binding: Equatable, Sendable, Codable {
    case key(Key)
    case chord([Key])
    case momentaryLayer(String)
    case toggleLayer(String)
    case disabled

    private enum CodingKeys: String, CodingKey {
        case type, key, keys, layer
    }

    private enum Kind: String, Codable {
        case key, chord, momentaryLayer, toggleLayer, disabled
    }

    public init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        switch try values.decode(Kind.self, forKey: .type) {
        case .key: self = .key(try values.decode(Key.self, forKey: .key))
        case .chord: self = .chord(try values.decode([Key].self, forKey: .keys))
        case .momentaryLayer: self = .momentaryLayer(try values.decode(String.self, forKey: .layer))
        case .toggleLayer: self = .toggleLayer(try values.decode(String.self, forKey: .layer))
        case .disabled: self = .disabled
        }
    }

    public func encode(to encoder: any Encoder) throws {
        var values = encoder.container(keyedBy: CodingKeys.self)
        switch self {
        case .key(let key):
            try values.encode(Kind.key, forKey: .type)
            try values.encode(key, forKey: .key)
        case .chord(let keys):
            try values.encode(Kind.chord, forKey: .type)
            try values.encode(keys, forKey: .keys)
        case .momentaryLayer(let layer):
            try values.encode(Kind.momentaryLayer, forKey: .type)
            try values.encode(layer, forKey: .layer)
        case .toggleLayer(let layer):
            try values.encode(Kind.toggleLayer, forKey: .type)
            try values.encode(layer, forKey: .layer)
        case .disabled:
            try values.encode(Kind.disabled, forKey: .type)
        }
    }
}

public struct JoystickConfig: Codable, Equatable, Sendable {
    public enum Output: String, Codable, CaseIterable, Sendable {
        case wasd, arrows
    }

    public var deadZone: Double
    public var hysteresis: Double
    public var diagonals: Bool
    public var output: Output

    public init(
        deadZone: Double = 0.25,
        hysteresis: Double = 0,
        diagonals: Bool = true,
        output: Output = .wasd
    ) {
        self.deadZone = deadZone
        self.hysteresis = hysteresis
        self.diagonals = diagonals
        self.output = output
    }

    private enum CodingKeys: String, CodingKey {
        case deadZone, hysteresis, diagonals, output
    }

    public init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        let defaults = Self()
        deadZone = try values.decodeIfPresent(Double.self, forKey: .deadZone) ?? defaults.deadZone
        hysteresis = try values.decodeIfPresent(Double.self, forKey: .hysteresis) ?? defaults.hysteresis
        diagonals = try values.decodeIfPresent(Bool.self, forKey: .diagonals) ?? defaults.diagonals
        output = try values.decodeIfPresent(Output.self, forKey: .output) ?? defaults.output
    }
}

public struct Profile: Codable, Equatable, Sendable {
    public var name: String
    public var baseLayer: String
    public var layers: [String: [String: Binding]]
    public var joystick: JoystickConfig?

    public init(
        name: String,
        baseLayer: String = "base",
        layers: [String: [String: Binding]],
        joystick: JoystickConfig? = nil
    ) {
        self.name = name
        self.baseLayer = baseLayer
        self.layers = layers
        self.joystick = joystick
    }

    private enum CodingKeys: String, CodingKey {
        case name, baseLayer, layers, joystick
    }

    public init(from decoder: any Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        name = try values.decode(String.self, forKey: .name)
        baseLayer = try values.decode(String.self, forKey: .baseLayer)
        layers = try values.decode([String: [String: Binding]].self, forKey: .layers)
        joystick = try values.decodeIfPresent(JoystickConfig.self, forKey: .joystick)
        try validate()
    }

    public func validate() throws {
        guard !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            throw ProfileError("Profile name is empty.")
        }
        guard layers[baseLayer] != nil else {
            throw ProfileError("Base layer '\(baseLayer)' is missing.")
        }

        for layer in layers.keys.sorted() {
            guard Self.validIdentifier(layer) else {
                throw ProfileError("Invalid layer name '\(layer)'.")
            }
            for (source, binding) in layers[layer, default: [:]].sorted(by: { $0.key < $1.key }) {
                guard Self.validIdentifier(source) else {
                    throw ProfileError("Invalid input ID '\(source)' in layer '\(layer)'.")
                }

                switch binding {
                case .chord(let keys):
                    guard keys.count >= 2, Set(keys).count == keys.count else {
                        throw ProfileError("Chord '\(source)' in layer '\(layer)' needs at least two distinct keys.")
                    }
                case .momentaryLayer(let target), .toggleLayer(let target):
                    guard layers[target] != nil else {
                        throw ProfileError("Input '\(source)' in layer '\(layer)' references missing layer '\(target)'.")
                    }
                case .key, .disabled:
                    break
                }
            }
        }

        if let joystick {
            guard joystick.deadZone >= 0, joystick.deadZone < 1 else {
                throw ProfileError("Joystick deadZone must be at least 0 and below 1.")
            }
            guard joystick.hysteresis >= 0, joystick.hysteresis <= joystick.deadZone else {
                throw ProfileError("Joystick hysteresis must be between 0 and deadZone.")
            }
        }
    }

    private static func validIdentifier(_ value: String) -> Bool {
        !value.isEmpty
            && value.trimmingCharacters(in: .whitespacesAndNewlines) == value
            && value.rangeOfCharacter(from: .controlCharacters) == nil
    }
}

public struct ProfileError: LocalizedError, Equatable, Sendable {
    public let message: String
    public var errorDescription: String? { message }

    public init(_ message: String) {
        self.message = message
    }
}
