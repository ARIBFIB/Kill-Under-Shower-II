# play.ps1 - Build + run the game directly (F5 jaisa)
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [switch]$Editor,      # editor kholna ho to: .\play.ps1 -Editor
    [switch]$SkipBuild    # build chhorna ho to: .\play.ps1 -SkipBuild
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$exe  = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"

if (-not (Test-Path $exe))                  { throw "Godot exe not found: $exe" }
if (-not (Test-Path "$Root\project.godot")) { throw "Run this from the project folder." }

if (-not $SkipBuild) {
    Write-Host "`n=== Building C# ===" -ForegroundColor Cyan
    Push-Location $Root
    try {
        & dotnet build 2>&1 | Select-Object -Last 6 | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Build failed. Fix the errors above first." }
    } finally { Pop-Location }
}

if ($Editor) {
    Write-Host "`n=== Opening Godot editor ===" -ForegroundColor Cyan
    Start-Process -FilePath $exe -ArgumentList @("--editor", "--path", "`"$Root`"")
} else {
    Write-Host "`n=== Running game (close the game window to return here) ===" -ForegroundColor Cyan
    Start-Process -FilePath $exe -ArgumentList @("--path", "`"$Root`"") -Wait -NoNewWindow
    Write-Host "Game closed." -ForegroundColor Green
}