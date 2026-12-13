# change10.ps1 - Surface-aware jump / land sounds + horse hooves (grass/dirt/sand/snow/water = soft layer, stone/wood = hard hoof)
# Project root se:  powershell -ExecutionPolicy Bypass -File .\change10.ps1
# Audio files ki zaroorat nahi (change9 ke fs_* clips use hote hain).
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64"
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$Utf8 = New-Object System.Text.UTF8Encoding($false)
$sfxCs = Join-Path $Root "scripts\World\Sfx.cs"
$extraCs = Join-Path $Root "scripts\World\SfxExtra.cs"
$newCs = Join-Path $Root "scripts\World\SfxSurface2.cs"
$surfCs = Join-Path $Root "scripts\World\SfxSurface.cs"
foreach ($f in @($sfxCs, $extraCs, $surfCs)) {
    if (-not (Test-Path -LiteralPath $f)) { throw "Not found: $f  (change9 pehle chalayein)" }
}

Write-Host "`n=== STEP 1: Code ===" -ForegroundColor Cyan
$cs = @'
using Godot;

// change10 (audio) - jump / land follow the ground; ridden horse hooves follow the ground too.
public partial class Sfx
{
    string SurfaceOf(CharacterBody3D body)
    {
        var pos = body.GlobalPosition;
        var q = PhysicsRayQueryParameters3D.Create(pos + Vector3.Up * 0.5f, pos + Vector3.Down * 2.5f);
        q.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
        var hit = body.GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node col)
        {
            int up = 0;
            for (Node n = col; n != null && up < 4; n = n.GetParent(), up++)
            {
                string s = ByName(n.Name.ToString().ToLower());
                if (s != null) return s;
            }
        }
        var p2 = new Vector2(pos.X, pos.Z);
        if (WorldPlan.Wet(p2, 0.9f, out _)) return "water";
        if (p2.DistanceTo(Plaza) < PlazaRadius) return "stone";
        foreach (var h in GetTree().GetNodesInGroup("kus_house"))
            if (h is Node3D h3 && p2.DistanceTo(new Vector2(h3.GlobalPosition.X, h3.GlobalPosition.Z)) < YardRadius) return "gravel";
        var biome = WorldPlan.BiomeAt(p2);
        return biome == WorldPlan.Biome.Badlands ? "sand" : biome == WorldPlan.Biome.Highlands ? "dirt" : "grass";
    }

    string StepKey(string surface)
    {
        foreach (var c in Chain(surface))
            if (_variants.ContainsKey("fs_" + c)) return "fs_" + c;
        return null;
    }

    void PlayJump()
    {
        Play("jump", null, -8f);
        var k = StepKey(SurfaceUnder());
        if (k != null) Play(k, null, -9f);
    }

    void PlayLand()
    {
        var k = StepKey(SurfaceUnder());
        if (k == null) { Play("land", null, -8f); return; }
        Play(k, null, -3f);          // ground texture
        Play("land", null, -13f);    // low thud underneath
    }

    void PlayHoof(CharacterBody3D horse, float speed)
    {
        string surf = SurfaceOf(horse);
        bool hard = surf == "stone" || surf == "wood" || surf == "metal";
        Play("hoof", null, hard ? -6f : -11f);
        if (hard) return;
        var k = StepKey(surf);
        if (k != null) Play(k, null, speed > 9f ? -4f : -7f);
    }
}
'@
[IO.File]::WriteAllText($newCs, $cs, $Utf8)

function Patch-File([string]$path, [string]$old, [string]$new) {
    $t = [IO.File]::ReadAllText($path)
    if ($t.Contains($new)) { return }
    if (-not $t.Contains($old)) { throw "$(Split-Path $path -Leaf) mein anchor nahi mila: $old" }
    [IO.File]::WriteAllText($path, $t.Replace($old, $new), $Utf8)
}
Patch-File $sfxCs 'Play("jump", null, -8f);' 'PlayJump();'
Patch-File $sfxCs 'Play("land", null, -8f);' 'PlayLand();'
Patch-File $extraCs 'Play("hoof", null, -6f);' 'PlayHoof(horse, speed);'
Write-Host "  OK  SfxSurface2.cs + Sfx.cs + SfxExtra.cs"

Write-Host "`n=== STEP 2: Build ===" -ForegroundColor Cyan
Push-Location $Root
try {
    & dotnet build
    if ($LASTEXITCODE -ne 0) { throw "Build failed. Errors bhejein." }
} finally { Pop-Location }
Write-Host "`nDONE. Ab chalayein:  .\play.ps1" -ForegroundColor Green