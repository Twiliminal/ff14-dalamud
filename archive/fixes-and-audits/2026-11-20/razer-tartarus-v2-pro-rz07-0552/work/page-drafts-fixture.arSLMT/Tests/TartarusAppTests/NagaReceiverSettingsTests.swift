import XCTest
@testable import TartarusApp

final class NagaReceiverSettingsTests: XCTestCase {
    private typealias Settings = NagaReceiverSettings
    private typealias Request = Settings.Request

    func testExactReceiverCommandEncodingAndBounds() throws {
        let dpi = try Request.writeDPI(x: 100, y: 30_000).encode()
        XCTAssertEqual(dpi.count, 90)
        XCTAssertEqual(Array(dpi[0...14]), [0, 0x1f, 0, 0, 0, 7, 4, 5, 1, 0, 100, 0x75, 0x30, 0, 0])
        XCTAssertEqual(dpi[88], 0x26)
        XCTAssertEqual(Array(Request.readDPI.encode()[5...7]), [7, 4, 0x85])
        XCTAssertEqual(Array(Request.readPolling.encode()[5...8]), [1, 0, 0x85, 0])
        XCTAssertEqual(Array(Request.readBattery.encode()[5...9]), [2, 7, 0x80, 0, 0])
        XCTAssertEqual(try Settings.pollingRates.map { try Request.writePolling($0).encode()[8] }, [8, 2, 1])
        XCTAssertThrowsError(try Request.writeDPI(x: 99, y: 1_600))
        XCTAssertThrowsError(try Request.writeDPI(x: 1_600, y: 30_001))
        XCTAssertThrowsError(try Request.writePolling(2_000))
    }

    func testReceiverOnlyAcceptsCompleteMatchingResponses() throws {
        let readDPI = Request.readDPI
        let values: [UInt8] = [1, 0x06, 0x40, 0x06, 0x40, 0, 0]
        let valid = reply(for: readDPI, status: 2, data: values)
        XCTAssertEqual(try readDPI.accept(valid), values)
        XCTAssertNil(try Request.readPolling.accept(valid))
        XCTAssertNil(try readDPI.accept(reply(for: readDPI, status: 1)))

        XCTAssertThrowsError(try readDPI.accept(reply(for: readDPI, status: 4))) { error in
            guard case Settings.SettingsError.rejected(4) = error else { return XCTFail("Wrong device error \(error)") }
        }
        XCTAssertThrowsError(try readDPI.accept(reply(for: readDPI, status: 2)))
        XCTAssertThrowsError(try readDPI.accept(Array(valid.dropLast())))
        var corrupt = valid
        corrupt[88] ^= 1
        XCTAssertThrowsError(try readDPI.accept(corrupt))
    }

    func testRefreshingReceiverRetainsOnlyEditedFields() async throws {
        try await MainActor.run {
            let previous = NagaReceiverEditor.Draft(Settings.Snapshot(
                receiverID: 20, dpiX: 1600, dpiY: 1600, pollingHz: 500, batteryPercent: nil
            ))
            let current = NagaReceiverEditor.Draft(Settings.Snapshot(
                receiverID: 20, dpiX: 1200, dpiY: 1200, pollingHz: 1000, batteryPercent: nil
            ))
            var draft = previous
            draft.dpiX = "2500"

            let merged = draft.refreshed(from: previous, to: current)
            let values = try merged.values()
            XCTAssertEqual(values.x, 2500)
            XCTAssertEqual(values.y, 1200)
            XCTAssertEqual(values.rate, 1000)
        }
    }

    private func reply(for request: Request, status: UInt8, data: [UInt8] = []) -> [UInt8] {
        var bytes = [UInt8](repeating: 0, count: 90)
        bytes[0] = status
        bytes[1] = 0x1f
        bytes[5] = UInt8(data.count)
        bytes[6] = request.commandClass
        bytes[7] = request.command
        bytes.replaceSubrange(8..<(8 + data.count), with: data)
        bytes[88] = bytes[2..<88].reduce(0, ^)
        return bytes
    }
}
