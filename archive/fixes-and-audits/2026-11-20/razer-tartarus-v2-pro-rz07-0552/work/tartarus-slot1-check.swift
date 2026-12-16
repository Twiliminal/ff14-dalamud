import Darwin
import Foundation

@main
enum SlotCheck {
    static func main() async {
        guard CommandLine.arguments.count == 2,
              let action = CommandLine.arguments.last,
              ["--write-static-red", "--read-brightness", "--read-last-reply"].contains(action),
              case let .attached(attachment) = TartarusUSBMonitor.current()
        else {
            fputs("This operation requires exactly one connected Tartarus V2 Pro and an explicit action.\n", stderr)
            exit(2)
        }
        do {
            let lighting = LEDDevice()
            if action == "--write-static-red" {
                try await lighting.writeFirstSlotColor(.staticColor(red: 255, green: 0, blue: 0),
                                                        at: attachment.registryID)
                print("Validated acknowledgement for first-slot static RGB #FF0000.")
            } else if action == "--read-last-reply" {
                let result = try await lighting.readPreviousReply(at: attachment.registryID)
                print("Last feature reply (GET only): \(result.map { String(format: "%02x", $0) }.joined(separator: " "))")
            } else {
                let brightness = try await lighting.readBrightness(at: attachment.registryID)
                print("Brightness (read only): \(brightness)/255.")
            }
            print(String(format: "USB attachment ID: 0x%llx", attachment.registryID))
        } catch {
            fputs("\(error.localizedDescription)\n", stderr)
            exit(1)
        }
    }
}
