import Foundation

@main
struct LEDProbe {
    static func main() async {
        let device = LEDDevice()
        do {
            switch Array(CommandLine.arguments.dropFirst()) {
            case []:
                print("Brightness \(try await device.readBrightness())")
            case let args where args.count == 2 && args[0] == "brightness":
                guard let value = UInt8(args[1]) else { throw ProbeError.invalidArgument }
                try await device.setBrightness(to: value)
                print("Verified brightness \(value)")
            case let args where args.count == 2 && args[0] == "static":
                guard args[1].count == 6, let rgb = UInt32(args[1], radix: 16) else { throw ProbeError.invalidArgument }
                try await device.setEffect(.staticColor(red: UInt8((rgb >> 16) & 255), green: UInt8((rgb >> 8) & 255), blue: UInt8(rgb & 255)))
                print("Static command acknowledged")
            case ["off"]:
                try await device.setEffect(.off)
                print("Off command acknowledged")
            default:
                throw ProbeError.invalidArgument
            }
        } catch {
            FileHandle.standardError.write(Data((error.localizedDescription + "\n").utf8))
            exit(1)
        }
    }

    private enum ProbeError: LocalizedError {
        case invalidArgument

        var errorDescription: String? {
            "Usage: led-probe [brightness 0-255 | static RRGGBB | off]"
        }
    }
}
