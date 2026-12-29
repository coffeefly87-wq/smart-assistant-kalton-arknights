$ErrorActionPreference="Stop"
& "$PSScriptRoot/build.ps1" -LinkTest
if($LASTEXITCODE -ne 0){exit 1}
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /out:work\link-test\KaltonMockHost.exe /r:System.Windows.Forms.dll work\MockHost.cs
if($LASTEXITCODE -ne 0){exit 1}
& .\work\link-test\KaltonMockHost.exe
if($LASTEXITCODE -ne 0){exit 1}
