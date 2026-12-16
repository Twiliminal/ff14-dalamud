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

    var body: some View {
        HStack(spacing: 0) {
            sidebar
            Divider()
            VStack(alignment: .leading, spacing: 0) {
                header
                Divider()
                content
                    .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(Color(nsColor: .windowBackgroundColor))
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
            stickSettings.padding(24)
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
            NagaReceiverSettingsView(editor: NagaReceiverEditor()).padding(24)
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
            Picker("输出模式", selection: Binding(get: { app.mode }, set: { app.chooseMode($0) })) {
                Text("FF14 模拟左摇杆").tag(ControllerService.Mode.analog)
                Text("方向键 ↑↓←→").tag(ControllerService.Mode.arrows)
            }
            .pickerStyle(.segmented)
            .frame(maxWidth: 430, alignment: .leading)

            VStack(alignment: .leading, spacing: 8) {
                Text(app.controllerState.title).font(.headline)
                Text(app.controllerState.detail)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                if !app.controllerState.action.isEmpty {
                    Button(app.controllerState.action, action: app.performPrimaryAction)
                        .disabled(!app.controllerState.actionEnabled)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(16)
            .background(.quaternary.opacity(0.45), in: RoundedRectangle(cornerRadius: 9))
        }
    }

    private var generalSettings: some View {
        VStack(alignment: .leading, spacing: 12) {
            Toggle("登录 Mac 时启动", isOn: Binding(get: { app.loginEnabled }, set: { _ in app.toggleLoginItem() }))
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
