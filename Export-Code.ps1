# Export-Code.ps1 (change149) - project ka chhota, saaf code dump
param([string]$Out = "")
$root = $PSScriptRoot
if (-not $root) { $root = (Get-Location).Path }
if (-not $Out) { $Out = Join-Path $root "KillUnderShower_Code_Dump.txt" }
$skipDirs = @('_tools','_backups','_backup','.godot','.git','.vs','.mono','bin','obj','Builds','Build','SourceArt','Reports','node_modules')
$textExt  = @('.cs','.gd','.gdshader','.godot','.cfg','.csproj','.tscn','.tres','.md','.txt','.json','.svg','.ps1','.gitignore','.gdignore')
$maxBytes = 400KB
$self     = [IO.Path]::GetFileName($Out)

function Get-Items([string]$dir) {
    foreach ($d in (Get-ChildItem -LiteralPath $dir -Directory -Force | Sort-Object Name)) {
        if ($skipDirs -contains $d.Name) { continue }
        Get-Items $d.FullName
    }
    Get-ChildItem -LiteralPath $dir -File -Force | Sort-Object Name
}
$files = @(Get-Items $root)

function Add-Tree([string]$dir, [string]$prefix, $sb) {
    $kids = @(Get-ChildItem -LiteralPath $dir -Force | Where-Object { $_.Extension -ne '.import' -and $_.Extension -ne '.uid' } | Sort-Object @{e={-not $_.PSIsContainer}}, Name)
    for ($i = 0; $i -lt $kids.Count; $i++) {
        $k = $kids[$i]; $last = ($i -eq $kids.Count - 1)
        $br = '|-- '; if ($last) { $br = '`-- ' }
        $tag = ''; if ($k.PSIsContainer -and ($skipDirs -contains $k.Name)) { $tag = '  [skipped]' }
        [void]$sb.AppendLine($prefix + $br + $k.Name + $tag)
        if ($k.PSIsContainer -and -not ($skipDirs -contains $k.Name)) {
            $np = $prefix + '|   '; if ($last) { $np = $prefix + '    ' }
            Add-Tree $k.FullName $np $sb
        }
    }
}

$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('# Project Structure')
[void]$sb.AppendLine('')
Add-Tree $root '' $sb
[void]$sb.AppendLine('')
[void]$sb.AppendLine('## FILE LIST')
$count = 0
foreach ($f in $files) {
    $rel = $f.FullName.Substring($root.Length).TrimStart('\')
    if ($f.Name -eq $self) { continue }
    if ($f.Name -like '*.bak*') { continue }
    $ext = $f.Extension.ToLower()
    if (-not ($textExt -contains $ext) -and $f.Name -notin @('.gitignore','.gdignore','.godot-path.txt')) { continue }
    if ($f.Length -gt $maxBytes) { continue }
    $text = [IO.File]::ReadAllText($f.FullName)
    if ($rel -like 'Logs\*') {
        $lines = $text -split "`r?`n"
        if ($lines.Count -gt 80) { $text = "...(last 80 lines)`r`n" + (($lines | Select-Object -Last 80) -join "`r`n") }
    }
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('================================================================================')
    [void]$sb.AppendLine('FILE: ' + $rel)
    [void]$sb.AppendLine('================================================================================')
    [void]$sb.AppendLine($text)
    $count++
}
[IO.File]::WriteAllText($Out, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Host ("Done -> {0}  ({1} files, {2} KB)" -f $Out, $count, [int]((Get-Item $Out).Length / 1KB))