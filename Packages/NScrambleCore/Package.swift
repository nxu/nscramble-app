// swift-tools-version: 6.2
import PackageDescription

// The C API the Windows app (Windows/) calls: a DLL with the other packages linked in statically.
let package = Package(
    name: "NScrambleCore",
    platforms: [.macOS(.v26), .iOS(.v26)],
    products: [
        .library(name: "NScrambleCore", type: .dynamic, targets: ["NScrambleCore"]),
    ],
    dependencies: [
        .package(path: "../ScrambleKit"),
        .package(path: "../StatsKit"),
        .package(path: "../Storage"),
        .package(path: "../TimerKit"),
    ],
    targets: [
        .target(name: "NScrambleCore", dependencies: ["ScrambleKit", "StatsKit", "Storage", "TimerKit"]),
        .testTarget(name: "NScrambleCoreTests", dependencies: ["NScrambleCore"]),
    ]
)
