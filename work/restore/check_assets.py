"""Validate artwork before generating either cache. No network access."""
from pathlib import Path
import hashlib
from PIL import Image

folder = Path(__file__).resolve().parents[2] / 'assets'
sources = [
    ('spin.gif', (170, 244), 48, '1f33a5b6735050125834451c72c17db12fc2864be66647beff7d60240b24ea9e'),
    ('nod.gif', (850, 850), 12, '2f6c5a1cded5b7b87d39b8e170b09f3aad36acb7fae683f53507d850d1a56590'),
]

def verify():
    errors = []
    for name, size, count, digest in sources:
        path = folder / name
        if not path.is_file():
            errors.append(f'Missing assets/{name}')
            continue
        with Image.open(path) as im:
            if im.format != 'GIF' or im.size != size or im.n_frames != count:
                errors.append(f'{name} requires {size[0]} x {size[1]}, {count} GIF frames')
                continue
        if hashlib.sha256(path.read_bytes()).hexdigest() != digest:
            print(f'{name}: different artwork. Check the landmarks and masks before baking.')
    if errors:
        raise SystemExit('\n'.join(errors + ['See assets/README.md for input requirements.']))

if __name__ == '__main__':
    verify()
