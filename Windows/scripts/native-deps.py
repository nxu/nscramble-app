"""Copies the DLLs an app folder needs but doesn't contain from the given runtime folders, transitively.

Usage: native-deps.py APP_DIR SYSTEM32_DIR RUNTIME_DIR...

Reads every DLL and EXE's import and delay-import tables (enough of the PE format for that, so no Visual
Studio prompt is needed). A missing DLL is copied from the first runtime folder that has it; otherwise it must
be a Windows one (an API set, or in System32). The Visual C++ runtime counts as missing even though System32
usually has it: it isn't part of Windows, so it ships with the app. Fails if anything can't be found.
"""

import shutil
import struct
import sys
from pathlib import Path

# Visual C++ runtime DLLs: present on most machines, but only via a separately installed redistributable.
VC_RUNTIME_PREFIXES = ("vcruntime140", "msvcp140", "concrt140", "vccorlib140")


def imports(path: Path) -> set[str]:
    data = path.read_bytes()
    if data[:2] != b"MZ":
        return set()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    if data[pe : pe + 4] != b"PE\0\0":
        return set()
    section_count, optional_size = struct.unpack_from("<H", data, pe + 6)[0], struct.unpack_from("<H", data, pe + 20)[0]
    optional = pe + 24
    magic = struct.unpack_from("<H", data, optional)[0]
    directories = optional + (112 if magic == 0x20B else 96)
    sections = [
        struct.unpack_from("<IIII", data, s + 8)  # VirtualSize, VirtualAddress, SizeOfRawData, PointerToRawData
        for s in range(optional + optional_size, optional + optional_size + 40 * section_count, 40)
    ]

    def offset(rva: int) -> int | None:
        for virtual_size, address, raw_size, raw in sections:
            if address <= rva < address + max(virtual_size, raw_size):
                return raw + rva - address
        return None

    def name_at(rva: int) -> str:
        start = offset(rva)
        return data[start : data.index(b"\0", start)].decode("ascii").lower()

    names = set()
    # Import table (directory 1): 20-byte descriptors, name RVA at +12. Delay imports (13): 32 bytes, name at +4.
    for index, size, name_field in ((1, 20, 12), (13, 32, 4)):
        rva = struct.unpack_from("<I", data, directories + 8 * index)[0]
        position = offset(rva) if rva else None
        while position is not None:
            descriptor = data[position : position + size]
            if len(descriptor) < size or not any(descriptor):
                break
            names.add(name_at(struct.unpack_from("<I", descriptor, name_field)[0]))
            position += size
    return names


def main() -> int:
    app, system32, runtimes = Path(sys.argv[1]), Path(sys.argv[2]), [Path(p) for p in sys.argv[3:]]
    present = {p.name.lower() for p in app.iterdir()}
    # File names as the runtime folders spell them (imports are compared case-insensitively).
    available = {p.name.lower(): p for r in reversed(runtimes) for p in r.iterdir() if p.is_file()}
    pending = [p for p in app.iterdir() if p.suffix.lower() in (".dll", ".exe")]
    copied, missing = [], set()
    while pending:
        for name in sorted(imports(pending.pop())):
            if name in present:
                continue
            source = available.get(name)
            if source is not None:
                shutil.copy2(source, app / source.name)
                present.add(name)
                copied.append(source.name)
                pending.append(app / source.name)
            elif not (name.startswith(("api-ms-", "ext-ms-")) or
                      ((system32 / name).is_file() and not name.startswith(VC_RUNTIME_PREFIXES))):
                missing.add(name)
    for name in sorted(copied, key=str.lower):
        print(f"bundled {name}")
    if missing:
        print("not found anywhere: " + ", ".join(sorted(missing)), file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
