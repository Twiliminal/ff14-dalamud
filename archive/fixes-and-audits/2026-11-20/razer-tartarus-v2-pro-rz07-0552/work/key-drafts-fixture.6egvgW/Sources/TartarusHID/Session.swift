import Foundation
import IOKit
import IOKit.hid

public struct HIDInput: CustomStringConvertible {
    public let device: HIDDeviceInfo
    public let usagePage: Int
    public let usage: Int
    public let value: Int
    public let logicalMin: Int
    public let logicalMax: Int
    public let reportID: Int
    public let cookie: UInt32
    public let timestamp: UInt64
    public let isRelative: Bool
    public let hasNullState: Bool

    init(device: HIDDeviceInfo, value event: IOHIDValue) {
        let element = IOHIDValueGetElement(event)
        self.device = device
        usagePage = Int(IOHIDElementGetUsagePage(element))
        usage = Int(IOHIDElementGetUsage(element))
        value = IOHIDValueGetIntegerValue(event)
        logicalMin = IOHIDElementGetLogicalMin(element)
        logicalMax = IOHIDElementGetLogicalMax(element)
        reportID = Int(IOHIDElementGetReportID(element))
        cookie = IOHIDElementGetCookie(element)
        timestamp = IOHIDValueGetTimeStamp(event)
        isRelative = IOHIDElementIsRelative(element)
        hasNullState = IOHIDElementHasNullState(element)
    }

    public var description: String {
        "VALUE ticks=\(timestamp) \(device) element=\(hex(usagePage, width: 4)):\(hex(usage, width: 4)) value=\(value) range=\(logicalMin)...\(logicalMax) report=\(reportID) cookie=\(cookie) relative=\(isRelative) null=\(hasNullState)"
    }
}

public struct HIDReport: CustomStringConvertible {
    public let device: HIDDeviceInfo
    public let reportID: UInt32
    public let bytes: Data
    public let timestamp: UInt64

    public var description: String {
        let contents = bytes.map { hex($0) }.joined(separator: " ")
        return "REPORT ticks=\(timestamp) \(device) report=\(reportID) length=\(bytes.count) bytes=\(contents)"
    }
}

public enum HIDEvent: CustomStringConvertible {
    case connected(HIDDeviceInfo)
    case disconnected(HIDDeviceInfo)
    case openFailed(HIDDeviceInfo, Int32)
    case value(HIDInput)
    case report(HIDReport)

    public var description: String {
        switch self {
        case .connected(let device): return "OPEN \(device)"
        case .disconnected(let device): return "CLOSED \(device)"
        case .openFailed(let device, let status):
            let detail = status == kIOReturnExclusiveAccess ? " (exclusive access held by another client)" : ""
            return "OPEN FAILED \(device) status=\(hidStatusHex(status))\(detail)"
        case .value(let input): return input.description
        case .report(let report): return report.description
        }
    }
}

public enum HIDSessionError: LocalizedError {
    case mainThreadRequired
    case unsupportedSources
    case ambiguousSources
    case openFailed(HIDDeviceInfo, Int32)

    public var errorDescription: String? {
        switch self {
        case .mainThreadRequired: return "Start the HID session on the main thread."
        case .unsupportedSources: return "Exclusive remapping supports only the Tartarus boot keyboard on USB interface 2."
        case .ambiguousSources: return "Exclusive remapping needs one Tartarus V2 Pro with all configured HID sources present."
        case .openFailed(let device, let status): return HIDEvent.openFailed(device, status).description
        }
    }
}

/// Use from the main thread. Input and connection callbacks run on the main run loop.
public final class HIDSession {
    public enum Mode {
        case monitor(rawReports: Bool, excluding: Set<HIDSource> = [])
        case seize(Set<HIDSource>)
    }

    private final class OpenDevice {
        let device: IOHIDDevice
        let info: HIDDeviceInfo
        let options: IOOptionBits
        weak var session: HIDSession?
        private let reportBuffer: UnsafeMutablePointer<UInt8>?

        init(device: IOHIDDevice, info: HIDDeviceInfo, options: IOOptionBits, rawReports: Bool, session: HIDSession) {
            self.device = device
            self.info = info
            self.options = options
            self.session = session
            if rawReports && (1...65_535).contains(info.maxInputReportSize) {
                reportBuffer = .allocate(capacity: info.maxInputReportSize)
            } else {
                reportBuffer = nil
            }
        }

        func registerCallbacks() {
            let context = Unmanaged.passUnretained(self).toOpaque()
            IOHIDDeviceRegisterInputValueCallback(device, { context, status, _, value in
                guard status == kIOReturnSuccess, let context,
                      (1...MemoryLayout<Int>.size).contains(IOHIDValueGetLength(value)) else { return }
                let entry = Unmanaged<OpenDevice>.fromOpaque(context).takeUnretainedValue()
                entry.session?.onEvent(.value(HIDInput(device: entry.info, value: value)))
            }, context)

            if let reportBuffer {
                IOHIDDeviceRegisterInputReportWithTimeStampCallback(device, reportBuffer, info.maxInputReportSize, {
                    context, status, _, type, reportID, bytes, length, time in
                    guard status == kIOReturnSuccess, type == kIOHIDReportTypeInput, let context else { return }
                    let entry = Unmanaged<OpenDevice>.fromOpaque(context).takeUnretainedValue()
                    guard length >= 0, length <= entry.info.maxInputReportSize else { return }
                    let report = HIDReport(device: entry.info, reportID: reportID,
                                           bytes: Data(bytes: bytes, count: length), timestamp: time)
                    entry.session?.onEvent(.report(report))
                }, context)
            }
        }

        func close() {
            session = nil
            IOHIDDeviceRegisterInputValueCallback(device, nil, nil)
            if let reportBuffer {
                IOHIDDeviceRegisterInputReportWithTimeStampCallback(device, reportBuffer, info.maxInputReportSize, nil, nil)
            }
            IOHIDDeviceClose(device, options)
        }

        deinit {
            reportBuffer?.deallocate()
        }
    }

    private let mode: Mode
    private let onEvent: (HIDEvent) -> Void
    private var manager: IOHIDManager?
    private var discovered: [IOHIDDevice: HIDDeviceInfo] = [:]
    private var opened: [IOHIDDevice: OpenDevice] = [:]

    public init(mode: Mode, onEvent: @escaping (HIDEvent) -> Void) {
        self.mode = mode
        self.onEvent = onEvent
    }

    public func start() throws {
        guard Thread.isMainThread else { throw HIDSessionError.mainThreadRequired }
        guard manager == nil else { return }
        if case .seize(let sources) = mode,
           sources.isEmpty || !sources.allSatisfy(\.isTargetKeyboard) {
            throw HIDSessionError.unsupportedSources
        }

        let manager = TartarusHID.makeManager()
        self.manager = manager
        let context = Unmanaged.passUnretained(self).toOpaque()
        IOHIDManagerRegisterDeviceMatchingCallback(manager, { context, status, _, device in
            guard status == kIOReturnSuccess, let context else { return }
            let session = Unmanaged<HIDSession>.fromOpaque(context).takeUnretainedValue()
            session.discover(device)
        }, context)
        IOHIDManagerRegisterDeviceRemovalCallback(manager, { context, _, _, device in
            guard let context else { return }
            let session = Unmanaged<HIDSession>.fromOpaque(context).takeUnretainedValue()
            session.remove(device)
        }, context)
        IOHIDManagerScheduleWithRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.defaultMode.rawValue)

        // Open each collection directly. An exclusive lock on one interface should never hide
        // other sources during capture, and the manager should never seize every matching source.
        let candidates = TartarusHID.matchingDevices(manager)
            .map { ($0, HIDDeviceInfo($0)) }
            .sorted { $0.1.description < $1.1.description }
        discovered = Dictionary(uniqueKeysWithValues: candidates)
        do {
            switch mode {
            case .monitor(let reports, let excluding):
                for (device, info) in candidates where self.manager != nil {
                    guard info.source.map(excluding.contains) != true else { continue }
                    monitor(device, info: info, rawReports: reports)
                }
            case .seize(let sources):
                try reconcileSeized(sources, starting: true)
            }
        } catch {
            stop()
            throw error
        }
    }

    public func stop() {
        if let manager {
            IOHIDManagerUnscheduleFromRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.defaultMode.rawValue)
            self.manager = nil
        }
        _ = closeAll()
        discovered.removeAll()
    }

    deinit {
        stop()
    }

    private func discover(_ device: IOHIDDevice) {
        guard manager != nil, discovered[device] == nil, HIDDeviceInfo.isTargetUSB(device) else { return }
        let info = HIDDeviceInfo(device)
        discovered[device] = info
        switch mode {
        case .monitor(let reports, let excluding):
            guard info.source.map(excluding.contains) != true else { return }
            monitor(device, info: info, rawReports: reports)
        case .seize(let sources): reconcileAfterHotplug(sources)
        }
    }

    private func remove(_ device: IOHIDDevice) {
        guard manager != nil, discovered.removeValue(forKey: device) != nil else { return }
        switch mode {
        case .monitor:
            if let entry = opened.removeValue(forKey: device) {
                entry.close()
                onEvent(.disconnected(entry.info))
            }
        case .seize(let sources):
            reconcileAfterHotplug(sources)
        }
    }

    private func monitor(_ device: IOHIDDevice, info: HIDDeviceInfo, rawReports: Bool) {
        do {
            let entry = try open(device, info: info, options: IOOptionBits(kIOHIDOptionsTypeNone), rawReports: rawReports)
            opened[device] = entry
            entry.registerCallbacks()
            onEvent(.connected(info))
        } catch HIDSessionError.openFailed(let device, let status) {
            onEvent(.openFailed(device, status))
        } catch {
            onEvent(.openFailed(info, kIOReturnError))
        }
    }

    private func open(_ device: IOHIDDevice, info: HIDDeviceInfo, options: IOOptionBits, rawReports: Bool) throws -> OpenDevice {
        let status = IOHIDDeviceOpen(device, options)
        guard status == kIOReturnSuccess else { throw HIDSessionError.openFailed(info, status) }
        return OpenDevice(device: device, info: info, options: options, rawReports: rawReports, session: self)
    }

    private func reconcileAfterHotplug(_ sources: Set<HIDSource>) {
        do {
            try reconcileSeized(sources, starting: false)
        } catch HIDSessionError.openFailed(let device, let status) {
            onEvent(.openFailed(device, status))
        } catch {
            if let info = discovered.values.first {
                onEvent(.openFailed(info, kIOReturnUnsupported))
            }
        }
    }

    private func reconcileSeized(_ sources: Set<HIDSource>, starting: Bool) throws {
        let matches = discovered.filter { device, info in
            (info.source.map(sources.contains) ?? false) && TartarusHID.isKeyboardOnly(device)
        }
        let locations = Set(discovered.values.map(\.locationID))
        let matchedSources = Set(matches.values.compactMap(\.source))
        let oneDevice = locations.count == 1 && !locations.contains(0)
        let complete = oneDevice && matches.count == sources.count && matchedSources == sources
        if complete && Set(opened.keys) == Set(matches.keys) { return }

        let closed = closeAll()
        for info in closed where manager != nil {
            onEvent(.disconnected(info))
        }
        guard manager != nil, !discovered.isEmpty else { return }
        guard complete else {
            // Callback order during attach is unspecified. Wait for other expected sources on hotplug.
            if starting || locations.count > 1 || matches.count > sources.count {
                throw HIDSessionError.ambiguousSources
            }
            return
        }

        let ordered = matches.sorted { $0.value.description < $1.value.description }
        do {
            for (device, info) in ordered {
                opened[device] = try open(device, info: info, options: IOOptionBits(kIOHIDOptionsTypeSeizeDevice), rawReports: false)
            }
        } catch {
            _ = closeAll()
            throw error
        }
        for (_, info) in ordered where manager != nil {
            onEvent(.connected(info))
        }
        for entry in opened.values {
            entry.registerCallbacks()
        }
    }

    private func closeAll() -> [HIDDeviceInfo] {
        let entries = Array(opened.values)
        opened.removeAll()
        return entries.map { entry in
            entry.close()
            return entry.info
        }
    }
}
