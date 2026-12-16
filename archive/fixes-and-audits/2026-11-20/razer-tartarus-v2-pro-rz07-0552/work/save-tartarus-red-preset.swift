import AppKit
import Darwin
import Foundation
import IOKit

@main
enum SaveTartarusRedPreset {
    private struct Preset: Codable {
        let brightness: UInt8?
        let effect: LEDDevice.Effect?
    }

    @MainActor
    static func main() async {
        let identifier = "local.tartarus.v2pro.arrows"
        let appURL = URL(fileURLWithPath: "/Applications/RAZER驱动.app")
        let key = "TartarusV2ProAppliedLighting"
        do {
            guard Bundle(url: appURL)?.bundleIdentifier == identifier,
                  case let .attached(attachment) = TartarusUSBMonitor.current()
            else { throw Failure.message("Expected the installed driver and one Tartarus V2 Pro.") }
            let service = IOServiceGetMatchingService(kIOMainPortDefault, IORegistryEntryIDMatching(attachment.registryID))
            guard service != IO_OBJECT_NULL else { throw Failure.message("Tartarus disconnected during detection.") }
            defer { IOObjectRelease(service) }
            guard let serial = IORegistryEntryCreateCFProperty(service, "USB Serial Number" as CFString,
                                                               kCFAllocatorDefault, 0)?.takeRetainedValue() as? String,
                  !serial.isEmpty else { throw Failure.message("The same-device identifier is unavailable.") }

            let brightness = try await LEDDevice().readBrightness(at: attachment.registryID)
            let app = NSRunningApplication.runningApplications(withBundleIdentifier: identifier)
                .first { $0.bundleURL?.path == appURL.path && $0.processIdentifier == 866 }
            guard let app, let preferences = UserDefaults(suiteName: identifier),
                  TartarusUSBMonitor.current() == .attached(attachment)
            else { throw Failure.message("The driver process or expected USB attachment changed.") }

            var presets: [String: Preset] = [:]
            if let existing = preferences.data(forKey: key) {
                presets = try JSONDecoder().decode([String: Preset].self, from: existing)
            }
            presets[serial] = Preset(brightness: brightness == 0 ? 255 : brightness,
                                    effect: .staticColor(red: 255, green: 0, blue: 0))
            let data = try JSONEncoder().encode(presets)
            preferences.set(data, forKey: key)
            guard preferences.synchronize(), preferences.data(forKey: key) == data
            else { throw Failure.message("The new local preset could not be verified.") }

            guard app.terminate() else { throw Failure.message("The local lighting preset was saved but the panel did not accept normal quit.") }
            for _ in 0..<45 where !app.isTerminated {
                try await Task.sleep(for: .milliseconds(70))
            }
            guard app.isTerminated else { throw Failure.message("The local lighting preset was saved but the panel has not yet exited.") }
            print("Saved static red #FF0000 for the attached device; retained brightness \(brightness == 0 ? 255 : brightness)/255.")
        } catch {
            fputs("\(error.localizedDescription)\n", stderr)
            exit(1)
        }
    }

    private enum Failure: LocalizedError {
        case message(String)
        var errorDescription: String? {
            switch self { case .message(let message): message }
        }
    }
}
