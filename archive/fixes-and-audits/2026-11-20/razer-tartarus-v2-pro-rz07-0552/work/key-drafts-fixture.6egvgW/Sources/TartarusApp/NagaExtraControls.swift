import CoreGraphics
import Foundation
import IOKit.hid
import SwiftUI
import TartarusCore

enum NagaTiltDirection: String, Codable, Equatable, Sendable {
    case left, right

    init?(panValue: Int) {
        guard panValue != 0 else { return nil }
        self = panValue < 0 ? .left : .right
    }

    var title: String { self == .left ? "滚轮左倾" : "滚轮右倾" }
}

struct NagaTiltShortcut: Codable, Equatable, Sendable {
    var key: Key?
    var control = false
    var option = false
    var shift = false
    var command = false

    var flags: CGEventFlags {
        let modifiers: [(Bool, CGEventFlags)] = [
            (control, .maskControl), (option, .maskAlternate), (shift, .maskShift), (command, .maskCommand)
        ]
        return modifiers.reduce(into: []) { result, modifier in
            if modifier.0 { result.insert(modifier.1) }
        }
    }
}

struct NagaTiltConfiguration: Codable, Equatable, Sendable {
    var enabled = false
    var left: NagaTiltShortcut = .init()
    var right: NagaTiltShortcut = .init()
    var hasShortcuts: Bool { left.key != nil || right.key != nil }

    func shortcut(for direction: NagaTiltDirection) -> NagaTiltShortcut {
        direction == .left ? left : right
    }
}

struct NagaTiltPulseFilter {
    // AC Pan is relative. The normal HID descriptor does not expose a release edge.
    // Suppress the repeat train while allowing an immediate change of direction.
    static let quietInterval: TimeInterval = 0.35
    private var mostRecent: [UInt64: (direction: NagaTiltDirection, timestamp: TimeInterval)] = [:]

    mutating func accept(direction: NagaTiltDirection, timestamp: TimeInterval, deviceID: UInt64) -> Bool {
        let previous = mostRecent[deviceID]
        guard previous.map({ timestamp >= $0.timestamp }) ?? true else { return false }
        mostRecent[deviceID] = (direction, timestamp)
        guard let previous, previous.direction == direction else { return true }
        return timestamp - previous.timestamp >= Self.quietInterval
    }

    mutating func remove(deviceID: UInt64) {
        mostRecent[deviceID] = nil
    }

    mutating func reset() {
        mostRecent.removeAll()
    }
}

@MainActor
final class NagaExtraController: ObservableObject {
    private enum DraftError: LocalizedError {
        case missingShortcut, unsupportedKey, missingInputPermission, missingOutputPermission

        var errorDescription: String? {
            switch self {
            case .missingShortcut: "请为滚轮左倾或右倾设置至少一个快捷键。"
            case .unsupportedKey: "滚轮快捷键需要一个非修饰键。"
            case .missingInputPermission: Status.missingInputPermission.title
            case .missingOutputPermission: Status.missingOutputPermission.title
            }
        }
    }

    enum Status: Equatable {
        case disabled, missingInputPermission, missingOutputPermission, waiting, listening
        case unavailable(IOReturn)

        var title: String {
            switch self {
            case .disabled: "滚轮快捷键已关闭。"
            case .missingInputPermission: "需要在系统设置允许 RAZER驱动「输入监控」。"
            case .missingOutputPermission: "需要在系统设置允许 RAZER驱动「辅助功能」。"
            case .waiting: "等待 Naga V2 HyperSpeed 连接。"
            case .listening: "正在监听 Naga 的横向滚轮。原有滚动仍会发送。"
            case .unavailable(let result):
                "无法共享读取 Naga（\(String(format: "0x%08X", UInt32(bitPattern: result)))）。"
            }
        }
    }

    @Published private(set) var configuration: NagaTiltConfiguration
    @Published var draft: NagaTiltConfiguration
    @Published private(set) var status: Status = .disabled
    @Published private(set) var lastShortcut: NagaTiltDirection?
    @Published private(set) var draftError: String?

    private static let preferenceKey = "NagaTiltShortcuts"
    private let defaults: UserDefaults
    private let eventSource = CGEventSource(stateID: .privateState)
    private var registration: Registration?
    private var pulses = NagaTiltPulseFilter()

    private final class Registration {
        let manager: IOHIDManager
        let since = mach_absolute_time()

        init(manager: IOHIDManager) { self.manager = manager }

        deinit {
            IOHIDManagerUnscheduleFromRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
            IOHIDManagerRegisterDeviceMatchingCallback(manager, nil, nil)
            IOHIDManagerRegisterDeviceRemovalCallback(manager, nil, nil)
            IOHIDManagerRegisterInputValueCallback(manager, nil, nil)
            IOHIDManagerClose(manager, IOOptionBits(kIOHIDOptionsTypeNone))
        }
    }

    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        let configuration = defaults.data(forKey: Self.preferenceKey)
            .flatMap { try? JSONDecoder().decode(NagaTiltConfiguration.self, from: $0) } ?? .init()
        self.configuration = configuration
        self.draft = configuration
    }

    var isDirty: Bool { draft != configuration }

    var editorStatus: Status {
        guard isDirty, draft.enabled else { return status }
        if IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) != kIOHIDAccessTypeGranted { return .missingInputPermission }
        if !CGPreflightPostEventAccess() { return .missingOutputPermission }
        return status
    }

    func validateDraft() throws {
        guard isDirty, draft.enabled else { return }
        guard draft.hasShortcuts else { throw DraftError.missingShortcut }
        guard draft.left.key?.modifier == nil, draft.right.key?.modifier == nil else {
            throw DraftError.unsupportedKey
        }
        try validatePermissions()
    }

    private func validatePermissions() throws {
        guard IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) == kIOHIDAccessTypeGranted else {
            throw DraftError.missingInputPermission
        }
        guard CGPreflightPostEventAccess() else { throw DraftError.missingOutputPermission }
    }

    func applyDraft() throws {
        guard isDirty else { return }
        do {
            try validateDraft()
            defaults.set(try JSONEncoder().encode(draft), forKey: Self.preferenceKey)
            configuration = draft
            draftError = nil
            refresh()
        } catch {
            draftError = error.localizedDescription
            throw error
        }
    }

    func refresh() {
        stop()
        start()
    }

    func start() {
        guard registration == nil else { return }
        guard configuration.enabled, configuration.hasShortcuts else {
            status = .disabled
            return
        }
        guard IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) == kIOHIDAccessTypeGranted else {
            status = .missingInputPermission
            return
        }
        guard CGPreflightPostEventAccess() else {
            status = .missingOutputPermission
            return
        }

        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        let transports: [(NagaInput.Transport, String)] = [
            (.bluetooth, "Bluetooth Low Energy"), (.receiver, "USB")
        ]
        let matching = transports.map { transport, type in
            [
                kIOHIDVendorIDKey: transport.deviceID.vendor, kIOHIDProductIDKey: transport.deviceID.product,
                kIOHIDTransportKey: type, kIOHIDPrimaryUsagePageKey: 1, kIOHIDPrimaryUsageKey: 2
            ] as [String: Any]
        }
        IOHIDManagerSetDeviceMatchingMultiple(manager, matching as CFArray)
        let result = IOHIDManagerOpen(manager, IOOptionBits(kIOHIDOptionsTypeNone))
        guard result == kIOReturnSuccess else {
            status = .unavailable(result)
            return
        }

        registration = Registration(manager: manager)
        let context = Unmanaged.passUnretained(self).toOpaque()
        IOHIDManagerRegisterDeviceMatchingCallback(manager, { context, result, _, _ in
            guard let context, result == kIOReturnSuccess else { return }
            let controller = Unmanaged<NagaExtraController>.fromOpaque(context).takeUnretainedValue()
            MainActor.assumeIsolated { controller.updateConnection() }
        }, context)
        IOHIDManagerRegisterDeviceRemovalCallback(manager, { context, _, _, device in
            guard let context else { return }
            let controller = Unmanaged<NagaExtraController>.fromOpaque(context).takeUnretainedValue()
            MainActor.assumeIsolated {
                if let id = deviceID(device) {
                    controller.pulses.remove(deviceID: id)
                } else {
                    controller.pulses.reset()
                }
                controller.lastShortcut = nil
                controller.updateConnection()
            }
        }, context)
        IOHIDManagerRegisterInputValueCallback(manager, { context, result, _, value in
            guard let context, result == kIOReturnSuccess,
                  (1...MemoryLayout<Int>.size).contains(IOHIDValueGetLength(value)) else { return }
            let element = IOHIDValueGetElement(value)
            guard IOHIDElementGetUsagePage(element) == 0x0c,
                  IOHIDElementGetUsage(element) == 0x238,
                  IOHIDElementIsRelative(element),
                  let direction = NagaTiltDirection(panValue: IOHIDValueGetIntegerValue(value)) else { return }
            let device = IOHIDElementGetDevice(element)
            guard let id = deviceID(device) else { return }
            let timestamp = IOHIDValueGetTimeStamp(value)
            let controller = Unmanaged<NagaExtraController>.fromOpaque(context).takeUnretainedValue()
            MainActor.assumeIsolated { controller.handle(direction, deviceID: id, timestamp: timestamp) }
        }, context)
        IOHIDManagerScheduleWithRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        updateConnection()
    }

    func stop() {
        registration = nil
        pulses.reset()
        lastShortcut = nil
        status = .disabled
    }

    private func updateConnection() {
        guard let manager = registration?.manager else { return }
        let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
        status = devices.isEmpty ? .waiting : .listening
    }

    private func handle(_ direction: NagaTiltDirection, deviceID: UInt64, timestamp: UInt64) {
        guard let registration, timestamp >= registration.since,
              let due = seconds(for: timestamp),
              pulses.accept(direction: direction, timestamp: due, deviceID: deviceID) else { return }
        let shortcut = configuration.shortcut(for: direction)
        guard let key = shortcut.key, key.modifier == nil else { return }
        guard CGPreflightPostEventAccess() else {
            status = .missingOutputPermission
            return
        }
        let keyCode = key.virtualKeyCode
        guard !CGEventSource.keyState(.combinedSessionState, key: keyCode),
              let down = CGEvent(keyboardEventSource: eventSource, virtualKey: keyCode, keyDown: true),
              let up = CGEvent(keyboardEventSource: eventSource, virtualKey: keyCode, keyDown: false) else { return }
        let flags = CGEventSource.flagsState(.combinedSessionState).union(shortcut.flags)
        down.flags = flags
        up.flags = flags
        down.post(tap: .cghidEventTap)
        up.post(tap: .cghidEventTap)
        lastShortcut = direction
    }

    private static let timebase: mach_timebase_info_data_t = {
        var value = mach_timebase_info_data_t()
        _ = mach_timebase_info(&value)
        return value
    }()

    private func seconds(for timestamp: UInt64) -> TimeInterval? {
        let base = Self.timebase
        guard base.denom != 0 else { return nil }
        return Double(timestamp) * Double(base.numer) / Double(base.denom) / 1_000_000_000
    }
}

private func deviceID(_ device: IOHIDDevice) -> UInt64? {
    let service = IOHIDDeviceGetService(device)
    var identifier: UInt64 = 0
    guard service != IO_OBJECT_NULL,
          IORegistryEntryGetRegistryEntryID(service, &identifier) == KERN_SUCCESS else { return nil }
    return identifier
}
