from pathlib import Path
import os,shutil,json
here=Path(__file__).resolve().parent
home=Path(os.environ.get('CODEX_HOME',str(Path.home()/'.codex')))
folder=Path(os.environ['LOCALAPPDATA'])/'Programs'/'Kalton'
cfg=home/'hooks.json'
exe=folder/'KaltonNotice.exe'
src=here.parent/'live'/'KaltonNotice.exe'
assert src.is_file() and (folder/'Kalton.exe').is_file()
if exe.exists() and exe.read_bytes()!=src.read_bytes():raise RuntimeError('Different existing helper')
if cfg.exists():raise RuntimeError('A hooks file already exists; no settings overwritten')
cmd=exe.as_posix()
if any(ch in cmd for ch in ' &$|;()'):raise RuntimeError('Path needs explicit shell quoting')
definition={'hooks':{'PermissionRequest':[{'hooks':[{'type':'command','command':cmd,'timeout':3}]}]}}
if not exe.exists():shutil.copyfile(src,exe)
assert src.read_bytes()==exe.read_bytes()
with cfg.open('x',encoding='utf8') as f:json.dump(definition,f,ensure_ascii=False,indent=2);f.write('\n')
print('Installed notification helper. No permission decisions.')
