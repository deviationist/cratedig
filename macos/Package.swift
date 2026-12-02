// swift-tools-version:5.10
//
// The Mac app: a window and a menu bar item around the same server the Docker image runs. It starts the server as its
// own child process under the desktop profile, logs the window in, and stops the server when it quits. See
// docs/desktop-app-plan.md; bin/build-macos puts it together with the server and ffmpeg into cratedig.app.

import PackageDescription

let package = Package(
    name: "cratedig",
    platforms: [.macOS(.v14)],
    dependencies: [
        // updates: an appcast and signed archives on GitHub Releases (MIT); pinned, and in step with the tools
        // bin/release-macos downloads to sign updates
        .package(url: "https://github.com/sparkle-project/Sparkle", exact: "2.10.1"),
    ],
    targets: [
        .executableTarget(
            name: "cratedig",
            dependencies: [.product(name: "Sparkle", package: "Sparkle")],
            path: "Sources/cratedig",
            linkerSettings: [
                // the framework travels in the app, in Contents/Frameworks
                .unsafeFlags(["-Xlinker", "-rpath", "-Xlinker", "@executable_path/../Frameworks"]),
            ]
        ),
    ]
)
