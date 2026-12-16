import Foundation
import IOKit
import IOKit.hid
import IOKit.hidsystem
import IOKit.usb

print(IOHIDCheckAccess(kIOHIDRequestTypeListenEvent).rawValue)
let manager = IOHIDManagerCreate(kCFAllocatorDefault, 0)
IOHIDManagerSetDeviceMatching(manager, [kIOHIDVendorIDKey: 5426, kIOHIDProductIDKey: 747] as CFDictionary)
let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
for dev in devices {
    let service = IOHIDDeviceGetService(dev)
    var parent: io_registry_entry_t = 0
    _ = IORegistryEntryGetParentEntry(service, kIOServicePlane, &parent)
    defer { IOObjectRelease(parent) }
    let number = IORegistryEntryCreateCFProperty(parent, "bInterfaceNumber" as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue()
    let r = IOHIDDeviceOpen(dev, 0)
    if r == kIOReturnSuccess { IOHIDDeviceClose(dev, 0) }
    print(number as? Int ?? -1, String(format: "0x%08X", UInt32(bitPattern: r)), IOHIDDeviceGetProperty(dev, kIOHIDPrimaryUsagePageKey as CFString) as? Int ?? -1, (IOHIDDeviceCopyMatchingElements(dev, nil, 0) as? [IOHIDElement])?.count as Any)
}
