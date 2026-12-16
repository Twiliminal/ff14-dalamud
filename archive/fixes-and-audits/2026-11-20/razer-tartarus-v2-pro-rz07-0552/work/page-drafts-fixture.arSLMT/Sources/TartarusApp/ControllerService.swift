import AppKit
import CoreGraphics
import OSLog

@MainActor
final class ControllerService {
    enum Mode: String {
        case analog
        case arrows
    }

    struct State: Equatable {
        var title: String
        var detail: String
        var action: String
        var actionEnabled: Bool = true
    }

    private let stick = StickService()
    private let driver = OJDController()
    private let usbMonitor = TartarusUSBMonitor()
    private let logger = Logger(subsystem: "local.tartarus.v2pro.arrows", category: "Controller")
    private let analogDirectory = FileManager.default.homeDirectoryForCurrentUser
        .appendingPathComponent("Library/Application Support/TartarusAnalog", isDirectory: true)
    private let preferenceKey = "TartarusControllerMode"
    private var started = false
    private var runningArrows = false
    private var snapshot: OJDController.Snapshot?
    private var operation: Task<String?, Never>?
    private var refreshTask: Task<Void, Never>?
    private var manualRefreshPending = false
    private var lastManualRefresh: Date?
    private var recoveryTask: Task<Void, Never>?
    private var recoveryPermit: RecoveryPermit?
    private var waitingAttachment: (device: TartarusUSBMonitor.Attachment, previousSessionID: String?)?
    private var lastObservedSessionID: String?
    private var wineRecoveryDetail: String?
    private var timer: Timer?
    private var busy: String?
    private var lastError: String?

    var onChange: (() -> Void)?
    private(set) var mode: Mode
    private(set) var state = State(title: "正在检查设备", detail: "正在读取连接状态。", action: "刷新", actionEnabled: false)
    var isChangingMode: Bool { operation != nil || recoveryTask != nil }

    init() {
        let cli = FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/Application Support/TartarusAnalog/ojd")
        let defaultMode: Mode = FileManager.default.isExecutableFile(atPath: cli.path) ? .analog : .arrows
        mode = UserDefaults.standard.string(forKey: preferenceKey).flatMap(Mode.init(rawValue:)) ?? defaultMode
        stick.onChange = { [weak self] in self?.updateState() }
        usbMonitor.onChange = { [weak self] previous, next in
            self?.deviceChanged(from: previous, to: next)
        }
    }

    func start() {
        guard !started else { return }
        started = true
        usbMonitor.start()
        let refreshTimer = Timer(timeInterval: 12, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.refresh() }
        }
        timer = refreshTimer
        RunLoop.main.add(refreshTimer, forMode: .common)
        logger.notice("Starting panel with mode \(self.mode.rawValue, privacy: .public)")
        if mode == .arrows && !hasDriver {
            startArrows()
        }
        refresh()
        updateState()
    }

    func stop() {
        started = false
        usbMonitor.stop()
        cancelRecovery()
        timer?.invalidate()
        timer = nil
        refreshTask?.cancel()
        refreshTask = nil
        operation?.cancel()
        operation = nil
        stopArrows()
    }

    func waitForTransition() async {
        started = false
        let currentRecovery = recoveryTask
        cancelRecovery()
        _ = await operation?.value
        await currentRecovery?.value
    }

    func refresh(userRequested: Bool = false) {
        guard started else { return }
        if userRequested {
            manualRefreshPending = true
            updateState()
        }
        usbMonitor.refresh()
        guard refreshTask == nil, operation == nil, recoveryTask == nil else { return }
        let driver = self.driver
        let attached = usbMonitor.presence
        refreshTask = Task { [weak self] in
            let observed = await driver.inspect()
            guard !Task.isCancelled, let self else { return }
            refreshTask = nil
            usbMonitor.refresh()
            if attached == usbMonitor.presence {
                remember(observed)
                if manualRefreshPending {
                    manualRefreshPending = false
                    lastManualRefresh = .now
                    logger.notice("Manual controller refresh completed")
                }
            }
            updateState()
            if manualRefreshPending { refresh() }
        }
    }

    func selectMode(_ newMode: Mode) {
        guard operation == nil else {
            onChange?()
            return
        }
        if newMode != mode {
            cancelRecovery()
            mode = newMode
            lastError = nil
            wineRecoveryDetail = nil
            manualRefreshPending = false
            lastManualRefresh = nil
            UserDefaults.standard.set(newMode.rawValue, forKey: preferenceKey)
            logger.notice("Selected mode \(newMode.rawValue, privacy: .public)")
            updateState()
        }
        refresh()
    }

    func applyMode(_ requested: Mode) async throws {
        guard requested != mode else { return }
        guard started, !isChangingMode else {
            throw TransitionError.inputUnavailable("手柄正在连接或恢复，请稍后应用输出模式。")
        }
        if requested == .arrows && !CGPreflightPostEventAccess() {
            throw TransitionError.permissionChanged
        }
        if requested == .analog && !hasDriver {
            throw TransitionError.inputUnavailable("找不到 OpenJoystickDriver。")
        }
        let previous = mode
        selectMode(requested)
        do {
            switch requested {
            case .analog:
                if runningArrows || snapshot?.analogReady != true { activateAnalog() }
            case .arrows:
                if !runningArrows && hasDriver {
                    activateArrows()
                } else if !runningArrows {
                    startArrows()
                    do {
                        try await waitForArrowConnection()
                    } catch {
                        stopArrows()
                        throw error
                    }
                }
            }
            if let failure = await operation?.value {
                throw TransitionError.inputUnavailable(failure)
            }
            updateState()
        } catch {
            selectMode(previous)
            throw error
        }
    }

    func performPrimaryAction() {
        guard operation == nil, recoveryTask == nil else { return }
        lastError = nil
        switch mode {
        case .analog:
            if snapshot?.analogReady == true && !runningArrows {
                refresh(userRequested: true)
            } else if snapshot?.serviceRunning == false && hasDriver && !runningArrows {
                let driverApp = analogDirectory.appendingPathComponent("OpenJoystickDriver.app", isDirectory: true)
                if FileManager.default.fileExists(atPath: driverApp.path), NSWorkspace.shared.open(driverApp) {
                    refresh(userRequested: true)
                } else {
                    lastError = "找不到已安装的 OpenJoystickDriver 应用。"
                }
            } else if snapshot?.canRestore == true || (runningArrows && hasDriver) {
                activateAnalog()
            } else {
                refresh(userRequested: true)
            }
        case .arrows:
            if runningArrows && stick.state != .needsPermission {
                stopArrows()
            } else if !CGPreflightPostEventAccess() {
                stick.refreshPermission(request: true)
                if !CGPreflightPostEventAccess(),
                   let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") {
                    NSWorkspace.shared.open(url)
                }
            } else if hasDriver {
                activateArrows()
            } else {
                startArrows()
            }
        }
        updateState()
    }

    private var hasDriver: Bool {
        FileManager.default.isExecutableFile(atPath: analogDirectory.appendingPathComponent("ojd").path)
    }

    private func startArrows() {
        cancelRecovery()
        runningArrows = true
        stick.start()
    }

    private func stopArrows() {
        runningArrows = false
        stick.stop()
    }

    private func activateAnalog() {
        begin("正在连接模拟左摇杆…") { service in
            let restoreLocalArrows = service.runningArrows
            service.stopArrows()
            do {
                let restored = try await service.driver.restoreAnalog()
                service.wineRecoveryDetail = nil
                service.remember(restored)
            } catch {
                let observed = await service.driver.inspect()
                service.snapshot = observed
                if restoreLocalArrows && observed.suspended && !observed.virtualPublished && !Task.isCancelled {
                    service.startArrows()
                }
                throw error
            }
        }
    }

    private func deviceChanged(from previous: TartarusUSBMonitor.Presence, to next: TartarusUSBMonitor.Presence) {
        guard started else { return }
        let previousSessionID = lastObservedSessionID
        cancelRecovery()
        refreshTask?.cancel()
        refreshTask = nil
        snapshot = nil
        lastError = nil
        wineRecoveryDetail = nil
        lastManualRefresh = nil

        if mode == .analog && !runningArrows, case .attached(let attached) = next {
            switch previous {
            case .absent, .attached:
                waitingAttachment = (attached, previousSessionID)
            case .multiple, .unknown:
                break
            }
            recoverIfPending()
        }
        updateState()
    }

    private func remember(_ observed: OJDController.Snapshot) {
        snapshot = observed
        if let sessionID = observed.sessionID {
            lastObservedSessionID = sessionID
        }
    }

    private func recoverIfPending() {
        guard started, mode == .analog, !runningArrows, operation == nil, recoveryTask == nil,
              let waitingAttachment else { return }
        self.waitingAttachment = nil
        let permit = RecoveryPermit(attachment: waitingAttachment.device)
        guard permit.isCurrent() else { return }
        recoveryPermit = permit
        let recovery = HotplugRecovery(driver: driver, game: WineControllerProbe())
        logger.notice("Starting recovery for one newly attached V2 Pro")
        recoveryTask = Task { [weak self] in
            let result = await recovery.run(previousSessionID: waitingAttachment.previousSessionID) {
                permit.isCurrent()
            }
            guard let self, recoveryPermit === permit else { return }
            recoveryTask = nil
            recoveryPermit = nil
            if let result, permit.isCurrent(), !Task.isCancelled {
                remember(result.snapshot)
                wineRecoveryDetail = result.wineDetail
                logger.notice("Finished V2 Pro recovery; hostReady=\(result.snapshot.analogReady, privacy: .public)")
            }
            recoverIfPending()
            updateState()
            refresh()
        }
    }

    private func cancelRecovery() {
        waitingAttachment = nil
        recoveryPermit?.cancel()
        recoveryTask?.cancel()
    }

    private func activateArrows() {
        begin("正在切换为方向键…") { service in
            let released = try await service.driver.prepareKeyboard()
            service.snapshot = released
            do {
                try Task.checkCancellation()
                guard CGPreflightPostEventAccess() else { throw TransitionError.permissionChanged }
                service.startArrows()
                try await service.waitForArrowConnection()
            } catch {
                service.stopArrows()
                if released.suspendedByOperation {
                    do {
                        service.snapshot = try await service.driver.restoreAnalog()
                    } catch {
                        throw TransitionError.rollbackFailed(error.localizedDescription)
                    }
                }
                throw error
            }
        }
    }

    private func waitForArrowConnection() async throws {
        for _ in 0..<12 {
            try Task.checkCancellation()
            switch stick.state {
            case .ready, .waitingForCenter, .waitingForDevice:
                return
            case .needsPermission:
                throw TransitionError.permissionChanged
            case .stopped, .failed:
                try await Task.sleep(nanoseconds: 250_000_000)
            }
        }
        if case .failed(let detail) = stick.state {
            throw TransitionError.inputUnavailable(detail)
        }
        throw TransitionError.inputUnavailable("未能打开 V2 Pro 的摇杆接口。")
    }

    private func begin(_ label: String, action: @escaping @MainActor (ControllerService) async throws -> Void) {
        refreshTask?.cancel()
        refreshTask = nil
        busy = label
        updateState()
        operation = Task { [weak self] in
            guard let self else { return nil }
            let failure: String?
            do {
                try await action(self)
                failure = nil
            } catch {
                failure = error.localizedDescription
                if !Task.isCancelled {
                    lastError = failure
                }
            }
            busy = nil
            operation = nil
            recoverIfPending()
            updateState()
            refresh()
            return failure
        }
    }

    private func updateState() {
        let next = makeState()
        if next != state {
            state = next
            logger.notice("Controller mode \(self.mode.rawValue, privacy: .public): \(next.title, privacy: .public)")
        }
        onChange?()
    }

    private func makeState() -> State {
        if let busy {
            return State(title: busy, detail: "正在核对 V2 Pro 的输入状态。", action: "请稍候", actionEnabled: false)
        }
        if recoveryTask != nil {
            if mode == .analog && usbMonitor.presence != .absent {
                return State(title: "正在自动恢复模拟左摇杆", detail: "正在核对虚拟手柄与 Wine。", action: "请稍候", actionEnabled: false)
            }
            return State(title: "正在完成上一次设备交接", detail: "完成后会刷新 V2 Pro 状态。", action: "请稍候", actionEnabled: false)
        }
        var result = mode == .analog ? analogState() : arrowState()
        if manualRefreshPending {
            result.action = "正在刷新…"
            result.actionEnabled = false
        } else if let lastManualRefresh {
            result.detail += "\n已刷新 \(lastManualRefresh.formatted(date: .omitted, time: .standard))"
        }
        if let lastError {
            result.detail = "\(result.detail)\n\(lastError)"
        }
        return result
    }

    private func analogState() -> State {
        if runningArrows {
            return State(title: "当前输出方向键", detail: "切换后，V2 Pro 将由 OpenJoystickDriver 输出模拟轴。", action: "切换为模拟左摇杆", actionEnabled: hasDriver)
        }
        if usbMonitor.presence == .absent {
            return State(title: "等待 V2 Pro 接入", detail: "接入后会自动检查模拟左摇杆。", action: "刷新状态")
        }
        if usbMonitor.presence == .multiple {
            return State(title: "检测到多台 V2 Pro", detail: "需要唯一目标才能自动恢复。", action: "刷新状态")
        }
        guard let snapshot else {
            return State(title: "正在检查手柄", detail: "正在读取 OpenJoystickDriver 的状态。", action: "刷新", actionEnabled: false)
        }
        if snapshot.analogReady {
            if let wineRecoveryDetail {
                return State(title: "虚拟手柄已发布", detail: wineRecoveryDetail, action: "刷新状态")
            }
            let profile = snapshot.profile.map { "「\($0)」" } ?? "当前配置"
            return State(title: "虚拟 Xbox 手柄已就绪", detail: "OpenJoystickDriver 正在使用\(profile)。可在 FF14 通过手柄左摇杆控制移动。", action: "刷新状态")
        }
        if !snapshot.available {
            return State(title: "未找到手柄驱动", detail: snapshot.detail, action: "刷新状态")
        }
        if !snapshot.serviceRunning {
            return State(title: "手柄驱动尚未就绪", detail: snapshot.detail, action: "打开手柄驱动")
        }
        if let conflict = snapshot.conflict {
            return State(title: "摇杆接口被占用", detail: conflict, action: "刷新状态")
        }
        return State(
            title: snapshot.modelConnected ? "虚拟手柄尚未就绪" : "等待 V2 Pro 接入",
            detail: wineRecoveryDetail ?? snapshot.detail,
            action: snapshot.canRestore ? "恢复手柄" : "刷新状态"
        )
    }

    private func arrowState() -> State {
        if runningArrows {
            switch stick.state {
            case .waitingForDevice:
                return State(title: "等待 V2 Pro 接入", detail: "插上 V2 Pro 后自动连接。", action: "停止方向转换")
            case .waitingForCenter:
                return State(title: "已连接，等待摇杆回中", detail: "如果仍在等待，轻推一下再松手。", action: "停止方向转换")
            case .ready:
                return State(title: "方向键已启用", detail: "摇杆输出 ↑ ↓ ← →。斜推同时按住两个方向键。", action: "停止方向转换")
            case .failed(let detail):
                return State(title: "方向键暂不可用", detail: detail, action: "停止方向转换")
            case .stopped, .needsPermission:
                break
            }
        }
        if !CGPreflightPostEventAccess() {
            return State(title: "方向键需要辅助功能权限", detail: "允许本 App 发送键盘事件后，可以启用方向转换。", action: "打开辅助功能设置")
        }
        if snapshot?.analogReady == true {
            return State(title: "当前输出模拟左摇杆", detail: "切换为方向键会暂时让 OpenJoystickDriver 释放这台 V2 Pro。", action: "切换为方向键")
        }
        return State(title: "方向键转换已停止", detail: "启动后，摇杆会输出键盘方向键。", action: "启动方向转换")
    }

    private enum TransitionError: LocalizedError {
        case permissionChanged
        case inputUnavailable(String)
        case rollbackFailed(String)

        var errorDescription: String? {
            switch self {
            case .permissionChanged:
                return "请先在系统设置中允许本 App 发送方向键。"
            case let .inputUnavailable(detail):
                return detail
            case let .rollbackFailed(detail):
                return "方向键未能启动，重新连接模拟手柄也未成功。\(detail)"
            }
        }
    }
}
