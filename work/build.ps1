param([switch]$LinkTest)
$ErrorActionPreference="Stop"
$fw="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("PresentationCore","PresentationFramework","WindowsBase") | ForEach-Object {"/r:$fw\WPF\$_.dll"}
$folder="work\live"
$options=@("/nologo","/target:winexe","/platform:x64","/optimize+","/codepage:65001")
if($LinkTest){
    $folder="work\link-test"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $options+="/define:LINK_TEST"
}
python work/restore/icon.py
if($LASTEXITCODE -ne 0){throw "Icon export failed"}
& "$fw\csc.exe" @options /define:NOTICE "/out:$folder\KaltonNotice.exe" /r:System.Web.Extensions.dll work\live\KaltonNotice.cs work\live\Version.cs
if($LASTEXITCODE -ne 0){exit 1}
& "$fw\csc.exe" @options /define:WATCHER "/out:$folder\KaltonLink.exe" work\live\KaltonLink.cs work\live\Version.cs
if($LASTEXITCODE -ne 0){exit 1}
& "$fw\csc.exe" @options "/out:$folder\Kalton.exe" /win32icon:work\live\Kalton.ico /r:System.Xaml.dll /r:Microsoft.CSharp.dll @refs /resource:work\live\motion.dat,motion.dat /resource:work\live\stars.dat,stars.dat work\live\Kalton.cs work\live\KaltonLink.cs work\live\Motion.cs work\live\Signals.cs work\live\Alerts.cs work\live\Companion.cs work\live\Version.cs /r:System.Web.Extensions.dll
if($LASTEXITCODE -ne 0){exit 1}
Write-Output "Built $folder\Kalton.exe, KaltonLink.exe and KaltonNotice.exe"
