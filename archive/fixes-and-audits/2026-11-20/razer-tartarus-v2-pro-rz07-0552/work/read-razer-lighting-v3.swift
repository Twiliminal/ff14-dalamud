import Foundation

@main
enum ReadDeviceLighting {
    static func main() async throws {
        guard case .attached(let unit) = TartarusUSBMonitor.current() else {
            print("One V2 Pro USB attachment was not present.")
            return
        }
        print("V2 Pro brightness (read only): \(try await LEDDevice().readBrightness(at: unit.registryID)) / 255")
    }
}
