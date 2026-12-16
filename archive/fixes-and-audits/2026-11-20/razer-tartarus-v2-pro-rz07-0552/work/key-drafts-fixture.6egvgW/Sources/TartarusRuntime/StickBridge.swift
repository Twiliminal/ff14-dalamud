import Foundation
import TartarusCore

public struct StickBridge {
    let source: StickSource
    let orientation: StickOrientation
    public private(set) var ready = false

    public init(source: StickSource = .right, orientation: StickOrientation = .local) {
        self.source = source
        self.orientation = orientation
    }

    public mutating func reset() {
        ready = false
    }

    public mutating func accept(_ packet: [UInt8]) -> (x: Double, y: Double)? {
        guard let frame = StickFrame(bytes: packet) else { return nil }
        let position = frame.position(source: source, orientation: orientation)
        // The first packet after open can contain full-scale values before the resting sample.
        if !ready {
            guard abs(position.x) <= 0.12, abs(position.y) <= 0.12 else { return nil }
            ready = true
        }
        return position
    }
}
