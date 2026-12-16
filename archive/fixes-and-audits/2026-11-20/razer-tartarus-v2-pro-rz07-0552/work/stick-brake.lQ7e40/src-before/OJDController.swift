import Darwin
import Foundation

final class OJDController: Sendable {
    static let expectedProfile = "Tartarus FF14 左摇杆"

    struct Snapshot: Equatable, Sendable {
        var available = false
        var serviceRunning = false
        var serviceStopped = false
        var modelConnected = false
        var virtualPublished = false
        var suspended = false
        var canRestore = false
        var analogReady = false
        var canRecoverAfterAttach = false
        var suspendedByOperation = false
        var sessionID: String?
        /// OJD's installation-local, port-scoped identifier.
        var deviceUnitID: String?
        var publicationState: String?
        var publicationReason: String?
        var lastCompletedNanoseconds: UInt64?
        var profile: String?
        var conflict: String?
        var detail = ""
    }

    private enum ServiceState {
        case unavailable, unknown, stopped, running
    }

    private enum Session: String, Decodable {
        case active = "Active"
        case suspended = "Suspended"
    }

    private enum AttachRepair {
        case selectPersona
        case reopenSession
    }

    private struct Reading {
        var snapshot = Snapshot()
        var serviceState = ServiceState.unknown
        var supported = false
        var targetID: String?
        var multipleTargets = false
        var session: Session?
        var expectedModelOverride = false
        var expectedProfileID: UUID?
        var attachRepair: AttachRepair?
        var onlyPublishedTarget = false
        var rawUSB = false
    }

    private struct SystemReport: Decodable {
        struct Service: Decodable {
            let state: String
            let version: String?
        }

        struct Controller: Decodable {
            let id: String
            let vendorID: Int
            let productID: Int
            // This flag means profile mapping is paused, not that USB handles were released.
            let paused: Bool
        }

        struct UnboundDevice: Decodable {
            struct Owner: Decodable {
                let name: String?
            }
            let vendorID: Int
            let productID: Int
            let reason: String?
            let owner: Owner?
        }

        struct VirtualDevice: Decodable {
            let enabled: Bool?
            let published: Set<String>
        }

        let apiVersion: String
        let kind: String
        let service: Service
        let controllers: [Controller]?
        let unboundDevices: [UnboundDevice]?
        let passThroughDevices: [UnboundDevice]?
        let virtualDevice: VirtualDevice?
    }

    private struct ControllerReport: Decodable {
        struct Ownership: Decodable {
            let hidInput: String?
            let discoverySource: String?
        }
        struct Publication: Decodable {
            let state: String
            let reason: String?
            let target: String?
            let failure: String?
            let lastCompletedNanoseconds: UInt64?
        }
        struct Persona: Decodable {
            let profile: String?
            let override: String?
            let overrideScope: String?
        }

        let apiVersion: String
        let kind: String
        let id: String
        let unit: String?
        let vendorID: Int
        let productID: Int
        let interfaceNumber: Int?
        let connection: String
        let `protocol`: String
        let session: Session
        let ownership: Ownership?
        let publication: Publication?
        let virtual: Persona?
    }

    private struct ProfilesReport: Decodable {
        struct Profile: Decodable {
            let id: UUID
            let name: String
            let controller: String
            let active: Bool
            let scope: String
            let bindings: Int
        }

        let apiVersion: String
        let kind: String
        let items: [Profile]
    }

    private struct ProfileDocumentReport: Decodable {
        struct Document: Decodable {
            struct Device: Decodable {
                let vendorID: Int
                let productID: Int
            }
            struct Control: Decodable {
                let type: String
                let axis: String?
            }
            struct Binding: Decodable {
                let source: Control
                let destination: Control
                let behavior: String?
                let turbo: ExtraMapping?
                let longHold: ExtraMapping?
                let multiTap: [ExtraMapping]?
                let additionalActions: [ExtraMapping]?

                var onlyAxis: Bool {
                    source.type == "Axis" && destination.type == "GamepadAxis"
                        && (behavior == nil || behavior == "Hold")
                        && turbo == nil && longHold == nil
                        && multiTap?.isEmpty != false && additionalActions?.isEmpty != false
                }
            }
            struct OutputPolicy: Decodable {
                let physicalInput: String
                let virtualGamepad: String
            }
            struct ExtraMapping: Decodable {}

            let id: UUID
            let device: Device
            let outputPolicy: OutputPolicy
            let bindings: [Binding]
            let chords: [ExtraMapping]
            let sequences: [ExtraMapping]
            let layers: [ExtraMapping]
            let stickMappings: [ExtraMapping]?
            let triggerMappings: [ExtraMapping]?
            let touchMappings: [ExtraMapping]?
            let gyroOutput: ExtraMapping?
            let physicalColor: ExtraMapping?
            let pointerSpeed: ExtraMapping?
        }

        let apiVersion: String
        let kind: String
        let profile: ProfilesReport.Profile
        let document: Document
    }

    private struct SessionChange: Decodable {
        let controller: String
        let session: Session
        let changed: Bool
    }

    private struct PersonaChange: Decodable {
        let controller: String
        let requested: String?
    }

    private struct ServiceChange: Decodable {
        let state: String
    }

    private struct OperationError: LocalizedError {
        let message: String
        var errorDescription: String? { message }
    }

    private static let vendorID = 0x1532
    private static let productID = 0x02eb
    private static let selector = "1532:02eb"
    private static let persona = "GameControllerCompatible"
    private static let apiVersion = "openjoystickdriver/v1alpha3"
    private static let supportedVersion = "0.6.0-alpha.3"
    private let executable: URL
    private let queue = DispatchQueue(label: "TartarusV2Pro.OJDController", qos: .userInitiated)

    init(executable: URL = JoystickDriverInstallation.executable) {
        self.executable = executable
    }

    func inspect() async -> Snapshot {
        await withCheckedContinuation { continuation in
            queue.async {
                continuation.resume(returning: self.read().snapshot)
            }
        }
    }

    func startService() async throws -> Snapshot {
        try await onQueue {
            let before = self.read()
            if before.snapshot.serviceRunning { return before.snapshot }
            guard before.snapshot.serviceStopped else {
                throw OperationError(message: before.snapshot.detail)
            }
            let started: ServiceChange = try self.command(["service", "start"], timeout: 8)
            guard started.state == "Running", self.waitForServiceState("Running") else {
                throw OperationError(message: "仍无法确认后台手柄服务在线。")
            }
            return self.read().snapshot
        }
    }

    func restoreAnalog() async throws -> Snapshot {
        try await onQueue {
            let before = self.read()
            guard before.snapshot.canRestore, let target = before.targetID, let session = before.session else {
                throw OperationError(message: before.snapshot.detail)
            }
            if before.snapshot.analogReady, before.expectedModelOverride {
                return before.snapshot
            }

            try self.validateProfile(before.expectedProfileID)
            if !before.expectedModelOverride {
                let change: PersonaChange = try self.command(
                    ["virtual", "set", "game-controller-compatible", Self.selector], timeout: 5
                )
                guard change.controller == target, change.requested == Self.persona else {
                    throw OperationError(message: "OJD 未确认 V2 Pro 的手柄类型设置。")
                }
            }
            if session == .suspended {
                _ = try self.changeSession(to: .active, target: target)
            } else if before.expectedModelOverride && !before.snapshot.virtualPublished {
                // Reapplying an unchanged persona does not rebuild its virtual device in OJD.
                // Reopen just this controller session to give OJD a new publication attempt.
                try self.reopenSession(target: target, mayContinue: { true })
            }
            return try self.verify(target: target) {
                $0.expectedModelOverride && $0.snapshot.analogReady
            }.snapshot
        }
    }

    /// Called only for a locally observed USB attach. App selection and the physical generation
    /// must still be current when the serialized operation executes.
    func recoverAfterAttach(
        expectedSessionID: String,
        previousSessionID: String?,
        attachmentIsCurrent: @escaping @Sendable () -> Bool
    ) async throws -> Snapshot {
        try await onQueue {
            guard attachmentIsCurrent() else { throw CancellationError() }
            let before = self.read()
            guard attachmentIsCurrent() else { throw CancellationError() }
            guard before.snapshot.sessionID == expectedSessionID, expectedSessionID != previousSessionID else {
                throw OperationError(message: "OJD 尚未确认这一轮接入对应的新会话。")
            }
            // A healthy virtual pad is already visible to the game. Recreating it may interrupt
            // a live consumer, so only act on positive evidence of a failed or wrong publication.
            guard let repair = before.attachRepair else {
                return before.snapshot
            }
            try self.validateProfile(before.expectedProfileID)
            guard attachmentIsCurrent() else { throw CancellationError() }
            switch repair {
            case .selectPersona:
                // Passing the session ID resolves that exact controller; without --unit OJD
                // persists the persona for its model, including future ports.
                let change: PersonaChange = try self.command(
                    ["virtual", "set", "game-controller-compatible", expectedSessionID], timeout: 5
                )
                guard change.controller == expectedSessionID, change.requested == Self.persona else {
                    throw OperationError(message: "OJD 未确认新会话的兼容手柄类型。")
                }
            case .reopenSession:
                try self.reopenSession(target: expectedSessionID, mayContinue: attachmentIsCurrent)
            }
            return try self.verify(target: expectedSessionID) {
                $0.expectedModelOverride && $0.snapshot.analogReady
            }.snapshot
        }
    }

    /// The caller has just confirmed, twice, that the same running Wine game cannot see the
    /// published controller. Restart is an escalation only when the driver serves this one unit.
    func restartForStaleWine(
        expectedSessionID: String,
        attachmentIsCurrent: @escaping @Sendable () -> Bool,
        gameIsCurrent: @escaping @Sendable () -> Bool
    ) async throws -> Snapshot {
        try await onQueue {
            guard gameIsCurrent(), attachmentIsCurrent() else { throw CancellationError() }
            let before = self.read()
            guard before.snapshot.sessionID == expectedSessionID, before.snapshot.analogReady,
                  before.expectedModelOverride, before.onlyPublishedTarget, before.rawUSB,
                  let unit = before.snapshot.deviceUnitID, let profile = before.expectedProfileID else {
                throw OperationError(message: "OJD 无法确认当前只在服务这一只已发布的 V2 Pro。")
            }
            try self.validateProfile(profile)
            let status = try self.systemReport()
            guard self.hasOnlyPublishedTarget(expectedSessionID, in: status) else {
                throw OperationError(message: "OJD 的已连接设备发生变化，已取消服务恢复。")
            }
            guard gameIsCurrent(), attachmentIsCurrent() else { throw CancellationError() }

            let stopped = Result {
                let result: ServiceChange = try self.command(["service", "stop"], timeout: 4)
                guard result.state == "Stopped" else {
                    throw OperationError(message: "OJD 未确认服务已停止。")
                }
            }
            let stopVerified: Bool
            switch stopped {
            case .success:
                stopVerified = true
            case .failure:
                // STOP waits for the socket to go away. If it times out just before exit, give
                // that exit a moment; otherwise START could see the old service and do nothing.
                stopVerified = self.waitForServiceState("Stopped")
            }
            // A STOP may take effect even when its acknowledgement fails. Always try START once
            // after the STOP attempt, even if the attachment or game has already gone away.
            do {
                let started: ServiceChange = try self.command(["service", "start"], timeout: 8)
                guard started.state == "Running" else {
                    throw OperationError(message: "OJD 未确认服务已启动。")
                }
            } catch {
                throw OperationError(message: "OJD 未能恢复服务。\(error.localizedDescription)")
            }
            guard self.waitForServiceState("Running") else {
                throw OperationError(message: "OJD 已执行启动命令，但仍无法确认服务在线。")
            }
            if !stopVerified { try stopped.get() }

            for attempt in 0..<5 {
                guard attachmentIsCurrent(), gameIsCurrent() else { throw CancellationError() }
                let current = self.read()
                if current.snapshot.deviceUnitID == unit, current.expectedProfileID == profile,
                   current.snapshot.analogReady, current.expectedModelOverride,
                   current.onlyPublishedTarget, current.rawUSB {
                    guard attachmentIsCurrent(), gameIsCurrent() else { throw CancellationError() }
                    return current.snapshot
                }
                if attempt < 4 { Thread.sleep(forTimeInterval: 0.25) }
            }
            throw OperationError(message: "OJD 已启动，但还无法验证 V2 Pro 的兼容手柄重新发布。")
        }
    }

    func prepareKeyboard() async throws -> Snapshot {
        try await onQueue {
            let before = self.read()
            switch before.serviceState {
            case .unavailable, .stopped:
                return before.snapshot
            case .unknown:
                throw OperationError(message: before.snapshot.detail)
            case .running:
                break
            }
            if before.multipleTargets {
                throw OperationError(message: before.snapshot.detail)
            }
            guard let target = before.targetID else {
                return before.snapshot
            }
            guard before.supported, let session = before.session else {
                throw OperationError(message: before.snapshot.detail)
            }
            if session == .suspended {
                guard !before.snapshot.virtualPublished else {
                    throw OperationError(message: "OJD 已暂停 V2 Pro，但虚拟手柄尚未释放。")
                }
                return before.snapshot
            }

            try self.validateProfile(before.expectedProfileID)
            let changed = try self.changeSession(to: .suspended, target: target)
            do {
                var snapshot = try self.verify(target: target) {
                    $0.session == .suspended && !$0.snapshot.virtualPublished
                }.snapshot
                snapshot.suspendedByOperation = changed
                return snapshot
            } catch {
                if changed {
                    self.resumeIfStillSuspended(target: target)
                }
                throw error
            }
        }
    }

    private func onQueue<T: Sendable>(_ operation: @escaping @Sendable () throws -> T) async throws -> T {
        try await withCheckedThrowingContinuation { continuation in
            queue.async {
                continuation.resume(with: Result(catching: operation))
            }
        }
    }

    private func read() -> Reading {
        var result = Reading()
        guard FileManager.default.isExecutableFile(atPath: executable.path) else {
            result.serviceState = .unavailable
            result.snapshot.detail = "本机的 OJD 命令行工具不可用。"
            return result
        }
        result.snapshot.available = true

        let status: SystemReport
        do {
            status = try systemReport()
        } catch {
            result.snapshot.detail = error.localizedDescription
            return result
        }

        if status.service.state == "Stopped" {
            result.serviceState = .stopped
            result.snapshot.serviceStopped = true
            result.snapshot.detail = "OJD 服务未运行。"
            return result
        }
        guard status.service.state == "Running", let controllers = status.controllers,
              let virtualDevice = status.virtualDevice else {
            result.snapshot.detail = "OJD 未报告可验证的控制器状态。"
            return result
        }
        result.serviceState = .running
        result.snapshot.serviceRunning = true
        result.supported = status.service.version == Self.supportedVersion
        let targets = controllers.filter { Self.isTarget($0.vendorID, $0.productID) }
        let unbound = status.unboundDevices?.first { Self.isTarget($0.vendorID, $0.productID) }
        result.snapshot.modelConnected = !targets.isEmpty || unbound != nil

        guard targets.count <= 1 else {
            result.multipleTargets = true
            result.snapshot.detail = "OJD 检测到多台 V2 Pro，无法确定目标。"
            result.snapshot.conflict = result.snapshot.detail
            return result
        }
        guard let target = targets.first else {
            if unbound?.reason == "DeviceInUse" {
                let owner = unbound?.owner?.name ?? "其他应用"
                result.snapshot.conflict = "\(owner) 正在占用 V2 Pro 摇杆接口。"
            }
            result.snapshot.detail = result.snapshot.conflict ?? (
                result.snapshot.modelConnected
                    ? "OJD 检测到 V2 Pro，但没有接管摇杆。"
                    : "OJD 当前未检测到 V2 Pro。"
            )
            return result
        }
        result.targetID = target.id
        result.snapshot.virtualPublished = virtualDevice.published.contains(target.id)
        result.onlyPublishedTarget = hasOnlyPublishedTarget(target.id, in: status)

        let device: ControllerReport
        do {
            device = try command(["controller", "show", Self.selector])
            guard device.apiVersion == Self.apiVersion, device.kind == "Controller", device.id == target.id,
                  Self.isTarget(device.vendorID, device.productID), device.interfaceNumber == 0,
                  device.connection == "USB", device.protocol == "XboxXUSB:Wired" else {
                throw OperationError(message: "OJD 的 V2 Pro 会话已变化，请重新检查。")
            }
        } catch {
            result.snapshot.detail = error.localizedDescription
            return result
        }
        result.session = device.session
        result.snapshot.suspended = device.session == .suspended
        result.snapshot.sessionID = device.id
        result.snapshot.deviceUnitID = device.unit
        result.snapshot.publicationState = device.publication?.state
        result.snapshot.publicationReason = device.publication?.reason
        result.snapshot.lastCompletedNanoseconds = device.publication?.lastCompletedNanoseconds
        result.rawUSB = device.ownership?.discoverySource == "RawUSB"
        result.expectedModelOverride = device.virtual?.override == Self.persona
            && device.virtual?.overrideScope == "Model"
        if device.ownership?.hidInput == "OwnedByAnotherClient"
            || device.publication?.reason == "HeldByAnotherClient" {
            result.snapshot.conflict = "另一个应用正在占用 V2 Pro 摇杆接口。"
        }

        do {
            let profiles: ProfilesReport = try command(["profile", "list"])
            guard profiles.apiVersion == Self.apiVersion, profiles.kind == "ProfileList" else {
                throw OperationError(message: "OJD 的配置列表格式与当前版本不兼容。")
            }
            let active = profiles.items.filter { $0.active && $0.controller.lowercased() == Self.selector }
            if active.count == 1, let profile = active.first {
                result.snapshot.profile = profile.name
                if Self.isExpectedProfile(profile) {
                    result.expectedProfileID = profile.id
                }
            }
        } catch {
            result.snapshot.detail = error.localizedDescription
            return result
        }

        if !result.supported {
            result.snapshot.detail = "当前 OJD 服务版本尚未验证。"
        } else if target.paused {
            result.snapshot.detail = "OJD 已暂停此控制器的配置映射。"
        } else if result.expectedProfileID == nil {
            result.snapshot.detail = "OJD 未确认 V2 Pro 只启用了「\(Self.expectedProfile)」两轴配置。"
        } else if let conflict = result.snapshot.conflict {
            result.snapshot.detail = conflict
        } else if virtualDevice.enabled != true {
            result.snapshot.detail = virtualDevice.enabled == false ? "OJD 的虚拟手柄输出当前已关闭。" : "未确认 OJD 虚拟手柄输出已启用。"
        } else {
            result.snapshot.canRestore = true
            result.snapshot.analogReady = device.session == .active
                && result.snapshot.virtualPublished
                && device.publication?.state == "Published"
                && device.publication?.target == Self.persona
                && device.virtual?.profile == Self.persona
            if result.snapshot.analogReady {
                result.snapshot.detail = "OJD 已发布兼容手柄，并启用了「\(Self.expectedProfile)」。"
            } else if result.snapshot.suspended {
                result.snapshot.detail = "OJD 已暂停此控制器的摇杆会话。"
            } else if device.publication?.reason == "NoInputYet" {
                result.snapshot.detail = "OJD 正在等待 V2 Pro 的摇杆输入。"
            } else if device.publication?.state == "Failed" {
                result.snapshot.detail = "OJD 已接管 V2 Pro，但虚拟手柄发送失败。"
            } else {
                result.snapshot.detail = "OJD 尚未发布 V2 Pro 的兼容手柄。"
            }
        }
        if result.snapshot.canRestore, !result.snapshot.analogReady, device.session == .active,
           result.rawUSB, device.virtual?.overrideScope != "Unit",
           let publication = device.publication {
            if result.expectedModelOverride, publication.state == "Failed",
               publication.target == Self.persona, publication.failure?.isEmpty == false {
                result.attachRepair = .reopenSession
            } else if !result.expectedModelOverride,
                      (publication.state == "Published" && publication.target != nil && publication.target != Self.persona)
                          || (publication.state == "NotPublished" && publication.reason == "NoVirtualProfile") {
                result.attachRepair = .selectPersona
            }
        }
        result.snapshot.canRecoverAfterAttach = result.attachRepair != nil
        return result
    }

    private static func isTarget(_ vendorID: Int, _ productID: Int) -> Bool {
        vendorID == Self.vendorID && productID == Self.productID
    }

    private func systemReport() throws -> SystemReport {
        let report: SystemReport = try command(["status"])
        guard report.apiVersion == Self.apiVersion, report.kind == "SystemStatus" else {
            throw OperationError(message: "OJD 的状态格式与当前版本不兼容。")
        }
        return report
    }

    private func hasOnlyPublishedTarget(_ sessionID: String, in report: SystemReport) -> Bool {
        guard report.service.state == "Running", report.service.version == Self.supportedVersion,
              report.unboundDevices?.isEmpty == true, report.passThroughDevices?.isEmpty == true,
              report.virtualDevice?.enabled == true, report.virtualDevice?.published == [sessionID],
              let controllers = report.controllers, controllers.count == 1, let controller = controllers.first else {
            return false
        }
        return controller.id == sessionID && !controller.paused
            && Self.isTarget(controller.vendorID, controller.productID)
    }

    private func waitForServiceState(_ state: String) -> Bool {
        for attempt in 0..<4 {
            if (try? systemReport().service.state) == state { return true }
            if attempt < 3 { Thread.sleep(forTimeInterval: 0.25) }
        }
        return false
    }

    private static func isExpectedProfile(_ profile: ProfilesReport.Profile) -> Bool {
        profile.active && profile.scope == "global" && profile.bindings == 2
            && profile.name == Self.expectedProfile && profile.controller.lowercased() == Self.selector
    }

    private func validateProfile(_ id: UUID?) throws {
        guard let id else {
            throw OperationError(message: "OJD 未确认 V2 Pro 只启用了「\(Self.expectedProfile)」两轴配置。")
        }
        let report: ProfileDocumentReport = try command(["profile", "show", id.uuidString])
        let document = report.document
        let expectedAxes = ["RightStickX": "LeftStickY", "RightStickY": "LeftStickX"]
        guard report.apiVersion == Self.apiVersion, report.kind == "Profile",
              report.profile.id == id, document.id == id, Self.isExpectedProfile(report.profile),
              Self.isTarget(document.device.vendorID, document.device.productID),
              document.outputPolicy.physicalInput == "Shared", document.outputPolicy.virtualGamepad == "Mapped",
              document.bindings.count == 2, Set(document.bindings.compactMap(\.source.axis)).count == 2,
              document.bindings.allSatisfy({ binding in
                  guard binding.onlyAxis,
                        let source = binding.source.axis, let destination = binding.destination.axis else { return false }
                  return expectedAxes[source] == destination
              }),
              document.chords.isEmpty, document.sequences.isEmpty, document.layers.isEmpty,
              document.stickMappings?.isEmpty != false, document.triggerMappings?.isEmpty != false,
              document.touchMappings?.isEmpty != false, document.gyroOutput == nil,
              document.physicalColor == nil, document.pointerSpeed == nil else {
            throw OperationError(message: "「\(Self.expectedProfile)」包含未验证的映射，已停止模式切换。")
        }
    }

    private func changeSession(to session: Session, target: String) throws -> Bool {
        let action = session == .suspended ? "suspend" : "resume"
        // A reconnect creates a new token. Never suspend or resume a different session.
        let response: SessionChange = try command(["controller", action, target])
        guard response.controller == target, response.session == session else {
            throw OperationError(message: "OJD 未确认预期的 V2 Pro 会话状态。")
        }
        return response.changed
    }

    private func resumeIfStillSuspended(target: String) {
        let current = read()
        if current.targetID == target, current.session == .suspended {
            _ = try? changeSession(to: .active, target: target)
        }
    }

    private func reopenSession(target: String, mayContinue: () -> Bool) throws {
        guard mayContinue() else { throw CancellationError() }
        do {
            _ = try changeSession(to: .suspended, target: target)
            guard mayContinue() else { throw CancellationError() }
            _ = try changeSession(to: .active, target: target)
        } catch {
            resumeIfStillSuspended(target: target)
            throw error
        }
    }

    private func verify(target: String, _ predicate: (Reading) -> Bool) throws -> Reading {
        var state = read()
        for _ in 0..<3 {
            guard state.targetID == target else { break }
            if predicate(state) { return state }
            Thread.sleep(forTimeInterval: 0.15)
            state = read()
        }
        if state.targetID == target, predicate(state) { return state }
        throw OperationError(message: "OJD 操作后未能验证结果。\(state.snapshot.detail)")
    }

    private func command<Result: Decodable>(_ arguments: [String], timeout: Int = 2) throws -> Result {
        // Pass the documented selector as an argument; never run a shell or forward user input.
        let process = Process()
        process.executableURL = executable
        process.arguments = ["--json", "--no-input", "--no-color", "--timeout", String(timeout)] + arguments
        var environment = ProcessInfo.processInfo.environment
        environment["OJD_RUN_REPOSITORY_CLI"] = "1"
        process.environment = environment
        process.standardInput = FileHandle.nullDevice
        process.standardError = FileHandle.nullDevice

        // File redirection keeps a long JSON report from filling a child-process pipe.
        let temporary = FileManager.default.temporaryDirectory
            .appendingPathComponent("Tartarus-OJD-\(UUID().uuidString)", isDirectory: true)
        try FileManager.default.createDirectory(at: temporary, withIntermediateDirectories: false,
                                                attributes: [.posixPermissions: 0o700])
        defer { try? FileManager.default.removeItem(at: temporary) }
        let output = temporary.appendingPathComponent("stdout")
        guard FileManager.default.createFile(atPath: output.path, contents: nil,
                                             attributes: [.posixPermissions: 0o600]) else {
            throw OperationError(message: "无法读取 OJD 命令的输出。")
        }
        let writer = try FileHandle(forWritingTo: output)
        defer { try? writer.close() }
        process.standardOutput = writer

        let ended = DispatchSemaphore(value: 0)
        process.terminationHandler = { _ in ended.signal() }
        try process.run()
        guard ended.wait(timeout: .now() + .seconds(timeout + 1)) == .success else {
            if process.isRunning { process.terminate() }
            if ended.wait(timeout: .now() + .milliseconds(250)) == .timedOut, process.isRunning {
                kill(process.processIdentifier, SIGKILL)
            }
            throw OperationError(message: "OJD 命令超时。")
        }
        guard process.terminationReason == .exit, process.terminationStatus == 0 else {
            let code = process.terminationStatus
            if code == 69 {
                throw OperationError(message: "OJD 服务未运行。")
            }
            if code == 77 {
                throw OperationError(message: "OJD 缺少 macOS 权限。")
            }
            throw OperationError(message: "OJD 命令失败（退出码 \(code)）。")
        }

        let reader = try FileHandle(forReadingFrom: output)
        defer { try? reader.close() }
        let limit = 1_048_576
        guard let data = try reader.read(upToCount: limit + 1), data.count <= limit,
              let result = try? JSONDecoder().decode(Result.self, from: data) else {
            throw OperationError(message: "OJD 未返回可验证的命令结果。")
        }
        return result
    }
}
