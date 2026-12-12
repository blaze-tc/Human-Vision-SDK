"""Check the load segments of Android arm64 shared libraries before packaging."""
import argparse
import struct
from pathlib import Path

MIN_PAGE = 16384
HEADER = struct.Struct("<16sHHIQQQIHHHHHH")
SEGMENT = struct.Struct("<IIQQQQQQ")


def check_arm64(path):
    with path.open("rb") as file:
        header = HEADER.unpack(file.read(HEADER.size))
        if header[0][:6] != b"\x7fELF\x02\x01" or header[1:3] != (3, 183):
            raise ValueError("expected ELF64 little-endian AArch64 shared library")
        offset, stride, count = header[5], header[9], header[10]
        if stride != SEGMENT.size or not count:
            raise ValueError("invalid program header table")
        file.seek(offset)
        loads = 0
        for _ in range(count):
            kind, flags, pos, addr, _, _, _, align = SEGMENT.unpack(file.read(stride))
            if kind != 1:
                continue
            loads += 1
            if align < MIN_PAGE or align & (align - 1) or (pos - addr) % align:
                raise ValueError(f"PT_LOAD {loads} requires 16 KB alignment (p_align={align})")
        if not loads:
            raise ValueError("missing PT_LOAD")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("libraries", nargs="+", type=Path)
    args = parser.parse_args()
    errors = 0
    for path in args.libraries:
        try:
            check_arm64(path)
        except (OSError, ValueError, struct.error) as exc:
            print(f"{path.name}: {exc}")
            errors += 1
    print(f"16 KB ELF alignment: {len(args.libraries)-errors}/{len(args.libraries)}")
    return int(bool(errors))


if __name__ == "__main__":
    raise SystemExit(main())
