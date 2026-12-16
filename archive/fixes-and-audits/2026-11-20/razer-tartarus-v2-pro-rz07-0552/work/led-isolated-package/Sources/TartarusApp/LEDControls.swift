import AppKit
import IOKit
import OSLog

@MainActor
final class LEDControls: NSObject {
    struct Hardware {
        let read: (UInt64) async throws -> UInt8
        let write: (UInt64, UInt8?, LEDDevice.Effect?) async throws -> UInt8
        let writeFirstSlotColor: (UInt64, LEDDevice.Effect) async throws -> Void

        static func live() -> Self {
            let device = LEDDevice()
            return Self(read: { try await device.readBrightness(at: $0) },
                        write: { try await device.setLighting(brightness: $1, effect: $2, at: $0) },
                        writeFirstSlotColor: { try await device.writeFirstSlotColor($1, at: $0) })
        }
    }

    private struct Settings: Codable, Equatable {
        var brightness: UInt8?
        var effect: LEDDevice.Effect?
        var isEmpty: Bool { brightness == nil && effect == nil }
    }

    private struct Attachment: Equatable {
        let id: UInt64
        let serial: String?

        func matches(_ other: Self) -> Bool {
            if let serial { return serial == other.serial }
            return id == other.id
        }
    }

    private enum Failure: LocalizedError {
        case unavailable, ambiguous, otherDevice, confirmationRequired, invalidColor
        case partialWrite(String)

        var errorDescription: String? {
            switch self {
            case .unavailable: "请连接 V2 Pro 后再应用灯光。"
            case .ambiguous: "检测到多台 V2 Pro，请只保留需要设置的一台。"
            case .otherDevice: "V2 Pro 在操作期间变化。请连接原设备，或撤销本页修改后重新设置。"
            case .confirmationRequired: "写入首个板载灯光槽需要确认。"
            case .invalidColor: "无法转换这个颜色，请重新选择。"
            case .partialWrite(let detail): "运行灯光已应用，板载写入未确认。\(detail)"
            }
        }
    }

    private enum EffectOption: Int, CaseIterable {
        case staticColor, breathing, spectrum, waveRight, waveLeft

        init(_ effect: LEDDevice.Effect) {
            switch effect {
            case .off, .staticColor: self = .staticColor
            case .breathingColor: self = .breathing
            case .spectrum: self = .spectrum
            case .wave(let direction): self = direction == .leftToRight ? .waveRight : .waveLeft
            }
        }

        var title: String {
            switch self {
            case .staticColor: "静态颜色"
            case .breathing: "单色呼吸"
            case .spectrum: "光谱循环"
            case .waveRight: "波浪 · 从左到右"
            case .waveLeft: "波浪 · 从右到左"
            }
        }

        var needsColor: Bool { self == .staticColor || self == .breathing }

        func deviceEffect(red: UInt8, green: UInt8, blue: UInt8) -> LEDDevice.Effect {
            switch self {
            case .staticColor: .staticColor(red: red, green: green, blue: blue)
            case .breathing: .breathingColor(red: red, green: green, blue: blue)
            case .spectrum: .spectrum
            case .waveRight: .wave(.leftToRight)
            case .waveLeft: .wave(.rightToLeft)
            }
        }
    }

    private static let preferenceKey = "TartarusV2ProAppliedLighting"
    private let hardware: Hardware
    private let currentPresence: () -> TartarusUSBMonitor.Presence
    private let serialLookup: (UInt64) -> String?
    private let preferences: UserDefaults
    private let monitor = TartarusUSBMonitor()
    private let logger = Logger(subsystem: "local.tartarus.v2pro.arrows", category: "Lighting")

    private let measuredLabel = NSTextField(labelWithString: "设备灯光 · 等待读取")
    private let status = NSTextField(wrappingLabelWithString: "")
    private let readButton = NSButton()
    private let brightness = NSSlider()
    private let brightnessValue = NSTextField(labelWithString: "—")
    private let effectPicker = NSPopUpButton()
    private let color = NSColorWell()
    private let offButton = NSButton()
    private let onboardButton = NSButton()
    private let applyButton = NSButton()
    private let discardButton = NSButton()

    private(set) lazy var contentView = makeContentView()
    private var contentLoaded = false
    private var wakeObservers: [NSObjectProtocol] = []
    private var restoreTask: Task<Void, Never>?
    private var readTask: Task<Void, Never>?
    private var applying: Task<Void, Error>?
    private var lastRestored: (id: UInt64, date: Date)?
    private var busy = false
    private var idleWaiters: [CheckedContinuation<Void, Never>] = []
    private var presence: TartarusUSBMonitor.Presence = .unknown
    private var attachment: Attachment?
    private var measuredBrightness: UInt8?
    private var saved: [String: Settings]
    private var draft = Settings()
    private var draftTarget: Attachment?
    private var onboardColor: LEDDevice.Effect?

    var isDirty: Bool { !draft.isEmpty || onboardColor != nil }
    var draftRequiresOnboardConfirmation: Bool { onboardColor != nil }
    var isApplying: Bool { applying != nil }
    var onDraftChange: (() -> Void)?

    init(
        hardware: Hardware? = nil,
        currentPresence: @escaping () -> TartarusUSBMonitor.Presence = TartarusUSBMonitor.current,
        serialLookup: ((UInt64) -> String?)? = nil,
        preferences: UserDefaults = .standard
    ) {
        self.hardware = hardware ?? .live()
        self.currentPresence = currentPresence
        self.serialLookup = serialLookup ?? Self.usbSerial
        self.preferences = preferences
        saved = preferences.data(forKey: Self.preferenceKey).flatMap {
            try? JSONDecoder().decode([String: Settings].self, from: $0)
        } ?? [:]
        super.init()
    }

    func startMonitoring() {
        guard wakeObservers.isEmpty else { return }
        monitor.onChange = { [weak self] _, _ in
            MainActor.assumeIsolated { self?.scheduleRestore() }
        }
        monitor.start()
        let notifications = NSWorkspace.shared.notificationCenter
        wakeObservers = [NSWorkspace.didWakeNotification, NSWorkspace.screensDidWakeNotification].map { name in
            notifications.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
                MainActor.assumeIsolated { self?.scheduleRestore() }
            }
        }
        scheduleRestore()
    }

    func stopMonitoring() {
        monitor.stop()
        for observer in wakeObservers {
            NSWorkspace.shared.notificationCenter.removeObserver(observer)
        }
        wakeObservers.removeAll()
        readTask?.cancel()
        restoreTask?.cancel()
    }

    func deactivateColorPanel() {
        if contentLoaded { color.deactivate() }
    }

    func refreshStatus(reloadBrightness: Bool = false) {
        let previous = presence
        refreshAttachment()
        if reloadBrightness || previous != presence { readLighting() }
    }

    func validateDraft() throws {
        guard isDirty else { return }
        _ = try target(for: draftTarget)
    }

    func applyDraft(allowOnboardWrite: Bool = false) async throws {
        guard isDirty else { return }
        guard allowOnboardWrite || !draftRequiresOnboardConfirmation else { throw Failure.confirmationRequired }
        if let applying {
            try await applying.value
            return
        }
        let submission = Task { try await commitDraft(allowOnboardWrite: allowOnboardWrite) }
        applying = submission
        updateControls()
        defer {
            applying = nil
            updateControls()
        }
        try await submission.value
    }

    func waitForApplication() async {
        _ = try? await applying?.value
    }

    private func commitDraft(allowOnboardWrite: Bool) async throws {
        do {
            guard allowOnboardWrite || !draftRequiresOnboardConfirmation else { throw Failure.confirmationRequired }
            let target = try target(for: draftTarget)
            let changes = Settings(brightness: draft.brightness, effect: draft.effect ?? onboardColor)
            let requestedOnboard = onboardColor
            restoreTask?.cancel()
            let value = try await operate(at: target, "正在应用灯光…") {
                try await self.hardware.write(target.id, changes.brightness, changes.effect)
            }
            if let serial = target.serial {
                let preset = Settings(brightness: value, effect: changes.effect ?? saved[serial]?.effect)
                var updated = saved
                updated[serial] = preset
                preferences.set(try JSONEncoder().encode(updated), forKey: Self.preferenceKey)
                saved = updated
            }
            draft = Settings()
            lastRestored = (target.id, Date())
            if let requestedOnboard {
                do {
                    _ = try await operate(at: target, "正在写入首个板载灯光槽…") {
                        try await self.hardware.writeFirstSlotColor(target.id, requestedOnboard)
                        return value
                    }
                } catch {
                    onDraftChange?()
                    throw Failure.partialWrite(error.localizedDescription)
                }
                onboardColor = nil
            }
            draftTarget = nil
            showStagedValues()
            if requestedOnboard != nil {
                setStatus("已应用灯光，设备已接收首个板载灯光槽的静态颜色写入。")
            } else {
                setStatus(target.serial == nil ? "已应用灯光。此设备缺少用于自动恢复的序列号。" : "已应用并保存灯光。")
            }
            logger.notice("Applied Tartarus lighting")
            updateControls()
            onDraftChange?()
        } catch {
            setStatus(error.localizedDescription)
            throw error
        }
    }

    // Only replay settings explicitly applied to this same physical device.
    func restoreSavedLighting() async throws {
        refreshAttachment()
        guard let target = attachment, let serial = target.serial, let preset = saved[serial] else { return }
        _ = try await operate(at: target, "正在恢复已保存的灯光…") {
            try await self.hardware.write(target.id, preset.brightness, preset.effect)
        }
        lastRestored = (target.id, Date())
        setStatus(isDirty ? "已恢复上次灯光。本页有待应用的修改。" : "已恢复上次应用的灯光。")
        logger.notice("Restored Tartarus lighting")
    }

    private func scheduleRestore() {
        refreshAttachment()
        restoreTask?.cancel()
        guard let attachment, let serial = attachment.serial, saved[serial] != nil else { return }
        if let lastRestored, lastRestored.id == attachment.id, Date().timeIntervalSince(lastRestored.date) < 2 { return }
        restoreTask = Task { [weak self] in
            for delay in [0.4, 1, 2.5] {
                do {
                    try await Task.sleep(for: .seconds(delay))
                    try await self?.restoreSavedLighting()
                    return
                } catch is CancellationError {
                    return
                } catch {
                    self?.setStatus("恢复灯光失败：\(error.localizedDescription)")
                    self?.logger.error("Could not restore Tartarus lighting: \(error.localizedDescription, privacy: .public)")
                }
            }
        }
    }

    private func operate(at target: Attachment, _ message: String, _ work: () async throws -> UInt8) async throws -> UInt8 {
        while busy { await withCheckedContinuation { idleWaiters.append($0) } }
        try Task.checkCancellation()
        guard try self.target(for: target) == target else { throw Failure.otherDevice }
        busy = true
        setStatus(message)
        updateControls()
        defer {
            busy = false
            let waiters = idleWaiters
            idleWaiters.removeAll()
            for waiter in waiters { waiter.resume() }
            updateControls()
        }
        let value = try await work()
        guard try self.target(for: target) == target else { throw Failure.otherDevice }
        try Task.checkCancellation()
        measuredBrightness = value
        showStagedValues()
        return value
    }

    private func makeContentView() -> NSView {
        let content = NSView()
        measuredLabel.font = .systemFont(ofSize: 13, weight: .medium)
        status.font = .systemFont(ofSize: 13)
        status.maximumNumberOfLines = 3
        configure(readButton, "刷新亮度", #selector(readLighting))
        configure(offButton, "设为关闭", #selector(stageOff))
        configure(onboardButton, "写入首个板载灯光槽（实验，仅静态颜色）", #selector(stageOnboard))
        onboardButton.setButtonType(.switch)
        onboardButton.toolTip = "首个灯光槽与档位指示颜色的对应关系尚未实测。设备使用其他档位时仍可能显示该档位的灯光。"
        configure(discardButton, "撤销本页修改", #selector(discardDraft))
        configure(applyButton, "应用本页", #selector(applyThisPage))

        brightness.minValue = 0
        brightness.maxValue = 255
        brightness.isContinuous = true
        brightness.target = self
        brightness.action = #selector(stageBrightness)
        brightness.setAccessibilityLabel("灯光亮度")
        brightness.widthAnchor.constraint(equalToConstant: 136).isActive = true
        brightnessValue.font = .monospacedDigitSystemFont(ofSize: 12, weight: .medium)
        brightnessValue.alignment = .right
        brightnessValue.widthAnchor.constraint(equalToConstant: 45).isActive = true

        effectPicker.addItems(withTitles: EffectOption.allCases.map(\.title))
        effectPicker.target = self
        effectPicker.action = #selector(stageEffect)
        effectPicker.setAccessibilityLabel("选择灯效")
        color.color = .systemBlue
        color.target = self
        color.action = #selector(stageEffect)
        color.isContinuous = true
        color.setAccessibilityLabel("灯效颜色")

        let intensity = row("设置亮度", [brightness, brightnessValue, offButton])
        let effects = row("选择灯效", [effectPicker, color])
        let actions = NSStackView(views: [applyButton, discardButton])
        let divider = NSBox()
        divider.boxType = .separator
        let stack = NSStackView(views: [measuredLabel, status, readButton, divider, intensity, effects, onboardButton, actions])
        stack.translatesAutoresizingMaskIntoConstraints = false
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 10
        stack.setCustomSpacing(14, after: readButton)
        stack.setCustomSpacing(14, after: divider)
        content.addSubview(stack)
        NSLayoutConstraint.activate([
            stack.topAnchor.constraint(equalTo: content.topAnchor, constant: 24),
            stack.bottomAnchor.constraint(lessThanOrEqualTo: content.bottomAnchor, constant: -24),
            stack.leadingAnchor.constraint(equalTo: content.leadingAnchor, constant: 24),
            stack.trailingAnchor.constraint(equalTo: content.trailingAnchor, constant: -24),
            divider.widthAnchor.constraint(equalTo: stack.widthAnchor),
            status.widthAnchor.constraint(equalTo: stack.widthAnchor)
        ])
        contentLoaded = true
        showStagedValues()
        updateControls()
        return content
    }

    private func configure(_ button: NSButton, _ title: String, _ action: Selector) {
        button.title = title
        button.target = self
        button.action = action
        button.bezelStyle = .rounded
    }

    private func row(_ heading: String, _ controls: [NSView]) -> NSStackView {
        let label = NSTextField(labelWithString: heading)
        label.widthAnchor.constraint(equalToConstant: 60).isActive = true
        let row = NSStackView(views: [label] + controls)
        row.alignment = .centerY
        row.spacing = 10
        return row
    }

    private func setStatus(_ message: String) {
        status.stringValue = message
        status.isHidden = message.isEmpty
    }

    private func refreshAttachment() {
        let found = currentPresence()
        guard found != presence else { return }
        presence = found
        measuredBrightness = nil
        attachment = if case .attached(let current) = found {
            Attachment(id: current.registryID, serial: serialLookup(current.registryID))
        } else { nil }
        showStagedValues()
        updateControls()
    }

    private func target(for expected: Attachment?) throws -> Attachment {
        refreshAttachment()
        if presence == .multiple { throw Failure.ambiguous }
        guard let attachment else { throw Failure.unavailable }
        if let expected, !expected.matches(attachment) { throw Failure.otherDevice }
        return attachment
    }

    private func showStagedValues() {
        guard contentLoaded else { return }
        let preset = attachment?.serial.flatMap { saved[$0] }
        brightness.doubleValue = Double(draft.brightness ?? measuredBrightness ?? preset?.brightness ?? 255)
        if let effect = draft.effect ?? preset?.effect {
            effectPicker.selectItem(at: EffectOption(effect).rawValue)
            switch effect {
            case let .staticColor(red, green, blue), let .breathingColor(red, green, blue):
                color.color = NSColor(srgbRed: CGFloat(red) / 255, green: CGFloat(green) / 255,
                                      blue: CGFloat(blue) / 255, alpha: 1)
            default: break
            }
        }
        color.isHidden = !selectedEffect.needsColor
        showBrightnessValue()
    }

    private func updateControls() {
        let canEdit = !busy && !isApplying && attachment.map { draftTarget?.matches($0) ?? true } == true
        readButton.isEnabled = attachment != nil && !busy
        brightness.isEnabled = canEdit
        effectPicker.isEnabled = canEdit
        color.isEnabled = canEdit
        offButton.isEnabled = canEdit
        onboardButton.isEnabled = canEdit && selectedEffect == .staticColor
        onboardButton.state = onboardColor == nil ? .off : .on
        applyButton.isEnabled = canEdit && isDirty
        discardButton.isEnabled = !busy && !isApplying && isDirty
        measuredLabel.stringValue = switch presence {
        case .absent: "设备灯光 · 等待 V2 Pro 接入"
        case .multiple: "设备灯光 · 检测到多台 V2 Pro"
        case .unknown: "设备灯光 · 暂无法读取"
        case .attached:
            measuredBrightness.map { "设备灯光 · 当前亮度 \(Self.percent($0))%" } ?? "设备灯光 · 暂无亮度读数"
        }
    }

    private static func percent(_ value: UInt8) -> Int {
        Int((Double(value) * 100 / 255).rounded())
    }

    private func showBrightnessValue() {
        brightnessValue.stringValue = "\(Self.percent(UInt8(brightness.doubleValue.rounded())))%"
    }

    private func didStage() {
        draftTarget = isDirty ? attachment : nil
        setStatus(isDirty ? "有待应用的灯光修改。" : "")
        updateControls()
        onDraftChange?()
    }

    @objc private func stageBrightness() {
        showBrightnessValue()
        let value = UInt8(brightness.doubleValue.rounded())
        draft.brightness = value == measuredBrightness ? nil : value
        didStage()
    }

    private var selectedEffect: EffectOption {
        EffectOption(rawValue: effectPicker.indexOfSelectedItem) ?? .staticColor
    }

    @objc private func stageEffect() {
        let selected = selectedEffect
        if !selected.needsColor { color.deactivate() }
        color.isHidden = !selected.needsColor
        do {
            let effect = try effectFromControls(selected)
            draft.effect = effect
            if onboardColor != nil { onboardColor = selected == .staticColor ? effect : nil }
            didStage()
        } catch {
            setStatus(error.localizedDescription)
        }
    }

    private func effectFromControls(_ selected: EffectOption) throws -> LEDDevice.Effect {
        let rgb = color.color.usingColorSpace(.sRGB)
        if selected.needsColor && rgb == nil { throw Failure.invalidColor }
        func component(_ value: CGFloat?) -> UInt8 {
            UInt8((min(max(value ?? 0, 0), 1) * 255).rounded())
        }
        return selected.deviceEffect(red: component(rgb?.redComponent), green: component(rgb?.greenComponent),
                                     blue: component(rgb?.blueComponent))
    }

    @objc private func stageOnboard() {
        do {
            onboardColor = onboardButton.state == .on && selectedEffect == .staticColor
                ? try effectFromControls(.staticColor) : nil
            didStage()
        } catch {
            setStatus(error.localizedDescription)
            updateControls()
        }
    }

    @objc private func stageOff() {
        brightness.doubleValue = 0
        showBrightnessValue()
        draft.brightness = 0
        didStage()
    }

    @objc private func discardDraft() {
        draft = Settings()
        onboardColor = nil
        showStagedValues()
        didStage()
    }

    @objc private func readLighting() {
        guard readTask == nil, let target = attachment else { return }
        readTask = Task { [weak self] in
            guard let self else { return }
            defer { readTask = nil }
            do {
                _ = try await operate(at: target, "正在读取亮度…") { try await self.hardware.read(target.id) }
                setStatus(isDirty ? "有待应用的灯光修改。" : "")
            } catch is CancellationError {
                return
            } catch {
                setStatus(error.localizedDescription)
            }
        }
    }

    @objc private func applyThisPage() {
        guard draftRequiresOnboardConfirmation else {
            Task { try? await applyDraft() }
            return
        }
        guard let window = contentView.window, window.attachedSheet == nil else { return }
        let alert = NSAlert()
        alert.messageText = "写入首个板载灯光槽？"
        alert.informativeText = "这会覆盖该槽的静态颜色。设备使用其他档位时可能继续显示其他灯光。"
        alert.addButton(withTitle: "写入并应用")
        alert.addButton(withTitle: "取消")
        alert.beginSheetModal(for: window) { [weak self] response in
            guard response == .alertFirstButtonReturn else { return }
            Task { try? await self?.applyDraft(allowOnboardWrite: true) }
        }
    }

    private static func usbSerial(_ id: UInt64) -> String? {
        let service = IOServiceGetMatchingService(kIOMainPortDefault, IORegistryEntryIDMatching(id))
        guard service != IO_OBJECT_NULL else { return nil }
        defer { IOObjectRelease(service) }
        guard let value = IORegistryEntryCreateCFProperty(service, "USB Serial Number" as CFString,
                                                          kCFAllocatorDefault, 0)?.takeRetainedValue() as? String,
              !value.isEmpty else { return nil }
        return value
    }
}
