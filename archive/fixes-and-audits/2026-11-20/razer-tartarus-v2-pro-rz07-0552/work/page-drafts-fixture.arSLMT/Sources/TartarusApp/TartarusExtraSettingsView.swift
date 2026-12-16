import SwiftUI
import TartarusCore

@MainActor
struct TartarusExtraSettingsView: View {
    @ObservedObject var service: TartarusExtraService
    @State private var cycleToObserve: TartarusExtraButton?

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                VStack(alignment: .leading, spacing: 0) {
                    ForEach(TartarusExtraButton.allCases) { button in
                        settingsRow(button)
                        if button != .stickClick { Divider() }
                    }
                }
                .padding(.horizontal, 14)
                .background(.quaternary.opacity(0.50), in: RoundedRectangle(cornerRadius: 10))
                VStack(alignment: .leading, spacing: 9) {
                    if !service.status.isEmpty {
                        Text(service.status).font(.callout).fixedSize(horizontal: false, vertical: true)
                    }
                    if service.calibration != nil {
                        Button("停止观察", action: service.stopDiagnosis)
                    }
                    ForEach(service.seen) { report in
                        LabeledContent(report.title, value: report.value)
                            .font(.caption.monospaced())
                    }
                    if service.extraState == .permissionRequired || service.draftNeedsInputMonitoring {
                        Button("打开输入监控设置…", action: service.openInputSettings)
                    }
                    if !service.outputAllowed {
                        Button("打开辅助功能设置…", action: service.openAccessibilitySettings)
                    }
                }
                HStack {
                    Spacer()
                    Button("应用本页") { try? service.applyDraft() }
                        .buttonStyle(.borderedProminent)
                        .disabled(!service.isDirty || service.calibration != nil)
                }
            }
        }
        .onAppear(perform: service.refresh)
        .onDisappear { service.stopDiagnosis() }
        .alert("板载档位会随实体侧键切换", isPresented: confirmingCycle, presenting: cycleToObserve) { button in
            Button("取消", role: .cancel) { cycleToObserve = nil }
            Button("开始观察") {
                service.diagnose(button)
                cycleToObserve = nil
            }
        } message: { _ in
            Text("B/C 的板载功能仍会执行。请在合适的时机观察，并记住当前档位。")
        }
    }

    private var confirmingCycle: SwiftUI.Binding<Bool> {
        SwiftUI.Binding(get: { cycleToObserve != nil }, set: { visible in
            if !visible { cycleToObserve = nil }
        })
    }

    private func settingsRow(_ button: TartarusExtraButton) -> some View {
        HStack(alignment: .center, spacing: 12) {
            VStack(alignment: .leading, spacing: 3) {
                Text(button.title).fontWeight(.medium)
                Text(detail(button)).font(.caption).foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            Spacer()
            Picker("输出", selection: assigned(button)) {
                Text("原有功能").tag(nil as Key?)
                ForEach(Key.allCases, id: \.self) { key in
                    Text(display(key)).tag(Optional(key))
                }
            }
            .labelsHidden()
            .frame(width: 130)
            .accessibilityLabel("\(button.title)输出")
            .disabled(!service.settings.canMap(button) || service.calibration != nil)
            Button("观察") {
                if button.needsCalibration {
                    cycleToObserve = button
                } else {
                    service.diagnose(button)
                }
            }
            .accessibilityLabel("观察\(button.title)")
            .disabled(service.calibration != nil)
        }
        .padding(.vertical, 10)
    }

    private func detail(_ button: TartarusExtraButton) -> String {
        switch button {
        case .sideA:
            "本机已采集按下及松开。"
        case .sideB, .sideC:
            service.settings.canMap(button)
                ? "按本机已识别的档位事件输出，板载切换保留。"
                : "等待识别板载档位事件。"
        case .stickClick:
            service.settings.canMap(button)
                ? "从 OpenJoystickDriver 读取实体按压。"
                : "保留当前摇杆配置，通过 OpenJoystickDriver 观察。"
        }
    }

    private func assigned(_ button: TartarusExtraButton) -> SwiftUI.Binding<Key?> {
        SwiftUI.Binding(get: { service.bindingDraft[button] }, set: { service.bindingDraft[button] = $0 })
    }

    private func display(_ key: Key) -> String {
        switch key {
        case .upArrow: "↑"
        case .downArrow: "↓"
        case .leftArrow: "←"
        case .rightArrow: "→"
        case .space: "空格"
        case .escape: "Esc"
        case .returnKey: "Return"
        case .backspace: "Delete"
        default: Self.readableKey(key)
        }
    }

    private static func readableKey(_ key: Key) -> String {
        if key.rawValue.hasPrefix("digit") { return String(key.rawValue.dropFirst(5)) }
        if key.rawValue.count == 1 || key.rawValue.range(of: "^f[0-9]+$", options: .regularExpression) != nil {
            return key.rawValue.uppercased()
        }
        return key.rawValue.prefix(1).uppercased() + key.rawValue.dropFirst()
    }
}
