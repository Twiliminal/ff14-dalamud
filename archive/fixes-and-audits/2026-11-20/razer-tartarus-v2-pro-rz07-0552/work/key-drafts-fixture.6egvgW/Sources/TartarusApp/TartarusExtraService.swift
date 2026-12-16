import AppKit
import CoreGraphics
import Foundation
import IOKit.hid
import SwiftUI
import TartarusCore
import TartarusRuntime

@MainActor
final class TartarusExtraService: ObservableObject {
    private enum DraftError: LocalizedError {
        case observing, unsupportedButton(TartarusExtraButton), inputMonitoring, accessibility, couldNotSave

        var errorDescription: String? {
            switch self {
            case .observing: "请先结束额外按键观察。"
            case .unsupportedButton(let button): "请先识别「\(button.title)」的实体输入。"
            case .inputMonitoring: "请在系统设置允许 RAZER驱动「输入监控」。"
            case .accessibility: "请在系统设置允许 RAZER驱动「辅助功能」。"
            case .couldNotSave: "无法保存额外按键配置。"
            }
        }
    }

    struct Settings: Codable, Equatable {
        var bindings: [TartarusExtraButton: Key] = [:]
        var verifiedCycles: [TartarusExtraReports.Cycle: TartarusExtraButton] = [:]
        var verifiedClick = false

        func canMap(_ button: TartarusExtraButton) -> Bool {
            switch button {
            case .sideA: true
            case .sideB, .sideC: cycleCount(for: button) >= 2
            case .stickClick: verifiedClick
            }
        }

        func cycleCount(for button: TartarusExtraButton) -> Int {
            verifiedCycles.values.filter { $0 == button }.count
        }

        mutating func learn(_ cycle: TartarusExtraReports.Cycle, for button: TartarusExtraButton) -> Bool {
            guard button.needsCalibration,
                  cycle.capturedButton.map({ $0 == button }) != false,
                  verifiedCycles[cycle].map({ $0 == button }) != false else { return false }
            verifiedCycles[cycle] = button
            return true
        }
    }

    struct SeenReport: Identifiable {
        let id = UUID()
        let title: String
        let value: String
    }

    private let hid = TartarusExtraHID()
    private let joystick = TartarusExtraOJDWatch()
    private let usb = TartarusUSBMonitor()
    private let keyboard = KeyboardOutput()
    private var mapper: Mapper?
    private var watching = false
    private var clickNeutral = false
    private var delayedRefresh: Task<Void, Never>?
    private var tapTasks: [TartarusExtraButton: Task<Void, Never>] = [:]
    private var pressAObserved = false
    private var pressClickObserved = false
    private var calibrationDeadline: Task<Void, Never>?
    private let defaults = UserDefaults.standard
    private var running = false
    private static let defaultsKey = "TartarusExtraSettings.v1"

    @Published private(set) var settings = Settings()
    @Published var bindingDraft: [TartarusExtraButton: Key] = [:]
    @Published private(set) var extraState = TartarusExtraHID.State.stopped
    @Published private(set) var seen: [SeenReport] = []
    @Published private(set) var calibration: TartarusExtraButton?
    @Published private(set) var status = ""
    @Published private(set) var outputAllowed = false

    init() {
        if let data = defaults.data(forKey: Self.defaultsKey),
           let stored = try? JSONDecoder().decode(Settings.self, from: data) {
            settings = stored
            bindingDraft = stored.bindings
        }
    }

    func start() {
        guard !running else { return }
        running = true
        hid.onState = { [weak self] state in
            guard let self else { return }
            extraState = state
            if state != .listening {
                emit(mapper?.button(TartarusExtraButton.sideA.rawValue, pressed: false))
                pressAObserved = false
                clearTaps()
                if let calibration, calibration != .stickClick { stopDiagnosis() }
            }
        }
        hid.onReport = { [weak self] report in self?.receive(report) }
        usb.onChange = { [weak self] _, newState in
            guard let self else { return }
            if case .attached = newState {
                applyObservation()
                // USB Registry can see the device before the HID collection and OJD route appear.
                delayedRefresh?.cancel()
                delayedRefresh = Task { @MainActor [weak self] in
                    try? await Task.sleep(for: .seconds(1.2))
                    guard !Task.isCancelled else { return }
                    self?.refresh()
                }
            } else {
                delayedRefresh?.cancel()
                releaseAll()
                stopDiagnosis()
                stopJoystick()
            }
        }
        usb.start()
        rebuildMapper()
        refresh()
    }

    func stop() {
        running = false
        usb.stop()
        delayedRefresh?.cancel()
        releaseAll()
        stopDiagnosis()
        stopJoystick()
        hid.stop()
    }

    func refresh() {
        usb.refresh()
        if hidNeeded {
            hid.refresh()
        }
        outputAllowed = CGPreflightPostEventAccess()
        applyObservation()
    }

    func openInputSettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent") {
            NSWorkspace.shared.open(url)
        }
    }

    func openAccessibilitySettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") {
            NSWorkspace.shared.open(url)
        }
    }

    var isDirty: Bool { bindingDraft != settings.bindings }

    var draftNeedsInputMonitoring: Bool {
        changedAssignments.contains { $0 != .stickClick }
            && IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) != kIOHIDAccessTypeGranted
    }

    private var changedAssignments: [TartarusExtraButton] {
        TartarusExtraButton.allCases.filter { button in
            guard let key = bindingDraft[button] else { return false }
            return settings.bindings[button] != key
        }
    }

    func validateDraft() throws {
        guard isDirty else { return }
        guard calibration == nil else { throw DraftError.observing }
        let changed = changedAssignments
        if !changed.isEmpty {
            if let unsupported = changed.first(where: { !settings.canMap($0) }) {
                throw DraftError.unsupportedButton(unsupported)
            }
            guard CGPreflightPostEventAccess() else { throw DraftError.accessibility }
            guard !draftNeedsInputMonitoring else { throw DraftError.inputMonitoring }
        }
    }

    func applyDraft() throws {
        guard isDirty else { return }
        do {
            try validateDraft()
            var next = settings
            next.bindings = bindingDraft
            guard persist(next) else { throw DraftError.couldNotSave }
            rebuildMapper()
            refresh()
            status = "已应用额外按键。"
        } catch {
            status = error.localizedDescription
            throw error
        }
    }

    func diagnose(_ button: TartarusExtraButton) {
        stopDiagnosis()
        releaseAll()
        calibration = button
        seen.removeAll()
        pressAObserved = false
        pressClickObserved = false
        if button == .stickClick {
            stopJoystick()
            guard startJoystick() else {
                status = "无法读取 OpenJoystickDriver 的物理摇杆状态。"
                stopDiagnosis()
                return
            }
        } else {
            applyObservation()
            guard extraState == .listening else {
                status = extraState.message
                stopDiagnosis()
                return
            }
        }

        status = button.needsCalibration
            ? "请只按选中的侧键。观察过程中会继续记录经过的档位。"
            : "请按下并松开此键。观察期间暂停本页的键盘输出。"
        calibrationDeadline = Task { @MainActor [weak self] in
            try? await Task.sleep(for: .seconds(24))
            guard !Task.isCancelled, let self else { return }
            if let selected = calibration, selected.needsCalibration {
                status = cycleStatus(selected)
            } else {
                status = "观察结束。未收到完整的按下和松开。"
            }
            stopDiagnosis()
        }
    }

    func stopDiagnosis() {
        guard calibration != nil else { return }
        calibrationDeadline?.cancel()
        calibrationDeadline = nil
        let watchedStick = calibration == .stickClick
        calibration = nil
        if watchedStick { stopJoystick() }
        applyObservation()
    }

    private var hidNeeded: Bool {
        calibration.map { $0 != .stickClick } == true || settings.bindings.keys.contains { $0 != .stickClick }
    }

    private var stickNeeded: Bool {
        calibration == .stickClick || (settings.canMap(.stickClick) && settings.bindings[.stickClick] != nil)
    }

    private func applyObservation() {
        guard running else { return }
        if hidNeeded {
            if extraState == .stopped { hid.start() }
        } else if extraState != .stopped {
            hid.stop()
        }
        if stickNeeded, !watching { _ = startJoystick() }
        if !stickNeeded, watching { stopJoystick() }
    }

    private func startJoystick() -> Bool {
        clickNeutral = false
        watching = joystick.start(duration: calibration == .stickClick ? 23 : nil) { [weak self] event in
            guard let self else { return }
            switch event {
            case .reading(.pressed(let pressed)): receiveClick(pressed)
            case .reading(.detached), .ended:
                stopJoystick()
                if calibration == .stickClick {
                    status = "观察结束。OpenJoystickDriver 尚未报告完整的摇杆按压。"
                    stopDiagnosis()
                }
            }
        }
        return watching
    }

    private func stopJoystick() {
        joystick.stop()
        watching = false
        clickNeutral = false
        emit(mapper?.button(TartarusExtraButton.stickClick.rawValue, pressed: false))
    }

    private func receive(_ signal: TartarusExtraReports.Signal) {
        switch signal {
        case .sideA(let pressed):
            if calibration == .sideA {
                addSeen(.sideA, pressed ? "04 01 按下" : "04 00 松开")
                if pressed { pressAObserved = true }
                if !pressed, pressAObserved {
                    status = "已在本机观察到侧键 A 的按下和松开。"
                    stopDiagnosis()
                }
            } else if calibration == nil {
                emit(mapper?.button(TartarusExtraButton.sideA.rawValue, pressed: pressed))
            }

        case .cycle(let cycle):
            if let button = calibration, button.needsCalibration {
                addSeen(button, cycle.hexadecimal)
                var next = settings
                guard next.learn(cycle, for: button) else {
                    status = "此报文已对应另一个侧键，未加入。"
                    return
                }
                persist(next)
                status = cycleStatus(button)
                if next.cycleCount(for: button) >= button.presetCount {
                    stopDiagnosis()
                }
            } else if calibration == nil,
                      let button = settings.verifiedCycles[cycle], settings.canMap(button),
                      settings.bindings[button] != nil, tapTasks[button] == nil {
                tap(button)
            }
        }
    }

    private func receiveClick(_ pressed: Bool) {
        if !clickNeutral {
            clickNeutral = !pressed
            return
        }
        if calibration == .stickClick {
            if pressed {
                pressClickObserved = true
                addSeen(.stickClick, "OJD · 按下")
            } else if pressClickObserved {
                addSeen(.stickClick, "OJD · 松开")
                var next = settings
                next.verifiedClick = true
                persist(next)
                status = "已在本机通过 OJD 观察到摇杆按压和松开。"
                stopDiagnosis()
            }
        } else if calibration == nil {
            emit(mapper?.button(TartarusExtraButton.stickClick.rawValue, pressed: pressed))
        }
    }

    private func tap(_ button: TartarusExtraButton) {
        emit(mapper?.button(button.rawValue, pressed: true))
        tapTasks[button] = Task { @MainActor [weak self] in
            try? await Task.sleep(for: .milliseconds(35))
            guard !Task.isCancelled, let self else { return }
            emit(mapper?.button(button.rawValue, pressed: false))
            tapTasks[button] = nil
        }
    }

    private func clearTaps() {
        for (button, task) in tapTasks {
            task.cancel()
            emit(mapper?.button(button.rawValue, pressed: false))
        }
        tapTasks.removeAll()
    }

    private func releaseAll() {
        clearTaps()
        emit(mapper?.releaseAll())
    }

    private func emit(_ events: [KeyEvent]?) {
        guard let events, !events.isEmpty else { return }
        if CGPreflightPostEventAccess() {
            for event in events { keyboard.send(event) }
        } else {
            outputAllowed = false
        }
    }

    @discardableResult
    private func persist(_ next: Settings) -> Bool {
        guard let data = try? JSONEncoder().encode(next) else { return false }
        defaults.set(data, forKey: Self.defaultsKey)
        settings = next
        return true
    }

    private func rebuildMapper() {
        releaseAll()
        let bindings = settings.bindings.reduce(into: [String: TartarusCore.Binding]()) { output, entry in
            guard settings.canMap(entry.key) else { return }
            output[entry.key.rawValue] = .key(entry.value)
        }
        mapper = try? Mapper(profile: Profile(name: "Tartarus extra buttons", layers: ["base": bindings]))
    }

    private func addSeen(_ button: TartarusExtraButton, _ value: String) {
        seen.insert(SeenReport(title: button.title, value: value), at: 0)
        if seen.count > 6 { seen.removeLast() }
    }

    private func cycleStatus(_ button: TartarusExtraButton) -> String {
        let count = settings.cycleCount(for: button)
        if count == 0 { return "尚未收到能对应此侧键的成对档位报文。" }
        if count == 1 { return "已观察 1 个档位。需要至少两个不同的档位报文才能保存按键映射。" }
        return "已观察 \(count) 个档位，可设置按键输出。未观察到的档位沿用原有行为。"
    }
}
