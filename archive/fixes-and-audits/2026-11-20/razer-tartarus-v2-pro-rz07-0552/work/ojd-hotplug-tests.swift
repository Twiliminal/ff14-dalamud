import Foundation

@main
struct HotplugTests {
    static func main() async throws {
        let work = URL(fileURLWithPath: FileManager.default.currentDirectoryPath, isDirectory: true).appendingPathComponent("work")
        let executable = work.appendingPathComponent("ojd-hotplug-mock.py")
        let stateFile = work.appendingPathComponent("ojd-hotplug-mock.json")
        let controller = OJDController(executable: executable)
        let session = "E-TEST000000000000"
        let oldSession = "E-TEST999999999999"
        let activeProfile: [String: Any] = ["session": "Active"]
        let upCommands = [["service", "stop"], ["service", "start"]]

        func set(_ values: [String: Any]) throws {
            let data = try JSONSerialization.data(withJSONObject: activeProfile.merging(values) { _, new in new })
            try data.write(to: stateFile, options: .atomic)
        }

        @Sendable func state() throws -> [String: Any] {
            try JSONSerialization.jsonObject(with: Data(contentsOf: stateFile)) as? [String: Any] ?? [:]
        }

        func assertCommands(_ expected: [[String]]) throws {
            let calls = try state()["commands"] as? [[String]] ?? []
            precondition(calls == expected, "Actual commands: \(calls). Expected commands: \(expected).")
        }

        try set([:])
        let healthy = try await controller.recoverAfterAttach(
            expectedSessionID: session, previousSessionID: oldSession, attachmentIsCurrent: { true }
        )
        precondition(healthy.analogReady && healthy.sessionID == session && healthy.deviceUnitID != nil)
        try assertCommands([])

        for (expected, previous, current) in [
            (session, session, true), (oldSession, session, true), (session, oldSession, false)
        ] {
            try set(["failedPublication": true])
            do {
                _ = try await controller.recoverAfterAttach(
                    expectedSessionID: expected, previousSessionID: previous, attachmentIsCurrent: { current }
                )
                preconditionFailure("Stale or cancelled attempt should fail")
            } catch {
                try assertCommands([])
            }
        }

        try set(["failedPublication": true])
        let failure = await controller.inspect()
        precondition(failure.canRecoverAfterAttach && failure.publicationState == "Failed")
        let reopened = try await controller.recoverAfterAttach(
            expectedSessionID: session, previousSessionID: oldSession, attachmentIsCurrent: { true }
        )
        precondition(reopened.analogReady)
        try assertCommands([["controller","suspend",session],["controller","resume",session]])

        try set(["failedPublication": true])
        do {
            _ = try await controller.recoverAfterAttach(
                expectedSessionID: session, previousSessionID: oldSession,
                attachmentIsCurrent: { (try? state()["session"] as? String) != "Suspended" }
            )
            preconditionFailure("Mid-operation detach cannot verify")
        } catch {
            try assertCommands([["controller","suspend",session],["controller","resume",session]])
        }

        for fields: [String: Any] in [
            ["missingPublication": true], ["missingPublication": true, "notPublishedReason": "Suppressed"],
            ["failedPublication": true, "discovery": "HID"], ["failedPublication": true, "session": "Suspended"],
            ["failedPublication": true, "profile": "Other"], ["persona": "Generic", "overrideScope": "Unit"],
            ["failedPublication": true, "outputDisabled": true],
        ] {
            try set(fields)
            let skipped = try await controller.recoverAfterAttach(
                expectedSessionID: session, previousSessionID: nil, attachmentIsCurrent: { true }
            )
            precondition(!skipped.canRecoverAfterAttach)
            try assertCommands([])
        }

        try set(["persona": "Generic"])
        let repaired = try await controller.recoverAfterAttach(
            expectedSessionID: session, previousSessionID: oldSession, attachmentIsCurrent: { true }
        )
        precondition(repaired.analogReady)
        try assertCommands([["virtual", "set", "game-controller-compatible", session]])

        try set([:])
        let restarted = try await controller.restartForStaleWine(
            expectedSessionID: session, attachmentIsCurrent: { true }, gameIsCurrent: { true }
        )
        precondition(restarted.analogReady && restarted.sessionID != session)
        try assertCommands(upCommands)

        for fields: [String: Any] in [
            ["extraController": true], ["unbound": true], ["passThrough": true],
            ["extraPublished": true], ["unexpectedAction": true], ["profile": "Other"],
            ["discovery": "HID"], ["outputDisabled": true], ["missingPublication": true],
        ] {
            try set(fields)
            do {
                _ = try await controller.restartForStaleWine(
                    expectedSessionID: session, attachmentIsCurrent: { true }, gameIsCurrent: { true }
                )
                preconditionFailure("Restart must refuse these facts")
            } catch {
                try assertCommands([])
            }
        }
        try set([:])
        do {
            _ = try await controller.restartForStaleWine(
                expectedSessionID: session, attachmentIsCurrent: { true }, gameIsCurrent: { false }
            )
            preconditionFailure("Expired game must block restart")
        } catch {
            try assertCommands([])
        }
        for fields: [String: Any] in [["cancelAfterStop": true], ["switchUnitOnStart": true]] {
            try set(fields)
            do {
                _ = try await controller.restartForStaleWine(
                    expectedSessionID: session, attachmentIsCurrent: { (try? state()["detached"]) == nil },
                    gameIsCurrent: { true }
                )
                preconditionFailure("A detached or wrong-unit restart cannot verify")
            } catch {
                try assertCommands(upCommands)
                let running = try state()["service"] as? String
                precondition(running == "Running")
            }
        }
        try set(["failStop": true])
        let restoredWithoutAck = try await controller.restartForStaleWine(
            expectedSessionID: session, attachmentIsCurrent: { true }, gameIsCurrent: { true }
        )
        precondition(restoredWithoutAck.analogReady)
        try assertCommands(upCommands)

        try set(["failStart": true])
        do {
            _ = try await controller.restartForStaleWine(
                expectedSessionID: session, attachmentIsCurrent: { true }, gameIsCurrent: { true }
            )
            preconditionFailure("Lack of START must be reported")
        } catch {
            try assertCommands(upCommands)
        }

        print("Mock hotplug and stale-Wine recovery paths passed")
    }
}
