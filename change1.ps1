# change7.ps1 - Rain Forest SFX pack add karna + paani ki ghalat sound theek karna
# Project root se:  powershell -ExecutionPolicy Bypass -File .\change7.ps1
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [string]$PackZip = "C:\Users\Dell 5590\Downloads\Rain Forest SFX.zip"
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$sfxDir = Join-Path $Root "assets\audio\sfx"
$godot = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
foreach ($f in @($PackZip, $godot, (Join-Path $Root "scripts\World\SfxNature.cs"))) {
    if (-not (Test-Path -LiteralPath $f)) { throw "File not found: $f (change6 pehle chalayein)" }
}

Write-Host "`n=== STEP 1: Rain Forest sounds ===" -ForegroundColor Cyan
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
$zip = [IO.Compression.ZipFile]::OpenRead($PackZip)
$all = @($zip.Entries | Where-Object { $_.FullName -match '\.(wav|ogg|mp3)$' -and $_.FullName -notmatch '__MACOSX' } | Sort-Object FullName)
Write-Host "  Pack mein $($all.Count) files:"
$all | ForEach-Object { Write-Host "    $($_.Name)" }
$used = @{}
$script:new = @()
function Take([string]$slot, [string]$pattern, [int]$max) {
    $hits = @($all | Where-Object { -not $used[$_.FullName] -and ($_.Name.ToLower() -replace '[_\-]', ' ') -match $pattern } | Select-Object -First $max)
    if ($hits.Count -eq 0) { Write-Host "  SKIP $slot (pack mein nahi)" -ForegroundColor Yellow; return }
    Get-ChildItem $sfxDir | Where-Object { $_.Name -match "^$slot\d*\.(wav|ogg|mp3)(\.import)?$" } | Remove-Item -Force
    for ($i = 0; $i -lt $hits.Count; $i++) {
        $e = $hits[$i]
        $used[$e.FullName] = $true
        $num = if ($max -gt 1 -or $slot -eq "forest") { $i + 1 } else { "" }
        $dest = Join-Path $sfxDir ("$slot$num" + [IO.Path]::GetExtension($e.Name).ToLower())
        [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $dest, $true)
        if ($dest.EndsWith(".wav")) { [WavFix]::Run($dest, 45) }
        $script:new += $dest
        Write-Host "  OK  $(Split-Path $dest -Leaf) <- $($e.Name)"
    }
}
# change6 ne cave ki tapakti boondon ko darya bana diya tha
$marker = Join-Path $sfxDir "change7.txt"
if (-not (Test-Path -LiteralPath $marker)) {
    Remove-Item (Join-Path $sfxDir "water.wav*") -ErrorAction SilentlyContinue
}
Take "thunder"  'thunder' 3
Take "frog"     'frog|toad' 2
Take "owl"      '\bowl' 2
Take "crickets" 'cricket|insect|night' 1
Take "water"    'river|stream|brook|creek|waterfall' 1
Take "wind"     '\bwind' 1
Take "rain"     'rain(?! ?forest)|shower|drizzle|downpour' 1
Take "forest"   'bird|chirp|forest|jungle|ambien' 1
$zip.Dispose()

Write-Host "`n=== STEP 2: Darya / hawa (agar pack mein nahi) ===" -ForegroundColor Cyan
$rate = 22050
$rng = New-Object Random 7
# Part: start(s), length(s), freqFrom, freqTo, toneVol, noiseVol, noiseSmooth(0..0.99), decay
function New-Sound([string]$name, [object[]]$parts, [switch]$Loop) {
    if (Get-ChildItem $sfxDir -Filter "$name.*" | Where-Object { $_.Extension -match '^\.(wav|ogg|mp3)$' }) {
        Write-Host "  KEEP  $name"; return
    }
    $total = 0.0
    foreach ($p in $parts) { $total = [Math]::Max($total, $p[0] + $p[1]) }
    $buf = New-Object double[] ([int]($total * $rate))
    foreach ($p in $parts) {
        $start = [int]($p[0] * $rate); $len = [int]($p[1] * $rate)
        $phase = 0.0; $low = 0.0
        for ($i = 0; $i -lt $len -and ($start + $i) -lt $buf.Length; $i++) {
            $t = $i / $len
            $phase += 2 * [Math]::PI * ($p[2] + ($p[3] - $p[2]) * $t) / $rate
            $low = $low * $p[6] + ($rng.NextDouble() * 2 - 1) * (1 - $p[6])
            $env = 1.0
            if (-not $Loop) { $env = [Math]::Min(1.0, $i / 100.0) * [Math]::Pow(1 - $t, $p[7]) }
            $buf[$start + $i] += ([Math]::Sin($phase) * $p[4] + $low * $p[5]) * $env
        }
    }
    $ms = New-Object IO.MemoryStream
    $w = New-Object IO.BinaryWriter($ms)
    $bytes = $buf.Length * 2
    $w.Write([Text.Encoding]::ASCII.GetBytes("RIFF")); $w.Write([int](36 + $bytes))
    $w.Write([Text.Encoding]::ASCII.GetBytes("WAVEfmt ")); $w.Write([int]16)
    $w.Write([int16]1); $w.Write([int16]1); $w.Write([int]$rate); $w.Write([int]($rate * 2))
    $w.Write([int16]2); $w.Write([int16]16)
    $w.Write([Text.Encoding]::ASCII.GetBytes("data")); $w.Write([int]$bytes)
    foreach ($s in $buf) { $w.Write([int16]([Math]::Max(-1.0, [Math]::Min(1.0, $s)) * 30000)) }
    [IO.File]::WriteAllBytes((Join-Path $sfxDir "$name.wav"), $ms.ToArray())
    Write-Host "  NEW   $name"
}

New-Sound "water" -Loop @(@(0, 4.0, 0, 0, 0, 0.55, 0.55, 0), @(0, 4.0, 0, 0, 0, 0.8, 0.93, 0))
New-Sound "wind" -Loop @(,@(0, 4.0, 0, 0, 0, 2.2, 0.975, 0))
$script:new += @(Get-ChildItem $sfxDir | Where-Object { $_.Name -match '^(water|wind)\.(wav|ogg|mp3)$' } | ForEach-Object { $_.FullName })
Set-Content -LiteralPath $marker -Value "done"

Write-Host "`n=== STEP 3: Godot import ===" -ForegroundColor Cyan
Start-Process -FilePath $godot -ArgumentList @("--headless", "--path", "`"$Root`"", "--import") -Wait -NoNewWindow
$bad = @($script:new | Where-Object {
    -not (Test-Path -LiteralPath "$_.import") -or (Select-String -LiteralPath "$_.import" -Pattern 'valid=false' -Quiet)
})
if ($bad.Count -gt 0) { throw "Import fail: $($bad -join ', ')" }
Write-Host "`nDONE. Ab chalayein:  .\play.ps1" -ForegroundColor Green