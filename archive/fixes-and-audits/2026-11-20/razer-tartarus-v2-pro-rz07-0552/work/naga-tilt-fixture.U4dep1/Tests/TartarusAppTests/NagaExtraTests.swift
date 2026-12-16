import Foundation
import XCTest
@testable import TartarusApp

final class NagaExtraTests: XCTestCase {
    func testNativePanUsesHIDSignAndDoesNotTreatZeroAsAControl() {
        XCTAssertEqual(NagaTiltDirection(panValue: -1), .left)
        XCTAssertEqual(NagaTiltDirection(panValue: 1), .right)
        XCTAssertNil(NagaTiltDirection(panValue: 0))
    }

    func testContinuousTiltCoalescesAndDirectionChangesStayImmediate() {
        var pulses = NagaTiltPulseFilter()
        XCTAssertTrue(pulses.accept(direction: .left, timestamp: 10, deviceID: 7))
        XCTAssertFalse(pulses.accept(direction: .left, timestamp: 10.2, deviceID: 7))
        XCTAssertFalse(pulses.accept(direction: .left, timestamp: 10.4, deviceID: 7))
        XCTAssertTrue(pulses.accept(direction: .right, timestamp: 10.41, deviceID: 7))
        XCTAssertFalse(pulses.accept(direction: .right, timestamp: 10.45, deviceID: 7))
        XCTAssertFalse(pulses.accept(direction: .left, timestamp: 10.44, deviceID: 7))
        XCTAssertTrue(pulses.accept(direction: .right, timestamp: 10.81, deviceID: 7))
    }

    func testDisconnectAndSeparateDeviceResetOnlyTheRelevantInput() {
        var pulses = NagaTiltPulseFilter()
        XCTAssertTrue(pulses.accept(direction: .right, timestamp: 1, deviceID: 7))
        XCTAssertTrue(pulses.accept(direction: .right, timestamp: 1.1, deviceID: 8))
        pulses.remove(deviceID: 7)
        XCTAssertTrue(pulses.accept(direction: .right, timestamp: 1.15, deviceID: 7))
        XCTAssertFalse(pulses.accept(direction: .right, timestamp: 1.2, deviceID: 8))
        pulses.reset()
        XCTAssertTrue(pulses.accept(direction: .right, timestamp: 1.25, deviceID: 8))
    }

    func testStoredShortcutsDefaultOffAndRoundTrip() throws {
        let fresh = NagaTiltConfiguration()
        XCTAssertFalse(fresh.enabled)
        XCTAssertFalse(fresh.hasShortcuts)

        let changed = NagaTiltConfiguration(left: .init(key: .space, shift: true), right: .init(key: .tab, command: true))
        let decoded = try JSONDecoder().decode(NagaTiltConfiguration.self, from: JSONEncoder().encode(changed))
        XCTAssertEqual(decoded, changed)
        XCTAssertTrue(decoded.hasShortcuts)
        XCTAssertFalse(decoded.enabled)
        XCTAssertEqual(decoded.shortcut(for: .left).flags, .maskShift)
        XCTAssertEqual(decoded.shortcut(for: .right).flags, .maskCommand)
    }
}
