import Foundation
import IOKit
import IOKit.hid
import IOKit.hidsystem
import IOKit.usb

print(IOHIDCheckAccess(kIOHIDRequestTypeListenEvent).rawValue)
let manager = IOHIDManagerCreate(kCFAllocatorDefault, 0)
IOHIDManagerSetDeviceMatching(manager, [kIOHIDVendorIDKey: 5426, kIOHIDProductIDKey: 747] as CFDictionary)
IOHIDManagerRegisterDeviceMatchingCallback(manager, { _, result, _, dev in print(result, IOHIDDeviceGetService(dev)) }, nil)
IOHIDManagerScheduleWithRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.defaultMode.rawValue)
print(IOHIDManagerCopyDevices(manager) as Any)
CFRunLoopRunInMode(.defaultMode, 0.8, false)
let _: UnsafeMutablePointer<UnsafeMutablePointer<IOUSBDeviceInterface>?>? = nil
let _: UnsafeMutablePointer<UnsafeMutablePointer<IOCFPlugInInterface>?>? = nil
