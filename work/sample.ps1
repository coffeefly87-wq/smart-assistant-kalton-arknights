$ErrorActionPreference="Stop"
$p=Start-Process -WindowStyle Hidden -FilePath (Resolve-Path work/live/Kalton.exe) -ArgumentList '--render','work/alerts/samples' -Wait -PassThru
if($p.ExitCode -ne 0){throw 'Preview failed'}
python work/demo.py
