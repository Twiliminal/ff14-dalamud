// swift-tools-version: 5.9
import PackageDescription
let package = Package(
    name: "LEDValidation",
    platforms: [.macOS(.v13)],
    targets: [
        .target(name: "TartarusApp"),
        .testTarget(name: "TartarusAppTests", dependencies: ["TartarusApp"])
    ]
)
