#!/usr/bin/env bash
# Builds the Windows app as a zip that runs without anything installed: .NET and the Windows App SDK are
# bundled (self-contained), and so are the Swift runtime DLLs NScrambleCore.dll loads. Expects `just win-core`
# to have staged a release NScrambleCore.dll. Runs in WSL or Git Bash (CI).
#
# Usage: package.sh VERSION [BUILD]   e.g. package.sh 1.2.3-beta.1 42
# Output: dist/NScramble-VERSION-windows-x64.zip, with an NScramble-VERSION-windows-x64 folder inside.
set -euo pipefail
export MSYS_NO_PATHCONV=1

version="$1"
build="${2:-1}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
name="NScramble-$version-windows-x64"
stage="$root/Windows/.build/package/$name"

if command -v cygpath >/dev/null; then
    winpath() { cygpath -aw "$1"; }
    pypath() { cygpath -am "$1"; } # Windows Python: C:/... paths
    unixpath() { cygpath -au "$1"; }
    python="$(command -v python || command -v python3)" # python3 may be the Microsoft Store stub
else
    winpath() { wslpath -w "$1"; }
    pypath() { echo "$1"; }
    unixpath() { wslpath -u "$1"; }
    python=python3
fi

# The Swift runtime folder: wherever swiftCore.dll is on PATH (the Swift installer puts it there).
runtime=""
IFS=: read -ra dirs <<<"$PATH"
for dir in "${dirs[@]}"; do
    if [[ -f "$dir/swiftCore.dll" ]]; then
        runtime="$dir"
        break
    fi
done
[[ -n "$runtime" ]] || { echo "no Swift runtime (swiftCore.dll) on PATH" >&2; exit 1; }

# Windows file versions are four numbers: 1.2.3-beta.1 + build 42 -> 1.2.3.42.
numeric="$(echo "$version" | cut -d- -f1)"
[[ "$numeric" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "version must start with MAJOR.MINOR.PATCH: $version" >&2; exit 1; }

rm -rf "$stage"
dotnet.exe publish "$(winpath "$root/Windows/NScramble/NScramble.csproj")" \
    -c Release -p:Platform=x64 -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true \
    -p:Version="$version" -p:FileVersion="$numeric.$build" -p:AssemblyVersion="$numeric.0" \
    -o "$(winpath "$stage")"

"$python" -I "$(pypath "$root/Windows/scripts/native-deps.py")" \
    "$(pypath "$stage")" "$(pypath "$(unixpath 'C:\Windows\System32')")" "$(pypath "$runtime")"
# Debug info stays out of the zip: the .NET symbol files, and the DWARF sections in the Swift core
# (~10 MB; dev builds keep them).
find "$stage" -maxdepth 1 -name '*.pdb' -delete
llvm-strip.exe --strip-debug "$(winpath "$stage/NScrambleCore.dll")"

mkdir -p "$root/dist"
rm -f "$root/dist/$name.zip"
(cd "$(dirname "$stage")" && "$python" -I -m zipfile -c "$(pypath "$root/dist/$name.zip")" "$name")
echo "packaged dist/$name.zip ($(du -sh "$stage" | cut -f1) unpacked)"
