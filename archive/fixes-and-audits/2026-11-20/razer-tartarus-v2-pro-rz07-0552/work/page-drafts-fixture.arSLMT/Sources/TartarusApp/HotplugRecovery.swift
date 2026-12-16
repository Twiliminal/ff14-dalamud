import Foundation

protocol HotplugDriver: Sendable {
    func inspect() async -> OJDController.Snapshot
    func recoverAfterAttach(expectedSessionID: String, previousSessionID: String?,
                            attachmentIsCurrent: @escaping @Sendable () -> Bool) async throws -> OJDController.Snapshot
    func restartForStaleWine(expectedSessionID: String,
                             attachmentIsCurrent: @escaping @Sendable () -> Bool,
                             gameIsCurrent: @escaping @Sendable () -> Bool) async throws -> OJDController.Snapshot
}

protocol HotplugGame: Sendable {
    func sample() async -> WineControllerProbe.Result
    func isGameCurrent(_ pid: Int32) -> Bool
}

extension OJDController: HotplugDriver {}

extension WineControllerProbe: HotplugGame {
    func isGameCurrent(_ pid: Int32) -> Bool { Self.isCurrentGame(pid) }
}

// One permit represents one physical USB attachment and one requested output mode.
final class RecoveryPermit: @unchecked Sendable {
    private let lock = NSLock()
    private var cancelled = false
    private let attachment: TartarusUSBMonitor.Attachment

    init(attachment: TartarusUSBMonitor.Attachment) {
        self.attachment = attachment
    }

    func cancel() {
        lock.lock()
        cancelled = true
        lock.unlock()
    }

    func isCurrent() -> Bool {
        guard TartarusUSBMonitor.current() == .attached(attachment) else { return false }
        lock.lock()
        defer { lock.unlock() }
        return !cancelled
    }
}

struct HotplugRecovery {
    struct Result {
        let snapshot: OJDController.Snapshot
        let wineDetail: String?
    }

    let driver: any HotplugDriver
    let game: any HotplugGame
    var delay: @Sendable () async throws -> Void = {
        try await Task.sleep(nanoseconds: 700_000_000)
    }

    func run(previousSessionID: String?, isCurrent: @escaping @Sendable () -> Bool) async -> Result? {
        var snapshot = OJDController.Snapshot()
        var repairedPublication = false
        for attempt in 0..<12 {
            guard isCurrent(), !Task.isCancelled else { return nil }
            snapshot = await driver.inspect()
            guard isCurrent(), !Task.isCancelled else { return nil }
            if let id = snapshot.sessionID, id != previousSessionID {
                if snapshot.analogReady {
                    return await checkWine(snapshot, sessionID: id, isCurrent: isCurrent)
                }
                // Allow OJD's own publication recovery to finish before intervening.
                if attempt >= 8 && !repairedPublication && snapshot.canRecoverAfterAttach {
                    repairedPublication = true
                    do {
                        snapshot = try await driver.recoverAfterAttach(
                            expectedSessionID: id,
                            previousSessionID: previousSessionID,
                            attachmentIsCurrent: isCurrent
                        )
                        guard isCurrent(), !Task.isCancelled else { return nil }
                        if snapshot.analogReady {
                            return await checkWine(snapshot, sessionID: id, isCurrent: isCurrent)
                        }
                    } catch {
                        guard isCurrent(), !Task.isCancelled else { return nil }
                        let observed = await driver.inspect()
                        guard isCurrent(), !Task.isCancelled else { return nil }
                        if observed.analogReady, observed.sessionID == id {
                            return await checkWine(observed, sessionID: id, isCurrent: isCurrent)
                        }
                        return Result(snapshot: observed, wineDetail: error.localizedDescription)
                    }
                }
            }
            guard (try? await delay()) != nil else { return nil }
        }
        guard isCurrent(), !Task.isCancelled else { return nil }
        return Result(snapshot: snapshot, wineDetail: nil)
    }

    private func checkWine(
        _ snapshot: OJDController.Snapshot,
        sessionID: String,
        isCurrent: @escaping @Sendable () -> Bool
    ) async -> Result? {
        guard isCurrent(), !Task.isCancelled else { return nil }
        guard case .missing(let pid) = await game.sample() else {
            return isCurrent() && !Task.isCancelled ? Result(snapshot: snapshot, wineDetail: nil) : nil
        }

        // A fresh virtual device can appear to Wine after its first enumeration pass.
        guard (try? await delay()) != nil, isCurrent(), !Task.isCancelled else { return nil }
        switch await game.sample() {
        case .visible:
            return isCurrent() && !Task.isCancelled ? Result(snapshot: snapshot, wineDetail: nil) : nil
        case .unavailable:
            return isCurrent() && !Task.isCancelled
                ? Result(snapshot: snapshot, wineDetail: "Wine 识别状态尚未确认。")
                : nil
        case .missing(let otherPID) where otherPID != pid:
            return isCurrent() && !Task.isCancelled
                ? Result(snapshot: snapshot, wineDetail: "Wine 识别状态尚未确认。")
                : nil
        case .missing:
            break
        }

        let game = self.game
        let gameIsCurrent: @Sendable () -> Bool = { game.isGameCurrent(pid) }
        guard !Task.isCancelled, gameIsCurrent(), isCurrent() else { return nil }

        // The previous FF14 replug case recovered after restarting OJD alone. The backend
        // checks that the target is its sole device before restarting that service.
        do {
            let restored = try await driver.restartForStaleWine(
                expectedSessionID: sessionID,
                attachmentIsCurrent: isCurrent,
                gameIsCurrent: gameIsCurrent
            )
            guard isCurrent(), !Task.isCancelled else { return nil }
            guard (try? await delay()) != nil, isCurrent(), !Task.isCancelled else { return nil }
            let detail: String?
            switch await game.sample() {
            case .visible:
                detail = nil
            case .missing:
                detail = "OJD 已重新发布虚拟手柄，Wine 仍未识别。"
            case .unavailable:
                detail = "OJD 已重新发布虚拟手柄，Wine 识别状态尚未确认。"
            }
            guard isCurrent(), !Task.isCancelled else { return nil }
            return Result(snapshot: restored, wineDetail: detail)
        } catch {
            guard isCurrent(), !Task.isCancelled else { return nil }
            let observed = await driver.inspect()
            guard isCurrent(), !Task.isCancelled else { return nil }
            return Result(snapshot: observed, wineDetail: error.localizedDescription)
        }
    }
}
