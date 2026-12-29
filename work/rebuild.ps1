# Run from the directory containing work. Bake local artwork before compiling a fresh checkout.
param([switch]$RegenerateMotion,[switch]$Test)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if($RegenerateMotion){
        python work/restore/check_assets.py
        if($LASTEXITCODE -ne 0){throw "Artwork check failed"}
        python work/restore/turn.py
        if($LASTEXITCODE -ne 0){throw "Rotation compile failed"}
        python work/restore/bake.py
        if($LASTEXITCODE -ne 0){throw "Pose compile failed"}
        python work/restore/verify.py
        if($LASTEXITCODE -ne 0){throw "Motion validation failed"}
    }
    if(!(Test-Path work/live/motion.dat) -or !(Test-Path work/live/stars.dat)){
        throw "Missing motion cache. Run .\work\rebuild.ps1 -RegenerateMotion first."
    }
    & .\work\build.ps1
    if($LASTEXITCODE -ne 0){throw "Build failed"}
    if($Test){
        & .\work\restore\interaction-test.ps1
        if($LASTEXITCODE -ne 0){throw "Interaction test failed"}
        python work/test.py
        if($LASTEXITCODE -ne 0){throw "Task and quota tests failed"}
        python work/alerts/signal-test.py
        if($LASTEXITCODE -ne 0){throw "Hook test failed"}
        & .\work\test-link.ps1
        if($LASTEXITCODE -ne 0){throw "Window tests failed"}
    }
} finally {Pop-Location}
