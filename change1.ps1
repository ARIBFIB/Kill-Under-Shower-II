# change4.ps1 - editor physics errors aur weapon shop warnings theek karta hai
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
if (-not (Test-Path (Join-Path $Root "project.godot"))) { throw "Script ko project root folder mein rakhein" }
$Utf8 = New-Object System.Text.UTF8Encoding($false)

$edits = @(
    @{ File = "scripts\Player\ThirdPersonPlayer.cs"
       Old  = "        if (!_started) return;`n        float d = (float)delta;`n`n        if (_groundPending)"
       New  = "        if (!_started || !_body.CanProcess()) return;   // change4: editor mein body band hoti hai`n        float d = (float)delta;`n`n        if (_groundPending)" },
    @{ File = "scripts\World\WeaponShop.cs"
       Old  = "            cont.RemoveChild(p.node);`n"
       New  = "            p.node.Owner = null;   // change4`n            cont.RemoveChild(p.node);`n" }
)

$files = @{}; $orig = @{}
foreach ($e in $edits) {
    $path = Join-Path $Root $e.File
    $orig[$path] = [IO.File]::ReadAllText($path)
    $text = $orig[$path].Replace("`r`n", "`n")
    if ($text.Contains($e.New)) { Write-Host "  pehle se: $($e.File)"; continue }
    if (-not $text.Contains($e.Old)) { throw "$($e.File): code match nahi hua. Koi file change nahi hui." }
    $text = $text.Replace($e.Old, $e.New)
    if ($orig[$path].Contains("`r`n")) { $text = $text.Replace("`n", "`r`n") }
    $files[$path] = $text
}
if ($files.Count -eq 0) { Write-Host "Sab pehle se laga hua hai"; return }

foreach ($p in $files.Keys) { [IO.File]::WriteAllText($p, $files[$p], $Utf8) }
Push-Location $Root
$ErrorActionPreference = "Continue"
& dotnet build KillUnderShowerII.sln
$code = $LASTEXITCODE
$ErrorActionPreference = "Stop"
Pop-Location
if ($code -ne 0) {
    foreach ($p in $files.Keys) { [IO.File]::WriteAllText($p, $orig[$p], $Utf8) }
    throw "Build fail hua, purani files wapas rakh di hain"
}
Write-Host "Done. Ab game chalayein." -ForegroundColor Green