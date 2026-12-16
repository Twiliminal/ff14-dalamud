import Foundation

typealias Receiver = NagaReceiverSettings
typealias Request = Receiver.Request

@main
struct Probe {
    static func main() async throws {
        let dpiRead = Request.readDPI
        let dpi = try Request.writeDPI(x: 100, y: 30_000)
        let polling = try Receiver.pollingRates.map { try Request.writePolling($0).encode()[8] }
        precondition(polling == [8, 2, 1])
        precondition(Array(dpi.encode()[0...14]) == [0, 0x1f, 0, 0, 0, 7, 4, 5, 1, 0, 100, 0x75, 0x30, 0, 0])
        precondition(dpi.encode()[88] == 0x26)
        precondition(Array(dpiRead.encode()[5...7]) == [7, 4, 0x85])
        precondition(Array(Request.readPolling.encode()[5...8]) == [1, 0, 0x85, 0])
        precondition(Array(Request.readBattery.encode()[5...9]) == [2, 7, 0x80, 0, 0])
        let expectedDPI: [UInt8] = [1, 0x06, 0x40, 0x06, 0x40, 0, 0]
        var reply = fixture(dpiRead, status: 2, data: expectedDPI)
        let accepted = try dpiRead.accept(reply)
        precondition(accepted == expectedDPI)
        let stale = try Request.readPolling.accept(reply)
        precondition(stale == nil)
        let busy = try dpiRead.accept(fixture(dpiRead, status: 1, data: []))
        precondition(busy == nil)
        do {
            _ = try dpiRead.accept(fixture(dpiRead, status: 4, data: []))
            preconditionFailure("timeout was accepted")
        } catch Receiver.SettingsError.rejected(4) {}
        do {
            _ = try dpiRead.accept(fixture(dpiRead, status: 2, data: []))
            preconditionFailure("missing arguments were accepted")
        } catch Receiver.SettingsError.malformedReply {}
        reply[88] ^= 1
        do {
            _ = try dpiRead.accept(reply)
            preconditionFailure("invalid checksum was accepted")
        } catch Receiver.SettingsError.malformedReply {}
        do {
            _ = try await Receiver().apply(dpiX: 99, dpiY: 1600, pollingHz: 500)
            preconditionFailure("out-of-range DPI was accepted")
        } catch Receiver.SettingsError.invalidDPI {}
        do {
            _ = try await Receiver().apply(dpiX: 1600, dpiY: 1600, pollingHz: 2000)
            preconditionFailure("unsupported polling rate was accepted")
        } catch Receiver.SettingsError.invalidPolling {}
        if !Receiver.isAvailable() {
            do {
                _ = try await Receiver().read()
                preconditionFailure("absent receiver returned a snapshot")
            } catch Receiver.SettingsError.receiverMissing {}
            print("exact USB receiver unavailable")
        }
        print("request encoding, readback, stale/busy, malformed framing, and no-hardware validation passed")
    }
    private static func fixture(_ request: Request, status: UInt8, data: [UInt8]) -> [UInt8] {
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
