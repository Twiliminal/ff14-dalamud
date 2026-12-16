// swift-tools-version: 5.9
import PackageDescription
let package = Package(name: "NagaTiltFixture", platforms: [.macOS(.v13)], targets: [
    .target(name: "TartarusCore"),
    .target(name: "TartarusApp", dependencies: ["TartarusCore"]),
    .testTarget(name: "TartarusAppTests", dependencies: ["TartarusApp"])
])
