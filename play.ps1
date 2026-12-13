param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [switch]$Editor,
    [switch]$SkipBuild
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$exe  = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
if (-not (Test-Path $exe)) { throw "Godot exe not found: $exe" }
if (-not $SkipBuild) {
    Push-Location $Root
    try {
        & dotnet build 2>&1 | Select-Object -Last 6 | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Build failed." }
    } finally { Pop-Location }
}
if ($Editor) {
    Start-Process -FilePath $exe -ArgumentList @("--editor", "--path", "`"$Root`"")
} else {
    Start-Process -FilePath $exe -ArgumentList @("--path", "`"$Root`"") -Wait -NoNewWindow
}