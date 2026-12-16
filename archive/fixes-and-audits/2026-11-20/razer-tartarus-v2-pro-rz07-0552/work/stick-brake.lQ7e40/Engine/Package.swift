// swift-tools-version:6.3
import PackageDescription
let package = Package(name: "Playback",defaultLocalization: "en-US",platforms: [.macOS(.v14)], targets:[.executableTarget(name:"OpenJoystickDriverKit",resources:[.process("Resources")])])
