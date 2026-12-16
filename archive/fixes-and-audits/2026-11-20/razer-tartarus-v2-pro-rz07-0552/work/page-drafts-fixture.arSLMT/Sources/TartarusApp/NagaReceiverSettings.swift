import Foundation
import IOKit
import IOKit.hid

final class NagaReceiverSettings: Sendable {
    struct Snapshot: Equatable, Sendable {
        let receiverID: UInt64
        let dpiX: Int
        let dpiY: Int
        let pollingHz: Int
        let batteryPercent: Int?
    }

    enum SettingsError: LocalizedError {
        case receiverMissing, ambiguousReceiver, invalidDPI, invalidPolling
        case refreshRequired, applying, stale(Snapshot)
        case transport(String, IOReturn)
        case malformedReply, busy, transferTimedOut, rejected(UInt8), readbackMismatch
        case updateIncomplete(String, Snapshot?)

        var errorDescription: String? {
            switch self {
            case .receiverMissing: "请连接 Naga V2 HyperSpeed 的 2.4 GHz USB 接收器。"
            case .ambiguousReceiver: "检测到多个 Naga V2 HyperSpeed 接收器，请只保留要设置的一个。"
            case .invalidDPI: "每个方向的 DPI 必须在 100 到 30000 之间。"
            case .invalidPolling: "回报率可以设为 125、500 或 1000 Hz。"
            case .refreshRequired: "请重新读取接收器后应用保留的改动。"
            case .applying: "请等待当前接收器操作完成。"
            case .stale: "接收器或其设置已变化。请核对当前值后再应用。"
            case let .transport(operation, code):
                "\(operation)失败（\(String(format: "0x%08X", UInt32(bitPattern: code)))）。"
            case .malformedReply: "接收器返回了无法验证的响应。"
            case .busy: "接收器未及时响应。请移动鼠标唤醒后刷新。"
            case .transferTimedOut: "USB 通信超时。请重新连接接收器后刷新。"
            case .rejected(4): "鼠标响应超时。请移动鼠标唤醒并确认拨到 2.4 GHz。"
            case .rejected(let code): "接收器未接受此请求（状态 \(code)）。"
            case .readbackMismatch: "读回的设置与请求值不一致。"
            case let .updateIncomplete(detail, actual):
                if let actual {
                    "设置未完全确认。当前为 \(actual.dpiX) × \(actual.dpiY) DPI，\(actual.pollingHz) Hz。\(detail)"
                } else {
                    "设置未完全确认。请刷新核对设备当前值。\(detail)"
                }
            }
        }
    }

    static let dpiRange = 100...30_000
    static let pollingRates = [125, 500, 1000]
    private static let codeByRate: [Int: UInt8] = [125: 8, 500: 2, 1000: 1]
    private static let queue = DispatchQueue(label: "TartarusV2Pro.NagaReceiverSettings", qos: .userInitiated)

    // OpenNaga verified these commands on macOS with this receiver in normal mode.
    // https://github.com/Zer0codestuff/OpenNaga/blob/422d9c02d0e21bff377d83bf05c89b1dfe1ddde2/Documentation/verification-2026-10-12.md
    // https://github.com/Zer0codestuff/OpenNaga/blob/422d9c02d0e21bff377d83bf05c89b1dfe1ddde2/Sources/NagaController/Hardware/RazerProtocol.swift
    private static let vendorID = 0x1532
    private static let productID = 0x00b4
    private static let interfaceNumber = 0
    private static let reportSize = 90
    private static let transaction: UInt8 = 0x1f

    struct Request {
        let commandClass: UInt8
        let command: UInt8
        let data: [UInt8]
        let responsePrefix: [UInt8]

        init(commandClass: UInt8, command: UInt8, data: [UInt8], responsePrefix: [UInt8] = []) {
            precondition(data.count <= 80 && responsePrefix.count <= data.count)
            self.commandClass = commandClass
            self.command = command
            self.data = data
            self.responsePrefix = responsePrefix
        }

        static let readDPI = Request(commandClass: 0x04, command: 0x85, data: Array(repeating: 0, count: 7))
        static let readPolling = Request(commandClass: 0x00, command: 0x85, data: [0])
        static let readBattery = Request(commandClass: 0x07, command: 0x80, data: [0, 0])

        static func writeDPI(x: Int, y: Int) throws -> Request {
            guard dpiRange.contains(x), dpiRange.contains(y) else { throw SettingsError.invalidDPI }
            return Request(commandClass: 0x04, command: 0x05,
                           data: [1, UInt8(x >> 8), UInt8(x & 0xff), UInt8(y >> 8), UInt8(y & 0xff), 0, 0])
        }

        static func writePolling(_ rate: Int) throws -> Request {
            guard let code = codeByRate[rate] else { throw SettingsError.invalidPolling }
            return Request(commandClass: 0x00, command: 0x05, data: [code])
        }

        func encode() -> [UInt8] {
            var bytes = Array(repeating: UInt8(0), count: reportSize)
            bytes[1] = transaction
            bytes[5] = UInt8(data.count)
            bytes[6] = commandClass
            bytes[7] = command
            bytes.replaceSubrange(8..<(8 + data.count), with: data)
            bytes[88] = Self.checksum(bytes)
            return bytes
        }

        func accept(_ response: [UInt8]) throws -> [UInt8]? {
            guard response.count == reportSize, response[5] <= 80,
                  response[2] == 0, response[3] == 0, response[4] == 0, response[89] == 0,
                  response[88] == Self.checksum(response), (1...5).contains(response[0]) else {
                throw SettingsError.malformedReply
            }
            // A receiver may still return the previous complete report while the mouse responds.
            guard response[1] == transaction, response[6] == commandClass, response[7] == command,
                  response[0] != 1 else { return nil }
            guard response[0] == 2 else { throw SettingsError.rejected(response[0]) }
            guard response[5] == data.count else { throw SettingsError.malformedReply }
            let payload = Array(response[8..<(8 + data.count)])
            return payload.starts(with: responsePrefix) ? payload : nil
        }

        private static func checksum(_ bytes: [UInt8]) -> UInt8 {
            bytes[2..<88].reduce(0, ^)
        }
    }

    static func isAvailable() -> Bool {
        let manager = makeManager()
        return receivers(manager).count == 1
    }

    static func validateAvailability(for receiverID: UInt64) throws {
        let manager = makeManager()
        let device = try uniqueReceiver(manager)
        guard try registryID(of: device) == receiverID else { throw SettingsError.refreshRequired }
    }

    func read() async throws -> Snapshot {
        try await access { try Self.readSettings($0) }
    }

    func apply(dpiX: Int, dpiY: Int, pollingHz: Int, expected: Snapshot) async throws -> Snapshot {
        let dpiWrite = try Request.writeDPI(x: dpiX, y: dpiY)
        let pollingWrite = try Request.writePolling(pollingHz)
        return try await access { device in
            let before = try Self.readSettings(device, includeBattery: false)
            guard before.receiverID == expected.receiverID,
                  before.dpiX == expected.dpiX, before.dpiY == expected.dpiY,
                  before.pollingHz == expected.pollingHz else {
                throw SettingsError.stale(before)
            }
            do {
                if (before.dpiX, before.dpiY) != (dpiX, dpiY) {
                    _ = try Self.exchange(dpiWrite, on: device)
                    guard try Self.readDPI(device) == (dpiX, dpiY) else { throw SettingsError.readbackMismatch }
                }
                if before.pollingHz != pollingHz {
                    _ = try Self.exchange(pollingWrite, on: device)
                }
                let actual = try Self.readSettings(device)
                guard (actual.dpiX, actual.dpiY, actual.pollingHz) == (dpiX, dpiY, pollingHz) else {
                    throw SettingsError.readbackMismatch
                }
                return actual
            } catch SettingsError.transferTimedOut {
                // A USB transfer may still be pending. Close this session before asking for readback.
                throw SettingsError.updateIncomplete(SettingsError.transferTimedOut.localizedDescription, nil)
            } catch {
                let actual = try? Self.readSettings(device, includeBattery: false)
                throw SettingsError.updateIncomplete(error.localizedDescription, actual)
            }
        }
    }

    func access<Value: Sendable>(_ operation: @escaping @Sendable (IOHIDDevice) throws -> Value) async throws -> Value {
        try await withCheckedThrowingContinuation { continuation in
            Self.queue.async {
                continuation.resume(with: Result { try Self.withReceiver(operation) })
            }
        }
    }

    private static func makeManager() -> IOHIDManager {
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        IOHIDManagerSetDeviceMatching(manager, [
            kIOHIDTransportKey: "USB",
            kIOHIDVendorIDKey: vendorID,
            kIOHIDProductIDKey: productID,
            kIOHIDPrimaryUsagePageKey: 1,
            kIOHIDPrimaryUsageKey: 2
        ] as CFDictionary)
        return manager
    }

    private static func receivers(_ manager: IOHIDManager) -> [IOHIDDevice] {
        (IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []).filter { device in
            guard IOHIDDeviceGetProperty(device, kIOHIDMaxFeatureReportSizeKey as CFString) as? Int == reportSize else {
                return false
            }
            let service = IOHIDDeviceGetService(device)
            guard service != IO_OBJECT_NULL else { return false }
            return IORegistryEntrySearchCFProperty(
                service, kIOServicePlane, "bInterfaceNumber" as CFString, kCFAllocatorDefault,
                IOOptionBits(kIORegistryIterateParents | kIORegistryIterateRecursively)
            ) as? Int == interfaceNumber
        }
    }

    private static func withReceiver<Value>(_ operation: (IOHIDDevice) throws -> Value) throws -> Value {
        let manager = makeManager()
        let device = try uniqueReceiver(manager)
        let options = IOOptionBits(kIOHIDOptionsTypeNone)
        let status = IOHIDDeviceOpen(device, options)
        guard status == kIOReturnSuccess else { throw SettingsError.transport("打开接收器", status) }
        let runLoop = CFRunLoopGetCurrent()!
        IOHIDDeviceScheduleWithRunLoop(device, runLoop, CFRunLoopMode.defaultMode.rawValue)
        defer {
            IOHIDDeviceClose(device, options)
            IOHIDDeviceUnscheduleFromRunLoop(device, runLoop, CFRunLoopMode.defaultMode.rawValue)
            withExtendedLifetime(manager) {}
        }
        return try operation(device)
    }

    private static func uniqueReceiver(_ manager: IOHIDManager) throws -> IOHIDDevice {
        let matches = receivers(manager)
        guard !matches.isEmpty else { throw SettingsError.receiverMissing }
        guard matches.count == 1, let device = matches.first else { throw SettingsError.ambiguousReceiver }
        return device
    }

    private static func registryID(of device: IOHIDDevice) throws -> UInt64 {
        var receiverID: UInt64 = 0
        let service = IOHIDDeviceGetService(device)
        guard service != IO_OBJECT_NULL,
              IORegistryEntryGetRegistryEntryID(service, &receiverID) == KERN_SUCCESS else {
            throw SettingsError.receiverMissing
        }
        return receiverID
    }

    private static func readSettings(_ device: IOHIDDevice, includeBattery: Bool = true) throws -> Snapshot {
        let receiverID = try registryID(of: device)
        let (x, y) = try readDPI(device)
        let polling = try exchange(.readPolling, on: device)[0]
        guard let rate = codeByRate.first(where: { $0.value == polling })?.key else {
            throw SettingsError.malformedReply
        }
        var battery: Int?
        if includeBattery, let level = try? exchange(.readBattery, on: device)[1], level > 0 {
            battery = (Int(level) * 100 + 127) / 255
        }
        return Snapshot(receiverID: receiverID, dpiX: x, dpiY: y, pollingHz: rate, batteryPercent: battery)
    }

    private static func readDPI(_ device: IOHIDDevice) throws -> (Int, Int) {
        let data = try exchange(.readDPI, on: device)
        let x = Int(data[1]) << 8 | Int(data[2])
        let y = Int(data[3]) << 8 | Int(data[4])
        guard dpiRange.contains(x), dpiRange.contains(y) else { throw SettingsError.malformedReply }
        return (x, y)
    }

    static func exchange(_ request: Request, on device: IOHIDDevice) throws -> [UInt8] {
        _ = try transfer(request.encode(), on: device, reading: false)

        // The receiver needs at least 31 ms. Read again on busy/stale frames without resending SET_REPORT.
        Thread.sleep(forTimeInterval: 0.035)
        let deadline = ProcessInfo.processInfo.systemUptime + 0.5
        repeat {
            let reply = try transfer(Array(repeating: 0, count: reportSize), on: device, reading: true)
            if let response = try request.accept(reply) { return response }
            Thread.sleep(forTimeInterval: 0.025)
        } while ProcessInfo.processInfo.systemUptime < deadline
        throw SettingsError.busy
    }

    private final class Transfer {
        let bytes = UnsafeMutablePointer<UInt8>.allocate(capacity: reportSize)
        let capacity = UnsafeMutablePointer<CFIndex>.allocate(capacity: 1)
        var completion: (status: IOReturn, length: CFIndex)?

        init(_ packet: [UInt8]) {
            bytes.initialize(from: packet, count: reportSize)
            capacity.initialize(to: reportSize)
        }

        deinit {
            bytes.deallocate()
            capacity.deallocate()
        }
    }

    private static func transfer(_ packet: [UInt8], on device: IOHIDDevice, reading: Bool) throws -> [UInt8] {
        let transfer = Transfer(packet)
        // IOKit may still reference these pointers after the caller's wait expires.
        // The callback owns a separate retain until the OS stops using them.
        let retained = Unmanaged.passRetained(transfer)
        let callback: IOHIDReportCallback = { context, status, _, _, _, _, length in
            guard let context else { return }
            let transfer = Unmanaged<Transfer>.fromOpaque(context).takeRetainedValue()
            transfer.completion = (status, length)
        }
        let timeoutMilliseconds: TimeInterval = 1000
        let status: IOReturn
        let operation: String
        if reading {
            operation = "读取接收器响应"
            status = IOHIDDeviceGetReportWithCallback(device, kIOHIDReportTypeFeature, 0, transfer.bytes,
                                                     transfer.capacity, timeoutMilliseconds, callback, retained.toOpaque())
        } else {
            operation = "发送接收器请求"
            status = IOHIDDeviceSetReportWithCallback(device, kIOHIDReportTypeFeature, 0, transfer.bytes,
                                                     reportSize, timeoutMilliseconds, callback, retained.toOpaque())
        }
        guard status == kIOReturnSuccess else {
            retained.release()
            throw SettingsError.transport(operation, status)
        }

        let deadline = ProcessInfo.processInfo.systemUptime + 1.25
        while transfer.completion == nil, ProcessInfo.processInfo.systemUptime < deadline {
            CFRunLoopRunInMode(.defaultMode, 0.025, true)
        }
        guard let completion = transfer.completion else { throw SettingsError.transferTimedOut }
        guard completion.status == kIOReturnSuccess else { throw SettingsError.transport(operation, completion.status) }
        guard reading else { return [] }
        guard completion.length == reportSize else { throw SettingsError.malformedReply }
        return Array(UnsafeBufferPointer(start: transfer.bytes, count: reportSize))
    }
}
