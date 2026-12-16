import Foundation

@main
struct Probe {
    static func main() async throws {
        let arguments = Array(CommandLine.arguments.dropFirst())
        let controller = arguments.isEmpty
            ? OJDController()
            : OJDController(executable: URL(fileURLWithPath: arguments[0]))
        let snapshot: OJDController.Snapshot
        switch arguments.dropFirst().first {
        case "prepare": snapshot = try await controller.prepareKeyboard()
        case "restore": snapshot = try await controller.restoreAnalog()
        default: snapshot = await controller.inspect()
        }
        print(snapshot)
    }
}
