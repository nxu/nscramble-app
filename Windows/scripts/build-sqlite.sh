#!/usr/bin/env bash
# Builds a static sqlite3.lib for GRDB on Windows from the official amalgamation, with the options GRDB
# expects there (FTS5, and WAL snapshots, which it only disables on Linux). Runs in WSL (driving the Windows
# MSVC toolchain through interop) or in Git Bash on Windows (CI).
#
# Output: Windows/.build/sqlite/include/sqlite3.h and Windows/.build/sqlite/lib/sqlite3.lib
set -euo pipefail
export MSYS_NO_PATHCONV=1

if command -v cygpath >/dev/null; then
    unixpath() { cygpath -au "$1"; }
    pypath() { cygpath -am "$1"; } # Windows Python: C:/... paths
    python="$(command -v python || command -v python3)" # python3 may be the Microsoft Store stub
else
    unixpath() { wslpath -u "$1"; }
    pypath() { echo "$1"; }
    python=python3
fi

version=3550000 # 3.55.0
year=2026
sha3=d1ae05ff834bde94ce8d795034d3727ea12fae09711b96703539ba580b824214 # SHA3-256 from sqlite.org/download.html

root="$(cd "$(dirname "$0")/.." && pwd)"
out="$root/.build/sqlite"
src="$out/src"

if [[ -f "$out/lib/sqlite3.lib" && "$(cat "$out/VERSION" 2>/dev/null)" == "$version" ]]; then
    echo "sqlite $version already built in $out"
    exit 0
fi

rm -rf "$out"
mkdir -p "$src" "$out/include" "$out/lib"

zip="$src/sqlite-amalgamation-$version.zip"
curl -fsSL -o "$zip" "https://sqlite.org/$year/sqlite-amalgamation-$version.zip"
actual="$("$python" -I -c 'import hashlib,sys; print(hashlib.sha3_256(open(sys.argv[1],"rb").read()).hexdigest())' "$(pypath "$zip")")"
if [[ "$actual" != "$sha3" ]]; then
    echo "checksum mismatch for $zip: got $actual" >&2
    exit 1
fi
"$python" -I -m zipfile -e "$(pypath "$zip")" "$(pypath "$src")"
amalgamation="$src/sqlite-amalgamation-$version"

vswhere="$(unixpath 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe')"
vs="$("$vswhere" -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | tr -d '\r')"
[[ -n "$vs" ]] || { echo "no Visual Studio with the x64 C++ tools found" >&2; exit 1; }

# /MD: the dynamic CRT, as Swift on Windows uses.
cat > "$amalgamation/build.bat" <<EOF
@echo off
call "$vs\\VC\\Auxiliary\\Build\\vcvars64.bat" >nul || exit /b 1
cl /nologo /c /O2 /MD /DSQLITE_ENABLE_FTS5 /DSQLITE_ENABLE_SNAPSHOT /DSQLITE_THREADSAFE=1 sqlite3.c || exit /b 1
lib /nologo /OUT:sqlite3.lib sqlite3.obj || exit /b 1
EOF
(cd "$amalgamation" && cmd.exe /c build.bat)

cp "$amalgamation/sqlite3.h" "$amalgamation/sqlite3ext.h" "$out/include/"
cp "$amalgamation/sqlite3.lib" "$out/lib/"
echo "$version" > "$out/VERSION"
echo "built sqlite $version in $out"
