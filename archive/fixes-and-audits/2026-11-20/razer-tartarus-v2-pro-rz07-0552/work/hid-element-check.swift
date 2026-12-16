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
    guard let index = number as? Int, index == 1 || index == 2 else { continue }
    let elements = IOHIDDeviceCopyMatchingElements(dev, nil, 0) as? [IOHIDElement] ?? []
    let nonKey = elements.filter { [1, 2, 3, 4].contains(IOHIDElementGetType($0).rawValue) && IOHIDElementGetUsagePage($0) != 7 && IOHIDElementGetUsagePage($0) != 0xff00 }
    var labels = Set<String>()
    for elem in nonKey {
        labels.insert("#\(index) id=\(IOHIDElementGetReportID(elem)) page=\(String(IOHIDElementGetUsagePage(elem),radix:16)) usage=\(String(IOHIDElementGetUsage(elem),radix:16)) range=\(IOHIDElementGetLogicalMin(elem))...\(IOHIDElementGetLogicalMax(elem)) relative=\(IOHIDElementIsRelative(elem)) null=\(IOHIDElementHasNullState(elem))")
    }
    for label in labels.sorted() { print(label) }
}
