import Foundation
let profile = try PropertyListDecoder().decode(RemappingProfile.self,from: Data(contentsOf:URL(fileURLWithPath:CommandLine.arguments[1])))
try profile.validate()
if CommandLine.arguments.count > 2 { try PropertyListEncoder().encode(profile).write(to:URL(fileURLWithPath:CommandLine.arguments[2])) }
let id = LogicalControllerID(vendorID:0x1532,productID:0x02eb)
var engine = RemappingEngineState()
while let input = readLine() {
  if input == "reset" { engine = RemappingEngineState(); continue }
  let nums = input.split(separator:",").map { Double($0)! }
  let ns = UInt64(nums[0]*1e6)
  _ = engine.tick(at:ns)
  if nums.count > 1 { _ = engine.process(changes:[.rightStick(x:Float(nums[1]), y:Float(nums[2]))],from:id,profile:profile,at:ns) }
  let d = engine.devices[id]!
  let axes = d.outputs.gamepad.state.axes
  print("\(axes[.leftStickX] ?? 0),\(axes[.leftStickY] ?? 0),\(d.layers.activeLayers.count)")
}
