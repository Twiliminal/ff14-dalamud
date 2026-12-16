// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "TartarusMac",
    platforms: [.macOS(.v13)],
    products: [
        .executable(name: "tartarus", targets: ["Tartarus"]),
        .executable(name: "TartarusApp", targets: ["TartarusApp"])
    ],
    targets: [
        .target(name: "HIDUSB", linkerSettings: [.linkedFramework("IOKit"), .linkedFramework("CoreFoundation")]),
        .target(name: "TartarusCore"),
        .target(name: "TartarusHID"),
        .target(name: "TartarusRuntime", dependencies: ["HIDUSB", "TartarusCore"]),
        .executableTarget(name: "Tartarus", dependencies: ["TartarusCore", "TartarusHID", "TartarusRuntime"]),
        .executableTarget(name: "TartarusApp", dependencies: ["TartarusCore", "TartarusHID", "TartarusRuntime"]),
        .testTarget(name: "TartarusCoreTests", dependencies: ["TartarusCore", "HIDUSB"]),
        .testTarget(name: "TartarusAppTests", dependencies: ["TartarusApp"])
    ]
)
