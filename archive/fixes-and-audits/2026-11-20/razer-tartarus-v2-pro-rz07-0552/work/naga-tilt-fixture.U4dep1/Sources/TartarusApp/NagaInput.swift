import Foundation
import IOKit
import IOKit.hid

enum NagaInput {
    struct DeviceID: Equatable, Hashable, Sendable {
        let vendor: Int
        let product: Int
    }

    enum Transport: String, Equatable, Sendable {
        case bluetooth
        case receiver

        var deviceID: DeviceID {
            switch self {
            case .bluetooth: DeviceID(vendor: 0x068e, product: 0x00b5)
            case .receiver: DeviceID(vendor: 0x1532, product: 0x00b4)
            }
        }
    }

    struct Usage: Equatable, Hashable, Sendable {
        let page: Int
        let code: Int
    }

    enum Trigger: Equatable, Sendable {
        case key(usage: Usage, name: String)
        case click(usage: Usage)
        case horizontalScroll(direction: Int)
        case receiverDriverReport

        var usage: Usage? {
            switch self {
            case .key(let usage, _), .click(let usage): usage
            case .horizontalScroll: Usage(page: 0x0c, code: 0x238)
            case .receiverDriverReport: nil
            }
        }
    }

    struct Pin: Identifiable, Equatable, Sendable {
        let id: Int
        let title: String
        let trigger: Trigger

        /// A reference event for this control. An onboard profile may emit a different event.
        var source: [String: String]? {
            switch trigger {
            case .key(_, let name): ["key_code": name]
            case .click(let usage): ["pointing_button": "button\(usage.code)"]
            case .horizontalScroll, .receiverDriverReport: nil
            }
        }
    }

    struct Endpoint: Identifiable, Equatable, Sendable {
        let id: UInt64
        let transport: Transport
        let primaryUsage: Usage?
        let declaredInputs: Set<Usage>
    }

    struct Snapshot: Equatable, Sendable {
        let endpoints: [Endpoint]

        /// A descriptor declaration, rather than evidence that the physical control emitted it.
        func supports(_ pin: Pin) -> Bool {
            guard let usage = pin.trigger.usage else { return false }
            return endpoints.contains { $0.declaredInputs.contains(usage) }
        }
    }

    struct CapturedInput: Equatable, Sendable {
        let transport: Transport
        let usage: Usage
        let source: [String: String]?
        let title: String
    }

    @MainActor
    final class Capture {
        enum StartResult: Equatable {
            case started
            case permissionRequired
            case unavailable(IOReturn)
        }

        private final class Registration {
            let manager: IOHIDManager
            let openedAt = mach_absolute_time()

            init(manager: IOHIDManager) {
                self.manager = manager
            }

            deinit {
                IOHIDManagerUnscheduleFromRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
                IOHIDManagerRegisterInputValueCallback(manager, nil, nil)
                IOHIDManagerClose(manager, IOOptionBits(kIOHIDOptionsTypeNone))
            }
        }

        private var registration: Registration?
        private var onEvent: ((CapturedInput) -> Void)?

        func start(onEvent: @escaping (CapturedInput) -> Void) -> StartResult {
            stop()
            let manager = makeManager()
            let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
            guard devices.contains(where: { transport(for: $0) != nil }) else {
                return .unavailable(kIOReturnNoDevice)
            }
            guard IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) == kIOHIDAccessTypeGranted else {
                return .permissionRequired
            }

            // Normal shared input access keeps macOS and the game receiving the original event.
            let status = IOHIDManagerOpen(manager, IOOptionBits(kIOHIDOptionsTypeNone))
            guard status == kIOReturnSuccess else { return .unavailable(status) }
            registration = Registration(manager: manager)
            self.onEvent = onEvent
            IOHIDManagerRegisterInputValueCallback(manager, { context, status, _, input in
                guard status == kIOReturnSuccess, let context,
                      (1...MemoryLayout<Int>.size).contains(IOHIDValueGetLength(input)) else { return }
                let element = IOHIDValueGetElement(input)
                guard let transport = transport(for: IOHIDElementGetDevice(element)) else { return }
                let usage = Usage(page: Int(IOHIDElementGetUsagePage(element)), code: Int(IOHIDElementGetUsage(element)))
                guard let event = capturedInput(transport: transport, usage: usage,
                                                value: IOHIDValueGetIntegerValue(input),
                                                isRelative: IOHIDElementIsRelative(element)) else { return }
                let capture = Unmanaged<Capture>.fromOpaque(context).takeUnretainedValue()
                let timestamp = IOHIDValueGetTimeStamp(input)
                MainActor.assumeIsolated {
                    capture.receive(event, timestamp: timestamp)
                }
            }, Unmanaged.passUnretained(self).toOpaque())
            IOHIDManagerScheduleWithRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
            return .started
        }

        func stop() {
            onEvent = nil
            registration = nil
        }

        private func receive(_ event: CapturedInput, timestamp: UInt64) {
            guard let registration, timestamp >= registration.openedAt, let onEvent else { return }
            self.onEvent = nil
            // Return from the IOKit callback before closing its manager.
            DispatchQueue.main.async { [weak self, weak registration] in
                guard let self, let registration, self.registration === registration else { return }
                self.stop()
                onEvent(event)
            }
        }
    }

    // Reference mapping observed by OpenNaga for the common 1…0, -, = thumb grid.
    // https://github.com/Zer0codestuff/OpenNaga/blob/422d9c02d0e21bff377d83bf05c89b1dfe1ddde2/Sources/NagaController/HID/InputModel.swift
    static let pins: [Pin] = {
        let keyNames = (1...9).map(String.init) + ["0", "hyphen", "equal_sign"]
        let keyUsages = Array(0x1e...0x27) + [0x2d, 0x2e]
        let thumb = zip(keyNames, keyUsages).enumerated().map { offset, key in
            Pin(id: offset + 1, title: "侧键 \(offset + 1)",
                trigger: .key(usage: Usage(page: 0x07, code: key.1), name: key.0))
        }
        return thumb + [
            Pin(id: 13, title: "DPI 提高", trigger: .receiverDriverReport),
            Pin(id: 14, title: "DPI 降低", trigger: .receiverDriverReport),
            Pin(id: 15, title: "滚轮左倾", trigger: .horizontalScroll(direction: -1)),
            Pin(id: 16, title: "滚轮右倾", trigger: .horizontalScroll(direction: 1)),
            Pin(id: 17, title: "滚轮按下", trigger: .click(usage: Usage(page: 0x09, code: 3))),
            Pin(id: 18, title: "左键", trigger: .click(usage: Usage(page: 0x09, code: 1))),
            Pin(id: 19, title: "右键", trigger: .click(usage: Usage(page: 0x09, code: 2)))
        ]
    }()

    static func snapshot() -> Snapshot {
        let manager = makeManager()
        let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
        let endpoints = devices.compactMap { device -> Endpoint? in
            guard let transport = transport(for: device) else { return nil }
            let service = IOHIDDeviceGetService(device)
            var registryID: UInt64 = 0
            guard service != IO_OBJECT_NULL,
                  IORegistryEntryGetRegistryEntryID(service, &registryID) == KERN_SUCCESS else { return nil }

            let page = number(device, key: kIOHIDPrimaryUsagePageKey)
            let usage = number(device, key: kIOHIDPrimaryUsageKey)
            let primaryUsage = page.flatMap { page in usage.map { Usage(page: page, code: $0) } }
            return Endpoint(id: registryID, transport: transport, primaryUsage: primaryUsage,
                            declaredInputs: declaredInputs(device))
        }
        return Snapshot(endpoints: endpoints.sorted { $0.id < $1.id })
    }

    static func capturedInput(transport: Transport, usage: Usage, value: Int, isRelative: Bool) -> CapturedInput? {
        if usage == Usage(page: 0x0c, code: 0x238), value != 0 {
            return CapturedInput(transport: transport, usage: usage, source: nil,
                                 title: value < 0 ? "向左横向滚动" : "向右横向滚动")
        }
        guard value == 1, !isRelative else { return nil }

        let source: [String: String]
        let title: String
        switch (usage.page, usage.code) {
        case (0x07, 0x04...0xe7):
            if let key = pins.first(where: { $0.trigger.usage == usage })?.source?["key_code"] {
                source = ["key_code": key]
                title = "键盘 \(key)"
            } else {
                source = ["key_code": "usage:\(usage.code)"]
                title = String(format: "键盘用法 0x%02X", usage.code)
            }
        case (0x09, 1...255):
            source = ["pointing_button": "button\(usage.code)"]
            title = "鼠标按钮 \(usage.code)"
        case (0x0c, _):
            guard let key = consumerKeys[usage.code] else { return nil }
            source = ["consumer_key_code": key]
            title = "媒体键 \(key)"
        default:
            return nil
        }
        return CapturedInput(transport: transport, usage: usage, source: source, title: title)
    }

    private static let consumerKeys: [Int: String] = [
        0xb5: "scan_next_track", 0xb6: "scan_previous_track", 0xb7: "stop",
        0xcd: "play_or_pause", 0xe2: "mute", 0xe9: "volume_increment", 0xea: "volume_decrement",
        0x224: "ac_back", 0x225: "ac_forward"
    ]

    private static let transports: [Transport] = [.bluetooth, .receiver]

    private static func makeManager() -> IOHIDManager {
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        let matches = transports.map { transport in
            [kIOHIDVendorIDKey: transport.deviceID.vendor, kIOHIDProductIDKey: transport.deviceID.product]
        }
        IOHIDManagerSetDeviceMatchingMultiple(manager, matches as CFArray)
        return manager
    }

    private static func transport(for device: IOHIDDevice) -> Transport? {
        let vendor = number(device, key: kIOHIDVendorIDKey)
        let product = number(device, key: kIOHIDProductIDKey)
        let actualTransport = IOHIDDeviceGetProperty(device, kIOHIDTransportKey as CFString) as? String
        return transports.first { transport in
            let expectedTransport = transport == .bluetooth ? "Bluetooth Low Energy" : "USB"
            return vendor == transport.deviceID.vendor && product == transport.deviceID.product
                && actualTransport == expectedTransport
        }
    }

    private static func number(_ device: IOHIDDevice, key: String) -> Int? {
        IOHIDDeviceGetProperty(device, key as CFString) as? Int
    }

    private static func declaredInputs(_ device: IOHIDDevice) -> Set<Usage> {
        let elements = IOHIDDeviceCopyMatchingElements(device, nil, IOOptionBits(kIOHIDOptionsTypeNone))
            as? [IOHIDElement] ?? []
        return Set(elements.compactMap { element in
            switch IOHIDElementGetType(element) {
            case kIOHIDElementTypeInput_Misc, kIOHIDElementTypeInput_Button,
                 kIOHIDElementTypeInput_Axis, kIOHIDElementTypeInput_ScanCodes:
                return Usage(page: Int(IOHIDElementGetUsagePage(element)), code: Int(IOHIDElementGetUsage(element)))
            default:
                return nil
            }
        })
    }
}
