import Foundation
import IOKit.hid

let manager = IOHIDManagerCreate(kCFAllocatorDefault, 0)
IOHIDManagerSetDeviceMatchingMultiple(manager, [
    [kIOHIDVendorIDKey: 0x068e, kIOHIDProductIDKey: 0x00b5,
     kIOHIDTransportKey: "Bluetooth Low Energy", kIOHIDPrimaryUsagePageKey: 1, kIOHIDPrimaryUsageKey: 2],
    [kIOHIDVendorIDKey: 0x1532, kIOHIDProductIDKey: 0x00b4,
     kIOHIDTransportKey: "USB", kIOHIDPrimaryUsagePageKey: 1, kIOHIDPrimaryUsageKey: 2]
] as CFArray)
let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
for device in devices {
    let transport = IOHIDDeviceGetProperty(device, kIOHIDTransportKey as CFString) as? String ?? "unknown"
    let elements = IOHIDDeviceCopyMatchingElements(device, nil, 0) as? [IOHIDElement] ?? []
    let pans = elements.filter { IOHIDElementGetUsagePage($0) == 0x0c && IOHIDElementGetUsage($0) == 0x238 }
    print(transport, "AC Pan descriptor count", pans.count, "relative", pans.map(IOHIDElementIsRelative))
}
let result = IOHIDManagerOpen(manager, 0)
print("exact-device count", devices.count, "shared open", result)
if result == kIOReturnSuccess { IOHIDManagerClose(manager, 0) }
