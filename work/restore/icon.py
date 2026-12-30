"""Export the front pose of the local motion cache as a Windows application icon."""
from pathlib import Path
import struct
import zlib
from PIL import Image


def export_icon(folder):
    with (folder / 'motion.dat').open('rb') as stream:
        magic, width, height, tracks, frames, top, foot, size = struct.unpack(
            '<4s7i', stream.read(32))
        if (magic, width, height, tracks, frames) != (b'KLT3', 192, 244, 27, 576):
            raise ValueError('Unexpected motion cache')
        raw = zlib.decompress(stream.read(size), -15)
    # Frames use premultiplied BGRA. Undo premultiplication before ICO encoding.
    b, g, r, a = Image.frombytes('RGBa', (width, height), raw).split()
    art = Image.merge('RGBa', (r, g, b, a)).convert('RGBA')
    art = art.crop(art.getbbox())
    art.thumbnail((244, 244), Image.Resampling.LANCZOS)
    edge = max(art.size) + 6
    icon = Image.new('RGBA', (edge, edge))
    icon.paste(art, ((edge - art.width) // 2, (edge - art.height) // 2))
    icon = icon.resize((256, 256), Image.Resampling.LANCZOS)
    icon.save(folder / 'Kalton.ico', sizes=[(n, n) for n in (16, 24, 32, 48, 64, 128, 256)])


if __name__ == '__main__':
    export_icon(Path(__file__).resolve().parents[1] / 'live')
