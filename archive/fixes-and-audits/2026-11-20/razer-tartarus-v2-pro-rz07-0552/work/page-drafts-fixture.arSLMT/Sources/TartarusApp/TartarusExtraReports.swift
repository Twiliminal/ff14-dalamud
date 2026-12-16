import Foundation

enum TartarusExtraButton: String, CaseIterable, Identifiable, Codable {
    case sideA, sideB, sideC, stickClick

    var id: Self { self }

    var title: String {
        switch self {
        case .sideA: "侧键 A · HyperShift"
        case .sideB: "侧键 B · 循环键位"
        case .sideC: "侧键 C · 循环配置"
        case .stickClick: "摇杆按压"
        }
    }

    var needsCalibration: Bool { self == .sideB || self == .sideC }

    var presetCount: Int {
        switch self {
        case .sideB: 8
        case .sideC: 4
        default: 0
        }
    }
}

struct TartarusExtraReports {
    struct Cycle: Codable, Hashable {
        let kind: UInt8
        let position: UInt8

        var capturedButton: TartarusExtraButton? {
            switch (kind, position) {
            case (0x5e, 0x02): .sideB
            case (0x01, 0x01): .sideC
            default: nil
            }
        }

        var hexadecimal: String { String(format: "05 %02X %02X · 0B 00", kind, position) }
    }

    enum Signal: Equatable {
        case sideA(Bool)
        case cycle(Cycle)
    }

    static let size = 48

    // The B/C captures pair a vendor report with the next empty report 11.
    // Report 5 by itself is also compatible with a device state notification.
    private var pendingCycle: (cycle: Cycle, time: TimeInterval)?
    private var pressedA = false

    mutating func read(reportID: UInt32, bytes: UnsafeBufferPointer<UInt8>, time: TimeInterval) -> Signal? {
        guard bytes.count == Self.size, reportID == UInt32(bytes[0]) else {
            pendingCycle = nil
            return nil
        }

        let candidate = pendingCycle
        pendingCycle = nil

        switch reportID {
        case 4 where bytes[1] <= 1 && bytes.dropFirst(2).allSatisfy({ $0 == 0 }):
            let isPressed = bytes[1] == 1
            guard pressedA != isPressed else { return nil }
            pressedA = isPressed
            return .sideA(isPressed)

        case 5 where bytes.dropFirst(3).allSatisfy({ $0 == 0 }):
            let cycle = Cycle(kind: bytes[1], position: bytes[2])
            pendingCycle = (cycle, time)
            return nil

        case 11 where bytes.dropFirst().allSatisfy({ $0 == 0 }):
            guard let candidate,
                  (0...0.025).contains(time - candidate.time) else { return nil }
            return .cycle(candidate.cycle)

        default:
            return nil
        }
    }
}
