$ErrorActionPreference="Stop"
$fw="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("PresentationCore","PresentationFramework","WindowsBase") | ForEach-Object {"/r:$fw\WPF\$_.dll"}
& "$fw\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /main:Interactions /out:work\restore\CompanionTests.exe /r:System.Xaml.dll /r:Microsoft.CSharp.dll @refs /resource:work\live\motion.dat,motion.dat /resource:work\live\stars.dat,stars.dat work\live\Kalton.cs work\live\KaltonLink.cs work\live\Motion.cs work\live\Signals.cs work\live\Alerts.cs work\live\Companion.cs /r:System.Web.Extensions.dll work\restore\Interactions.cs
if($LASTEXITCODE -ne 0){exit 1}
& .\work\restore\CompanionTests.exe
exit $LASTEXITCODE
