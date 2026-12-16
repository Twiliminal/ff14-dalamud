import Foundation
import IOKit
import IOKit.hid

final class LEDDevice: Sendable {
    enum WaveDirection: UInt8, Codable, Sendable {
        case leftToRight = 1
        case rightToLeft = 2
    }

    enum Effect: Codable, Equatable, Sendable {
        case off
        case staticColor(red: UInt8, green: UInt8, blue: UInt8)
        case breathingColor(red: UInt8, green: UInt8, blue: UInt8)
        case spectrum
        case wave(WaveDirection)
    }

    struct EffectRequest: Equatable, Sendable {
        let transaction: UInt8
        let arguments: [UInt8]
    }

    private enum DeviceError: LocalizedError {
        case notConnected
        case ambiguousDevice
        case attachmentChanged
        case unsupportedOnboardEffect
        case transport(String, IOReturn)
        case invalidReply(String)
        case rejected(UInt8)
        case brightnessMismatch

        var errorDescription: String? {
            switch self {
            case .notConnected:
                return "未找到 V2 Pro 的灯光接口。"
            case .ambiguousDevice:
                return "检测到多台 V2 Pro，无法确定要设置哪台的灯光。"
            case .attachmentChanged:
                return "V2 Pro 在操作期间重新连接，请再试一次。"
            case .unsupportedOnboardEffect:
                return "板载灯光槽当前仅支持静态颜色。"
            case .transport(let stage, let result):
                let code = String(format: "0x%08x", UInt32(bitPattern: result))
                return "\(stage)失败（\(code)）。"
            case .invalidReply(let detail):
                return "灯光接口返回了无法验证的响应（\(detail)）。"
            case .rejected(let status):
                let code = String(format: "0x%02x", status)
                return "设备未接受灯光命令（状态 \(code)）。"
            case .brightnessMismatch:
                return "读回的亮度和设定值不一致。"
            }
        }
    }

    // OpenRazer PR #2980 documents IF3 and volatile storage for RZ07-0552.
    // Its pinned driver/razerchromacommon.c defines the extended-matrix report fields.
    // https://github.com/Entharia/openrazer/blob/e28b78c2411680133b213796e48d8f14f365d6f0/driver/razerchromacommon.c#L479-L680
    private static let vendorID = 0x1532
    private static let productID = 0x02eb
    private static let interfaceNumber = 3
    private static let reportSize = 90
    private static let reportID = 0
    private static let transactionID: UInt8 = 0x1f
    private static let commandClass: UInt8 = 0x0f
    private static let noStore: UInt8 = 0
    private static let firstStorage: UInt8 = 0x01
    private static let backlight: UInt8 = 0x05
    private static let getBrightnessCommand: UInt8 = 0x84
    private static let setBrightnessCommand: UInt8 = 0x04
    private static let setEffectCommand: UInt8 = 0x02

    // Keep each feature SET/GET pair together and off the application's run loop.
    private let queue = DispatchQueue(label: "TartarusV2Pro.LEDDevice", qos: .userInitiated)

    func readPreviousReply(at registryID: UInt64) async throws -> [UInt8] {
        try await withDevice(at: registryID) { device in
            var reply = [UInt8](repeating: 0, count: Self.reportSize)
            var length = reply.count
            let result = IOHIDDeviceGetReport(device, kIOHIDReportTypeFeature, Self.reportID, &reply, &length)
            guard result == kIOReturnSuccess else { throw DeviceError.transport("读取上一次灯光回执", result) }
            guard length == Self.reportSize, reply[88] == Self.checksum(reply), reply[5] <= 80
                else { throw DeviceError.invalidReply("长度或校验和") }
            return Array(reply.prefix(8 + Int(reply[5])))
        }
    }

    func readBrightness(at registryID: UInt64) async throws -> UInt8 {
        try await withDevice(at: registryID) { device in
            try Self.readBrightness(device)
        }
    }

    func setLighting(brightness: UInt8?, effect: Effect?, at registryID: UInt64) async throws -> UInt8 {
        try await withDevice(at: registryID) { device in
            let before = try Self.readBrightness(device)
            for request in effect.map(Self.effectRequests(for:)) ?? [] {
                _ = try Self.transact(
                    device, command: Self.setEffectCommand, arguments: request.arguments,
                    transaction: request.transaction
                )
            }
            // Brightness zero leaves the previous effect available when the device is brightened again.
            let expected = effect == .off ? 0 : brightness ?? before
            let current = effect == nil ? before : try Self.readBrightness(device)
            if current != expected {
                _ = try Self.transact(device, command: Self.setBrightnessCommand,
                                      arguments: [Self.noStore, Self.backlight, expected])
                guard try Self.readBrightness(device) == expected else {
                    throw DeviceError.brightnessMismatch
                }
            }
            return expected
        }
    }

    func writeFirstSlotColor(_ effect: Effect, at registryID: UInt64) async throws {
        guard let request = Self.firstSlotColorRequest(for: effect) else {
            throw DeviceError.unsupportedOnboardEffect
        }
        try await withDevice(at: registryID) { device in
            _ = try Self.readBrightness(device)
            _ = try Self.transact(device, command: Self.setEffectCommand,
                                  arguments: request.arguments, transaction: request.transaction)
        }
    }

    static func firstSlotColorRequest(for effect: Effect) -> EffectRequest? {
        // RZ07-0552 VARSTORE addresses the first onboard effect slot, whose relation
        // to the visible profile selector is unverified. Use only the documented static RGB packet.
        // https://github.com/openrazer/openrazer/pull/2980
        guard case let .staticColor(red, green, blue) = effect else { return nil }
        return EffectRequest(transaction: transactionID,
                             arguments: [firstStorage, backlight, 0x01, 0, 0, 1, red, green, blue])
    }

    static func effectRequests(for effect: Effect) -> [EffectRequest] {
        let header = [noStore, backlight]
        let arguments: [UInt8]
        switch effect {
        case .off:
            return []
        case let .staticColor(red, green, blue):
            arguments = header + [0x01, 0, 0, 1, red, green, blue]
        case let .breathingColor(red, green, blue):
            arguments = header + [0x02, 1, 0, 1, red, green, blue]
            // Follow the exact PID's upstream sequence, which sends both IDs for breathing.
            // https://github.com/Entharia/openrazer/blob/e28b78c2411680133b213796e48d8f14f365d6f0/driver/razerkbd_driver.c#L3533-L3545
            return [
                EffectRequest(transaction: 0x3f, arguments: arguments),
                EffectRequest(transaction: transactionID, arguments: arguments)
            ]
        case .spectrum:
            arguments = header + [0x03, 0, 0, 0]
        case .wave(let direction):
            arguments = header + [0x04, direction.rawValue, 0x28, 0]
        }
        return [EffectRequest(transaction: transactionID, arguments: arguments)]
    }

    private func withDevice<T: Sendable>(
        at registryID: UInt64,
        _ operation: @escaping @Sendable (IOHIDDevice) throws -> T
    ) async throws -> T {
        try Task.checkCancellation()
        return try await withCheckedThrowingContinuation { continuation in
            queue.async {
                continuation.resume(with: Result { try Self.withOpenDevice(at: registryID, operation) })
            }
        }
    }

    private static func withOpenDevice<T>(
        at registryID: UInt64,
        _ operation: (IOHIDDevice) throws -> T
    ) throws -> T {
        let noOptions = IOOptionBits(kIOHIDOptionsTypeNone)
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, noOptions)
        IOHIDManagerSetDeviceMatching(manager, [
            kIOHIDTransportKey: "USB",
            kIOHIDVendorIDKey: vendorID,
            kIOHIDProductIDKey: productID
        ] as CFDictionary)
        let devices = (IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []).filter(isLEDInterface)
        guard !devices.isEmpty else { throw DeviceError.notConnected }
        guard devices.count == 1, let device = devices.first else { throw DeviceError.ambiguousDevice }
        guard usbRegistryID(for: device) == registryID else { throw DeviceError.attachmentChanged }

        let result = IOHIDDeviceOpen(device, noOptions)
        guard result == kIOReturnSuccess else { throw DeviceError.transport("打开灯光接口", result) }
        defer {
            IOHIDDeviceClose(device, noOptions)
            withExtendedLifetime(manager) {}
        }
        return try operation(device)
    }

    private static func usbRegistryID(for device: IOHIDDevice) -> UInt64? {
        var service = IOHIDDeviceGetService(device)
        guard service != IO_OBJECT_NULL else { return nil }
        var ownsService = false
        defer { if ownsService { IOObjectRelease(service) } }
        while IOObjectConformsTo(service, "IOUSBHostDevice") == 0 {
            var parent: io_registry_entry_t = 0
            guard IORegistryEntryGetParentEntry(service, kIOServicePlane, &parent) == KERN_SUCCESS,
                  parent != IO_OBJECT_NULL else { return nil }
            if ownsService { IOObjectRelease(service) }
            service = parent
            ownsService = true
        }
        var id: UInt64 = 0
        return IORegistryEntryGetRegistryEntryID(service, &id) == KERN_SUCCESS ? id : nil
    }

    private static func isLEDInterface(_ device: IOHIDDevice) -> Bool {
        func number(_ key: String) -> Int? {
            IOHIDDeviceGetProperty(device, key as CFString) as? Int
        }
        guard IOHIDDeviceGetProperty(device, kIOHIDTransportKey as CFString) as? String == "USB",
              number(kIOHIDVendorIDKey) == vendorID, number(kIOHIDProductIDKey) == productID,
              number(kIOHIDPrimaryUsagePageKey) == 0x0c, number(kIOHIDPrimaryUsageKey) == 1,
              number(kIOHIDMaxFeatureReportSizeKey) == reportSize else { return false }
        let service = IOHIDDeviceGetService(device)
        guard service != 0 else { return false }
        return IORegistryEntrySearchCFProperty(
            service, kIOServicePlane, "bInterfaceNumber" as CFString, kCFAllocatorDefault,
            IOOptionBits(kIORegistryIterateParents | kIORegistryIterateRecursively)
        ) as? Int == interfaceNumber
    }

    private static func readBrightness(_ device: IOHIDDevice) throws -> UInt8 {
        let reply = try transact(device, command: getBrightnessCommand, arguments: [noStore, 0, 0])
        guard reply[5] >= 3 else { throw DeviceError.invalidReply("缺少亮度字段") }
        return reply[10]
    }

    // Feature request and checksum format matches OpenRazer's pinned driver/razercommon.c.
    // https://github.com/Entharia/openrazer/blob/e28b78c2411680133b213796e48d8f14f365d6f0/driver/razercommon.c#L20-L121
    private static func transact(
        _ device: IOHIDDevice,
        command: UInt8,
        arguments: [UInt8],
        transaction: UInt8 = LEDDevice.transactionID
    ) throws -> [UInt8] {
        var request = [UInt8](repeating: 0, count: reportSize)
        request[1] = transaction
        request[5] = UInt8(arguments.count)
        request[6] = commandClass
        request[7] = command
        request.replaceSubrange(8..<(8 + arguments.count), with: arguments)
        request[88] = checksum(request)
        let sent = IOHIDDeviceSetReport(device, kIOHIDReportTypeFeature, reportID, request, request.count)
        guard sent == kIOReturnSuccess else { throw DeviceError.transport("发送灯光请求", sent) }

        // The device prepares the corresponding feature report after the request.
        Thread.sleep(forTimeInterval: 0.002)
        var response = [UInt8](repeating: 0, count: reportSize)
        var length = response.count
        let received = IOHIDDeviceGetReport(device, kIOHIDReportTypeFeature, reportID, &response, &length)
        guard received == kIOReturnSuccess else { throw DeviceError.transport("读取灯光响应", received) }
        guard length == reportSize else { throw DeviceError.invalidReply("长度 \(length)") }
        guard response[1] == transaction, response[2] == 0, response[3] == 0, response[4] == 0,
              response[5] <= 80, response[6] == commandClass, response[7] == command,
              response[89] == 0 else { throw DeviceError.invalidReply("报文头") }
        guard response[88] == checksum(response) else { throw DeviceError.invalidReply("校验和") }
        guard response[0] == 0x02 else { throw DeviceError.rejected(response[0]) }
        return response
    }

    private static func checksum(_ report: [UInt8]) -> UInt8 {
        report[2..<88].reduce(0, ^)
    }
}
