import Foundation
import IOKit
import IOKit.hid
import TartarusHID

@MainActor
final class TartarusExtraHID {
    enum State: Equatable {
        case stopped, waiting, multiple, permissionRequired, listening
        case unavailable(String)

        var message: String {
            switch self {
            case .stopped: "侧键观察已关闭。"
            case .waiting: "等待 Tartarus V2 Pro。"
            case .multiple: "检测到多台 Tartarus V2 Pro，只能监听一台。"
            case .permissionRequired: "读取侧键需要为 RAZER驱动开启「输入监控」。"
            case .listening: "正在监听侧键的独立 USB 接口。"
            case .unavailable(let issue): issue
            }
        }
    }

    private final class Registration {
        let device: IOHIDDevice
        let openedAt = mach_absolute_time()
        let buffer: UnsafeMutablePointer<UInt8> = .allocate(capacity: TartarusExtraReports.size)
        weak var owner: TartarusExtraHID?

        init(device: IOHIDDevice, owner: TartarusExtraHID) {
            self.device = device
            self.owner = owner
        }

        deinit {
            IOHIDDeviceUnscheduleFromRunLoop(device, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
            IOHIDDeviceRegisterInputReportWithTimeStampCallback(device, buffer, TartarusExtraReports.size, nil, nil)
            IOHIDDeviceClose(device, IOOptionBits(kIOHIDOptionsTypeNone))
            buffer.deallocate()
        }
    }

    private let usbMonitor = TartarusUSBMonitor()
    private var currentAttachment: TartarusUSBMonitor.Attachment?
    private var registration: Registration?
    private var decoder = TartarusExtraReports()

    var onState: ((State) -> Void)?
    var onReport: ((TartarusExtraReports.Signal) -> Void)?

    func start() {
        usbMonitor.onChange = { [weak self] _, next in self?.connect(to: next) }
        usbMonitor.start()
        connect(to: usbMonitor.presence)
    }

    func refresh() {
        usbMonitor.refresh()
        connect(to: usbMonitor.presence)
    }

    func stop() {
        usbMonitor.stop()
        usbMonitor.onChange = nil
        registration = nil
        currentAttachment = nil
        decoder = TartarusExtraReports()
        onState?(.stopped)
    }

    private func connect(to presence: TartarusUSBMonitor.Presence) {
        if case .attached(let attached) = presence, currentAttachment == attached, registration != nil { return }

        registration = nil
        currentAttachment = nil
        decoder = TartarusExtraReports()

        switch presence {
        case .unknown: onState?(.unavailable("无法确定 Tartarus 的 USB 接入状态。"))
        case .absent: onState?(.waiting)
        case .multiple: onState?(.multiple)
        case .attached(let attached):
            guard IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) == kIOHIDAccessTypeGranted else {
                onState?(.permissionRequired)
                return
            }
            open(for: attached)
        }
    }

    private func open(for attachment: TartarusUSBMonitor.Attachment) {
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        IOHIDManagerSetDeviceMatching(manager, [
            kIOHIDVendorIDKey: TartarusHID.vendorID, kIOHIDProductIDKey: TartarusHID.productID,
            kIOHIDTransportKey: "USB", kIOHIDPrimaryUsagePageKey: 1, kIOHIDPrimaryUsageKey: 6,
        ] as CFDictionary)
        let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
        let candidates = devices.filter { Self.isSideInterface($0, attachedTo: attachment) }
        guard candidates.count == 1, let device = candidates.first else {
            onState?(.unavailable("未找到唯一的 Tartarus 侧键接口。可在连接后重新检查。"))
            return
        }
        let status = IOHIDDeviceOpen(device, IOOptionBits(kIOHIDOptionsTypeNone))
        guard status == kIOReturnSuccess else {
            onState?(.unavailable("侧键接口暂时无法共享读取（\(hidStatusHex(status))）。"))
            return
        }

        let entry = Registration(device: device, owner: self)
        registration = entry
        currentAttachment = attachment
        IOHIDDeviceRegisterInputReportWithTimeStampCallback(device, entry.buffer, TartarusExtraReports.size, {
            context, status, _, type, reportID, bytes, count, time in
            guard status == kIOReturnSuccess, type == kIOHIDReportTypeInput, let context,
                  count == TartarusExtraReports.size else { return }
            let entry = Unmanaged<Registration>.fromOpaque(context).takeUnretainedValue()
            MainActor.assumeIsolated {
                let buffer = UnsafeBufferPointer(start: bytes, count: count)
                entry.owner?.receive(entry, reportID: reportID, bytes: buffer, time: time)
            }
        }, Unmanaged.passUnretained(entry).toOpaque())
        IOHIDDeviceScheduleWithRunLoop(device, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        onState?(.listening)
    }

    private func receive(_ entry: Registration, reportID: UInt32, bytes: UnsafeBufferPointer<UInt8>, time: UInt64) {
        guard registration === entry, time >= entry.openedAt else { return }
        // Convert elapsed ticks so successive reports can be paired reliably on Intel and Apple Silicon.
        var timebase = mach_timebase_info_data_t()
        mach_timebase_info(&timebase)
        let elapsed = Double(time - entry.openedAt) * Double(timebase.numer) / Double(timebase.denom) / 1_000_000_000
        if let signal = decoder.read(reportID: reportID, bytes: bytes, time: elapsed) {
            onReport?(signal)
        }
    }

    private static func isSideInterface(_ device: IOHIDDevice, attachedTo attachment: TartarusUSBMonitor.Attachment) -> Bool {
        guard IOHIDDeviceGetProperty(device, kIOHIDMaxInputReportSizeKey as CFString) as? Int == TartarusExtraReports.size
        else { return false }
        let service = IOHIDDeviceGetService(device)
        guard service != IO_OBJECT_NULL, IOObjectRetain(service) == kIOReturnSuccess else { return false }
        var current = service
        defer { IOObjectRelease(current) }

        var confirmedInterface = false
        while current != IO_OBJECT_NULL {
            if IOObjectConformsTo(current, "IOUSBHostInterface") != 0 {
                let number = IORegistryEntryCreateCFProperty(current, "bInterfaceNumber" as CFString, kCFAllocatorDefault, 0)?
                    .takeRetainedValue() as? Int
                guard number == 1 else { return false }
                confirmedInterface = true
            }
            if IOObjectConformsTo(current, "IOUSBHostDevice") != 0 {
                var id: UInt64 = 0
                return confirmedInterface
                    && IORegistryEntryGetRegistryEntryID(current, &id) == KERN_SUCCESS
                    && id == attachment.registryID
            }
            var parent: io_registry_entry_t = 0
            guard IORegistryEntryGetParentEntry(current, kIOServicePlane, &parent) == KERN_SUCCESS,
                  parent != IO_OBJECT_NULL else { return false }
            IOObjectRelease(current)
            current = parent
        }
        return false
    }
}
