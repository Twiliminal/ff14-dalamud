import Foundation
import IOKit
import IOKit.hid
import IOKit.hidsystem
import IOKit.usb

public struct HIDSource: Codable, Hashable, CustomStringConvertible {
    public let interfaceNumber: Int
    public let usagePage: Int
    public let usage: Int

    public init(interfaceNumber: Int, usagePage: Int, usage: Int) {
        self.interfaceNumber = interfaceNumber
        self.usagePage = usagePage
        self.usage = usage
    }

    public var description: String {
        "USB#\(interfaceNumber) collection \(hex(usagePage, width: 4)):\(hex(usage, width: 4))"
    }

    var isTargetKeyboard: Bool {
        interfaceNumber == 2 && usagePage == 1 && usage == 6
    }
}

public struct HIDDeviceInfo: CustomStringConvertible {
    public let source: HIDSource?
    public let registryID: UInt64
    public let locationID: Int
    public let product: String
    public let usagePage: Int
    public let usage: Int
    public let maxInputReportSize: Int

    init(_ device: IOHIDDevice) {
        let service = IOHIDDeviceGetService(device)
        var identifier: UInt64 = 0
        IORegistryEntryGetRegistryEntryID(service, &identifier)
        registryID = identifier
        locationID = Self.property(device, kIOHIDLocationIDKey) as? Int ?? 0
        product = Self.property(device, kIOHIDProductKey) as? String ?? "Razer Tartarus V2 Pro"
        usagePage = Self.property(device, kIOHIDPrimaryUsagePageKey) as? Int ?? 0
        usage = Self.property(device, kIOHIDPrimaryUsageKey) as? Int ?? 0
        maxInputReportSize = Self.property(device, kIOHIDMaxInputReportSizeKey) as? Int ?? 0

        if let number = Self.interfaceNumber(service) {
            source = HIDSource(interfaceNumber: number, usagePage: usagePage, usage: usage)
        } else {
            source = nil
        }
    }

    public var description: String {
        let collection = source?.description
            ?? "unknown USB interface collection \(hex(usagePage, width: 4)):\(hex(usage, width: 4))"
        let location = String(locationID, radix: 16)
        return "\(collection) registry=0x\(String(registryID, radix: 16)) location=0x\(location)"
    }

    static func isTargetUSB(_ device: IOHIDDevice) -> Bool {
        property(device, kIOHIDTransportKey) as? String == "USB"
            && property(device, kIOHIDVendorIDKey) as? Int == TartarusHID.vendorID
            && property(device, kIOHIDProductIDKey) as? Int == TartarusHID.productID
    }

    private static func property(_ device: IOHIDDevice, _ key: String) -> CFTypeRef? {
        IOHIDDeviceGetProperty(device, key as CFString)
    }

    private static func interfaceNumber(_ service: io_service_t) -> Int? {
        var current = service
        guard current != 0, IOObjectRetain(current) == kIOReturnSuccess else { return nil }
        defer { IOObjectRelease(current) }
        while IOObjectConformsTo(current, "IOUSBHostInterface") == 0 {
            var parent: io_registry_entry_t = 0
            guard IORegistryEntryGetParentEntry(current, kIOServicePlane, &parent) == kIOReturnSuccess,
                  parent != 0 else { return nil }
            IOObjectRelease(current)
            current = parent
        }
        guard registryInt(current, "bInterfaceClass") == 3 else { return nil }
        return registryInt(current, "bInterfaceNumber")
    }
}

public enum TartarusHID {
    public static let vendorID = 0x1532
    public static let productID = 0x02eb

    public static func accessStatus() -> String {
        switch IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) {
        case kIOHIDAccessTypeGranted: return "granted"
        case kIOHIDAccessTypeDenied: return "denied"
        default: return "not determined"
        }
    }

    public static func inventory() -> String {
        let manager = makeManager()
        let devices = matchingDevices(manager).map { device in
            (HIDDeviceInfo(device), inputElements(device))
        }.sorted { $0.0.description < $1.0.description }
        var lines = ["Razer Tartarus V2 Pro (RZ07-0552) USB 1532:02eb", "Input Monitoring: \(accessStatus())"]
        lines += USBInventory.lines()
        lines.append("IOHID collections: \(devices.count)")
        for (info, inputElements) in devices {
            let pages = Set(inputElements.map { IOHIDElementGetUsagePage($0) }).sorted()
            let reportIDs = Set(inputElements.map { IOHIDElementGetReportID($0) }).sorted()
            lines.append("  \(info) maxInput=\(info.maxInputReportSize)B inputElements=\(inputElements.count) inputPages=\(pages.map { hex($0, width: 4) }.joined(separator: ",")) reportIDs=\(reportIDs.map { String($0) }.joined(separator: ","))")
        }
        return lines.joined(separator: "\n")
    }

    static func isKeyboardOnly(_ device: IOHIDDevice) -> Bool {
        let elements = inputElements(device)
        return !elements.isEmpty && elements.allSatisfy { IOHIDElementGetUsagePage($0) == 7 }
    }

    private static func inputElements(_ device: IOHIDDevice) -> [IOHIDElement] {
        let elements = IOHIDDeviceCopyMatchingElements(device, nil, 0) as? [IOHIDElement] ?? []
        return elements.filter { element in
            switch IOHIDElementGetType(element) {
            case kIOHIDElementTypeInput_Misc, kIOHIDElementTypeInput_Button,
                 kIOHIDElementTypeInput_Axis, kIOHIDElementTypeInput_ScanCodes:
                return true
            default:
                return false
            }
        }
    }

    static func makeManager() -> IOHIDManager {
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        IOHIDManagerSetDeviceMatching(manager, [
            kIOHIDVendorIDKey: vendorID,
            kIOHIDProductIDKey: productID,
            kIOHIDTransportKey: "USB"
        ] as CFDictionary)
        return manager
    }

    static func matchingDevices(_ manager: IOHIDManager) -> Set<IOHIDDevice> {
        let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
        return Set(devices.filter(HIDDeviceInfo.isTargetUSB))
    }
}

func hex<T: BinaryInteger>(_ value: T, width: Int = 2) -> String {
    let digits = String(value, radix: 16)
    return String(repeating: "0", count: max(0, width - digits.count)) + digits
}

public func hidStatusHex(_ status: Int32) -> String {
    "0x" + hex(UInt32(bitPattern: status), width: 8)
}

private func registryInt(_ entry: io_registry_entry_t, _ key: String) -> Int? {
    IORegistryEntryCreateCFProperty(entry, key as CFString, kCFAllocatorDefault, 0)?
        .takeRetainedValue() as? Int
}

private enum USBInventory {
    // UUIDs from IOCFPlugIn.h and IOUSBLib.h. The C function-like macros are not imported into Swift.
    private static let deviceUserClientID = uuid("9DC7B780-9EC0-11D4-A54F-000A27052861")
    private static let plugInID = uuid("C244E858-109C-11D4-91D4-0050E4C6426F")
    private static let deviceInterfaceID = uuid("5C8187D0-9EF3-11D4-8B45-000A27052861")

    static func lines() -> [String] {
        var iterator: io_iterator_t = 0
        let status = IOServiceGetMatchingServices(kIOMainPortDefault, IOServiceMatching("IOUSBHostDevice"), &iterator)
        guard status == kIOReturnSuccess else { return ["USB registry scan failed (\(hidStatusHex(status)))."] }
        defer { IOObjectRelease(iterator) }

        var lines: [String] = []
        while case let service = IOIteratorNext(iterator), service != 0 {
            defer { IOObjectRelease(service) }
            guard registryInt(service, "idVendor") == TartarusHID.vendorID,
                  registryInt(service, "idProduct") == TartarusHID.productID else { continue }
            let location = registryInt(service, "locationID") ?? 0
            let revision = registryInt(service, "bcdDevice") ?? 0
            let current = registryInt(service, "kUSBCurrentConfiguration") ?? 0
            lines.append("USB location=0x\(hex(location, width: 8)) revision=0x\(hex(revision, width: 4)) activeConfiguration=\(current)")
            let descriptorLines = configurations(service)
            if descriptorLines.isEmpty {
                lines.append("  Cached USB descriptors unavailable. Endpoint addresses and intervals are unknown.")
                lines += registryInterfaces(service)
            } else {
                lines += descriptorLines
            }
        }
        return lines.isEmpty ? ["USB device is not present."] : lines
    }

    private static func uuid(_ string: String) -> CFUUID {
        CFUUIDCreateFromString(kCFAllocatorDefault, string as CFString)!
    }

    private static func configurations(_ service: io_service_t) -> [String] {
        var plugin: UnsafeMutablePointer<UnsafeMutablePointer<IOCFPlugInInterface>?>?
        var score: Int32 = 0
        let status = IOCreatePlugInInterfaceForService(service, deviceUserClientID, plugInID, &plugin, &score)
        guard status == kIOReturnSuccess, let plugin, let pluginAPI = plugin.pointee else { return [] }
        defer { IODestroyPlugInInterface(plugin) }

        var result: UnsafeMutableRawPointer?
        let queryStatus = pluginAPI.pointee.QueryInterface(plugin, CFUUIDGetUUIDBytes(deviceInterfaceID), &result)
        guard queryStatus == 0, let result else { return [] }
        let device = result.assumingMemoryBound(to: UnsafeMutablePointer<IOUSBDeviceInterface>?.self)
        guard let deviceAPI = device.pointee else { return [] }
        defer { _ = deviceAPI.pointee.Release(device) }

        let count = UInt8(clamping: registryInt(service, "bNumConfigurations") ?? 0)
        var lines: [String] = []
        for index in 0..<count {
            var descriptor: IOUSBConfigurationDescriptorPtr?
            let status = deviceAPI.pointee.GetConfigurationDescriptorPtr(device, index, &descriptor)
            guard status == kIOReturnSuccess, let descriptor else { continue }
            let bytes = UnsafeRawPointer(descriptor).assumingMemoryBound(to: UInt8.self)
            let length = Int(bytes[2]) | Int(bytes[3]) << 8
            guard length >= 9 else { continue }
            let buffer = UnsafeBufferPointer(start: bytes, count: length)
            lines += describeConfiguration(buffer)
        }
        return lines
    }

    private static func describeConfiguration(_ bytes: UnsafeBufferPointer<UInt8>) -> [String] {
        var lines = ["  Configuration \(bytes[5]) (\(bytes[4]) interfaces)"]
        var offset = 0
        while offset + 2 <= bytes.count {
            let length = Int(bytes[offset])
            guard length >= 2, offset + length <= bytes.count else { break }
            switch bytes[offset + 1] {
            case 4 where length >= 9:
                let classCode = (5...7).map { hex(bytes[offset + $0]) }.joined(separator: "/")
                lines.append("    USB#\(bytes[offset + 2]) alt=\(bytes[offset + 3]) class/subclass/protocol=\(classCode) endpoints=\(bytes[offset + 4])")
            case 5 where length >= 7:
                let endpoint = bytes[offset + 2]
                let direction = endpoint & 0x80 == 0 ? "OUT" : "IN"
                let transfer = ["control", "isochronous", "bulk", "interrupt"][Int(bytes[offset + 3] & 3)]
                let packet = UInt16(bytes[offset + 4]) | UInt16(bytes[offset + 5]) << 8
                lines.append("      Endpoint 0x\(hex(endpoint)) \(direction) \(transfer) maxPacket=\(packet & 0x07ff)B bInterval=\(bytes[offset + 6])")
            default:
                break
            }
            offset += length
        }
        return lines
    }

    private static func registryInterfaces(_ service: io_service_t) -> [String] {
        var iterator: io_iterator_t = 0
        guard IORegistryEntryGetChildIterator(service, kIOServicePlane, &iterator) == kIOReturnSuccess else { return [] }
        defer { IOObjectRelease(iterator) }
        var lines: [String] = []
        while case let child = IOIteratorNext(iterator), child != 0 {
            defer { IOObjectRelease(child) }
            guard IOObjectConformsTo(child, "IOUSBHostInterface") != 0,
                  let number = registryInt(child, "bInterfaceNumber") else { continue }
            let classCode = ["bInterfaceClass", "bInterfaceSubClass", "bInterfaceProtocol"]
                .map { key in registryInt(child, key).map { hex($0) } ?? "?" }.joined(separator: "/")
            let count = registryInt(child, "bNumEndpoints").map(String.init) ?? "?"
            lines.append("    USB#\(number) class/subclass/protocol=\(classCode) endpoints=\(count)")
        }
        return lines.sorted()
    }
}
