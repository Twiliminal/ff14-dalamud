// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "TartarusCoreCheck",
    targets: [
        .target(name: "TartarusCore"),
        .testTarget(name: "TartarusCoreTests", dependencies: ["TartarusCore"])
    ]
)
