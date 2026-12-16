import Foundation
import XCTest
@testable import TartarusApp

final class TartarusExtraInputTests: XCTestCase {
    func testSideAPressAndReleaseUseCapturedReportAndIgnoreRepeats() {
        var decoder = TartarusExtraReports()
        XCTAssertEqual(read([0x04, 0x01], into: &decoder), .sideA(true))
        XCTAssertNil(read([0x04, 0x01], into: &decoder))
        XCTAssertNil(read([0x04, 0x00, 0xff], into: &decoder))
        XCTAssertEqual(read([0x04, 0x00], into: &decoder), .sideA(false))
        XCTAssertNil(read([0x04, 0x00], into: &decoder))
    }

    func testCycleRequiresPairedReportsAndDoesNotEmitUnobservedSlots() {
        var decoder = TartarusExtraReports()
        let recordedB = TartarusExtraReports.Cycle(kind: 0x5e, position: 2)
        let recordedC = TartarusExtraReports.Cycle(kind: 0x01, position: 1)
        XCTAssertNil(read([0x0b, 0x00], into: &decoder))
        XCTAssertNil(read([0x05, 0x5e, 0x02], into: &decoder, time: 10))
        XCTAssertNil(read([0x0b, 0x00], into: &decoder, time: 10.2))
        XCTAssertNil(read([0x05, 0x5e, 0x02], into: &decoder, time: 11))
        XCTAssertEqual(read([0x0b, 0x00], into: &decoder, time: 11.001), .cycle(recordedB))
        XCTAssertNil(read([0x05, 0x01, 0x01], into: &decoder, time: 12))
        XCTAssertEqual(read([0x0b, 0x00], into: &decoder, time: 12.001), .cycle(recordedC))
        XCTAssertEqual(recordedB.capturedButton, .sideB)
        XCTAssertEqual(recordedC.capturedButton, .sideC)
        XCTAssertNil(TartarusExtraReports.Cycle(kind: 0x01, position: 15).capturedButton)
    }

    func testStickClickRequiresPhysicalConnectionAndAnExplicitClickFlag() {
        let neutral = sample(pressed: [])
        XCTAssertEqual(TartarusStickClickReading.read(neutral), .pressed(false))
        XCTAssertEqual(TartarusStickClickReading.read(sample(pressed: ["RightStickClick"])), .pressed(true))
        XCTAssertEqual(TartarusStickClickReading.read(sample(pressed: ["LeftStickClick"])), .pressed(true))
        XCTAssertEqual(TartarusStickClickReading.read(sample(pressed: ["RightStickX", "South"])), .pressed(false))
        XCTAssertEqual(TartarusStickClickReading.read(sample(pressed: [], connected: false)), .detached)
        XCTAssertNil(TartarusStickClickReading.read(sample(pressed: ["RightStickClick"], backend: "VirtualHID")))
    }

    @MainActor
    func testOnlyConfirmedControlsAreEligibleForBindings() {
        var settings = TartarusExtraService.Settings()
        XCTAssertTrue(settings.canMap(.sideA))
        XCTAssertFalse(settings.canMap(.sideB))
        XCTAssertFalse(settings.canMap(.sideC))
        XCTAssertFalse(settings.canMap(.stickClick))

        XCTAssertFalse(settings.learn(.init(kind: 0x01, position: 1), for: .sideB))
        XCTAssertTrue(settings.learn(.init(kind: 0x5e, position: 2), for: .sideB))
        XCTAssertTrue(settings.learn(.init(kind: 0x5e, position: 2), for: .sideB))
        XCTAssertFalse(settings.canMap(.sideB))
        XCTAssertTrue(settings.learn(.init(kind: 0x5e, position: 3), for: .sideB))
        XCTAssertFalse(settings.learn(.init(kind: 0x5e, position: 3), for: .sideC))
        XCTAssertTrue(settings.canMap(.sideB))
        XCTAssertFalse(settings.canMap(.sideC))
        settings.verifiedClick = true
        XCTAssertTrue(settings.canMap(.stickClick))
    }

    private func read(
        _ prefix: [UInt8],
        into decoder: inout TartarusExtraReports,
        time: TimeInterval = 0
    ) -> TartarusExtraReports.Signal? {
        let bytes = prefix + Array(repeating: 0, count: TartarusExtraReports.size - prefix.count)
        return bytes.withUnsafeBufferPointer { decoder.read(reportID: UInt32(prefix[0]), bytes: $0, time: time) }
    }

    private func sample(pressed: [String], connected: Bool = true, backend: String = "RawUSB") -> Data {
        let values: [String: Any] = [
            "apiVersion": "openjoystickdriver/v1alpha3",
            "kind": "ControllerState",
            "connection": ["backend": backend, "transport": "USB", "isConnected": connected],
            "pressed": pressed,
        ]
        return (try? JSONSerialization.data(withJSONObject: values)) ?? Data()
    }
}
