import SwiftUI

enum DriverPage: Hashable {
    case stick, tartarusKeys, tartarusExtra, lighting
    case nagaKeys, nagaExtra, nagaPerformance, nagaOnboard
    case general

    var title: String {
        switch self {
        case .stick: "摇杆"
        case .tartarusKeys: "主键"
        case .tartarusExtra: "侧键与按压"
        case .nagaKeys: "Mac 改键"
        case .nagaExtra: "滚轮倾斜"
        case .lighting: "灯光"
        case .nagaPerformance: "性能"
        case .nagaOnboard: "板载配置"
        case .general: "常规"
        }
    }

    var icon: String {
        switch self {
        case .stick: "gamecontroller"
        case .tartarusKeys: "keyboard"
        case .tartarusExtra: "switch.2"
        case .lighting: "lightbulb"
        case .nagaKeys: "computermouse"
        case .nagaExtra: "arrow.left.and.right"
        case .nagaPerformance: "speedometer"
        case .nagaOnboard: "memorychip"
        case .general: "gearshape"
        }
    }

    var device: String? {
        switch self {
        case .stick, .tartarusKeys, .tartarusExtra, .lighting: "Tartarus V2 Pro"
        case .nagaKeys, .nagaExtra, .nagaPerformance, .nagaOnboard: "Naga V2 HyperSpeed"
        case .general: nil
        }
    }
}

@MainActor
struct DriverPanelView: View {
    @ObservedObject var app: AppDelegate
    @State private var confirmApply = false
    @State private var showApplyResults = false

    var body: some View {
        HStack(spacing: 0) {
            sidebar.disabled(app.isApplyingAll)
            Divider()
            VStack(alignment: .leading, spacing: 0) {
                header
                Divider()
                content
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                    .disabled(app.isApplyingAll)
                Divider()
                applyBar
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(Color(nsColor: .windowBackgroundColor))
        .alert("应用所有更改？", isPresented: $confirmApply) {
            Button("取消", role: .cancel) {}
            Button("应用所有") { app.applyAll(confirmed: true) }
        } message: {
            Text(app.pendingConfirmations.joined(separator: "\n"))
        }
    }

    private var applyBar: some View {
        HStack(spacing: 12) {
            if let progress = app.applyProgress {
                ProgressView().controlSize(.small)
                Text("正在应用 \(progress.position)/\(progress.total) · \(progress.title)")
            } else if app.applyOutcomes.isEmpty || app.pendingCount > 0 && app.applyOutcomes.allSatisfy({ $0.status == .applied }) {
                Text(app.pendingCount == 0 ? "没有待应用的更改" : "\(app.pendingCount) 项待应用")
                    .foregroundStyle(.secondary)
            } else {
                Text(applySummary).foregroundStyle(.secondary)
                Button("应用结果") { showApplyResults.toggle() }
                    .popover(isPresented: $showApplyResults, arrowEdge: .bottom) { applyResults }
            }
            Spacer(minLength: 12)
            Button("应用所有") {
                if app.pendingConfirmations.isEmpty {
                    app.applyAll()
                } else {
                    confirmApply = true
                }
            }
            .buttonStyle(.borderedProminent)
            .disabled(app.pendingCount == 0 || app.isApplyingAll)
        }
        .font(.callout)
        .padding(.horizontal, 24)
        .padding(.vertical, 12)
    }

    private var applySummary: String {
        let failures = app.applyOutcomes.count { if case .failed = $0.status { true } else { false } }
        let notices = app.applyOutcomes.count { if case .notice = $0.status { true } else { false } }
        let applied = app.applyOutcomes.count - failures
        var parts = ["已应用 \(applied) 项"]
        if failures > 0 { parts.append("\(failures) 项未应用") }
        if notices > 0 { parts.append("\(notices) 项有状态提示") }
        return parts.joined(separator: " · ")
    }

    private var applyResults: some View {
        VStack(alignment: .leading, spacing: 9) {
            ForEach(app.applyOutcomes) { outcome in
                switch outcome.status {
                case .applied:
                    Label("\(outcome.title)已应用", systemImage: "checkmark.circle")
                case .notice(let detail):
                    Label("\(outcome.title) · \(detail)", systemImage: "info.circle")
                case .failed(let detail):
                    Label("\(outcome.title) · \(detail)", systemImage: "exclamationmark.circle")
                        .foregroundStyle(Color.red)
                }
            }
        }
        .padding(16)
        .frame(idealWidth: 380, maxWidth: 460, alignment: .leading)
    }

    private var sidebar: some View {
        VStack(alignment: .leading, spacing: 0) {
            Label("RAZER驱动", systemImage: "slider.horizontal.3")
                .font(.title3.weight(.semibold))
                .padding(.horizontal, 13)
                .padding(.top, 20)
                .padding(.bottom, 16)

            ScrollView {
                VStack(alignment: .leading, spacing: 18) {
                    deviceSection("Tartarus V2 Pro", status: app.tartarusStatus,
                                  pages: [.stick, .tartarusKeys, .tartarusExtra, .lighting])
                    deviceSection("Naga V2 HyperSpeed", status: app.nagaStatus,
                                  pages: [.nagaKeys, .nagaExtra, .nagaPerformance, .nagaOnboard])
                }
                .padding(.horizontal, 7)
                .padding(.bottom, 12)
            }

            Divider().padding(.horizontal, 8)
            sidebarButton(.general).padding(7)
        }
        .padding(.horizontal, 5)
        .padding(.bottom, 5)
        .frame(width: 205)
        .background(Color(nsColor: .controlBackgroundColor))
    }

    private func deviceSection(_ name: String, status: String, pages: [DriverPage]) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            VStack(alignment: .leading, spacing: 4) {
                Text(name).font(.callout.weight(.semibold))
                Text(status)
                    .font(.caption)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
            }
            .padding(.horizontal, 8)
            .padding(.bottom, 5)
            .accessibilityElement(children: .combine)
            ForEach(pages, id: \.self) { page in sidebarButton(page) }
        }
    }

    private func sidebarButton(_ page: DriverPage) -> some View {
        let selected = app.page == page
        return Button {
            app.selectPage(page)
        } label: {
            HStack(spacing: 8) {
                Image(systemName: page.icon)
                    .frame(width: 19)
                    .foregroundStyle(selected ? Color.accentColor : Color.secondary)
                    .accessibilityHidden(true)
                Text(page.title)
                    .fontWeight(selected ? .semibold : .regular)
                Spacer(minLength: 0)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.vertical, 7)
            .padding(.horizontal, 8)
            .background(
                RoundedRectangle(cornerRadius: 6)
                    .fill(selected ? Color.accentColor.opacity(0.17) : Color.clear)
            )
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel([page.device, page.title].compactMap { $0 }.joined(separator: " "))
        .accessibilityAddTraits(selected ? .isSelected : [])
    }

    private var header: some View {
        HStack(alignment: .center) {
            VStack(alignment: .leading, spacing: 3) {
                if let device = app.page.device {
                    Text(device).font(.callout).foregroundStyle(.secondary)
                }
                Text(app.page.title)
                    .font(.system(size: 25, weight: .semibold))
                    .accessibilityAddTraits(.isHeader)
            }
            Spacer(minLength: 12)
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 16)
    }

    @ViewBuilder
    private var content: some View {
        switch app.page {
        case .stick:
            ScrollView {
                stickSettings.padding(24)
            }
        case .tartarusKeys, .nagaKeys:
            PeripheralMappingsView(editor: app.mappings, naga: app.page == .nagaKeys) { device in
                app.selectPage(device == .tartarus ? .tartarusKeys : .nagaKeys)
            }
                .id(app.page)
                .padding(24)
        case .lighting:
            LEDSettingsPane(controls: app.lighting)
                .frame(maxWidth: 625, maxHeight: .infinity, alignment: .topLeading)
        case .nagaPerformance:
            NagaReceiverSettingsView(editor: app.nagaPerformance).padding(24)
        case .general:
            generalSettings.padding(24)
        case .nagaExtra:
            NagaExtraView(controller: app.nagaExtra).padding(24)
        case .tartarusExtra:
            TartarusExtraSettingsView(service: app.tartarusExtra).padding(24)
        case .nagaOnboard:
            NagaOnboardView(editor: app.nagaOnboard).padding(24)
        }
    }

    private var stickSettings: some View {
        VStack(alignment: .leading, spacing: 17) {
            Picker("输出模式", selection: Binding(get: { app.selectedMode }, set: { app.chooseMode($0) })) {
                Text("FF14 模拟左摇杆").tag(ControllerService.Mode.analog)
                Text("方向键 ↑↓←→").tag(ControllerService.Mode.arrows)
            }
            .pickerStyle(.segmented)
            .frame(maxWidth: 430, alignment: .leading)
            if app.modeDraft != nil {
                Text("点击「应用所有」切换输出。").foregroundStyle(.secondary)
            }

            VStack(alignment: .leading, spacing: 12) {
                HStack(alignment: .firstTextBaseline, spacing: 16) {
                    Text(app.controllerState.title).font(.headline)
                    Spacer(minLength: 8)
                    if !app.controllerState.action.isEmpty {
                        Button(app.controllerState.action, action: app.performPrimaryAction)
                            .fixedSize()
                            .disabled(!app.controllerState.actionEnabled)
                    }
                }
                if !app.controllerState.detail.isEmpty {
                    Text(app.controllerState.detail)
                        .foregroundStyle(.secondary)
                        .fixedSize(horizontal: false, vertical: true)
                }
                Divider()
                LabeledContent("Tartarus USB", value: app.tartarusStatus)
                if app.mode == .analog {
                    LabeledContent("手柄服务", value: controllerServiceStatus)
                    LabeledContent("虚拟手柄", value: virtualControllerStatus)
                    LabeledContent("当前手柄配置", value: app.controllerSnapshot?.profile ?? "未读取")
                }
            }
            .font(.callout)
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(16)
            .background(.quaternary.opacity(0.45), in: RoundedRectangle(cornerRadius: 9))
        }
    }

    private var controllerServiceStatus: String {
        guard let snapshot = app.controllerSnapshot else { return "未读取" }
        if snapshot.serviceRunning { return "运行中" }
        return snapshot.available ? "未就绪" : "组件不可用"
    }

    private var virtualControllerStatus: String {
        guard let snapshot = app.controllerSnapshot else { return "未读取" }
        if snapshot.analogReady { return "Xbox · 已就绪" }
        if snapshot.virtualPublished { return "已发布，待确认" }
        if snapshot.suspended { return "已暂停" }
        if snapshot.publicationReason == "NoInputYet" { return "等待摇杆输入" }
        return "未发布"
    }

    private var generalSettings: some View {
        VStack(alignment: .leading, spacing: 12) {
            Toggle("登录 Mac 时启动", isOn: Binding(get: { app.selectedLogin }, set: { app.chooseLogin($0) }))
                .toggleStyle(.switch)
            Text(app.loginStatus).foregroundStyle(.secondary)
            Button("打开系统登录项…", action: app.showLoginSettings)
            Divider().padding(.vertical, 6)
            Text("关闭窗口后可从菜单栏重新打开。").foregroundStyle(.secondary)
        }
    }
}

private struct LEDSettingsPane: NSViewRepresentable {
    let controls: LEDControls

    func makeNSView(context: Context) -> NSView {
        controls.contentView
    }

    func updateNSView(_ view: NSView, context: Context) {}
}
