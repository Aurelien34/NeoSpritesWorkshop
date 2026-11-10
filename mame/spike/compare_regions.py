"""Compares the regions dumped by the spike plugin with the ROM files of the
zips, and times the zip path (Q4).

Usage: python compare_regions.py <dump dir> <game> [mame exe] [roms dir]
ROM placement comes from `mame -listxml <game>` (region, offset, size, crc);
zip entries are matched by CRC (file names in the zips differ from MAME's).
-listxml does not expose the load flags: sprite ROMs with an odd/even offset
pair are assumed to be ROM_LOAD16_BYTE (one byte every two), which holds for
standard cartridges only.
"""
import subprocess
import sys
import time
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

LEAVES = {"sprites", "fixed", "fixedbios", "zoomy"}


def crc_index(zip_paths):
    index = {}
    for path in zip_paths:
        if path.exists():
            z = zipfile.ZipFile(path)
            for info in z.infolist():
                index.setdefault(f"{info.CRC:08x}", (z, info))
    return index


def main(dump_dir: str, game: str, mame: str = r"C:\MameNew\Mame.exe", roms_dir: str = r"C:\MameNew\roms") -> int:
    dump = Path(dump_dir)
    xml = subprocess.run([mame, "-listxml", game], capture_output=True, check=True).stdout
    machines = {m.get("name"): m for m in ET.fromstring(xml).iter("machine")}
    machine = machines[game]
    chain = [game] + [n for n in (machine.get("cloneof"), machine.get("romof")) if n]
    if "neogeo" not in chain:
        chain.append("neogeo")
    t0 = time.perf_counter()
    index = crc_index([Path(roms_dir) / f"{n}.zip" for n in dict.fromkeys(chain)])
    regions = {}
    for rom in machine.iter("rom"):
        leaf = rom.get("region", "").split(":")[-1]
        if leaf not in LEAVES or rom.get("status") == "nodump":
            continue
        z, info = index[rom.get("crc")]
        data = z.read(info)
        offset = int(rom.get("offset"), 16)
        region = regions.setdefault(leaf, bytearray())
        if leaf == "sprites":
            # ROM_LOAD16_BYTE: odd offset -> odd bytes
            end = (offset & ~1) + 2 * len(data)
            if len(region) < end:
                region.extend(b"\0" * (end - len(region)))
            region[offset:offset + 2 * len(data):2] = data
        else:
            if len(region) < offset + len(data):
                region.extend(b"\0" * (offset + len(data) - len(region)))
            region[offset:offset + len(data)] = data
    t1 = time.perf_counter()
    print(f"zip path: {', '.join(f'{k} {len(v)} bytes' for k, v in regions.items())} rebuilt in {t1 - t0:.3f} s")
    ok = True
    for leaf, data in regions.items():
        dumped = dump.joinpath(f"{leaf}.bin").read_bytes()
        same = dumped == bytes(data)
        ok &= same
        print(f"  {leaf}: {'identical to the zip files' if same else f'DIFFERENT (dump {len(dumped)}, zip {len(data)})'}")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main(*sys.argv[1:]))
