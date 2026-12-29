"""Generate two original, geometric test inputs for a separate example build.

The beacon exercises the same rotation, notification, and cloth pipeline
without requiring any third-party art. It is not the character skin.
"""
from pathlib import Path
from math import cos, sin, pi
from PIL import Image, ImageDraw
from anchors import anchors


def beacon(i):
    # Use an indexed palette with a reserved transparent background.
    frame = Image.new('P', (170, 244), 0)
    colors = ('000000', '242937', '438c9d', 'd8efef', 'f4f1ec',
              'e68d3a', 'ffce64', '95dce0', '246075', 'fff7bd')
    frame.putpalette(b''.join(bytes.fromhex(color) for color in colors))
    d = ImageDraw.Draw(frame)
    p = anchors[i].astype(int).tolist()
    x, top = p[5]
    base = max(p[6][1], p[7][1]) - 15
    angle = 2 * pi * i / 24
    w = round(48 + 8 * abs(cos(angle)))
    for u, v in p[6:8]:
        d.rounded_rectangle((u-10, v-25, u+10, v), 7, 1)
    for u, v in p[:2]:
        d.line((x, top+33, u, v+10), 8, 8)
        d.ellipse((u-9, v, u+9, v+18), 6, 1, 2)
        d.ellipse((u-4, v+3, u+1, v+8), 9)
    d.rounded_rectangle((x-w, top-5, x+w, base), 34, 7, 1, 2)
    d.rounded_rectangle((x-w+3, top, x+w-3, top+62), 29, 3)
    d.polygon([(x-w+10, top+57), (x+w-10, top+57),
               (x+w+6, base-9), (x+w-5, base), (x-w+5, base),
               (x-w-6, base-9)], 2, 1, 2)
    d.rounded_rectangle((x-w-6, base-14, x+w+6, base), 7, 8, 1, 2)
    d.line((x-w, base-10, x+w, base-10), 7, 2)
    eyes = [(u,v) for u,v in p[2:4] if u]
    if eyes:
        cx = round(sum(u for u,v in eyes)/len(eyes))
        cy = round(sum(v for u,v in eyes)/len(eyes))
        half = 31 if len(eyes)==2 else 15
        d.rounded_rectangle((cx-half,cy-18,cx+half,cy+18), 14, 4, 8, 2)
        for u,v in eyes:
            d.ellipse((u-4, v-7, u+4, v+6), 1)
            d.ellipse((u-2, v-5, u, v-3), 4)
    else:
        for offset in (-8,0,8):
            d.rounded_rectangle((x-18,top+29+offset,x+18,top+32+offset), 2, 8)
    q = x+round(.78*w*sin(angle))
    d.ellipse((q-9,base-44,q+9,base-26), 5, 1, 2)
    d.ellipse((q-5,base-41,q+3,base-33), 6)
    return frame


def markers(i):
    # nodref reads the bounding box, crown heights and two eye components.
    phase = i*pi/6
    y = round(23*(1-cos(phase)) + 3*sin(phase))
    x = round(7*sin(phase))
    f = Image.new('L', (850,850), 255)
    d = ImageDraw.Draw(f)
    d.rectangle((68+x, 170+y, 781+x, 750), 144)
    for direction in (-1,1):
        cx = 425+x+direction*56
        d.ellipse((cx-15, 322+y, cx+15, 368+y), 12)
        px = 425+direction*147
        h = 82+round(.8*y+direction*5*sin(phase))
        d.rectangle((px,h,px+29,196+y), 94)
    return f


if __name__ == '__main__':
    folder = Path(__file__).resolve().parents[2]/'assets'
    folder.mkdir(exist_ok=True)
    if any((folder/name).exists() for name in ('spin.gif','nod.gif')):
        raise SystemExit('Existing art found. Use an empty example directory.')
    for name, factory, count in [('spin.gif',beacon,48), ('nod.gif',markers,12)]:
        frames = [factory(i) for i in range(count)]
        opts = dict(transparency=0) if factory is beacon else {}
        frames[0].save(folder/name, save_all=True, append_images=frames[1:],
                       optimize=False, duration=40, loop=0, disposal=2, **opts)
