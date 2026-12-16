import Foundation

@main
struct MockTests {
    static func main() async throws {
        let work = URL(fileURLWithPath: FileManager.default.currentDirectoryPath, isDirectory: true).appendingPathComponent("work")
        let executable = work.appendingPathComponent("ojd-mock.py")
        let stateFile = work.appendingPathComponent("ojd-mock.json")
        let controller = OJDController(executable: executable)

        func set(_ fields: [String: Any]) throws {
            try JSONSerialization.data(withJSONObject: fields).write(to: stateFile, options: .atomic)
        }

        func commands() throws -> [[String]] {
            let object = try JSONSerialization.jsonObject(with: Data(contentsOf: stateFile)) as? [String: Any]
            return object?["commands"] as? [[String]] ?? []
        }

        try set(["session": "Active"])
        let alreadyAnalog = try await controller.restoreAnalog()
        let initialCommands = try commands()
        precondition(alreadyAnalog.analogReady && initialCommands.isEmpty)

        let prepared = try await controller.prepareKeyboard()
        precondition(prepared.suspended && !prepared.virtualPublished && prepared.suspendedByOperation)
        let alreadyPaused = try await controller.prepareKeyboard()
        precondition(alreadyPaused.suspended && !alreadyPaused.suspendedByOperation)
        let restored = try await controller.restoreAnalog()
        let savedCommands = try commands()
        precondition(restored.analogReady && restored.virtualPublished && !restored.suspended)
        precondition(savedCommands == [
            ["controller", "suspend", "E-TEST000000000000"],
            ["controller", "resume", "E-TEST000000000000"],
        ])

        try set(["session": "Active", "duplicate": true])
        let duplicate = await controller.inspect()
        precondition(duplicate.conflict != nil && !duplicate.canRestore)
        do {
            _ = try await controller.prepareKeyboard()
            preconditionFailure("Expected ambiguous controller to be blocked")
        } catch {
            let duplicateCommands = try commands()
            precondition(duplicateCommands.isEmpty)
        }

        try set(["session": "Active", "profile": "Another profile"])
        do {
            _ = try await controller.restoreAnalog()
            preconditionFailure("Expected mismatched profile to be blocked")
        } catch {
            let profileCommands = try commands()
            precondition(profileCommands.isEmpty)
        }

        try set(["session": "Active", "keepPublication": true])
        do {
            _ = try await controller.prepareKeyboard()
            preconditionFailure("Expected published-while-suspended to be rejected")
        } catch {
            let failedPreparationCommands = try commands()
            precondition(failedPreparationCommands == [
                ["controller", "suspend", "E-TEST000000000000"],
                ["controller", "resume", "E-TEST000000000000"],
            ])
        }

        try set(["session": "Active", "missingPublication": true])
        let republished = try await controller.restoreAnalog()
        let recoveryCommands = try commands()
        precondition(republished.analogReady && recoveryCommands == [
            ["controller", "suspend", "E-TEST000000000000"],
            ["controller", "resume", "E-TEST000000000000"],
        ])

        try set(["session": "Active", "persona": "Generic"])
        let corrected = try await controller.restoreAnalog()
        let overrideCommands = try commands()
        precondition(corrected.analogReady && overrideCommands == [
            ["virtual", "set", "game-controller-compatible", "1532:02eb"],
        ])

        for fields: [String: Any] in [
            ["session": "Active", "unexpectedAction": true],
            ["session": "Active", "unreadableProfiles": true],
            ["session": "Active", "profile": "Another profile"],
        ] {
            try set(fields)
            do {
                _ = try await controller.prepareKeyboard()
                preconditionFailure("Expected unverified profile to be blocked")
            } catch {
                let blockedCommands = try commands()
                precondition(blockedCommands.isEmpty)
            }
        }

        let absent = OJDController(executable: work.appendingPathComponent("missing-CLI"))
        let withoutOJD = try await absent.prepareKeyboard()
        precondition(!withoutOJD.available && !withoutOJD.serviceRunning)
        print("OJD read-only and mock transition paths passed")
    }
}
