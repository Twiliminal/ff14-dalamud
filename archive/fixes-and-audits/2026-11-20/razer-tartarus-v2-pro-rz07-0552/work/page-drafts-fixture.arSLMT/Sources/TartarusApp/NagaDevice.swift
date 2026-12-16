import Foundation
import IOKit
import IOKit.hid

enum NagaDevice {
    struct Snapshot: Equatable, Sendable {
        let receiverPresent: Bool
        let bluetoothConnected: Bool
        let batteryPercent: Int?
    }

    // The RZ01-0360 receiver and its Bluetooth mouse expose different PnP identities.
    private static let receiverVendor = 0x1532
    private static let receiverProduct = 0x00b4
    private static let bluetoothVendor = 0x068e
    private static let bluetoothProduct = 0x00b5

    static func snapshot() -> Snapshot {
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        IOHIDManagerSetDeviceMatching(manager, [
            kIOHIDVendorIDKey: bluetoothVendor,
            kIOHIDProductIDKey: bluetoothProduct,
            kIOHIDPrimaryUsagePageKey: 0x01,
            kIOHIDPrimaryUsageKey: 0x02
        ] as CFDictionary)
        let devices = (IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []).filter {
            IOHIDDeviceGetProperty($0, kIOHIDTransportKey as CFString) as? String == "Bluetooth Low Energy"
        }
        // Only a single matched mouse can supply an unambiguous percentage.
        let battery = devices.count == 1 ? devices.first.flatMap(readSystemBattery) : nil
        return Snapshot(receiverPresent: hasReceiver(), bluetoothConnected: !devices.isEmpty,
                        batteryPercent: battery)
    }

    private static func hasReceiver() -> Bool {
        let filter: [String: Any] = [
            kIOProviderClassKey: "IOUSBHostDevice",
            kIOPropertyMatchKey: ["idVendor": receiverVendor, "idProduct": receiverProduct]
        ]
        var iterator: io_iterator_t = 0
        guard IOServiceGetMatchingServices(kIOMainPortDefault, filter as CFDictionary, &iterator) == KERN_SUCCESS
        else { return false }
        defer { IOObjectRelease(iterator) }
        let receiver = IOIteratorNext(iterator)
        guard receiver != IO_OBJECT_NULL else { return false }
        IOObjectRelease(receiver)
        return true
    }

    private static func readSystemBattery(_ device: IOHIDDevice) -> Int? {
        guard let value = IOHIDDeviceGetProperty(device, "BatteryPercent" as CFString),
              CFGetTypeID(value) == CFNumberGetTypeID(),
              let percent = value as? Int, (0...100).contains(percent) else {
            return nil
        }
        return percent
    }
}
