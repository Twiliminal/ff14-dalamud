import SwiftUI
import TartarusCore

@MainActor
final class NagaOnboardEditor: ObservableObject {
    @Published private(set) var snapshot: NagaOnboard.Snapshot?
    @Published private(set) var draft: [NagaOnboard.Control: NagaOnboard.Action] = [:]
    @Published private(set) var working = false
    @Published private(set) var message = "接上 2.4 GHz USB 接收器，将鼠标切到 2.4 GHz，唤醒后读取。"
    @Published private(set) var failure = false
    private var task: Task<Void, Error>?

    var hasDraft: Bool { !draft.isEmpty }
    var writing: Bool { working && activeOperation != .read }
    private var activeOperation: Operation?

    enum Operation: String, Identifiable {
        case read, save, restore
        var id: Self { self }

        var title: String {
            switch self {
            case .read: "读取板载配置"
            case .save: "写入鼠标"
            case .restore: "恢复板载备份"
            }
        }

        var status: String {
            switch self {
            case .read: "正在读取板载配置…"
            case .save: "正在备份、写入并读回…"
            case .restore: "正在恢复并读回…"
            }
        }
    }

    private enum EditorError: LocalizedError {
        case busy, confirmationRequired, noBaseline, stale

        var errorDescription: String? {
            switch self {
            case .busy: "板载配置正在处理，请等当前操作结束后再试。"
            case .confirmationRequired: "写入鼠标前需要确认。"
            case .noBaseline: "请先读取这只鼠标的板载配置。"
            case .stale: "板载配置已变更。当前草稿已保留，可核对后撤销草稿并重新读取。"
            }
        }
    }

    func remember(_ action: NagaOnboard.Action, for control: NagaOnboard.Control) {
        guard !working else { return }
        draft[control] = action == snapshot?.action(for: control) ? nil : action
    }

    func clearDraft() {
        guard !working else { return }
        draft.removeAll()
    }

    func run(_ operation: Operation, confirmed: Bool = false) {
        do {
            _ = try start(operation, confirmed: confirmed)
        } catch {
            show(error)
        }
    }

    func applyDraft(confirmed: Bool) async throws {
        guard hasDraft else { return }
        try await start(.save, confirmed: confirmed).value
    }

    private func start(_ operation: Operation, confirmed: Bool) throws -> Task<Void, Error> {
        guard !working else { throw EditorError.busy }
        if operation != .read {
            guard confirmed else { throw EditorError.confirmationRequired }
        }
        if operation == .save {
            guard let snapshot else { throw EditorError.noBaseline }
            guard snapshot.backup != .interrupted else { throw NagaOnboard.Failure.recoveryRequired }
        }
        activeOperation = operation
        working = true
        failure = false
        message = operation.status
        let expected = snapshot
        let changes = draft
        let nextTask = Task { @MainActor in
            defer {
                working = false
                activeOperation = nil
                task = nil
            }
            do {
                switch operation {
                case .read:
                    let fresh = try await NagaOnboard.read()
                    if let expected, !changes.isEmpty,
                       fresh.receiver != expected.receiver || fresh.functions != expected.functions {
                        throw EditorError.stale
                    }
                    snapshot = fresh
                case .save:
                    guard let expected else { throw EditorError.noBaseline }
                    snapshot = try await NagaOnboard.save(changes, against: expected)
                case .restore: snapshot = try await NagaOnboard.restore()
                }
                if operation != .read { draft.removeAll() }
                switch operation {
                case .read: message = "已读取鼠标板载配置。"
                case .save: message = "已读回验证板载和当前按键配置。"
                case .restore: message = "已读回验证恢复后的板载配置。"
                }
            } catch {
                show(error)
                throw error
            }
        }
        task = nextTask
        return nextTask
    }

    func waitForWrite() async {
        if writing { _ = try? await task?.value }
    }

    private func show(_ error: Error) {
        failure = true
        message = error.localizedDescription
        if let problem = error as? NagaOnboard.Failure {
            switch problem {
            case .interrupted, .recoveryRequired:
                if let current = snapshot {
                    snapshot = NagaOnboard.Snapshot(receiver: current.receiver, functions: current.functions, backup: .interrupted)
                }
            default: break
            }
        }
    }
}

@MainActor
struct NagaOnboardView: View {
    @ObservedObject var editor: NagaOnboardEditor
    @State private var editing: NagaOnboard.Control?
    @State private var confirming: NagaOnboardEditor.Operation?

    private var controls: [NagaOnboard.Control] {
        [.tiltLeft, .tiltRight, .dpiUp, .dpiDown, .wheelClick, .leftClick, .rightClick] +
        NagaOnboard.Control.allCases.filter { $0.rawValue <= 12 }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(alignment: .top) {
                Spacer()
                Button("读取板载配置") { editor.run(.read) }.disabled(editor.working)
            }
            if let snapshot = editor.snapshot {
                List(controls) { control in
                    HStack {
                        Text(control.title)
                        Spacer()
                        Text(rowTitle(control, snapshot: snapshot))
                            .foregroundStyle(editor.draft[control] == nil ? Color.secondary : Color.accentColor)
                        if control == .leftClick {
                            Image(systemName: "lock")
                                .foregroundStyle(.secondary)
                                .help("主左键保留")
                        } else {
                            Button("设置…") { editing = control }
                                .buttonStyle(.borderless)
                                .accessibilityLabel("设置\(control.title)")
                        }
                    }
                }
                .listStyle(.bordered)
                .disabled(editor.working || snapshot.backup == .interrupted)
            } else {
                VStack(spacing: 8) {
                    Image(systemName: "memorychip").font(.title)
                    Text("读取后可设置 DPI 键、滚轮倾斜和其他板载按键。")
                }
                .foregroundStyle(.secondary)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            }
            if editor.snapshot?.backup == .interrupted {
                Text("检测到上次写入未完成，可以恢复原配置。").foregroundStyle(.orange)
            }
            HStack {
                if editor.working { ProgressView().controlSize(.small) }
                Text(editor.message).foregroundStyle(editor.failure ? Color.red : Color.secondary)
            }
            HStack {
                Button("恢复板载备份…") { confirming = .restore }
                    .disabled(editor.working || editor.snapshot == nil || editor.snapshot?.backup == NagaOnboard.BackupState.none)
                Spacer()
                Button("撤销草稿") { editor.clearDraft() }.disabled(editor.working || editor.draft.isEmpty)
                Button("写入鼠标…") { confirming = .save }
                    .disabled(editor.working || editor.draft.isEmpty || editor.snapshot?.backup == .interrupted)
                    .buttonStyle(.borderedProminent)
            }
        }
        .sheet(item: $editing) { control in
            NagaOnboardActionView(control: control, action: editor.draft[control] ?? editor.snapshot?.action(for: control)) { action in
                editor.remember(action, for: control)
            }
        }
        .alert(item: $confirming) { operation in
            Alert(title: Text(operation.title),
                  message: Text(operation == .save
                                ? "即将写入 \(editor.draft.count) 个实体键的设置。应用会保留原设置的本地备份。"
                                : "将恢复此前通过本应用重新设置过的板载按键，并清空当前草稿。"),
                  primaryButton: .default(Text(operation.title)) { editor.run(operation, confirmed: true) },
                  secondaryButton: .cancel(Text("取消")))
        }
    }

    private func rowTitle(_ control: NagaOnboard.Control, snapshot: NagaOnboard.Snapshot) -> String {
        if control == .leftClick { return "主左键保留" }
        return (editor.draft[control] ?? snapshot.action(for: control))?.title ?? "现有设备自定义"
    }

}

private struct NagaOnboardActionView: View {
    let control: NagaOnboard.Control
    let apply: (NagaOnboard.Action) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var category: Category = .keyboard
    @State private var key: Key = .space
    @State private var controlModifier = false
    @State private var shift = false
    @State private var option = false
    @State private var command = false
    @State private var mouse = NagaOnboard.MouseAction.middleClick
    @State private var media = NagaOnboard.Media.playPause

    private enum Category: String, CaseIterable, Identifiable {
        case keyboard = "键盘按键"
        case mouse = "鼠标、滚动与 DPI"
        case media = "媒体键"
        case disabled = "禁用"
        var id: Self { self }
    }

    init(control: NagaOnboard.Control, action: NagaOnboard.Action?, apply: @escaping (NagaOnboard.Action) -> Void) {
        self.control = control
        self.apply = apply
        switch action {
        case .keyboard(let key, let modifiers):
            _key = State(initialValue: key)
            _controlModifier = State(initialValue: modifiers.contains(.control))
            _shift = State(initialValue: modifiers.contains(.shift))
            _option = State(initialValue: modifiers.contains(.option))
            _command = State(initialValue: modifiers.contains(.command))
        case .mouse(let action):
            _category = State(initialValue: .mouse)
            _mouse = State(initialValue: action)
        case .media(let action):
            _category = State(initialValue: .media)
            _media = State(initialValue: action)
        case .disabled:
            _category = State(initialValue: .disabled)
        case nil:
            break
        }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text(control.title).font(.title3.bold())
            Picker("功能", selection: $category) {
                ForEach(Category.allCases) { category in Text(category.rawValue).tag(category) }
            }
            switch category {
            case .keyboard:
                Picker("按键", selection: $key) {
                    ForEach(Key.allCases.filter { $0.modifier == nil }, id: \.self) { key in
                        Text(key.onboardTitle).tag(key)
                    }
                }
                HStack {
                    Toggle("⌃ Control", isOn: $controlModifier)
                    Toggle("⇧ Shift", isOn: $shift)
                    Toggle("⌥ Option", isOn: $option)
                    Toggle("⌘ Command", isOn: $command)
                }
            case .mouse:
                Picker("功能", selection: $mouse) {
                    ForEach(NagaOnboard.MouseAction.allCases) { action in Text(action.title).tag(action) }
                }
            case .media:
                Picker("媒体键", selection: $media) {
                    ForEach(NagaOnboard.Media.allCases) { action in Text(action.title).tag(action) }
                }
            case .disabled:
                Text("此键在鼠标板载配置中停用。").foregroundStyle(.secondary)
            }
            HStack {
                Spacer()
                Button("取消") { dismiss() }.keyboardShortcut(.cancelAction)
                Button("存入草稿") {
                    apply(selectedAction)
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
            }
        }
        .padding(22)
        .frame(width: 420)
    }

    private var selectedAction: NagaOnboard.Action {
        switch category {
        case .keyboard:
            let modifiers: [(Bool, NagaOnboard.Modifiers)] = [
                (controlModifier, .control), (shift, .shift), (option, .option), (command, .command)
            ]
            return .keyboard(key, modifiers.reduce(into: []) { result, item in
                if item.0 { result.insert(item.1) }
            })
        case .mouse: return .mouse(mouse)
        case .media: return .media(media)
        case .disabled: return .disabled
        }
    }
}

private extension NagaOnboard.Action {
    var title: String {
        switch self {
        case .keyboard(let key, let modifiers):
            let symbols: [(NagaOnboard.Modifiers, String)] = [(.control, "⌃"), (.shift, "⇧"), (.option, "⌥"), (.command, "⌘")]
            return symbols.filter { modifiers.contains($0.0) }.map(\.1).joined() + key.onboardTitle
        case .mouse(let action): return action.title
        case .media(let action): return action.title
        case .disabled: return "已禁用"
        }
    }
}

private extension Key {
    var onboardTitle: String {
        switch self {
        case .upArrow: return "↑"
        case .downArrow: return "↓"
        case .leftArrow: return "←"
        case .rightArrow: return "→"
        case .space: return "空格"
        case .returnKey: return "Return"
        case .escape: return "Esc"
        case .minus: return "-"
        case .equals: return "="
        case .grave: return "`"
        case .leftBracket: return "["
        case .rightBracket: return "]"
        case .backslash: return "\\"
        case .semicolon: return ";"
        case .quote: return "'"
        case .comma: return ","
        case .period: return "."
        case .slash: return "/"
        default:
            if rawValue.hasPrefix("digit") { return String(rawValue.dropFirst(5)) }
            if rawValue.count == 1 || rawValue.hasPrefix("f") && rawValue.dropFirst().allSatisfy(\.isNumber) {
                return rawValue.uppercased()
            }
            return rawValue.prefix(1).uppercased() + rawValue.dropFirst()
        }
    }
}
