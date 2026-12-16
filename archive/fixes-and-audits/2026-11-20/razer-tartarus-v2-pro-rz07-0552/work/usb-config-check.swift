import Foundation
import IOKit
import IOKit.usb

var iterator: io_iterator_t = 0
let whereUSB = IOServiceMatching("IOUSBHostDevice")
IOServiceGetMatchingServices(kIOMainPortDefault, whereUSB, &iterator)
while case let service = IOIteratorNext(iterator), service != 0 {
    defer { IOObjectRelease(service) }
    guard let vendor = IORegistryEntryCreateCFProperty(service, "idVendor" as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue() as? Int,
          let product = IORegistryEntryCreateCFProperty(service, "idProduct" as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue() as? Int,
          vendor == 5426, product == 747 else { continue }
    var plugin: UnsafeMutablePointer<UnsafeMutablePointer<IOCFPlugInInterface>?>?
    var score: Int32 = 0
    let deviceClientID = CFUUIDCreateFromString(kCFAllocatorDefault, "9DC7B780-9EC0-11D4-A54F-000A27052861" as CFString)!
    let pluginID = CFUUIDCreateFromString(kCFAllocatorDefault, "C244E858-109C-11D4-91D4-0050E4C6426F" as CFString)!
    let deviceInterfaceID = CFUUIDCreateFromString(kCFAllocatorDefault, "5C8187D0-9EF3-11D4-8B45-000A27052861" as CFString)!
    let status = IOCreatePlugInInterfaceForService(service, deviceClientID, pluginID, &plugin, &score)
    print(status, score)
    guard status == kIOReturnSuccess, let plugin, let pluginAPI = plugin.pointee else { continue }
    defer { IODestroyPlugInInterface(plugin) }
    var result: UnsafeMutableRawPointer?
    let queryStatus = pluginAPI.pointee.QueryInterface(plugin, CFUUIDGetUUIDBytes(deviceInterfaceID), &result)
    print(queryStatus)
    guard queryStatus == 0, let result else { continue }
    let device = result.assumingMemoryBound(to: UnsafeMutablePointer<IOUSBDeviceInterface>?.self)
    guard let deviceAPI = device.pointee else { continue }
    defer { _ = deviceAPI.pointee.Release(device) }
    var descriptor: IOUSBConfigurationDescriptorPtr?
    let descriptorStatus = deviceAPI.pointee.GetConfigurationDescriptorPtr(device, 0, &descriptor)
    print(descriptorStatus)
    guard descriptorStatus == kIOReturnSuccess, let descriptor else { continue }
    print(descriptor.pointee)
    let bytes = UnsafeRawPointer(descriptor).assumingMemoryBound(to: UInt8.self)
    print((0..<Int(descriptor.pointee.wTotalLength)).map { String(format: "%02X", bytes[$0]) }.joined(separator: " "))
}
IOObjectRelease(iterator)
