import AppKit
import Carbon
import Combine
import CoreGraphics
import OSLog
import ServiceManagement
import SwiftUI

@main
enum TartarusApplication {
    @MainActor
    static func main() {
        let app = NSApplication.shared
        let delegate = AppDelegate()
        app.setActivationPolicy(.accessory)
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate, NSWindowDelegate, ObservableObject {
    static let name = "RAZER驱动"

    private let controller = ControllerService()
    private let loginItem = SMAppService.mainApp
    private let logger = Logger(subsystem: "local.tartarus.v2pro.arrows", category: "App")
    private let statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let menuState = NSMenuItem()
    private let menuAction = NSMenuItem()
    private let analogMenuItem = NSMenuItem()
    private let arrowsMenuItem = NSMenuItem()
    private let menuLogin = NSMenuItem()
    private var window: NSWindow?
    private var peripheralsTimer: Timer?
    private var panelVisible = false
    private var loginMessage: String?
    private var displayedIconMode: ControllerService.Mode?
    private var awaitingTransitionBeforeQuit = false
    private var draftObservers: Set<AnyCancellable> = []
    private var applyTask: Task<Void, Never>?

    let nagaExtra = NagaExtraController()
    let nagaOnboard = NagaOnboardEditor()
    let nagaPerformance = NagaReceiverEditor()
    let tartarusExtra = TartarusExtraService()
    let lighting = LEDControls()
    let mappings = PeripheralMappingsEditor()

    @Published private(set) var page: DriverPage = .stick
    @Published private(set) var controllerState = ControllerService.State(
        title: "正在检查设备", detail: "正在读取连接状态。", action: "", actionEnabled: false
    )
    @Published private(set) var mode: ControllerService.Mode = .analog
    @Published private(set) var modeDraft: ControllerService.Mode?
    @Published private(set) var loginEnabled = false
    @Published private(set) var loginDraft: Bool?
    @Published private(set) var loginStatus = ""
    @Published private(set) var nagaStatus = "正在检测连接状态"
    @Published private(set) var tartarusStatus = "正在检测连接状态"
    @Published private(set) var applyProgress: SettingsBatch.Progress?
    @Published private(set) var applyOutcomes: [SettingsBatch.Outcome] = []

    var pendingCount: Int { pendingChanges.count }
    var pendingConfirmations: [String] { pendingChanges.compactMap(\.confirmation) }
    var isApplyingAll: Bool { applyProgress != nil }
    var selectedMode: ControllerService.Mode { modeDraft ?? mode }
    var selectedLogin: Bool { loginDraft ?? loginEnabled }

    func applicationDidFinishLaunching(_ notification: Notification) {
        let arguments = Set(CommandLine.arguments.dropFirst())
        let event = NSAppleEventManager.shared().currentAppleEvent
        let openedManually = event?.eventID == kAEOpenApplication
            && event?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue != keyAELaunchedAsLogInItem

        configureMenu()
        observeDrafts()
        controller.onChange = { [weak self] in self?.updateControls() }
        if arguments.contains("--migrate-login") {
            migrateLoginItem()
        } else if arguments.contains("--register-login") {
            setLoginItem(true)
        }
        controller.start()
        startAdditionalServices()
        if arguments.contains("--request-accessibility") {
            _ = CGRequestPostEventAccess()
        }
        updateControls()

        if arguments.contains("--show") || (openedManually && !arguments.contains("--background")) {
            showWindow()
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        showWindow()
        return false
    }

    func applicationDidBecomeActive(_ notification: Notification) {
        controller.refresh()
        updateControls()
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        guard applyTask != nil || controller.isChangingMode || nagaOnboard.writing else { return .terminateNow }
        if !awaitingTransitionBeforeQuit {
            awaitingTransitionBeforeQuit = true
            Task {
                await applyTask?.value
                if controller.isChangingMode { await controller.waitForTransition() }
                await nagaOnboard.waitForWrite()
                sender.reply(toApplicationShouldTerminate: true)
            }
        }
        return .terminateLater
    }

    func applicationWillTerminate(_ notification: Notification) {
        peripheralsTimer?.invalidate()
        mappings.stopCapture()
        lighting.stopMonitoring()
        stopAdditionalServices()
        controller.stop()
    }

    func windowWillClose(_ notification: Notification) {
        setPanelVisible(false)
    }

    func windowDidMiniaturize(_ notification: Notification) {
        setPanelVisible(false)
    }

    func windowDidDeminiaturize(_ notification: Notification) {
        setPanelVisible(true)
    }

    func selectPage(_ next: DriverPage) {
        guard page != next else { return }
        mappings.stopCapture()
        lighting.deactivateColorPanel()
        page = next
        prepareCurrentPage()
    }

    private func prepareCurrentPage() {
        switch page {
        case .tartarusKeys:
            mappings.device = .tartarus
            mappings.refresh()
        case .nagaKeys:
            if mappings.device == .tartarus { mappings.selectNaga() }
            mappings.refresh()
        case .lighting:
            lighting.refreshStatus(reloadBrightness: true)
        default:
            break
        }
    }

    private func setPanelVisible(_ visible: Bool) {
        guard panelVisible != visible else { return }
        panelVisible = visible
        if visible {
            prepareCurrentPage()
            refreshPeripherals()
            let timer = Timer(timeInterval: 1.5, repeats: true) { [weak self] _ in
                Task { @MainActor in self?.refreshPeripherals() }
            }
            RunLoop.main.add(timer, forMode: .common)
            peripheralsTimer = timer
        } else {
            peripheralsTimer?.invalidate()
            peripheralsTimer = nil
            mappings.stopCapture()
            tartarusExtra.stopDiagnosis()
            lighting.deactivateColorPanel()
        }
    }

    private func refreshPeripherals() {
        guard panelVisible else { return }
        let tartarus: String
        switch TartarusUSBMonitor.current() {
        case .attached: tartarus = "USB 已连接"
        case .absent: tartarus = "未连接"
        case .multiple: tartarus = "检测到多台"
        case .unknown: tartarus = "暂无法读取"
        }
        if tartarusStatus != tartarus { tartarusStatus = tartarus }

        let current = NagaDevice.snapshot()
        var connections: [String] = []
        if current.bluetoothConnected { connections.append("蓝牙已连接") }
        if current.receiverPresent { connections.append("接收器已插入") }
        if let percent = current.batteryPercent { connections.append("电量 \(percent)%") }
        let naga = connections.isEmpty ? "未连接" : connections.joined(separator: " · ")
        if nagaStatus != naga { nagaStatus = naga }
        if page == .lighting { lighting.refreshStatus() }
    }

    private func menuItem(_ title: String, action: Selector, key: String = "") -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: key)
        item.target = self
        return item
    }

    private func configureMenu() {
        let menu = NSMenu()
        menu.autoenablesItems = false
        menuState.isEnabled = false
        menu.addItem(menuState)
        menu.addItem(menuItem("打开 RAZER驱动", action: #selector(showWindow)))
        menu.addItem(.separator())
        analogMenuItem.title = "FF14 模拟左摇杆"
        analogMenuItem.target = self
        analogMenuItem.action = #selector(selectAnalogMode)
        menu.addItem(analogMenuItem)
        arrowsMenuItem.title = "方向键"
        arrowsMenuItem.target = self
        arrowsMenuItem.action = #selector(selectArrowsMode)
        menu.addItem(arrowsMenuItem)
        menuAction.action = #selector(performPrimaryAction)
        menuAction.target = self
        menu.addItem(menuAction)
        menu.addItem(.separator())
        menu.addItem(menuItem("Tartarus 按键", action: #selector(showMappings)))
        menu.addItem(menuItem("Tartarus 灯光", action: #selector(showLighting)))
        menu.addItem(menuItem("Naga 按键", action: #selector(showNagaMappings)))
        menu.addItem(.separator())
        menuLogin.title = "登录 Mac 时启动"
        menuLogin.action = #selector(toggleLoginItem)
        menuLogin.target = self
        menu.addItem(menuLogin)
        menu.addItem(menuItem("关闭窗口", action: #selector(closeWindow), key: "w"))
        menu.addItem(menuItem("退出 RAZER驱动", action: #selector(quit), key: "q"))
        statusItem.menu = menu

        let mainMenu = NSMenu()
        let applicationItem = NSMenuItem()
        let applicationMenu = NSMenu(title: Self.name)
        applicationMenu.addItem(menuItem("关闭窗口", action: #selector(closeWindow), key: "w"))
        applicationMenu.addItem(.separator())
        applicationMenu.addItem(menuItem("退出 RAZER驱动", action: #selector(quit), key: "q"))
        applicationItem.submenu = applicationMenu
        mainMenu.addItem(applicationItem)
        NSApp.mainMenu = mainMenu
    }

    @objc private func showWindow() {
        if window == nil { window = makeWindow() }
        updateControls()
        if window?.isMiniaturized == true { window?.deminiaturize(nil) }
        window?.makeKeyAndOrderFront(nil)
        if #available(macOS 14, *) {
            NSApp.activate()
        } else {
            NSApp.activate(ignoringOtherApps: true)
        }
        setPanelVisible(true)
    }

    private func makeWindow() -> NSWindow {
        let initialSize = NSSize(width: 960, height: 680)
        let panel = NSWindow(
            contentRect: NSRect(origin: .zero, size: initialSize),
            styleMask: [.titled, .closable, .miniaturizable, .resizable],
            backing: .buffered, defer: false
        )
        panel.title = Self.name
        let host = NSHostingController(rootView: DriverPanelView(app: self))
        if #available(macOS 13.0, *) { host.sizingOptions = [] }
        panel.contentViewController = host
        panel.contentMinSize = NSSize(width: 860, height: 565)
        panel.setContentSize(initialSize)
        panel.delegate = self
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.center()
        return panel
    }

    @objc func closeWindow() {
        if let sheet = window?.attachedSheet {
            sheet.performClose(nil)
        } else {
            window?.performClose(nil)
        }
    }

    private func updateControls() {
        let state = controller.state
        let selectedMode = controller.mode
        if controllerState != state { controllerState = state }
        if mode != selectedMode { mode = selectedMode }
        analogMenuItem.state = selectedMode == .analog ? .on : .off
        arrowsMenuItem.state = selectedMode == .arrows ? .on : .off
        updateStatusIcon(mode: selectedMode)
        menuState.title = state.title
        statusItem.button?.toolTip = "\(Self.name) · \(state.title)"
        menuAction.title = state.action
        menuAction.isEnabled = state.actionEnabled
        menuAction.isHidden = state.action.isEmpty

        let current = loginItem.status
        let enabled = current == .enabled
        if loginEnabled != enabled { loginEnabled = enabled }
        menuLogin.state = enabled ? .on : .off
        let status = loginMessage ?? Self.loginText(for: current)
        if loginStatus != status { loginStatus = status }
    }

    private static func loginText(for status: SMAppService.Status) -> String {
        switch status {
        case .enabled: "已加入当前账户的登录项。"
        case .requiresApproval: "请在系统设置的「登录项与扩展」中允许。"
        case .notRegistered: "开启后，每次登录时会在菜单栏启动。"
        case .notFound: "请从访达打开已安装的应用后再设置。"
        @unknown default: "无法读取登录项状态。"
        }
    }

    private func updateStatusIcon(mode: ControllerService.Mode) {
        guard displayedIconMode != mode, let button = statusItem.button else { return }
        displayedIconMode = mode
        let symbol = mode == .analog ? "gamecontroller" : "arrowkeys"
        button.image = NSImage(systemSymbolName: symbol, accessibilityDescription: Self.name)
            ?? NSImage(systemSymbolName: "gamecontroller", accessibilityDescription: Self.name)
        button.title = button.image == nil ? "R" : ""
        button.setAccessibilityLabel(Self.name)
    }

    func chooseMode(_ mode: ControllerService.Mode) {
        guard !isApplyingAll else { return }
        modeDraft = mode == self.mode ? nil : mode
    }

    @objc private func selectAnalogMode() { openMode(.analog) }
    @objc private func selectArrowsMode() { openMode(.arrows) }

    private func openMode(_ mode: ControllerService.Mode) {
        guard !isApplyingAll else { return }
        chooseMode(mode)
        selectPage(.stick)
        showWindow()
    }

    @objc func performPrimaryAction() {
        guard controller.state.actionEnabled, !isApplyingAll else { return }
        controller.performPrimaryAction()
        updateControls()
    }

    @objc func toggleLoginItem() {
        guard !isApplyingAll else { return }
        chooseLogin(!selectedLogin)
        selectPage(.general)
        showWindow()
    }

    func chooseLogin(_ enabled: Bool) {
        guard !isApplyingAll else { return }
        loginDraft = enabled == loginEnabled ? nil : enabled
    }

    private func setLoginItem(_ enable: Bool) {
        loginMessage = nil
        do {
            if enable && loginItem.status != .enabled {
                try loginItem.register()
            } else if !enable && loginItem.status == .enabled {
                try loginItem.unregister()
            }
        } catch {
            let detail = error.localizedDescription
            logger.error("Login item registration failed: \(detail, privacy: .public)")
            if loginItem.status != .requiresApproval { loginMessage = detail }
        }
        logger.notice("Login item status rawValue = \(self.loginItem.status.rawValue, privacy: .public)")
        updateControls()
    }

    private func migrateLoginItem() {
        if loginItem.status == .enabled {
            do {
                try loginItem.unregister()
            } catch {
                logger.error("Could not refresh the login item path: \(error.localizedDescription, privacy: .public)")
                return
            }
        }
        setLoginItem(true)
    }

    @objc private func showLighting() {
        selectPage(.lighting)
        showWindow()
    }

    @objc private func showMappings() {
        selectPage(.tartarusKeys)
        showWindow()
    }

    @objc private func showNagaMappings() {
        selectPage(.nagaKeys)
        showWindow()
    }

    func showLoginSettings() {
        SMAppService.openSystemSettingsLoginItems()
    }

    @objc private func quit() { NSApp.terminate(nil) }

    private func startAdditionalServices() {
        lighting.startMonitoring()
        tartarusExtra.start()
        nagaExtra.start()
    }

    private func stopAdditionalServices() {
        nagaExtra.stop()
        tartarusExtra.stop()
    }

    private func observeDrafts() {
        let signals: [ObservableObjectPublisher] = [
            mappings.objectWillChange, tartarusExtra.objectWillChange, nagaExtra.objectWillChange,
            nagaPerformance.objectWillChange, nagaOnboard.objectWillChange
        ]
        for signal in signals {
            signal.sink { [weak self] in self?.objectWillChange.send() }.store(in: &draftObservers)
        }
        lighting.onDraftChange = { [weak self] in self?.objectWillChange.send() }
    }

    private var pendingChanges: [SettingsBatch.Change] {
        var result = mappings.dirtyDevices.map { target in
            SettingsBatch.Change(title: target.applyTitle) { [mappings] in
                try mappings.applyDraft(for: target)
            }
        }
        if tartarusExtra.isDirty {
            result.append(SettingsBatch.Change(title: "Tartarus 侧键与按压") { [tartarusExtra] in
                try tartarusExtra.applyDraft()
                return nil
            })
        }
        if lighting.isDirty {
            result.append(SettingsBatch.Change(title: "Tartarus 灯光") { [lighting] in
                try await lighting.applyDraft()
                return nil
            })
        }
        if nagaExtra.isDirty {
            result.append(SettingsBatch.Change(title: "Naga 滚轮倾斜") { [nagaExtra] in
                try nagaExtra.applyDraft()
                return nil
            })
        }
        if nagaPerformance.isDirty {
            result.append(SettingsBatch.Change(title: "Naga 性能") { [nagaPerformance] in
                try await nagaPerformance.applyDraft()
                return nil
            })
        }
        if let enabled = loginDraft, enabled != loginEnabled {
            result.append(SettingsBatch.Change(title: "登录启动") { [unowned self] in
                setLoginItem(enabled)
                guard loginEnabled == enabled else { throw ApplyError.detail(loginStatus) }
                loginDraft = nil
                return nil
            })
        }
        if nagaOnboard.hasDraft {
            result.append(SettingsBatch.Change(
                title: "Naga 板载配置",
                confirmation: "将备份并写入 Naga 的 \(nagaOnboard.draft.count) 个板载按键。"
            ) { [nagaOnboard] in
                try await nagaOnboard.applyDraft(confirmed: true)
                return nil
            })
        }
        if let target = modeDraft, target != mode {
            let title = target == .analog ? "FF14 模拟左摇杆" : "方向键"
            result.append(SettingsBatch.Change(title: "Tartarus 摇杆", confirmation: "摇杆输出将切换为「\(title)」。") { [unowned self] in
                try await controller.applyMode(target)
                modeDraft = nil
                return nil
            })
        }
        return result
    }

    func applyAll(confirmed: Bool = false) {
        guard applyTask == nil else { return }
        let changes = pendingChanges
        guard let first = changes.first, confirmed || changes.allSatisfy({ $0.confirmation == nil }) else { return }
        applyOutcomes = []
        applyProgress = SettingsBatch.Progress(title: first.title, position: 1, total: changes.count)
        applyTask = Task { [weak self] in
            guard let self else { return }
            let results = await SettingsBatch.run(changes) { [self] in applyProgress = $0 }
            applyOutcomes = results
            applyProgress = nil
            applyTask = nil
        }
    }

    private enum ApplyError: LocalizedError {
        case detail(String)

        var errorDescription: String? {
            switch self {
            case .detail(let detail): detail
            }
        }
    }
}
