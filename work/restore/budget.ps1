$fw="C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("PresentationCore","PresentationFramework","WindowsBase") | ForEach-Object {"/r:$fw\WPF\$_.dll"}
& "$fw\csc.exe" /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 /out:work\restore\Budget.exe /r:System.Xaml.dll @refs work\restore\Budget.cs
if($LASTEXITCODE -ne 0){exit 1}
& .\work\restore\Budget.exe work/live/Kalton.exe
exit $LASTEXITCODE
