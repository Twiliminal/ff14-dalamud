public enum StickSource: String, Codable {
    case right, left, dpad
}

public enum StickOrientation: String, Codable {
    case local, standard, halfTurn, quarterTurn
}

public struct StickFrame: Equatable {
    public let buttons: UInt16
    public let leftX: Int16
    public let leftY: Int16
    public let rightX: Int16
    public let rightY: Int16

    // This report shape was captured on RZ07-0552, USB release 0x0101.
    public init?(bytes: [UInt8]) {
        guard bytes.count == 20, bytes[0] == 0, bytes[1] == 20 else { return nil }
        func unsigned(_ offset: Int) -> UInt16 {
            UInt16(bytes[offset]) | (UInt16(bytes[offset + 1]) << 8)
        }
        buttons = unsigned(2)
        leftX = Int16(bitPattern: unsigned(6))
        leftY = Int16(bitPattern: unsigned(8))
        rightX = Int16(bitPattern: unsigned(10))
        rightY = Int16(bitPattern: unsigned(12))
    }

    public func position(
        source: StickSource = .right, orientation: StickOrientation = .local
    ) -> (x: Double, y: Double) {
        func normalized(_ value: Int16) -> Double {
            Double(value) / (value < 0 ? 32768 : 32767)
        }
        let x: Double
        let y: Double
        switch source {
        case .right:
            (x, y) = (normalized(rightX), normalized(rightY))
        case .left:
            (x, y) = (normalized(leftX), normalized(leftY))
        case .dpad:
            x = (buttons & 0x0008 == 0 ? 0 : 1) - (buttons & 0x0004 == 0 ? 0 : 1)
            y = (buttons & 0x0001 == 0 ? 0 : 1) - (buttons & 0x0002 == 0 ? 0 : 1)
        }
        switch orientation {
        case .local: return (-y, -x)
        case .standard: return (x, -y)
        case .halfTurn: return (-x, y)
        case .quarterTurn: return (y, x)
        }
    }
}
