# Play-LowEnd.ps1 - runs the game with the lightweight OpenGL (Compatibility) renderer
param([string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64")
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$exe = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
Push-Location $Root
try { & dotnet build 2>&1 | Select-Object -Last 4 | Out-Host } finally { Pop-Location }
Start-Process -FilePath $exe -ArgumentList @("--rendering-method", "gl_compatibility", "--rendering-driver", "opengl3", "--path", "`"$Root`"") -Wait -NoNewWindow