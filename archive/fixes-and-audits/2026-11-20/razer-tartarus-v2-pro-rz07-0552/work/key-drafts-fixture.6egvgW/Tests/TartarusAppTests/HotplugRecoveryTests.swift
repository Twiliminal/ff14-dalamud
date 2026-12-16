import XCTest
@testable import TartarusApp

final class HotplugRecoveryTests: XCTestCase {
    func testWaitsForNewSessionAndLeavesHealthyPublicationAlone() async {
        let driver = FakeDriver(reads: [ready("old"), ready("new")])
        let game = FakeGame([.visible])
        let result = await recovery(driver, game).run(previousSessionID: "old") { true }
        let mutations = await driver.mutations
        XCTAssertEqual(result?.snapshot.sessionID, "new")
        XCTAssertNil(result?.wineDetail)
        XCTAssertTrue(mutations.isEmpty)
    }

    func testOnlyRestartsWhenSameGameMissesTwice() async {
        let driver = FakeDriver(reads: [ready("new")], restarted: ready("restarted"))
        let game = FakeGame([.missing(gamePID: 42), .missing(gamePID: 42), .visible])
        let result = await recovery(driver, game).run(previousSessionID: "old") { true }
        let mutations = await driver.mutations
        XCTAssertEqual(result?.snapshot.sessionID, "restarted")
        XCTAssertNil(result?.wineDetail)
        XCTAssertEqual(mutations, ["restart:new"])
    }

    func testChangedGameOrUnknownWineStateNeverRestartsService() async {
        for second in [WineControllerProbe.Result.missing(gamePID: 43), .unavailable] {
            let driver = FakeDriver(reads: [ready("new")])
            let game = FakeGame([.missing(gamePID: 42), second])
            let result = await recovery(driver, game).run(previousSessionID: "old") { true }
            let mutations = await driver.mutations
            XCTAssertNotNil(result?.wineDetail)
            XCTAssertTrue(mutations.isEmpty)
        }
    }

    func testWineThatCatchesUpBeforeSecondSampleNeverRestarts() async {
        let driver = FakeDriver(reads: [ready("new")])
        let game = FakeGame([.missing(gamePID: 42), .visible])
        let result = await recovery(driver, game).run(previousSessionID: "old") { true }
        let mutations = await driver.mutations
        XCTAssertNil(result?.wineDetail)
        XCTAssertTrue(mutations.isEmpty)
    }

    func testEligiblePublicationFailureRepairsJustTheNewSession() async {
        var failed = ready("new")
        failed.analogReady = false
        failed.canRecoverAfterAttach = true
        let driver = FakeDriver(reads: [failed], repaired: ready("new"))
        let game = FakeGame([.unavailable])
        let result = await recovery(driver, game).run(previousSessionID: "old") { true }
        let mutations = await driver.mutations
        XCTAssertTrue(result?.snapshot.analogReady == true)
        XCTAssertEqual(mutations, ["repair:new"])
    }

    func testDriverMayRecoverItsOwnPublicationBeforeExplicitRepair() async {
        var failed = ready("new")
        failed.analogReady = false
        failed.canRecoverAfterAttach = true
        let driver = FakeDriver(reads: [failed, failed, ready("new")])
        let result = await recovery(driver, FakeGame([.visible])).run(previousSessionID: "old") { true }
        let mutations = await driver.mutations
        XCTAssertTrue(result?.snapshot.analogReady == true)
        XCTAssertTrue(mutations.isEmpty)
    }

    func testNoWritesIfDetachedOrSessionNeverChanges() async {
        let detached = FakeDriver(reads: [ready("new")])
        let detachedResult = await recovery(detached, FakeGame([.missing(gamePID: 42)]))
            .run(previousSessionID: "old") { false }
        let detachedMutations = await detached.mutations
        XCTAssertNil(detachedResult)
        XCTAssertTrue(detachedMutations.isEmpty)

        let old = FakeDriver(reads: [ready("old")])
        let oldResult = await recovery(old, FakeGame([.missing(gamePID: 42)]))
            .run(previousSessionID: "old") { true }
        let oldMutations = await old.mutations
        XCTAssertEqual(oldResult?.snapshot.sessionID, "old")
        XCTAssertTrue(oldMutations.isEmpty)
    }

    func testRunningGameGuardPreventsRestartAfterBothSamplesMiss() async {
        let driver = FakeDriver(reads: [ready("new")])
        let game = FakeGame([.missing(gamePID: 42), .missing(gamePID: 42)], currentPID: nil)
        let result = await recovery(driver, game).run(previousSessionID: "old") { true }
        let mutations = await driver.mutations
        XCTAssertNil(result)
        XCTAssertTrue(mutations.isEmpty)
    }

    private func recovery(_ driver: FakeDriver, _ game: FakeGame) -> HotplugRecovery {
        HotplugRecovery(driver: driver, game: game, delay: {})
    }

    private func ready(_ id: String) -> OJDController.Snapshot {
        var result = OJDController.Snapshot()
        result.sessionID = id
        result.analogReady = true
        return result
    }
}

private actor FakeDriver: HotplugDriver {
    private var reads: [OJDController.Snapshot]
    private let repaired: OJDController.Snapshot
    private let restarted: OJDController.Snapshot
    private(set) var mutations: [String] = []

    init(reads: [OJDController.Snapshot], repaired: OJDController.Snapshot = .init(),
         restarted: OJDController.Snapshot = .init()) {
        self.reads = reads
        self.repaired = repaired
        self.restarted = restarted
    }

    func inspect() async -> OJDController.Snapshot {
        reads.count > 1 ? reads.removeFirst() : reads[0]
    }

    func recoverAfterAttach(expectedSessionID: String, previousSessionID: String?,
                            attachmentIsCurrent: @escaping @Sendable () -> Bool) async throws -> OJDController.Snapshot {
        XCTAssertTrue(attachmentIsCurrent())
        mutations.append("repair:" + expectedSessionID)
        return repaired
    }

    func restartForStaleWine(expectedSessionID: String,
                             attachmentIsCurrent: @escaping @Sendable () -> Bool,
                             gameIsCurrent: @escaping @Sendable () -> Bool) async throws -> OJDController.Snapshot {
        XCTAssertTrue(attachmentIsCurrent())
        XCTAssertTrue(gameIsCurrent())
        mutations.append("restart:" + expectedSessionID)
        return restarted
    }
}

private actor FakeGame: HotplugGame {
    private var samples: [WineControllerProbe.Result]
    private let currentPID: Int32?

    init(_ samples: [WineControllerProbe.Result], currentPID: Int32? = 42) {
        self.samples = samples
        self.currentPID = currentPID
    }

    func sample() async -> WineControllerProbe.Result {
        samples.isEmpty ? .unavailable : samples.removeFirst()
    }

    nonisolated func isGameCurrent(_ pid: Int32) -> Bool { currentPID == pid }
}
