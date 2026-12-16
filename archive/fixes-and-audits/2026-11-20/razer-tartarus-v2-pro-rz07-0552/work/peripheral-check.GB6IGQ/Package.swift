// swift-tools-version: 5.9
import PackageDescription
let package = Package(
    name: "CoreCheck",
    platforms: [.macOS(.v13)],
    targets: [.target(name: "TartarusCore"), .executableTarget(name: "CoreCheck", dependencies: ["TartarusCore"])]
)
