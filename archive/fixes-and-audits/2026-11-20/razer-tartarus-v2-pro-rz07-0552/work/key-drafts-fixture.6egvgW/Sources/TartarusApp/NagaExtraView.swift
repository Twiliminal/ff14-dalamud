import AppKit
import SwiftUI
import TartarusCore

@MainActor
struct NagaExtraView: View {
    @ObservedObject var controller: NagaExtraController

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Toggle("启用滚轮倾斜快捷键", isOn: $controller.draft.enabled)
            Text("左倾或右倾时可额外发送键盘快捷键。原有横向滚动会保留。若要替换滚动或配置 DPI 键，请在「板载配置」保存。")
                .font(.callout)
                .foregroundStyle(.secondary)
                .fixedSize(horizontal: false, vertical: true)
            shortcut("滚轮左倾", value: $controller.draft.left)
            shortcut("滚轮右倾", value: $controller.draft.right)
            Text(controller.editorStatus.title).foregroundStyle(.secondary)
            if let error = controller.draftError {
                Text(error).foregroundStyle(.red).fixedSize(horizontal: false, vertical: true)
            }
            if let last = controller.lastShortcut {
                Text("上次触发了\(last.title)").font(.callout)
            }
            HStack {
                switch controller.editorStatus {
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
                Button("应用本页") { try? controller.applyDraft() }
                    .buttonStyle(.borderedProminent)
                    .disabled(!controller.isDirty)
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
