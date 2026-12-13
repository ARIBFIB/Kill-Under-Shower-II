# Build.ps1 - one command Windows .exe build: downloads export templates if missing, exports, zips
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [string]$TemplatesTpz = "$env:USERPROFILE\Downloads\Godot_v4.3-stable_mono_export_templates.tpz"
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$Utf8 = New-Object System.Text.UTF8Encoding($false)
function Step($m) { Write-Host "`n=== $m ===" -ForegroundColor Cyan }

Step "STEP 1: Checks"
$godot = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
$wlPath = Join-Path $Root "scripts\World\WorldLoader.cs"
foreach ($f in @($godot, $wlPath, (Join-Path $Root "project.godot"), (Join-Path $Root "KillUnderShowerII.sln"))) {
    if (-not (Test-Path $f)) { throw "File not found: $f" }
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "dotnet not found." }

function Need-File([string]$rel, [string]$pattern) {
    $dir = Join-Path $Root $rel
    $hit = @(Get-ChildItem $dir -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -match $pattern -and $_.FullName -notmatch '__MACOSX' })
    if ($hit.Count -eq 0) { throw "Game ki zaroori file nahi mili: $rel ($pattern)" }
    Write-Host ("  OK  {0}  ({1})" -f $rel, $hit.Count)
}
Need-File "assets\world"          '^world_forest_hq_5\.glb$'
Need-File "assets\ground_tex"     '_color\.png$'
Need-File "assets\weapons\axegun" '\.(fbx|glb|gltf)$'
Need-File "assets\weapons\tools"  '\.(glb|gltf)$'
Need-File "assets\shop"           '\.(glb|gltf|fbx)$'

Step "STEP 2: Export templates"
$tplDir = Join-Path $env:APPDATA "Godot\export_templates\4.3.stable.mono"
$tplExe = Join-Path $tplDir "windows_release_x86_64.exe"
$tplUrl = "https://github.com/godotengine/godot/releases/download/4.3-stable/Godot_v4.3-stable_mono_export_templates.tpz"
if (Test-Path $tplExe) {
    Write-Host "Templates mojood: $tplDir"
} else {
    if (-not (Test-Path $TemplatesTpz)) {
        Write-Host "Templates download ho rahe hain (lagbhag 1 GB, sirf pehli dafa)." -ForegroundColor Yellow
        Write-Host "Ruk jaye to Build.ps1 dobara chalayein, download wahin se aage barhega."
        $part = "$TemplatesTpz.part"
        New-Item -ItemType Directory -Force -Path (Split-Path $TemplatesTpz -Parent) | Out-Null
        if (-not (Get-Command curl.exe -ErrorAction SilentlyContinue)) { throw "curl.exe nahi mila. Browser se download karke yahan rakhein: $TemplatesTpz  Link: $tplUrl" }
        $ErrorActionPreference = "Continue"
        & curl.exe -L --fail --retry 5 --retry-delay 5 -C - -o $part $tplUrl
        $dl = $LASTEXITCODE
        $ErrorActionPreference = "Stop"
        if ($dl -ne 0) { throw "Download mukammal nahi hua (curl code $dl). Internet check karke Build.ps1 dobara chalayein." }
        Move-Item -LiteralPath $part -Destination $TemplatesTpz -Force
    }
    Write-Host "Templates install ho rahe hain..."
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    New-Item -ItemType Directory -Force -Path $tplDir | Out-Null
    try {
        $zip = [IO.Compression.ZipFile]::OpenRead($TemplatesTpz)
        try {
            foreach ($e in $zip.Entries) {
                if ($e.Name -like "windows_*x86_64*" -or $e.Name -eq "version.txt") {
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($e, (Join-Path $tplDir $e.Name), $true)
                }
            }
        } finally { $zip.Dispose() }
    } catch {
        # a half extracted template must not count as installed
        Remove-Item $tplExe -Force -ErrorAction SilentlyContinue
        throw "tpz file kharab ya adhoori hai. Isay delete karke Build.ps1 dobara chalayein: $TemplatesTpz  ($($_.Exception.Message))"
    }
    if (-not (Test-Path $tplExe)) { throw "tpz mein Windows template nahi mila. Isay delete karke dobara chalayein: $TemplatesTpz" }
    Write-Host "Templates install ho gaye."
}

Step "STEP 3: Export fixes"
$miPath = Join-Path $Root "scripts\World\MineInspector.cs"
$bk = Join-Path $Root ("_backups\build_" + (Get-Date -Format "yyyyMMdd_HHmmss"))
New-Item -ItemType Directory -Force -Path $bk | Out-Null
[IO.File]::WriteAllText((Join-Path $Root "_backups\.gdignore"), "", $Utf8)

$patched = @{}
function Add-Before([string]$path, [string]$marker, [string]$anchor, [string[]]$lines) {
    $text = [IO.File]::ReadAllText($path)
    if ($text.Contains($marker)) { return }
    if (-not $text.Contains($anchor)) { throw "$(Split-Path $path -Leaf): anchor line nahi mili: $anchor" }
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $patched[$path] = $text.Replace($anchor, ($lines -join ($nl + "        ")) + $nl + "        " + $anchor)
}

# raw asset folders and logs live next to the .exe in the exported game
Add-Before $wlPath 'SetCurrentDirectory' '_logPath = ProjectSettings.GlobalizePath("res://collision.log");' @(
    'if (!OS.HasFeature("editor"))',
    '    System.IO.Directory.SetCurrentDirectory(System.IO.Path.GetDirectoryName(OS.GetExecutablePath()));'
)
# the mine measuring tool is only for development
if (Test-Path $miPath) {
    Add-Before $miPath 'HasFeature("editor")' 'await ToSignal(GetTree().CreateTimer(3.0), SceneTreeTimer.SignalName.Timeout);' @(
        'if (!OS.HasFeature("editor")) return;'
    )
}

$saved = @($patched.Keys)
foreach ($f in $saved) {
    Copy-Item $f (Join-Path $bk ((Split-Path $f -Leaf) + ".bak"))
    [IO.File]::WriteAllText($f, $patched[$f], $Utf8)
    Write-Host "  patched $(Split-Path $f -Leaf)"
}

Push-Location $Root
try {
    $ErrorActionPreference = "Continue"
    & dotnet build 2>&1 | Select-Object -Last 12 | Out-Host
    $code = $LASTEXITCODE
} finally {
    $ErrorActionPreference = "Stop"
    Pop-Location
}
if ($code -ne 0) {
    foreach ($f in $saved) { Copy-Item (Join-Path $bk ((Split-Path $f -Leaf) + ".bak")) $f -Force }
    throw "Build failed. Purani files wapas rakh di."
}

Step "STEP 4: Export preset"
$preset = Join-Path $Root "export_presets.cfg"
$presetName = "KUS Windows"
if (Test-Path $preset) { Copy-Item $preset (Join-Path $bk "export_presets.cfg.bak") }
$cfg = @'
[preset.0]

name="KUS Windows"
platform="Windows Desktop"
runnable=true
dedicated_server=false
custom_features=""
export_filter="all_resources"
include_filter=""
exclude_filter="assets/world/*, build/*"
export_path="build/KillUnderShowerII/KillUnderShowerII.exe"
encryption_include_filters=""
encryption_exclude_filters=""
encrypt_pck=false
encrypt_directory=false

[preset.0.options]

custom_template/debug=""
custom_template/release=""
debug/export_console_wrapper=0
binary_format/embed_pck=false
binary_format/architecture="x86_64"
texture_format/bptc=true
texture_format/s3tc=true
texture_format/etc=false
texture_format/etc2=false
codesign/enable=false
application/modify_resources=false
dotnet/include_scripts_content=false
dotnet/include_debug_symbols=true
dotnet/embed_build_outputs=false
'@
[IO.File]::WriteAllText($preset, $cfg, $Utf8)

Step "STEP 5: Export (kai minute lag sakte hain, window band na karein)"
$buildDir = Join-Path $Root "build"
$outDir = Join-Path $buildDir "KillUnderShowerII"
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
[IO.File]::WriteAllText((Join-Path $buildDir ".gdignore"), "", $Utf8)
$exeOut = Join-Path $outDir "KillUnderShowerII.exe"
$outLog = Join-Path $Root "export.log"
$errLog = Join-Path $Root "export_errors.log"
$argLine = "--headless --path `"$Root`" --export-release `"$presetName`" `"$exeOut`""
$p = Start-Process -FilePath $godot -ArgumentList $argLine -Wait -PassThru -RedirectStandardOutput $outLog -RedirectStandardError $errLog
$dataDir = @(Get-ChildItem $outDir -Directory -Filter "data_*")
if (-not (Test-Path $exeOut) -or -not (Test-Path (Join-Path $outDir "KillUnderShowerII.pck")) -or $dataDir.Count -eq 0) {
    Write-Host "--- export_errors.log ---" -ForegroundColor Yellow
    Get-Content $errLog -Tail 30 -ErrorAction SilentlyContinue
    Write-Host "--- export.log ---" -ForegroundColor Yellow
    Get-Content $outLog -Tail 30 -ErrorAction SilentlyContinue
    throw "Export mukammal nahi hua (exit code $($p.ExitCode)). Upar wali output bhej dein."
}

Step "STEP 6: Raw asset files copy (sirf jo game load karta hai)"
$count = 0
foreach ($rel in @("assets\world", "assets\ground_tex", "assets\weapons\axegun", "assets\weapons\tools", "assets\shop", "assets\ui")) {
    $from = Join-Path $Root $rel
    $files = Get-ChildItem $from -Recurse -File | Where-Object {
        $_.Extension -match '^\.(glb|gltf|bin|fbx|png|jpg|jpeg|txt)$' -and
        $_.FullName -notmatch '__MACOSX|\\Thumbnails\\|\\demo\\'
    }
    foreach ($file in $files) {
        $dest = Join-Path $outDir $file.FullName.Substring($Root.Length).TrimStart('\')
        New-Item -ItemType Directory -Force -Path (Split-Path $dest -Parent) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $dest -Force
        $count++
    }
    Write-Host "  $rel"
}
Write-Host "  files: $count"
$credits = Join-Path $Root "CREDITS.txt"
if (Test-Path $credits) { Copy-Item $credits $outDir }

Step "STEP 7: Zip"
$zipOut = Join-Path $buildDir "KillUnderShowerII_Windows.zip"
try {
    Compress-Archive -Path $outDir -DestinationPath $zipOut -Force
    Write-Host "Zip: $zipOut"
} catch { Write-Warning "Zip nahi bani: $($_.Exception.Message). Folder ko haath se zip kar lein." }

Step "DONE"
Write-Host "EXE: $exeOut" -ForegroundColor Green
Write-Host "Sirf .exe copy na karein - poora KillUnderShowerII folder saath rakhein." -ForegroundColor Green