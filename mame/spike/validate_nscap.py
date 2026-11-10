"""Validates .nscap files written by the T02 spike plugin.

Usage: python validate_nscap.py <file.nscap>... [--extract-snap DIR]
Checks the header, the chunk list and the VRAM/PALR sizes of
docs/plan/reference/capture-format.md, prints META/REGS and a few sanity
statistics (visible sprites, fix map, palette usage).
"""
import json
import struct
import sys
from pathlib import Path

VRAM_WORDS = 0x8800
PALETTE_WORDS = 0x2000


def read_chunks(data: bytes):
    magic, version, reserved, count = struct.unpack_from("<8sHHI", data, 0)
    assert magic == b"NSCAP\0\0\0", f"bad magic {magic!r}"
    assert version == 1 and reserved == 0, (version, reserved)
    chunks, pos = [], 16
    for _ in range(count):
        fourcc, length = struct.unpack_from("<4sI", data, pos)
        chunks.append((fourcc.decode("ascii"), data[pos + 8: pos + 8 + length]))
        pos += 8 + length
    assert pos == len(data), f"trailing bytes: {len(data) - pos}"
    return chunks


def validate(path: Path, snap_dir: Path | None) -> None:
    data = path.read_bytes()
    chunks = dict(read_chunks(data))
    print(f"{path.name}: {len(data)} bytes, chunks {list(chunks)}")
    for required in ("META", "VRAM", "PALR", "REGS"):
        assert required in chunks, f"missing {required}"
    vram = struct.unpack(f"<{VRAM_WORDS}H", chunks["VRAM"])
    palr = struct.unpack(f"<{PALETTE_WORDS}H", chunks["PALR"])
    assert len(chunks["VRAM"]) == VRAM_WORDS * 2 and len(chunks["PALR"]) == PALETTE_WORDS * 2
    meta = json.loads(chunks["META"])
    regs = json.loads(chunks["REGS"])
    print("  META", meta)
    print("  REGS", regs)
    # Sprites with a non-zero height (SCB3 bits 5-0) or sticky (bit 6).
    scb3 = vram[0x8200:0x8400]
    shown = sum(1 for s in range(1, 381) if scb3[s] & 0x3F or scb3[s] & 0x40)
    fix = vram[0x7000:0x7500]
    fix_tiles = len({w & 0x0FFF for w in fix})
    bank = regs["paletteBank"]
    active = palr[bank * 0x1000:(bank + 1) * 0x1000]
    other = palr[(1 - bank) * 0x1000:(2 - bank) * 0x1000]
    print(f"  sprites with height or sticky (1..380): {shown}; distinct fix tiles: {fix_tiles}; "
          f"non-zero colours active bank: {sum(1 for c in active if c)}, other bank: {sum(1 for c in other if c)}; "
          f"backdrop {active[0xFFF]:04X}")
    if "SNAP" in chunks:
        png = chunks["SNAP"]
        assert png[:8] == b"\x89PNG\r\n\x1a\n", "SNAP is not a PNG"
        width, height = struct.unpack(">II", png[16:24])
        print(f"  SNAP png {width}x{height}, {len(png)} bytes")
        if snap_dir:
            snap_dir.mkdir(parents=True, exist_ok=True)
            (snap_dir / (path.stem + ".png")).write_bytes(png)


def main(argv: list[str]) -> int:
    snap_dir = None
    if "--extract-snap" in argv:
        i = argv.index("--extract-snap")
        snap_dir = Path(argv[i + 1])
        del argv[i:i + 2]
    for name in argv:
        validate(Path(name), snap_dir)
    print("OK")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
