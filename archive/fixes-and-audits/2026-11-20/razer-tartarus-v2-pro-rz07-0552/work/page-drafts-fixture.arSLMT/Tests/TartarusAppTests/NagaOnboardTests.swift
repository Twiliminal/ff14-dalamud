import Foundation
import TartarusCore
import XCTest
@testable import TartarusApp

final class NagaOnboardTests: XCTestCase {
    func testGlobalBoardApplyRequiresConfirmationAndBaseline() async {
        let editor = await MainActor.run {
            let editor = NagaOnboardEditor()
            editor.remember(.disabled, for: .dpiUp)
            return editor
        }
        do {
            try await editor.applyDraft(confirmed: false)
            XCTFail("Firmware change unexpectedly accepted without confirmation.")
        } catch {
            XCTAssertEqual(error.localizedDescription, "写入鼠标前需要确认。")
        }
        do {
            try await editor.applyDraft(confirmed: true)
            XCTFail("Firmware change unexpectedly accepted without a baseline.")
        } catch {
            XCTAssertEqual(error.localizedDescription, "请先读取这只鼠标的板载配置。")
        }
        await MainActor.run {
            XCTAssertEqual(editor.draft, [.dpiUp: .disabled])
            XCTAssertFalse(editor.working)
        }
    }

    func testPhysicalTiltAndDPIAssignmentsChangeOnlyRequestedStoredControls() throws {
        let hardware = Fixture()
        let backup = try backupLocation()
        let original = hardware.stored
        let before = try NagaOnboard.read(using: hardware.session, backupURL: backup)
        let after = try NagaOnboard.save([
            .dpiUp: .keyboard(.escape, [.shift, .option]),
            .dpiDown: .mouse(.dpiUp),
            .tiltLeft: .mouse(.scrollRight),
            .tiltRight: .media(.mute)
        ], against: before, using: hardware.session, backupURL: backup)

        XCTAssertEqual(hardware.writes, [
            [1, 0x0b, 0, 2, 2, 6, 0x29, 0, 0, 0],
            [1, 0x0c, 0, 6, 1, 1, 0, 0, 0, 0],
            [1, 0x34, 0, 0x0e, 3, 0x69, 0, 0x14, 0, 0],
            [1, 0x35, 0, 0x0a, 2, 0, 0xe2, 0, 0, 0]
        ])
        XCTAssertEqual(after.backup, .ready)
        XCTAssertEqual(hardware.stored, hardware.active)
        XCTAssertEqual(hardware.stored[0x41], original[0x41])
        XCTAssertEqual(hardware.stored[1], original[1])
        XCTAssertEqual(after.action(for: .dpiUp), .keyboard(.escape, [.shift, .option]))
        XCTAssertEqual(after.action(for: .tiltLeft), .mouse(.scrollRight))
        XCTAssertNil(after.action(for: .thumb2))
        XCTAssertEqual(try NagaOnboard.read(using: hardware.session, backupURL: backup), after)
    }

    func testUnchangedAndProtectedRequestsCannotTriggerWrites() throws {
        let hardware = Fixture()
        let backup = try backupLocation()
        let before = try NagaOnboard.read(using: hardware.session, backupURL: backup)
        let sameDraft: [NagaOnboard.Control: NagaOnboard.Action] = [.dpiUp: .mouse(.dpiUp)]
        XCTAssertEqual(try NagaOnboard.save(sameDraft, against: before, using: hardware.session, backupURL: backup), before)
        XCTAssertThrowsError(try NagaOnboard.save([.leftClick: .disabled], against: before, using: hardware.session, backupURL: backup))
        XCTAssertFalse(FileManager.default.fileExists(atPath: backup.path))

        hardware.active[0x40] = [2, 2, 0, 5, 0, 0, 0]
        XCTAssertThrowsError(try NagaOnboard.save([.dpiUp: .disabled], against: before, using: hardware.session, backupURL: backup))
        XCTAssertTrue(hardware.writes.isEmpty)
    }

    func testLostAcknowledgementKeepsJournalAndRestoresBothBanks() throws {
        let hardware = Fixture()
        let backup = try backupLocation()
        let before = try NagaOnboard.read(using: hardware.session, backupURL: backup)
        hardware.failNextWrite = true
        XCTAssertThrowsError(try NagaOnboard.save([.tiltLeft: .keyboard(.f1, [])], against: before,
                                                  using: hardware.session, backupURL: backup))
        XCTAssertTrue(FileManager.default.fileExists(atPath: backup.path))
        XCTAssertNotEqual(hardware.stored, hardware.active)
        let partial = try NagaOnboard.read(using: hardware.session, backupURL: backup)
        XCTAssertEqual(partial.backup, .interrupted)
        XCTAssertThrowsError(try NagaOnboard.save([.dpiUp: .disabled], against: partial,
                                                  using: hardware.session, backupURL: backup))
        XCTAssertEqual(hardware.writes.count, 1)
        let restored = try NagaOnboard.restore(using: hardware.session, backupURL: backup)
        XCTAssertEqual(before, restored)
        XCTAssertEqual(hardware.writes.count, 2)
        XCTAssertEqual(hardware.stored, hardware.active)
        XCTAssertFalse(FileManager.default.fileExists(atPath: backup.path))
    }

    func testRestoreKeepsUnrelatedExternalChangeAndRejectsWrongReceiver() throws {
        let hardware = Fixture()
        let backup = try backupLocation()
        let before = try NagaOnboard.read(using: hardware.session, backupURL: backup)
        _ = try NagaOnboard.save([.dpiDown: .disabled], against: before, using: hardware.session, backupURL: backup)
        let secondReceiver = Fixture(identity: "different receiver")
        XCTAssertThrowsError(try NagaOnboard.restore(using: secondReceiver.session, backupURL: backup))
        XCTAssertTrue(secondReceiver.writes.isEmpty)

        let external = [UInt8](repeating: 12, count: 7)
        hardware.stored[0x40] = external
        hardware.active[0x40] = external
        let restored = try NagaOnboard.restore(using: hardware.session, backupURL: backup)
        XCTAssertEqual(restored.functions[0x40], external)
        XCTAssertEqual(restored.action(for: .dpiDown), .mouse(.dpiDown))
        XCTAssertEqual(hardware.writes.map { $0[1] }, [0x0c, 0x0c])
    }

    func testSameCommandOldBankAndControlArePolledUntilMatched() throws {
        let prefix: [UInt8] = [1, 0x34]
        let command = NagaOnboard.Request(commandClass: 2, command: 0x8c, data: prefix + Array(repeating: 0, count: 8),
                                         responsePrefix: prefix)
        var reply = command.encode()
        reply[0] = 2
        reply[8] = 0
        reply[88] = reply[2..<88].reduce(0, ^)
        XCTAssertNil(try command.accept(reply))
        reply[8] = 1
        reply[9] = 0x35
        reply[88] = reply[2..<88].reduce(0, ^)
        XCTAssertNil(try command.accept(reply))
        reply[9] = 0x34
        reply[10] = 1
        reply[88] = reply[2..<88].reduce(0, ^)
        XCTAssertEqual(try command.accept(reply)?.prefix(3), [1, 0x34, 1])
    }

    private func backupLocation() throws -> URL {
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: false)
        addTeardownBlock { try FileManager.default.removeItem(at: directory) }
        return directory.appendingPathComponent("backup.json")
    }

    private final class Fixture {
        let identity: String
        var stored: NagaOnboard.Functions
        var active: NagaOnboard.Functions
        var writes: [[UInt8]] = []
        var failNextWrite = false

        init(identity: String = "1532:00b4:receiver") {
            self.identity = identity
            let ids = NagaOnboard.Control.allCases.map(\.hardwareID) + [9, 10]
            var entries = Dictionary(uniqueKeysWithValues: ids.map { ($0, [UInt8](repeating: 0, count: 7)) })
            entries[1] = NagaOnboard.MouseAction.leftClick.bytes
            entries[0x0b] = NagaOnboard.MouseAction.dpiUp.bytes
            entries[0x0c] = NagaOnboard.MouseAction.dpiDown.bytes
            entries[0x34] = NagaOnboard.MouseAction.scrollLeft.bytes
            entries[0x35] = NagaOnboard.MouseAction.scrollRight.bytes
            entries[0x41] = [0xff, 1, 2, 3, 4, 5, 6]
            stored = entries
            active = entries
        }

        var session: NagaOnboard.Session {
            NagaOnboard.Session(receiver: identity) { [self] command in
                switch (command.commandClass, command.command) {
                case (0, 0x84): return [0, 0]
                case (2, 0x84): return [21] + stored.keys.sorted()
                case (2, 0x8c):
                    let bank = command.data[0], id = command.data[1]
                    XCTAssertEqual(command.responsePrefix, [bank, id])
                    XCTAssertEqual(command.data[2], 0)
                    let mapping = (bank == 1 ? stored : active)[id] ?? []
                    return [bank, id, 1] + mapping
                case (2, 0x0c):
                    let bank = command.data[0], id = command.data[1]
                    XCTAssertEqual(bank, 1)
                    XCTAssertNotEqual(id, 1)
                    XCTAssertEqual(command.data[2], 0)
                    writes.append(command.data)
                    let function = Array(command.data.dropFirst(3))
                    stored[id] = function
                    if failNextWrite {
                        failNextWrite = false
                        throw NagaReceiverSettings.SettingsError.transferTimedOut
                    }
                    active[id] = function
                    return command.data
                default:
                    XCTFail("Unexpected command \(command.commandClass):\(command.command)")
                    return []
                }
            }
        }
    }
}
