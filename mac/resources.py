"""Use only data blocks, never execute the Windows application on a Mac."""
from pathlib import Path
from hashlib import sha256
from zipfile import ZipFile
import argparse
import struct
import zlib

BUNDLE = "0b12bfe4c6648218f5a1d6a852d7f604984b57a5b5237eb4311e83807be05ee4"
CACHE = {
    "motion.dat": (b"KLT3", 141968605, "6e0f9467197fe9f18ecdadcb5d47b1c291176b57718a03590dddaa4f35252b76"),
    "stars.dat": (b"KSH1", 24608, "d4ee3cf5541f17a086b729dfcab0c9623b31251cb13edf634b541903b6943d74"),
}


def unpack(archive):
    if sha256(archive.read_bytes()).hexdigest() != BUNDLE:
        raise ValueError("Expected the original Kalton-Windows-x64.zip from v1.0.0")
    with ZipFile(archive) as zip_file:
        exe = zip_file.read("Kalton/Kalton.exe")
    for name, (signature, size, digest) in CACHE.items():
        # Managed manifest resources are prefixed by a little-endian byte length.
        prefix = struct.pack("<I", size) + signature
        start = exe.index(prefix) + 4
        data = exe[start:start+size]
        if sha256(data).hexdigest() != digest:
            raise ValueError("Mismatched animation resource: " + name)
        yield name, data


def chunk(name, data):
    return (struct.pack(">I", len(data)) + name + data +
            struct.pack(">I", zlib.crc32(name + data)))


def export_icon(motion):
    # Export the first front-facing pose in a square, with real alpha.
    with motion.open("rb") as f:
        fmt, w, h, tracks, frames, top, bottom, size = struct.unpack("<4s7I", f.read(32))
        if (fmt, w, h, tracks, frames) != (b"KLT3", 192, 244, 27, 576):
            raise ValueError("Unsupported motion format")
        pixels = zlib.decompress(f.read(size), -15)
    if len(pixels) != 4*w*h or not 0 <= top < bottom < h:
        raise ValueError("Malformed front pose")
    rows = bytearray()
    side = max(w, bottom-top+1) + 22
    for j in range(side):
        y = j + (top + bottom + 1 - side)//2
        rows.append(0)
        for col in range(side):
            x = col - (side-w)//2
            if 0 <= x < w and 0 <= y < h:
                b, g, r, a = struct.unpack_from("4B", pixels, (y*w+x)*4)
                if a:
                    rows.extend(((v*255 + a//2)//a for v in (r,g,b)))
                    rows.append(a)
                    continue
            rows.extend(b"\0"*4)
    header = struct.pack(">2I5B", side, side, 8, 6, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) +
            chunk(b"IDAT", zlib.compress(rows)) + chunk(b"IEND", b""))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--archive", type=Path)
    source.add_argument("--local", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    entries = unpack(args.archive) if args.archive else (
        (name, (args.local/name).read_bytes()) for name in CACHE)
    for name, data in entries:
        (args.output/name).write_bytes(data)
        print(name, len(data), sha256(data).hexdigest())
    (args.output/"AppIcon.png").write_bytes(export_icon(args.output/"motion.dat"))
