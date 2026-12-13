# change8.ps1 - Tropical Ambiance + Rain Forest ki baqi files (grass steps, breeze, lightning, cicada, bush)
# Project root se:  powershell -ExecutionPolicy Bypass -File .\change8.ps1
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [string]$TropicalZip = "C:\Users\Dell 5590\Downloads\MSTR - Tropical Ambiance (Demo).zip",
    [string]$ForestZip = "C:\Users\Dell 5590\Downloads\Rain Forest SFX.zip"
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$Utf8 = New-Object System.Text.UTF8Encoding($false)
$sfxDir = Join-Path $Root "assets\audio\sfx"
$extra = Join-Path $Root "scripts\World\SfxExtra.cs"
$godot = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
foreach ($f in @($TropicalZip, $ForestZip, $godot, $extra)) {
    if (-not (Test-Path -LiteralPath $f)) { throw "File not found: $f" }
}
$marker = Join-Path $sfxDir "change8.txt"
if (Test-Path -LiteralPath $marker) { Write-Host "change8 pehle hi lag chuki hai."; return }

Write-Host "`n=== STEP 1: Code (din ki ambience badalti rahe) ===" -ForegroundColor Cyan
$code = [IO.File]::ReadAllText($extra)
$old = 'Toggle(_forest, night <= 0.6f && !rain);'
$pick = 'if (!_forest.Playing && _variants.TryGetValue("forest", out var fn)) _forest.Stream = _clips["forest" + GD.RandRange(1, fn)]; '
if (-not $code.Contains($pick)) {
    if (-not $code.Contains($old)) { throw "SfxExtra.cs mein anchor nahi mila." }
    [IO.File]::WriteAllText($extra, $code.Replace($old, $pick + $old), $Utf8)
}

Write-Host "`n=== STEP 2: Sounds ===" -ForegroundColor Cyan
if (-not ('WavFix' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Text;
public static class WavFix {
    // any PCM / float WAV -> 16-bit mono, max length, level matched
    public static void Run(string path, int maxSeconds) {
        byte[] b = File.ReadAllBytes(path);
        int pos = 12, fmt = 0, ch = 0, rate = 0, bits = 0, at = 0, len = 0;
        while (pos + 8 <= b.Length) {
            string id = Encoding.ASCII.GetString(b, pos, 4);
            int n = BitConverter.ToInt32(b, pos + 4);
            if (id == "fmt ") {
                fmt = BitConverter.ToUInt16(b, pos + 8); ch = BitConverter.ToUInt16(b, pos + 10);
                rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToUInt16(b, pos + 22);
                if (fmt == 65534) fmt = BitConverter.ToUInt16(b, pos + 32);
            } else if (id == "data") { at = pos + 8; len = Math.Min(n, b.Length - at); }
            pos += 8 + n + (n % 2);
        }
        if (at == 0 || bits < 16 || (fmt != 1 && fmt != 3)) throw new Exception("Unsupported WAV: " + path);
        int size = bits / 8, frame = size * ch;
        int count = Math.Min(len / frame, rate * maxSeconds);
        double[] mono = new double[count];
        double peak = 0.001;
        for (int i = 0; i < count; i++) {
            double sum = 0;
            for (int c = 0; c < ch; c++) {
                int o = at + i * frame + c * size;
                if (fmt == 3) sum += bits == 32 ? BitConverter.ToSingle(b, o) : BitConverter.ToDouble(b, o);
                else if (bits == 16) sum += BitConverter.ToInt16(b, o) / 32768.0;
                else if (bits == 24) sum += ((b[o] << 8 | b[o + 1] << 16 | b[o + 2] << 24) >> 8) / 8388608.0;
                else sum += BitConverter.ToInt32(b, o) / 2147483648.0;
            }
            mono[i] = sum / ch;
            peak = Math.Max(peak, Math.Abs(mono[i]));
        }
        using (var w = new BinaryWriter(File.Create(path))) {
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + count * 2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2);
            w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(count * 2);
            foreach (double s in mono) w.Write((short)(Math.Max(-1.0, Math.Min(1.0, s * 0.75 / peak)) * 32000));
        }
    }
}
'@
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$script:new = @()
function Get-Audio($zip) {
    @($zip.Entries | Where-Object { $_.FullName -match '\.(wav|ogg|mp3)$' -and $_.FullName -notmatch '__MACOSX' } | Sort-Object FullName)
}
function Save-Entry($e, [string]$name) {
    $dest = Join-Path $sfxDir ($name + [IO.Path]::GetExtension($e.Name).ToLower())
    [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $dest, $true)
    Remove-Item -LiteralPath "$dest.import" -ErrorAction SilentlyContinue
    if ($dest.EndsWith(".wav")) { [WavFix]::Run($dest, 45) }
    $script:new += $dest
    Write-Host "  OK  $(Split-Path $dest -Leaf) <- $($e.Name)"
}
# variant: agla khali number (step8, thunder2, forest2 ...)
function Add-Variant($e, [string]$slot) {
    $i = 1
    while (@(Get-ChildItem $sfxDir | Where-Object { $_.Name -match "^$slot$i\.(wav|ogg|mp3)$" }).Count -gt 0) { $i++ }
    Save-Entry $e "$slot$i"
}
function Set-Single($e, [string]$slot) {
    Get-ChildItem $sfxDir | Where-Object { $_.Name -match "^$slot\.(wav|ogg|mp3)(\.import)?$" } | Remove-Item -Force
    Save-Entry $e $slot
}

$zip = [IO.Compression.ZipFile]::OpenRead($ForestZip)
foreach ($e in Get-Audio $zip) {
    $n = $e.Name.ToLower()
    if ($n -match 'grass footstep short') { Add-Variant $e "step" }
    elseif ($n -match 'breeze') { Set-Single $e "wind" }
    elseif ($n -match 'lighting|lightning') { Add-Variant $e "thunder" }
    elseif ($n -match 'cicada') { Add-Variant $e "forest" }
    elseif ($n -match 'lurking') { Add-Variant $e "jump" }
    elseif ($n -match 'cricket long') { Set-Single $e "crickets" }
}
$zip.Dispose()

$zip = [IO.Compression.ZipFile]::OpenRead($TropicalZip)
$all = Get-Audio $zip
Write-Host "  Tropical pack mein $($all.Count) files:"
$all | ForEach-Object { Write-Host "    $($_.Name)" }
foreach ($e in $all) {
    $n = $e.Name.ToLower() -replace '[_\-]', ' '
    if ($n -match 'thunder|lightning') { Add-Variant $e "thunder" }
    elseif ($n -match 'rain(?! ?forest)') { Set-Single $e "rain" }
    elseif ($n -match 'river|stream|creek|waterfall|water') { Set-Single $e "water" }
    elseif ($n -match 'night') { Set-Single $e "crickets" }
    else { Add-Variant $e "forest" }
}
$zip.Dispose()
Set-Content -LiteralPath $marker -Value "done"

Write-Host "`n=== STEP 3: Build + import ===" -ForegroundColor Cyan
Push-Location $Root
try {
    & dotnet build
    if ($LASTEXITCODE -ne 0) { throw "Build failed. Errors bhejein." }
} finally { Pop-Location }
Start-Process -FilePath $godot -ArgumentList @("--headless", "--path", "`"$Root`"", "--import") -Wait -NoNewWindow
$bad = @($script:new | Where-Object {
    -not (Test-Path -LiteralPath "$_.import") -or (Select-String -LiteralPath "$_.import" -Pattern 'valid=false' -Quiet)
})
if ($bad.Count -gt 0) { throw "Import fail: $($bad -join ', ')" }
Write-Host "`nDONE. $($script:new.Count) sounds import ho gayi. Ab chalayein:  .\play.ps1" -ForegroundColor Green