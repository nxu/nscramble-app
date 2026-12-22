packages := "NScrambleCore ScrambleKit StatsKit Storage TimerKit"
ipad := "iPad (A16)"
iphone := "iPhone 17"
bundle_id := "hu.nxu.nscramble"

# Windows recipes run in WSL (driving the Windows tools through interop) or in Git Bash on Windows (CI).
win_path := if os() == "windows" { "cygpath -aw" } else { "wslpath -aw" }
unix_path := if os() == "windows" { "cygpath -au" } else { "wslpath -au" }
# Git Bash would otherwise rewrite arguments such as /LIBPATH:... as paths.
export MSYS_NO_PATHCONV := "1"

default:
    @just --list

# Run all Swift package tests
test:
    #!/usr/bin/env bash
    set -euo pipefail
    for p in {{packages}}; do
        echo "== $p"
        (cd Packages/$p && swift test)
    done

# Windows: build the static SQLite GRDB links against
win-sqlite:
    Windows/scripts/build-sqlite.sh

# Windows: run all Swift package tests with the Windows toolchain
win-test: win-sqlite
    #!/usr/bin/env bash
    set -euo pipefail
    sqlite="$({{win_path}} Windows/.build/sqlite)"
    for p in {{packages}}; do
        echo "== $p"
        (cd Packages/$p && swift.exe test -Xcc "-I$sqlite\\include" -Xlinker "/LIBPATH:$sqlite\\lib")
    done

# Windows: build the Swift core DLL (Packages/NScrambleCore) and stage it for the app
win-core config="release": win-sqlite
    #!/usr/bin/env bash
    set -euo pipefail
    sqlite="$({{win_path}} Windows/.build/sqlite)"
    cd Packages/NScrambleCore
    swift.exe build -c {{config}} --product NScrambleCore -Xcc "-I$sqlite\\include" -Xlinker "/LIBPATH:$sqlite\\lib"
    bin="$({{unix_path}} "$(swift.exe build -c {{config}} --show-bin-path | tr -d '\r')")"
    mkdir -p ../../Windows/.build/native
    cp "$bin/NScrambleCore.dll" ../../Windows/.build/native/

# Windows: end-to-end check of the core DLL from C#; pass a sync server to include sync
# (e.g. `just win-check http://127.0.0.1:8788 dev-key-0123456789` with nscramble-server's `just run`)
win-check url="" key="": win-core
    dotnet.exe run --project "$({{win_path}} Windows/NScramble.Check/NScramble.Check.csproj)" -p:Platform=x64 -- {{url}} {{key}}

# Windows: build the WinUI app
win-build config="Debug": win-core
    dotnet.exe build "$({{win_path}} Windows/NScramble/NScramble.csproj)" -c {{config}} -p:Platform=x64

# Windows: build and launch the WinUI app
win-run config="Debug": (win-build config)
    @# Start-Process detaches fully; through WSL interop, `&` or `cmd /c start` keep the recipe waiting on the app.
    powershell.exe -NoProfile -Command "Start-Process -FilePath '$({{win_path}} Windows/NScramble/bin/x64/{{config}}/net10.0-windows10.0.22621.0/win-x64/NScramble.exe)'"

# Windows: release build as a self-contained zip in dist/ (e.g. `just win-package 1.2.3 42`)
win-package version build="1": (win-core "release")
    Windows/scripts/package.sh {{version}} {{build}}

# Regenerate the cubing.js reference fixture used by ScrambleKit tests
cubingjs-fixture:
    cd scripts/cubingjs-fixture && bun install && bun generate.ts

# Redraw the app icon (scripts/app-icon.swift) into the asset catalog
app-icon:
    swift scripts/app-icon.swift App/Resources/Assets.xcassets/AppIcon.appiconset

# Generate NScramble.xcodeproj from project.yml
project:
    xcodegen generate

# Build the app for macOS
build-mac: project
    xcodebuild -project NScramble.xcodeproj -scheme NScramble -destination 'platform=macOS' -derivedDataPath DerivedData build

# Build the app for the iPad simulator
build-ipad: project
    xcodebuild -project NScramble.xcodeproj -scheme NScramble -destination 'generic/platform=iOS Simulator' -derivedDataPath DerivedData build

# Release build of the Mac app, zipped into dist/ (e.g. `just package-mac 1.2.3 42`)
package-mac version build="1": project
    #!/usr/bin/env bash
    set -euo pipefail
    # CFBundleShortVersionString must be numeric: 1.2.3-beta.1 -> 1.2.3 (the file name keeps the full version).
    xcodebuild -project NScramble.xcodeproj -scheme NScramble -configuration Release \
        -destination 'generic/platform=macOS' -derivedDataPath DerivedData \
        MARKETING_VERSION="$(echo "{{version}}" | cut -d- -f1)" CURRENT_PROJECT_VERSION="{{build}}" build
    mkdir -p dist
    ditto -c -k --keepParent DerivedData/Build/Products/Release/NScramble.app "dist/NScramble-{{version}}-macos.zip"

# Release build of the iPhone/iPad app as an unsigned IPA in dist/ (e.g. `just package-ios 1.2.3 42`)
package-ios version build="1": project
    #!/usr/bin/env bash
    set -euo pipefail
    xcodebuild -project NScramble.xcodeproj -scheme NScramble -configuration Release \
        -destination 'generic/platform=iOS' -derivedDataPath DerivedData \
        MARKETING_VERSION="$(echo "{{version}}" | cut -d- -f1)" CURRENT_PROJECT_VERSION="{{build}}" \
        CODE_SIGNING_ALLOWED=NO build
    rm -rf dist/ipa && mkdir -p dist/ipa/Payload
    cp -R DerivedData/Build/Products/Release-iphoneos/NScramble.app dist/ipa/Payload/
    (cd dist/ipa && zip -qr "../NScramble-{{version}}-ios-unsigned.ipa" Payload)
    rm -rf dist/ipa

# Build and run the macOS app
run-mac: build-mac
    -osascript -e 'quit app "NScramble"' 2>/dev/null
    sleep 1
    @# Refresh Launch Services so the Dock picks up a changed icon.
    /System/Library/Frameworks/CoreServices.framework/Frameworks/LaunchServices.framework/Support/lsregister -f DerivedData/Build/Products/Debug/NScramble.app
    open DerivedData/Build/Products/Debug/NScramble.app

# Build and run the app on an iOS simulator (default: the iPad one)
run-sim device=ipad: build-ipad
    -xcrun simctl boot "{{device}}" 2>/dev/null
    @# Newer Xcodes replace Simulator.app with DeviceHub.app.
    dev="$(xcode-select -p)"; if [ -d "$dev/Applications/Simulator.app" ]; then open "$dev/Applications/Simulator.app"; else open "$dev/../Applications/DeviceHub.app"; fi
    xcrun simctl install "{{device}}" DerivedData/Build/Products/Debug-iphonesimulator/NScramble.app
    xcrun simctl launch --terminate-running-process "{{device}}" {{bundle_id}}

# Build and run the app on the iPhone simulator
run-iphone: (run-sim iphone)

# Build and run the app on the iPad simulator
run-ipad: (run-sim ipad)

# Build, install and launch on a connected iPhone/iPad. team: your Team ID; device: its UDID or name
# (see `xcrun devicectl list devices`). Registers the device with the team on first use.
run-device team device: project
    #!/usr/bin/env bash
    set -euo pipefail
    if [[ "{{device}}" =~ ^[0-9A-Fa-f-]{20,}$ ]]; then dest="platform=iOS,id={{device}}"; else dest="platform=iOS,name={{device}}"; fi
    xcodebuild -project NScramble.xcodeproj -scheme NScramble -configuration Debug \
        -destination "$dest" -derivedDataPath DerivedData \
        -allowProvisioningUpdates -allowProvisioningDeviceRegistration DEVELOPMENT_TEAM={{team}} build
    xcrun devicectl device install app --device "{{device}}" DerivedData/Build/Products/Debug-iphoneos/NScramble.app
    xcrun devicectl device process launch --device "{{device}}" {{bundle_id}}

# Open the project in Xcode
open: project
    open NScramble.xcodeproj
