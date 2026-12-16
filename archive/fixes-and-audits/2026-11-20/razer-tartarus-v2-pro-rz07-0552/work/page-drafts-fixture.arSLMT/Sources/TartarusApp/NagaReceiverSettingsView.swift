import SwiftUI

@MainActor
final class NagaReceiverEditor: ObservableObject {
    typealias Snapshot = NagaReceiverSettings.Snapshot
    typealias SettingsError = NagaReceiverSettings.SettingsError

    struct Draft: Equatable {
        var dpiX = ""
        var dpiY = ""
        var pollingHz = 1000

        init() {}

        init(_ snapshot: Snapshot) {
            dpiX = String(snapshot.dpiX)
            dpiY = String(snapshot.dpiY)
            pollingHz = snapshot.pollingHz
        }

        func refreshed(from previous: Draft, to current: Draft) -> Draft {
            var updated = self
            if dpiX == previous.dpiX { updated.dpiX = current.dpiX }
            if dpiY == previous.dpiY { updated.dpiY = current.dpiY }
            if pollingHz == previous.pollingHz { updated.pollingHz = current.pollingHz }
            return updated
        }

        func values() throws -> (x: Int, y: Int, rate: Int) {
            guard let x = Int(dpiX), let y = Int(dpiY),
                  NagaReceiverSettings.dpiRange.contains(x), NagaReceiverSettings.dpiRange.contains(y) else {
                throw SettingsError.invalidDPI
            }
            guard NagaReceiverSettings.pollingRates.contains(pollingHz) else { throw SettingsError.invalidPolling }
            return (x, y, pollingHz)
        }
    }

    @Published var draft = Draft()
    @Published private(set) var snapshot: Snapshot?
    @Published private(set) var busy = false
    @Published private(set) var failed = false
    @Published private(set) var message = "正在读取接收器…"
    private var baseline: Draft?
    private var pendingWrite: Task<Snapshot, Error>?
    private let settings = NagaReceiverSettings()

    var writing: Bool { pendingWrite != nil }

    var isDirty: Bool {
        guard let baseline else { return false }
        return draft != baseline
    }

    func validateDraft() throws {
        guard isDirty else { return }
        guard !busy else { throw SettingsError.applying }
        guard let snapshot else { throw SettingsError.refreshRequired }
        _ = try draft.values()
        try NagaReceiverSettings.validateAvailability(for: snapshot.receiverID)
    }

    func readIfNeeded() async {
        guard baseline == nil else { return }
        await read()
    }

    func read() async {
        guard !busy, !Task.isCancelled else { return }
        busy = true
        failed = false
        message = "正在读取接收器…"
        defer { busy = false }
        do {
            let current = try await settings.read()
            accept(current, keepingEdits: true)
            message = isDirty ? "已读取接收器并保留未应用的改动。" : "已从 2.4 GHz 接收器读取设置。"
        } catch {
            snapshot = nil
            failed = true
            message = error.localizedDescription
        }
    }

    func applyDraft() async throws {
        guard isDirty else { return }
        do {
            try validateDraft()
            guard let expected = snapshot else { throw SettingsError.refreshRequired }
            let values = try draft.values()
            busy = true
            failed = false
            message = "正在应用并读回设备设置…"
            let write = Task { [settings] in
                try await settings.apply(dpiX: values.x, dpiY: values.y, pollingHz: values.rate, expected: expected)
            }
            pendingWrite = write
            defer {
                pendingWrite = nil
                busy = false
            }
            let current = try await write.value
            accept(current, keepingEdits: false)
            message = "设备已回读确认。"
        } catch {
            switch error {
            case SettingsError.stale(let current), SettingsError.updateIncomplete(_, .some(let current)):
                if current.receiverID == snapshot?.receiverID {
                    accept(current, keepingEdits: true)
                } else {
                    snapshot = nil
                }
            case SettingsError.updateIncomplete(_, .none), SettingsError.receiverMissing,
                 SettingsError.ambiguousReceiver, SettingsError.refreshRequired:
                snapshot = nil
            default:
                break
            }
            failed = true
            message = error.localizedDescription
            throw error
        }
    }

    func waitForWrite() async {
        _ = try? await pendingWrite?.value
    }

    private func accept(_ current: Snapshot, keepingEdits: Bool) {
        let fresh = Draft(current)
        let updated = keepingEdits ? baseline.map { draft.refreshed(from: $0, to: fresh) } : nil
        baseline = fresh
        snapshot = current
        draft = updated ?? fresh
    }
}

@MainActor
struct NagaReceiverSettingsView: View {
    @ObservedObject var editor: NagaReceiverEditor

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("2.4 GHz 接收器 · DPI 与回报率").foregroundStyle(.secondary)
            Grid(alignment: .leading, horizontalSpacing: 14, verticalSpacing: 10) {
                GridRow {
                    Text("水平 DPI")
                    TextField("DPI", text: $editor.draft.dpiX).labelsHidden()
                        .accessibilityLabel("水平 DPI").frame(width: 100)
                }
                GridRow {
                    Text("垂直 DPI")
                    TextField("DPI", text: $editor.draft.dpiY).labelsHidden()
                        .accessibilityLabel("垂直 DPI").frame(width: 100)
                }
                GridRow {
                    Text("回报率")
                    Picker("回报率", selection: $editor.draft.pollingHz) {
                        ForEach(NagaReceiverSettings.pollingRates, id: \.self) { rate in
                            Text("\(rate) Hz").tag(rate)
                        }
                    }
                    .labelsHidden()
                    .fixedSize()
                }
            }
            .disabled(editor.snapshot == nil || editor.busy)
            if let percent = editor.snapshot?.batteryPercent {
                Text("接收器读到电量 \(percent)%").foregroundStyle(.secondary)
            }
            Text(editor.message)
                .font(.callout)
                .foregroundStyle(editor.failed ? Color.red : Color.secondary)
                .fixedSize(horizontal: false, vertical: true)
            HStack {
                Button("重新读取") { Task { await editor.read() } }.disabled(editor.busy)
                Spacer()
                Button("应用本页") { Task { try? await editor.applyDraft() } }
                    .keyboardShortcut(.defaultAction)
                    .disabled(editor.busy || editor.snapshot == nil || !editor.isDirty)
            }
        }
        .frame(maxWidth: 505, alignment: .leading)
        .task { await editor.readIfNeeded() }
    }
}
