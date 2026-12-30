"""Package only the three built binaries, quick start and license."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile


def package():
    work = Path(__file__).resolve().parent
    target = work.parent / 'outputs'
    target.mkdir(exist_ok=True)
    path = target / 'Kalton-Windows-x64.zip'
    programs = ('Kalton.exe', 'KaltonLink.exe', 'KaltonNotice.exe')
    for name in programs:
        if not (work/'live'/name).is_file():
            raise FileNotFoundError(f'Build the Windows application first. Missing {name}')
    instructions = (work/'portable.txt').read_text(encoding='utf-8-sig')
    with ZipFile(path, 'w', ZIP_DEFLATED, compresslevel=3) as bundle:
        for name in programs:
            bundle.write(work/'live'/name, 'Kalton/'+name)
        bundle.write(work.parent/'LICENSE', 'Kalton/LICENSE.txt')
        bundle.writestr('Kalton/使用说明.txt', instructions.replace('\n', '\r\n').encode('utf-8-sig'))
    with ZipFile(path) as bundle:
        if bundle.testzip() is not None:
            raise ValueError('ZIP integrity check failed')
    digest = sha256(path.read_bytes()).hexdigest()
    line = f'{digest}  {path.name}\n'
    path.with_suffix('.zip.sha256').write_text(line, encoding='ascii', newline='\n')
    print(line.strip())


if __name__ == '__main__':
    package()
