import Foundation

@main
struct Probe {
    static func main() {
        let status = NagaDevice.snapshot()
        print("Naga BLE connected", status.bluetoothConnected)
        print("Naga HyperSpeed receiver", status.receiverPresent)
        print("Naga battery", status.batteryPercent.map(String.init) ?? "unavailable")
        if let battery = status.batteryPercent {
            precondition(status.bluetoothConnected && (0...100).contains(battery))
        }
    }
}
