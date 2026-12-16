import AppKit
import SwiftUI
import TartarusCore

@MainActor
struct NagaExtraView: View {
    @ObservedObject var controller: NagaExtraController
    @State private var draft: NagaTiltConfiguration

    init(controller: NagaExtraController) {
        self.controller = controller
        _draft = State(initialValue: controller.configuration)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Toggle("启用滚轮倾斜快捷键", isOn: $draft.enabled)
            Text("左倾或右倾时可额外发送键盘快捷键。原有横向滚动会保留。若要替换滚动或配置 DPI 键，请在「板载设置」保存。")
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            shortcut("滚轮左倾", value: $draft.left)
            shortcut("滚轮右倾", value: $draft.right)
            Text(controller.status.title).foregroundStyle(.secondary)
            if let last = controller.lastShortcut {
                Text("上次触发了\(last.title)").font(.callout)
            }
            HStack {
                switch controller.status {
                case .missingInputPermission:
                    Button("打开输入监控…") { openPrivacy("Privacy_ListenEvent") }
                    Button("重新检测", action: controller.refresh)
                case .missingOutputPermission:
                    Button("打开辅助功能…") { openPrivacy("Privacy_Accessibility") }
                    Button("重新检测", action: controller.refresh)
                case .unavailable:
                    Button("重新检测", action: controller.refresh)
                default:
                    EmptyView()
                }
                Spacer()
                Button("应用滚轮快捷键") { controller.apply(draft) }
                    .buttonStyle(.borderedProminent)
                    .disabled(draft == controller.configuration || draft.enabled && !draft.hasShortcuts)
            }
        }
    }

    private func shortcut(_ name: String, value: SwiftUI.Binding<NagaTiltShortcut>) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            Picker(name, selection: value.key) {
                Text("仅滚动").tag(Key?.none)
                ForEach(Key.allCases.filter { $0.modifier == nil }, id: \.self) { key in
                    Text(keyLabel(key)).tag(Optional(key))
                }
            }
            .pickerStyle(.menu)
            HStack {
                Toggle("⌃ Control", isOn: value.control)
                Toggle("⌥ Option", isOn: value.option)
                Toggle("⇧ Shift", isOn: value.shift)
                Toggle("⌘ Command", isOn: value.command)
            }
            .disabled(value.wrappedValue.key == nil)
        }
    }

    private func openPrivacy(_ name: String) {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?\(name)") {
            NSWorkspace.shared.open(url)
        }
    }

    private func keyLabel(_ key: Key) -> String {
        switch key {
        case .space: "空格"
        case .escape: "Esc"
        case .returnKey: "Return"
        case .upArrow: "↑"
        case .downArrow: "↓"
        case .leftArrow: "←"
        case .rightArrow: "→"
        default:
            key.rawValue.hasPrefix("digit") ? String(key.rawValue.dropFirst(5)) : key.rawValue.capitalized
        }
    }
}
