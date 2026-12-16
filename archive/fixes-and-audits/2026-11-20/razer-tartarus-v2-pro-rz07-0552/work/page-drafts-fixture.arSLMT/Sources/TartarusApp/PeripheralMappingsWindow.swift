import AppKit
import SwiftUI
import TartarusCore
import UniformTypeIdentifiers

typealias Rules = PeripheralKarabiner

enum MappingDevice: String, CaseIterable, Identifiable, Codable {
    case tartarus, nagaBluetooth, nagaReceiver

    var id: Self { self }

    var title: String {
        switch self {
        case .tartarus: "Tartarus V2 Pro"
        case .nagaBluetooth: "蓝牙"
        case .nagaReceiver: "2.4 GHz 接收器"
        }
    }

    var applyTitle: String {
        switch self {
        case .tartarus: "Tartarus 主键"
        case .nagaBluetooth: "Naga 蓝牙改键"
        case .nagaReceiver: "Naga 2.4 GHz 改键"
        }
    }

    var scope: Rules.Device {
        switch self {
        case .tartarus: .tartarus
        case .nagaBluetooth: .nagaBluetooth
        case .nagaReceiver: .nagaReceiver
        }
    }
}

private struct MappingProfile: Codable {
    let version: Int
    let device: MappingDevice
    let bindings: [Rules.Binding]
}

struct MappingSource: Identifiable {
    let input: Rules.Input
    let title: String
    var id: Rules.Input { input }

    static let tartarus: [Self] = [
        Key.grave, .digit1, .digit2, .digit3, .digit4, .digit5,
        .tab, .q, .w, .e, .r, .t,
        .capsLock, .a, .s, .d, .f, .g,
        .leftShift, .z, .x, .c, .v, .leftControl, .b, .i, .space
    ].enumerated().map { index, key in
        Self(input: .key(key), title: String(format: "主键 %02d · %@", index + 1, key.mappingLabel))
    }

    static let naga: [Self] = NagaInput.pins.compactMap { pin in
        switch pin.trigger {
        case .key(let usage, _):
            guard let key = Key.fromHIDUsage(UInt16(usage.code)) else { return nil }
            return Self(input: .key(key), title: "拇指键 \(pin.id) · \(key.mappingLabel)")
        case .click(let usage) where usage.code > 1:
            return Self(input: .pointingButton(usage.code), title: pin.title)
        default:
            return nil
        }
    }
}

private enum MappingAction: String, Identifiable, CaseIterable {
    case key, chord, mouse, scroll, consumer, holdLayer, toggleLayer, disabled

    var id: Self { self }

    var title: String {
        switch self {
        case .key: "键盘按键"
        case .chord: "组合键"
        case .mouse: "鼠标按键"
        case .scroll: "滚动"
        case .consumer: "媒体键"
        case .holdLayer: "按住切层"
        case .toggleLayer: "按一下切层"
        case .disabled: "禁用按键"
        }
    }
}

private struct LayerChoice: Identifiable {
    let id: String
    let title: String

    static let choices = [
        Self(id: "base", title: "基础层"), Self(id: "layer2", title: "第 2 层"),
        Self(id: "layer3", title: "第 3 层"), Self(id: "layer4", title: "第 4 层")
    ]

    static func label(for id: String) -> String {
        choices.first(where: { $0.id == id })?.title ?? id
    }
}

private struct ScrollChoice: Hashable, Identifiable {
    let title: String
    let vertical: Int
    let horizontal: Int
    var id: String { title }

    static let choices = [
        Self(title: "向上", vertical: 32, horizontal: 0),
        Self(title: "向下", vertical: -32, horizontal: 0),
        Self(title: "向左", vertical: 0, horizontal: 32),
        Self(title: "向右", vertical: 0, horizontal: -32)
    ]
}

private struct MediaChoice: Identifiable {
    let id: Int
    let title: String

    static let choices = [
        Self(id: 0xe9, title: "调高音量"), Self(id: 0xea, title: "调低音量"),
        Self(id: 0xe2, title: "静音"), Self(id: 0xcd, title: "播放／暂停"),
        Self(id: 0xb5, title: "下一曲"), Self(id: 0xb6, title: "上一曲")
    ]

    static func label(for usage: Int) -> String {
        choices.first(where: { $0.id == usage })?.title ?? String(format: "媒体键 0x%02X", usage)
    }
}

private enum MappingFileError: LocalizedError {
    case unsupportedVersion
    case tooLarge

    var errorDescription: String? {
        switch self {
        case .unsupportedVersion: "这个按键配置的版本暂不受支持。"
        case .tooLarge: "按键配置超过 2 MB。"
        }
    }
}

private enum MappingApplyError: LocalizedError {
    case noBaseline, karabinerUnavailable

    var errorDescription: String? {
        switch self {
        case .noBaseline: "未取得此设备的 Karabiner 配置。请先打开对应的改键页面并刷新。"
        case .karabinerUnavailable: "未找到 Karabiner-Elements。"
        }
    }
}

@MainActor
final class PeripheralMappingsEditor: ObservableObject {
    @Published var device: MappingDevice = .tartarus {
        didSet {
            guard device != oldValue else { return }
            stopCapture()
            status = nil
            captureNeedsPermission = false
            selection = nil
            message = ""
            refresh()
        }
    }
    @Published private(set) var status: Rules.Status?
    @Published private(set) var connection = ""
    @Published private(set) var message = ""
    @Published private(set) var failure = false
    @Published var selection: MappingSource.ID?
    @Published private(set) var drafts: [MappingDevice: [Rules.Binding]] = [:]
    @Published private(set) var learned: [MappingDevice: [MappingSource]] = [:]
    @Published private(set) var learning = false
    @Published private(set) var captureNeedsPermission = false

    private let capture = NagaInput.Capture()
    private let configurationURL: URL
    private let rulesAvailable: () -> Bool
    private var captureTask: Task<Void, Never>?
    private var baselines: [MappingDevice: Rules.Status] = [:]

    init(configurationURL: URL = Rules.configURL, rulesAvailable: @escaping () -> Bool = { Rules.isInstalled }) {
        self.configurationURL = configurationURL
        self.rulesAvailable = rulesAvailable
    }

    var bindings: [Rules.Binding] { drafts[device] ?? [] }
    var isDirty: Bool { hasDraft(for: device) }
    var isAvailable: Bool { rulesAvailable() }
    var dirtyDevices: [MappingDevice] { MappingDevice.allCases.filter(hasDraft(for:)) }

    private func hasDraft(for target: MappingDevice) -> Bool {
        guard let draft = drafts[target] else { return false }
        return draft != (baselines[target]?.bindings ?? [])
    }

    var sources: [MappingSource] {
        let defaults = device == .tartarus ? MappingSource.tartarus : MappingSource.naga
        let manual = learned[device] ?? []
        let custom = bindings.reduce(into: [MappingSource]()) { results, binding in
            if !results.contains(where: { $0.input == binding.input }) {
                results.append(MappingSource(input: binding.input, title: binding.input.mappingLabel))
            }
        }
        var seen = Set<Rules.Input>()
        return (defaults + manual + custom).filter { seen.insert($0.input).inserted }
    }

    func selectNaga() {
        let current = NagaDevice.snapshot()
        device = current.receiverPresent && !current.bluetoothConnected ? .nagaReceiver : .nagaBluetooth
    }

    func refresh() {
        switch device {
        case .tartarus:
            connection = "按设备默认编号配置主键 01–27。"
        case .nagaBluetooth, .nagaReceiver:
            let current = NagaDevice.snapshot()
            let connected = device == .nagaBluetooth ? current.bluetoothConnected : current.receiverPresent
            let state = connected ? (device == .nagaBluetooth ? "蓝牙已连接" : "2.4 GHz 接收器已插入") : "当前连接未检测到，可先编辑"
            connection = "\(state)。拇指键列表使用默认键位，改过板载键位时可识别实际输入。"
        }
        do {
            let current = try Rules.status(for: device.scope, at: configurationURL)
            if drafts[device] == nil || !isDirty {
                drafts[device] = current.bindings
                baselines[device] = current
            }
            status = current
            if let baseline = baselines[device], isDirty, baseline != current {
                display("Karabiner 配置已在外部变更。可先保存草稿，再点「撤销草稿」重新载入。")
            }
        } catch {
            status = nil
            show(error)
        }
    }

    func remember(_ binding: Rules.Binding, replacing previous: Rules.Binding?) {
        var draft = bindings
        if let previous {
            draft.removeAll { $0.input == previous.input && $0.layer == previous.layer }
        }
        draft.removeAll { $0.input == binding.input && $0.layer == binding.layer }
        draft.append(binding)
        drafts[device] = draft
        selection = binding.input
        display("已更新草稿。点「应用到 Mac」使规则生效。")
    }

    func delete(_ binding: Rules.Binding) {
        drafts[device] = bindings.filter { $0.input != binding.input || $0.layer != binding.layer }
        display(isDirty ? "已从草稿移除。点「应用到 Mac」更新规则。" : "已恢复为当前生效的配置。")
    }

    func apply() {
        do {
            _ = try applyDraft(for: device)
        } catch { show(error) }
    }

    /// A rule can be saved for a disconnected device. Its separate device-event permission stays explicit.
    func applyDraft(for target: MappingDevice) throws -> String? {
        guard hasDraft(for: target), let desired = drafts[target] else { return nil }
        guard let baseline = baselines[target] else { throw MappingApplyError.noBaseline }
        guard isAvailable else { throw MappingApplyError.karabinerUnavailable }
        let current: Rules.Status
        do {
            try Rules.apply(desired, for: target.scope, expected: baseline, at: configurationURL)
            current = try Rules.status(for: target.scope, at: configurationURL)
        } catch {
            if target == device { show(error) }
            throw error
        }
        baselines[target] = current
        drafts[target] = current.bindings
        let note = target != .tartarus && current.isEnabled && current.requiresPointingDeviceEnable
            ? "规则已保存。请在对应的 Mac 改键页启用这只鼠标后使用。"
            : nil
        if target == device {
            status = current
            display(note ?? (current.isEnabled
                ? "已写入当前 Karabiner 配置。"
                : "已清除本应用为此设备设置的规则。"))
        }
        return note
    }

    func restoreApplied() {
        refresh()
        guard let status else { return }
        drafts[device] = status.bindings
        baselines[device] = status
        display("已重新载入当前生效的配置。")
    }

    func openKarabiner() {
        NSWorkspace.shared.open(URL(fileURLWithPath: "/Applications/Karabiner-Elements.app"))
    }

    func setNagaEvents(_ enable: Bool) {
        guard let baseline = baselines[device], device != .tartarus else { return }
        do {
            if enable {
                try Rules.enableDeviceEvents(for: device.scope, expected: baseline, at: configurationURL)
            } else {
                try Rules.revertDeviceEvents(for: device.scope, expected: baseline, at: configurationURL)
            }
            let current = try Rules.status(for: device.scope, at: configurationURL)
            baselines[device] = current
            status = current
            display(enable ? "已允许 Karabiner 处理这只 Naga 的按键。" : "已恢复这只 Naga 原有的鼠标事件设置。")
        } catch { show(error) }
    }

    func saveProfile() {
        guard let window = NSApp.keyWindow, window.attachedSheet == nil else { return }
        let panel = NSSavePanel()
        panel.title = "保存 Mac 按键配置"
        panel.allowedContentTypes = [.json]
        let prefix = device == .tartarus ? device.title : "Naga \(device.title)"
        panel.nameFieldStringValue = "\(prefix) 按键配置.json"
        let profile = MappingProfile(version: 1, device: device, bindings: bindings)
        panel.beginSheetModal(for: window) { [weak self] response in
            guard response == .OK, let url = panel.url, let self else { return }
            do {
                let encoder = JSONEncoder()
                encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
                try encoder.encode(profile).write(to: url, options: .atomic)
                self.display("已保存 \(url.lastPathComponent)。")
            } catch { self.show(error) }
        }
    }

    func loadProfile(onLoaded: @escaping (MappingDevice) -> Void) {
        guard let window = NSApp.keyWindow, window.attachedSheet == nil else { return }
        let panel = NSOpenPanel()
        panel.title = "打开 Mac 按键配置"
        panel.allowedContentTypes = [.json]
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        panel.beginSheetModal(for: window) { [weak self] response in
            guard response == .OK, let url = panel.url, let self else { return }
            do {
                let size = try url.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
                guard size <= 2_000_000 else { throw MappingFileError.tooLarge }
                let profile = try JSONDecoder().decode(MappingProfile.self, from: Data(contentsOf: url))
                guard profile.version == 1 else { throw MappingFileError.unsupportedVersion }
                self.device = profile.device
                self.drafts[profile.device] = profile.bindings
                onLoaded(profile.device)
                self.display("已打开 \(url.lastPathComponent)。点「应用到 Mac」启用。")
            } catch { self.show(error) }
        }
    }

    func beginCapture() {
        guard device != .tartarus, !learning else { return }
        captureNeedsPermission = false
        let intendedDevice = device
        let result = capture.start { [weak self] event in
            guard let self, self.device == intendedDevice else { return }
            self.stopCapture()
            let expectedTransport: NagaInput.Transport = intendedDevice == .nagaBluetooth ? .bluetooth : .receiver
            guard event.transport == expectedTransport else {
                self.display("读到另一种连接的输入，请选择对应的 Naga 设备后再识别。")
                return
            }
            let input: Rules.Input?
            switch event.usage.page {
            case 0x07: input = UInt16(exactly: event.usage.code).flatMap(Key.fromHIDUsage).map(Rules.Input.key)
            case 0x09: input = event.usage.code > 1 ? .pointingButton(event.usage.code) : nil
            case 0x0c: input = event.source != nil ? .consumer(event.usage.code) : nil
            default: input = nil
            }
            guard let input else {
                self.display("已读到 \(event.title)。此输入暂无可靠的改键规则。")
                return
            }
            if !self.sources.contains(where: { $0.input == input }) {
                self.learned[intendedDevice, default: []].append(MappingSource(input: input, title: "识别到 · \(event.title)"))
            }
            self.selection = input
            self.display("已识别 \(event.title)。选中行可用「设置…」编辑。")
        }
        switch result {
        case .started:
            learning = true
            display("请按一次 Naga 上要识别的按键。")
            captureTask = Task { [weak self] in
                try? await Task.sleep(for: .seconds(8))
                guard !Task.isCancelled, let self else { return }
                self.stopCapture()
                self.display("未收到可识别的按键。请检查鼠标连接后重试。")
            }
        case .permissionRequired:
            captureNeedsPermission = true
            display("识别实物按键需要 macOS「输入监控」权限。默认键位仍可编辑。")
        case .unavailable:
            display("当前无法读取 Naga 的按键，请检查蓝牙或接收器连接。")
        }
    }

    func openInputMonitoring() {
        guard let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent") else { return }
        NSWorkspace.shared.open(url)
    }

    func stopCapture() {
        capture.stop()
        captureTask?.cancel()
        captureTask = nil
        learning = false
    }

    private func display(_ message: String) {
        self.message = message
        failure = false
    }

    private func show(_ error: Error) {
        message = error.localizedDescription
        failure = true
    }
}

struct PeripheralMappingsView: View {
    @ObservedObject var editor: PeripheralMappingsEditor
    let naga: Bool
    let onProfileLoaded: (MappingDevice) -> Void
    @State private var layer = "base"
    @State private var form: RuleForm?
    @State private var confirmNagaEvents = false

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            if naga {
                Picker("连接方式", selection: $editor.device) {
                    Text("蓝牙").tag(MappingDevice.nagaBluetooth)
                    Text("2.4 GHz 接收器").tag(MappingDevice.nagaReceiver)
                }
                .pickerStyle(.segmented)
                .frame(maxWidth: 385, alignment: .leading)
            }
            Text(editor.connection).font(.callout).foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            HStack {
                Picker("编辑层", selection: $layer) {
                    ForEach(LayerChoice.choices) { choice in Text(choice.title).tag(choice.id) }
                }
                .fixedSize()
                Text(editor.status.map { "Karabiner · \($0.profileName)" } ?? "Karabiner 配置未就绪")
                    .font(.callout)
                    .foregroundStyle(.secondary)
                Spacer()
                Button("刷新设备", action: editor.refresh)
                if editor.device != .tartarus {
                    if editor.captureNeedsPermission {
                        Button("打开输入监控…", action: editor.openInputMonitoring)
                    }
                    if editor.learning {
                        Button("停止识别", action: editor.stopCapture)
                    } else {
                        Button("识别按键", action: editor.beginCapture)
                    }
                }
            }
            if editor.device != .tartarus, let status = editor.status {
                if status.requiresPointingDeviceEnable {
                    HStack {
                        Text("启用后，Karabiner 会接管这只 Naga 的输入。")
                            .foregroundStyle(.secondary)
                        Spacer()
                        Button("启用这只鼠标…") { confirmNagaEvents = true }
                    }
                } else if status.isDeviceEnableManaged {
                    HStack {
                        Text("此连接已启用 Karabiner 鼠标事件。").foregroundStyle(.secondary)
                        Spacer()
                        Button("恢复原鼠标事件") { editor.setNagaEvents(false) }
                    }
                }
            }
            let visibleSources = editor.sources
            List(visibleSources, selection: $editor.selection) { source in
                let binding = editor.bindings.first { $0.input == source.input && $0.layer == layer }
                HStack {
                    Text(source.title)
                    Spacer()
                    Text(binding?.output.mappingLabel ?? (layer == "base" ? "原始功能" : "沿用基础层"))
                        .foregroundStyle(binding == nil ? .secondary : .primary)
                    Button("设置…") {
                        form = RuleForm(input: source.input, layer: layer, title: source.title, previous: binding)
                    }
                    .buttonStyle(.borderless)
                    .accessibilityLabel("设置\(source.title)")
                    if let binding {
                        Button {
                            editor.delete(binding)
                        } label: {
                            Image(systemName: "minus.circle")
                        }
                        .buttonStyle(.borderless)
                        .help("移除此层的改键")
                        .accessibilityLabel("移除\(source.title)的改键")
                    }
                }
                .tag(source.input)
            }
            .listStyle(.bordered)
            Text(editor.message.isEmpty ? "应用后的规则由 Karabiner 保持。配置文件可保存多套，打开后再应用。" : editor.message)
                .font(.callout)
                .foregroundStyle(editor.failure ? Color.red : Color.secondary)
                .fixedSize(horizontal: false, vertical: true)
            HStack {
                if editor.device != .tartarus {
                    Button("Karabiner 设备…", action: editor.openKarabiner)
                }
                Spacer()
                Button("打开配置…") { editor.loadProfile(onLoaded: onProfileLoaded) }
                Button("保存配置…", action: editor.saveProfile)
                Button("撤销草稿", action: editor.restoreApplied)
                    .disabled(!editor.isDirty || editor.status == nil)
                Button("应用到 Mac", action: editor.apply)
                    .buttonStyle(.borderedProminent)
                    .disabled(!editor.isDirty || editor.status == nil || !editor.isAvailable)
            }
        }
        .onDisappear(perform: editor.stopCapture)
        .sheet(item: $form) { selection in
            MappingRuleView(form: selection, save: editor.remember)
        }
        .alert("启用这只 Naga 的按键改动？", isPresented: $confirmNagaEvents) {
            Button("取消", role: .cancel) {}
            Button("启用这只鼠标") { editor.setNagaEvents(true) }
        } message: {
            Text("Karabiner 会通过虚拟鼠标转发这只 Naga 的输入，游戏识别的鼠标和指针手感可能随之变化。可在这里恢复。")
        }
    }
}

private struct RuleForm: Identifiable {
    let id = UUID()
    let input: Rules.Input
    let layer: String
    let title: String
    let previous: Rules.Binding?
}

private struct MappingRuleView: View {
    @Environment(\.dismiss) private var dismiss
    @State private var action: MappingAction
    @State private var key: Key = .space
    @State private var shift = false
    @State private var control = false
    @State private var option = false
    @State private var command = false
    @State private var mouse = 3
    @State private var media = 0xcd
    @State private var scroll = ScrollChoice.choices[0]
    @State private var targetLayer = "layer2"
    let form: RuleForm
    let save: (Rules.Binding, Rules.Binding?) -> Void

    init(form: RuleForm, save: @escaping (Rules.Binding, Rules.Binding?) -> Void) {
        self.form = form
        self.save = save
        switch form.previous?.output {
        case .key(let value):
            _action = State(initialValue: .key)
            _key = State(initialValue: value)
        case .chord(let keys):
            _action = State(initialValue: .chord)
            _key = State(initialValue: keys.last(where: { $0.modifier == nil }) ?? .space)
            _shift = State(initialValue: keys.contains { $0.modifier == .shift })
            _control = State(initialValue: keys.contains { $0.modifier == .control })
            _option = State(initialValue: keys.contains { $0.modifier == .option })
            _command = State(initialValue: keys.contains { $0.modifier == .command })
        case .pointingButton(let button):
            _action = State(initialValue: .mouse)
            _mouse = State(initialValue: button)
        case .scroll(let vertical, let horizontal):
            _action = State(initialValue: .scroll)
            let choice = ScrollChoice.choices.first { $0.vertical == vertical && $0.horizontal == horizontal }
            _scroll = State(initialValue: choice ?? ScrollChoice(title: "自定义滚动", vertical: vertical, horizontal: horizontal))
        case .consumer(let usage):
            _action = State(initialValue: .consumer)
            _media = State(initialValue: usage)
        case .holdLayer(let layer):
            _action = State(initialValue: .holdLayer)
            _targetLayer = State(initialValue: layer)
        case .toggleLayer(let layer):
            _action = State(initialValue: .toggleLayer)
            _targetLayer = State(initialValue: layer)
        case .disabled:
            _action = State(initialValue: .disabled)
        case nil:
            _action = State(initialValue: .key)
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            Text(form.title).font(.title3.bold())
            Text(LayerChoice.label(for: form.layer)).foregroundStyle(.secondary)
            Picker("功能", selection: $action) {
                ForEach(MappingAction.allCases) { item in Text(item.title).tag(item) }
            }
            details
            HStack {
                Spacer()
                Button("取消") { dismiss() }.keyboardShortcut(.cancelAction)
                Button("存入草稿") {
                    save(Rules.Binding(input: form.input, output: output, layer: form.layer), form.previous)
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
                .disabled(action == .chord && !(shift || control || option || command))
            }
        }
        .padding(24)
        .frame(width: 410)
    }

    @ViewBuilder
    private var details: some View {
        switch action {
        case .key, .chord:
            Picker("按键", selection: $key) {
                ForEach(Key.allCases.filter { action == .key || $0.modifier == nil }, id: \.self) { item in
                    Text(item.mappingLabel).tag(item)
                }
            }
            if action == .chord {
                HStack {
                    Toggle("⌃ Control", isOn: $control)
                    Toggle("⌥ Option", isOn: $option)
                    Toggle("⇧ Shift", isOn: $shift)
                    Toggle("⌘ Command", isOn: $command)
                }
            }
        case .mouse:
            Picker("按钮", selection: $mouse) {
                ForEach(1...max(8, mouse), id: \.self) { number in
                    Text(Rules.Input.pointingButton(number).mappingLabel).tag(number)
                }
            }
        case .scroll:
            Picker("方向", selection: $scroll) {
                ForEach(scrollChoices) { choice in Text(choice.title).tag(choice) }
            }
        case .consumer:
            Picker("媒体键", selection: $media) {
                ForEach(mediaChoices) { choice in Text(choice.title).tag(choice.id) }
            }
        case .holdLayer, .toggleLayer:
            Picker("切到", selection: $targetLayer) {
                ForEach(LayerChoice.choices.dropFirst()) { choice in Text(choice.title).tag(choice.id) }
            }
        case .disabled:
            Text("这个按键在当前层不输出事件。").foregroundStyle(.secondary)
        }
    }

    private var scrollChoices: [ScrollChoice] {
        let choices = ScrollChoice.choices
        return choices.contains(scroll) ? choices : choices + [scroll]
    }

    private var mediaChoices: [MediaChoice] {
        let choices = MediaChoice.choices
        return choices.contains { $0.id == media } ? choices : choices + [MediaChoice(id: media, title: MediaChoice.label(for: media))]
    }

    private var output: Rules.Output {
        switch action {
        case .key: .key(key)
        case .chord: .chord(chord)
        case .mouse: .pointingButton(mouse)
        case .scroll: .scroll(vertical: scroll.vertical, horizontal: scroll.horizontal)
        case .consumer: .consumer(media)
        case .holdLayer: .holdLayer(targetLayer)
        case .toggleLayer: .toggleLayer(targetLayer)
        case .disabled: .disabled
        }
    }

    private var chord: [Key] {
        let modifiers: [(Bool, Key)] = [(control, .leftControl), (option, .leftOption), (shift, .leftShift), (command, .leftCommand)]
        let mainKey = key.modifier == nil ? key : .space
        return modifiers.compactMap { $0.0 ? $0.1 : nil } + [mainKey]
    }
}

private extension Rules.Input {
    var mappingLabel: String {
        switch self {
        case .key(let key): key.mappingLabel
        case .pointingButton(1): "左键"
        case .pointingButton(2): "右键"
        case .pointingButton(3): "滚轮按压"
        case .pointingButton(let number): "鼠标键 \(number)"
        case .consumer(let usage): MediaChoice.label(for: usage)
        }
    }
}

private extension Rules.Output {
    var mappingLabel: String {
        switch self {
        case .key(let key): key.mappingLabel
        case .chord(let chord): chord.map(\.mappingLabel).joined(separator: " + ")
        case .pointingButton(let number): Rules.Input.pointingButton(number).mappingLabel
        case .scroll(let vertical, let horizontal):
            ScrollChoice.choices.first { $0.vertical == vertical && $0.horizontal == horizontal }.map { "滚动\($0.title)" } ?? "自定义滚动"
        case .consumer(let usage): MediaChoice.label(for: usage)
        case .holdLayer(let name): "按住 → \(LayerChoice.label(for: name))"
        case .toggleLayer(let name): "切换 → \(LayerChoice.label(for: name))"
        case .disabled: "禁用"
        }
    }
}

private extension Key {
    var mappingLabel: String {
        switch self {
        case .upArrow: "↑"
        case .downArrow: "↓"
        case .leftArrow: "←"
        case .rightArrow: "→"
        case .space: "空格"
        case .returnKey: "Return"
        case .escape: "Esc"
        case .backspace: "Delete"
        case .forwardDelete: "Forward Delete"
        case .leftControl, .rightControl: "Control"
        case .leftOption, .rightOption: "Option"
        case .leftShift, .rightShift: "Shift"
        case .leftCommand, .rightCommand: "Command"
        case .minus: "-"
        case .equals: "="
        case .grave: "`"
        case .leftBracket: "["
        case .rightBracket: "]"
        case .backslash: "\\"
        case .semicolon: ";"
        case .quote: "'"
        case .comma: ","
        case .period: "."
        case .slash: "/"
        default: generalMappingLabel
        }
    }

    private var generalMappingLabel: String {
        if rawValue.hasPrefix("digit") { return String(rawValue.dropFirst(5)) }
        if rawValue.count == 1 || rawValue.hasPrefix("f") && rawValue.dropFirst().allSatisfy(\.isNumber) {
            return rawValue.uppercased()
        }
        return rawValue.prefix(1).uppercased() + rawValue.dropFirst()
    }
}
