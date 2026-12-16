import Foundation
import TartarusCore

typealias K = PeripheralKarabiner
let directory = URL(fileURLWithPath: CommandLine.arguments[1], isDirectory: true)
let fixture = directory.appendingPathComponent("fixture.json")
let original = """
{"global":{"show_in_menu_bar":true},"profiles":[
 {"name":"Active","selected":true,"devices":[{"identifiers":{"vendor_id":198,"product_id":43},"ignore":true}],
  "complex_modifications":{"parameters":{"basic.to_if_alone_timeout_milliseconds":1234},"rules":[
  {"description":"Other rule","manipulators":[{"type":"basic","from":{"key_code":"b"},"to":[{"key_code":"v"}]}]}]}},
 {"name":"Other","virtual_hid_keyboard":{"keyboard_type":"iso"}}
]}
"""
try Data(original.utf8).write(to: fixture)
func root(_ bytes: Data) throws -> NSDictionary {
    try JSONSerialization.jsonObject(with: bytes) as! NSDictionary
}
let bindings: [K.Binding] = [
    .init(input: .key(.r), output: .holdLayer("战术")),
    .init(input: .pointingButton(5), output: .toggleLayer("战术")),
    .init(input: .key(.q), output: .toggleLayer("另外")),
    .init(input: .pointingButton(4), output: .key(.z)),
    .init(input: .pointingButton(4), output: .chord([.leftShift,.leftControl,.d]), layer: "战术"),
    .init(input: .pointingButton(4), output: .consumer(0x0cd), layer: "另外"),
    .init(input: .consumer(0x0e9), output: .scroll(vertical: 32, horizontal: 0)),
    .init(input: .key(.k), output: .pointingButton(1)),
    .init(input: .pointingButton(2), output: .disabled)
]
try K.assetData(bindings, for: .nagaBluetooth).write(to: directory.appendingPathComponent("naga.asset.json"))
let initial = try K.status(for:.nagaBluetooth, at:fixture)
precondition(initial.profileName == "Active" && initial.bindings.isEmpty && initial.requiresPointingDeviceEnable)
try K.apply(bindings, for:.nagaBluetooth, at:fixture)
do {
    try K.apply([.init(input:.key(.t), output:.key(.j))], for:.nagaBluetooth, expected: initial, at:fixture)
    fatalError("Stale app status accepted")
} catch {
    print("Stale app status rejected: \(error.localizedDescription)")
}
let saved = try K.status(for:.nagaBluetooth, at:fixture)
precondition(saved.isEnabled && saved.bindings == bindings)
try K.apply([.init(input:.key(.q), output:.key(.w))], for:.tartarus, at:fixture)
try K.remove(for:.nagaBluetooth, at:fixture)
let other = try K.status(for:.tartarus, at:fixture)
precondition(other.bindings.count == 1)
try K.remove(for:.tartarus, at:fixture)
let after = try root(Data(contentsOf:fixture))
let before = try root(Data(original.utf8))
precondition(after == before)
do {
    try K.apply([.init(input:.pointingButton(1), output:.disabled)], for:.nagaBluetooth, at:fixture)
    fatalError("Primary button accepted")
} catch {
    print("Primary button protection: \(error.localizedDescription)")
}
let symlink = directory.appendingPathComponent("symlink.json")
if (try? symlink.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink) == true {
    try FileManager.default.removeItem(at: symlink)
}
try FileManager.default.createSymbolicLink(at:symlink, withDestinationURL:fixture)
do {
    _ = try K.status(for:.nagaBluetooth, at:symlink)
    fatalError("Direct symlink accepted")
} catch {
    print("Direct symlink protected: \(error.localizedDescription)")
}
print("Managed rules roundtrip and unrelated config preserved.")

var mixed = (try JSONSerialization.jsonObject(with: Data(contentsOf: fixture))) as! [String: Any]
var states = mixed["profiles"] as! [[String: Any]]
var devices = states[0]["devices"] as! [[String: Any]]
devices.append(["identifiers": ["vendor_id": 0x1532, "product_id": 0x02eb, "is_keyboard": true], "ignore": true])
devices.append(["identifiers": ["vendor_id": 0x1532, "product_id": 0x02eb, "is_keyboard": true, "is_pointing_device": true], "ignore": true])
states[0]["devices"] = devices
mixed["profiles"] = states
let baseline = try JSONSerialization.data(withJSONObject: mixed)
try baseline.write(to: fixture)
let beforeEnable = try K.status(for: .tartarus, at: fixture)
try K.enableDeviceEvents(for: .tartarus, expected: beforeEnable, at: fixture)
let changedEnable = try K.status(for: .tartarus, at: fixture)
precondition(changedEnable.isDeviceEnableManaged && !changedEnable.requiresDeviceEnable)
let object = try JSONSerialization.jsonObject(with: Data(contentsOf: fixture)) as! [String: Any]
let profiles = object["profiles"] as! [[String:Any]]
let changedDevices = profiles[0]["devices"] as! [[String:Any]]
precondition(changedDevices[1]["ignore"] as? Bool == false)
precondition(changedDevices[2]["ignore"] as? Bool == true)
try K.revertDeviceEvents(for: .tartarus, expected: changedEnable, at: fixture)
let afterEnable = try K.status(for: .tartarus, at: fixture)
let restoredFile = try root(Data(contentsOf: fixture))
let originalEnableFile = try root(baseline)
precondition(!afterEnable.isDeviceEnableManaged && afterEnable.requiresDeviceEnable && restoredFile == originalEnableFile)
print("Exact live ID detected while applying only to the fixture; composite of same VID/PID was untouched.")
