# change2.ps1 - STEP 2: WATER (nadiyan, jheelein, pul)
#
# Kya karta hai:
#   1. WorldPlan.cs ko v2 se badalta hai (paani ki unchai, zameen khodne ka formula)
#   2. WaterBuilder.cs naya banata hai: nadi/jheel ki paani wali sateh (shader), aur
#      jahan sadak ya rail paani ke upar se guzre wahan lakdi ka pul (railing, pillars, collision)
#   3. FrontierTerrain.cs: Height() mein nadi/jheel ka bed aur kinare khodta hai
#   4. KingdomBuilder.cs: bahar ke jungle ke ped paani mein nahi lagte
#   5. RailBuilder.cs: rail paani ke upar barabar unchai par chalti hai (pul ke upar)
#   6. Main.cs: WaterBuilder node jodta hai
#   7. dotnet build. Fail ho to sab purani files wapas.
#
# Chalane ka tareeqa (project root mein):
#   powershell -ExecutionPolicy Bypass -File .\change2.ps1 -Play
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [switch]$Play,
    [switch]$SkipBuild
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
if (-not (Test-Path (Join-Path $Root "project.godot"))) { throw "Script ko project root folder mein rakhein (jahan project.godot hai)" }
if (-not (Test-Path (Join-Path $Root "scripts\Kingdoms\WorldPlan.cs"))) { throw "Pehle change1.ps1 chalayein (WorldPlan.cs nahi mili)" }
$Utf8 = New-Object System.Text.UTF8Encoding($false)

function NL([string]$s) { return $s.Replace("`r`n", "`n") }

# ------------------------------------------------------------------ poori files
$planCs = @'
using Godot;
using System;
using System.Collections.Generic;
using System.Text;

// change1/change2 - the world plan (+ water levels and terrain carving). One place that says what the world should contain.
//  - biomes (which part of the 4.4 km map is what), rivers, lakes
//  - bridge sites (where a road crosses a river)
//  - audit of the home forest: which 100 m cells already have hand placed objects
// This step only plans and shows it (map layer B, world_plan_report.txt). Next changes build it in 3D.
public static class WorldPlan
{
    public enum Biome { HomeForest, Highlands, Plains, Wildwood, Badlands }
    public static readonly string[] BiomeNames =
    {
        "Home jungle", "Uttari pahar (Highlands)", "Dakshini maidan (Plains)", "Maghribi jungle (Wildwood)", "Mashriqi badlands (Wild West)",
    };
    public static readonly Color[] BiomeColors =
    {
        new Color(0.15f, 0.60f, 0.30f), new Color(0.75f, 0.80f, 0.95f), new Color(0.90f, 0.80f, 0.30f),
        new Color(0.10f, 0.45f, 0.20f), new Color(0.85f, 0.50f, 0.25f),
    };

    public class Region { public Biome Biome; public Rect2 Box; }
    public class River { public string Name; public Vector2[] Points; public float Width; public float Length; public float[] Y; public float MinX, MaxX, MinZ, MaxZ; }
    public class Lake { public string Name; public Vector2 Pos; public float Radius; public float Y; }
    public class Bridge { public Vector2 Pos; public int Road; public string River; }

    public const float Cell = 100f;
    public const int CellCount = (int)(KingdomData.HomeForestHalf * 2f / Cell);

    public static readonly List<Region> Regions = new();
    public static readonly List<River> Rivers = new();
    public static readonly List<Lake> Lakes = new();
    public static readonly List<Bridge> Bridges = new();
    public static int[,] Coverage = new int[CellCount, CellCount];     // objects per 100 m cell of the home forest
    public static int[,] Buildings = new int[CellCount, CellCount];    // houses / buildings per cell
    public static int Edits;
    public static bool ShowLayer = true;
    static bool _done;
    public static bool WaterReady;      // change2: water levels are known, terrain can be carved

    public static Biome BiomeAt(Vector2 p)
    {
        float h = KingdomData.HomeForestHalf;
        if (Mathf.Abs(p.X) <= h && Mathf.Abs(p.Y) <= h) return Biome.HomeForest;
        if (p.Y < -h) return Biome.Highlands;
        if (p.Y > h) return Biome.Plains;
        return p.X < 0f ? Biome.Wildwood : Biome.Badlands;
    }

    public static void Ensure()
    {
        if (_done) return;
        _done = true;
        try { Generate(); }
        catch (Exception ex) { GD.PushWarning("[Plan] failed: " + ex.Message); }
    }

    static void Generate()
    {
        float w = KingdomData.WorldHalf, h = KingdomData.HomeForestHalf;
        Regions.Add(new Region { Biome = Biome.HomeForest, Box = new Rect2(-h, -h, h * 2f, h * 2f) });
        Regions.Add(new Region { Biome = Biome.Highlands, Box = new Rect2(-w, -w, w * 2f, w - h) });
        Regions.Add(new Region { Biome = Biome.Plains, Box = new Rect2(-w, h, w * 2f, w - h) });
        Regions.Add(new Region { Biome = Biome.Wildwood, Box = new Rect2(-w, -h, w - h, h * 2f) });
        Regions.Add(new Region { Biome = Biome.Badlands, Box = new Rect2(h, -h, w - h, h * 2f) });

        var rng = new RandomNumberGenerator { Seed = (ulong)(KingdomData.Seed + 31337) };
        MakeRiver("Silver Run", new Vector2(-1000f, -w), new Vector2(-1080f, w), 36f, rng);
        MakeRiver("Dusk River", new Vector2(1000f, -w), new Vector2(1060f, w), 40f, rng);
        MakeLakes(rng);
        FindBridges();
        AuditHome();
        WriteReport();
        GD.Print($"[Plan] rivers {Rivers.Count}, lakes {Lakes.Count}, bridge sites {Bridges.Count}, home objects {Edits}");
    }

    // ------------------------------------------------------------ water
    static Vector2 PushOut(Vector2 p, float width)
    {
        float h = KingdomData.HomeForestHalf + 140f;
        if (Mathf.Abs(p.X) < h && Mathf.Abs(p.Y) < h)
        {
            float ox = h - Mathf.Abs(p.X), oz = h - Mathf.Abs(p.Y);
            if (ox < oz) p.X = (p.X < 0f ? -1f : 1f) * h;
            else p.Y = (p.Y < 0f ? -1f : 1f) * h;
        }
        for (int i = 1; i < KingdomData.All.Count; i++)
        {
            var k = KingdomData.All[i];
            float min = k.Radius + 110f + width;
            float d = p.DistanceTo(k.Pos);
            if (d < min) p = k.Pos + (d < 0.01f ? Vector2.Right : (p - k.Pos) / d) * min;
        }
        return p;
    }

    static void MakeRiver(string name, Vector2 a, Vector2 b, float width, RandomNumberGenerator rng)
    {
        const int N = 111;                       // a point every ~40 m
        float phase = rng.RandfRange(0f, Mathf.Tau);
        float amp = rng.RandfRange(60f, 110f);
        var side = (b - a).Normalized().Orthogonal();
        var pts = new Vector2[N];
        for (int i = 0; i < N; i++)
        {
            float t = i / (N - 1f);
            pts[i] = a.Lerp(b, t) + side * (Mathf.Sin(t * Mathf.Tau * 3.2f + phase) * amp * Mathf.Sin(t * Mathf.Pi));
        }
        for (int iter = 0; iter < 12; iter++)
        {
            for (int i = 1; i < N - 1; i++) pts[i] = PushOut(pts[i], width);
            for (int i = 1; i < N - 1; i++) pts[i] = (pts[i - 1] + pts[i + 1] + pts[i] * 2f) * 0.25f;
        }
        for (int i = 1; i < N - 1; i++) pts[i] = PushOut(pts[i], width);
        float len = 0f;
        for (int i = 0; i + 1 < N; i++) len += pts[i].DistanceTo(pts[i + 1]);
        var rv = new River { Name = name, Points = pts, Width = width, Length = len, MinX = 1e9f, MaxX = -1e9f, MinZ = 1e9f, MaxZ = -1e9f };
        foreach (var q in pts)
        {
            rv.MinX = Math.Min(rv.MinX, q.X); rv.MaxX = Math.Max(rv.MaxX, q.X);
            rv.MinZ = Math.Min(rv.MinZ, q.Y); rv.MaxZ = Math.Max(rv.MaxZ, q.Y);
        }
        Rivers.Add(rv);
    }

    static bool LakeFree(Vector2 p, float r)
    {
        float h = KingdomData.HomeForestHalf + 160f + r;
        if (Mathf.Abs(p.X) < h && Mathf.Abs(p.Y) < h) return false;
        for (int i = 1; i < KingdomData.All.Count; i++)
            if (p.DistanceTo(KingdomData.All[i].Pos) < KingdomData.All[i].Radius + r + 120f) return false;
        foreach (var rv in Rivers)
            foreach (var q in rv.Points)
                if (q.DistanceTo(p) < r + rv.Width + 60f) return false;
        foreach (var road in KingdomData.Roads)
            for (int i = 0; i + 1 < road.Points.Length; i++)
                if (Geometry2D.GetClosestPointToSegment(p, road.Points[i], road.Points[i + 1]).DistanceTo(p) < r + 40f) return false;
        return true;
    }

    static void MakeLakes(RandomNumberGenerator rng)
    {
        string[] names = { "Mirror Lake", "Heron Pond", "Dark Tarn", "Reed Mere", "Salt Flat Lake" };
        float w = KingdomData.WorldHalf - 200f;
        int made = 0, tries = 0;
        while (made < names.Length && tries++ < 800)
        {
            var p = new Vector2(rng.RandfRange(-w, w), rng.RandfRange(-w, w));
            float r = rng.RandfRange(55f, 120f);
            if (!LakeFree(p, r)) continue;
            Lakes.Add(new Lake { Name = names[made], Pos = p, Radius = r });
            made++;
        }
    }

    static void FindBridges()
    {
        for (int ri = 0; ri < KingdomData.Roads.Count; ri++)
        {
            var road = KingdomData.Roads[ri];
            foreach (var rv in Rivers)
                for (int i = 0; i + 1 < road.Points.Length; i++)
                    for (int j = 0; j + 1 < rv.Points.Length; j++)
                    {
                        Variant hit = Geometry2D.SegmentIntersectsSegment(road.Points[i], road.Points[i + 1], rv.Points[j], rv.Points[j + 1]);
                        if (hit.VariantType == Variant.Type.Nil) continue;
                        var pos = hit.AsVector2();
                        bool dup = false;
                        foreach (var b in Bridges) if (b.Pos.DistanceTo(pos) < 30f) { dup = true; break; }
                        if (!dup) Bridges.Add(new Bridge { Pos = pos, Road = ri, River = rv.Name });
                    }
        }
    }

    // ------------------------------------------------------------ change2: water levels and terrain carving
    // called by FrontierTerrain once its ground is known; raw = height of the land without water
    public static void PrepareWater(Func<float, float, float> raw)
    {
        Ensure();
        try
        {
            foreach (var rv in Rivers)
            {
                int n = rv.Points.Length;
                var y = new float[n];
                for (int i = 0; i < n; i++) y[i] = raw(rv.Points[i].X, rv.Points[i].Y);
                for (int pass = 0; pass < 2; pass++)
                {
                    var sm = new float[n];
                    for (int i = 0; i < n; i++)
                    {
                        float sum = 0f; int c = 0;
                        for (int j = Math.Max(0, i - 4); j <= Math.Min(n - 1, i + 4); j++) { sum += y[j]; c++; }
                        sm[i] = sum / c;
                    }
                    y = sm;
                }
                for (int i = 0; i < n; i++) y[i] -= 1.2f;
                rv.Y = y;
            }
            foreach (var lk in Lakes)
            {
                float sum = 0f;
                for (int k = 0; k < 8; k++)
                {
                    var q = lk.Pos + Vector2.FromAngle(k * Mathf.Tau / 8f) * (lk.Radius * 1.4f);
                    sum += raw(q.X, q.Y);
                }
                lk.Y = sum / 8f - 0.8f;
            }
            WaterReady = true;
            GD.Print("[Plan] water levels ready");
        }
        catch (Exception ex) { GD.PushWarning("[Plan] water: " + ex.Message); }
    }

    // t = distance to the closest water in units where 0.5 is the water edge; y = water surface there
    static bool Nearest(float x, float z, out float t, out float y, out float depth)
    {
        t = 99f; y = 0f; depth = 2.5f;
        foreach (var rv in Rivers)
        {
            if (rv.Y == null) continue;
            float reach = rv.Width * 2.5f;
            if (x < rv.MinX - reach || x > rv.MaxX + reach || z < rv.MinZ - reach || z > rv.MaxZ + reach) continue;
            for (int i = 0; i + 1 < rv.Points.Length; i++)
            {
                var a = rv.Points[i]; var b = rv.Points[i + 1];
                float abx = b.X - a.X, abz = b.Y - a.Y;
                float len2 = abx * abx + abz * abz;
                float u = len2 < 0.0001f ? 0f : Mathf.Clamp(((x - a.X) * abx + (z - a.Y) * abz) / len2, 0f, 1f);
                float dx = a.X + abx * u - x, dz = a.Y + abz * u - z;
                float tt = Mathf.Sqrt(dx * dx + dz * dz) / rv.Width;
                if (tt < t) { t = tt; y = Mathf.Lerp(rv.Y[i], rv.Y[i + 1], u); depth = 2.5f; }
            }
        }
        foreach (var lk in Lakes)
        {
            float tt = new Vector2(x - lk.Pos.X, z - lk.Pos.Y).Length() / (lk.Radius * 2f);
            if (tt < t) { t = tt; y = lk.Y; depth = 3.5f; }
        }
        return t < 2.5f;
    }

    // ground shape around water: bed, bank, then back to the old height
    public static float Carve(float x, float z, float h)
    {
        if (!WaterReady) return h;
        if (!Nearest(x, z, out float t, out float s, out float depth)) return h;
        if (t < 0.5f) { float u = t * 2f; return s - depth * (1f - u * u); }
        float bank = s + 0.3f;
        if (t < 0.8f) return Mathf.Lerp(s, bank, Mathf.SmoothStep(0.5f, 0.8f, t));
        return Mathf.Lerp(bank, h, Mathf.SmoothStep(0.8f, 2.5f, t));
    }

    // water surface (+ a little) where rails and bridges must be level; NaN when not over water
    public static float BridgeLevel(float x, float z)
    {
        if (!WaterReady) return float.NaN;
        if (Nearest(x, z, out float t, out float s, out float depth) && t < 0.85f) return s + 0.35f;
        return float.NaN;
    }

    public static bool Wet(Vector2 p, float tMax, out float surface)
    {
        surface = 0f;
        if (!WaterReady) return false;
        bool hit = Nearest(p.X, p.Y, out float t, out float s, out float depth);
        surface = s;
        return hit && t < tMax;
    }

    // true when p is within 'margin' metres of any river or lake (works before water levels exist)
    public static bool NearWater(Vector2 p, float margin)
    {
        foreach (var rv in Rivers)
        {
            float reach = rv.Width + margin + 5f;
            if (p.X < rv.MinX - reach || p.X > rv.MaxX + reach || p.Y < rv.MinZ - reach || p.Y > rv.MaxZ + reach) continue;
            for (int i = 0; i + 1 < rv.Points.Length; i++)
                if (Geometry2D.GetClosestPointToSegment(p, rv.Points[i], rv.Points[i + 1]).DistanceTo(p) < rv.Width * 0.8f + margin) return true;
        }
        foreach (var lk in Lakes)
            if (p.DistanceTo(lk.Pos) < lk.Radius * 1.1f + margin) return true;
        return false;
    }

    // ------------------------------------------------------------ audit of the home forest
    static bool IsBuilding(string path)
    {
        string[] keys = { "cottage", "barn", "facade", "chapel", "mine_entrance", "windmill", "watchtower", "tent", "stable", "chicken_coop", "outhouse", "water_tower" };
        foreach (var k in keys) if (path.Contains(k)) return true;
        return false;
    }

    static void AuditHome()
    {
        Coverage = new int[CellCount, CellCount];
        Buildings = new int[CellCount, CellCount];
        Edits = 0;
        string file = ProjectSettings.GlobalizePath("res://world_edits.json");
        try
        {
            if (!System.IO.File.Exists(file)) return;
            float h = KingdomData.HomeForestHalf;
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file));
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                var pos = e.GetProperty("pos");
                float x = (float)pos[0].GetDouble(), z = (float)pos[2].GetDouble();
                string path = e.GetProperty("path").GetString() ?? "";
                int cx = Mathf.FloorToInt((x + h) / Cell), cz = Mathf.FloorToInt((z + h) / Cell);
                if (cx < 0 || cz < 0 || cx >= CellCount || cz >= CellCount) continue;
                Coverage[cx, cz]++;
                if (IsBuilding(path)) Buildings[cx, cz]++;
                Edits++;
            }
        }
        catch (Exception ex) { GD.PushWarning("[Plan] audit: " + ex.Message); }
    }

    // ------------------------------------------------------------ report
    static void WriteReport()
    {
        var sb = new StringBuilder();
        float h = KingdomData.HomeForestHalf;
        sb.AppendLine("WORLD PLAN REPORT (change1)");
        sb.AppendLine($"World {KingdomData.WorldHalf * 2f / 1000f:0.0} x {KingdomData.WorldHalf * 2f / 1000f:0.0} km | home forest {h * 2f / 1000f:0.0} km | kingdoms {KingdomData.All.Count - 1} | roads {KingdomData.Roads.Count}");
        sb.AppendLine();
        sb.AppendLine("[Biomes: kingdoms per style]");
        for (int b = 0; b < BiomeNames.Length; b++)
        {
            var count = new int[KingdomData.StyleNames.Length];
            int total = 0;
            for (int i = 1; i < KingdomData.All.Count; i++)
                if ((int)BiomeAt(KingdomData.All[i].Pos) == b) { count[(int)KingdomData.All[i].Style]++; total++; }
            var parts = new List<string>();
            for (int s = 0; s < count.Length; s++) if (count[s] > 0) parts.Add(KingdomData.StyleNames[s] + " x" + count[s]);
            sb.AppendLine($"  {BiomeNames[b]}: {total} kingdoms  ({string.Join(", ", parts)})");
        }
        sb.AppendLine();
        sb.AppendLine("[Rivers]");
        foreach (var r in Rivers) sb.AppendLine($"  {r.Name}: {r.Length:0} m long, {r.Width:0} m wide, {r.Points.Length} points");
        sb.AppendLine("[Lakes]");
        foreach (var l in Lakes) sb.AppendLine($"  {l.Name}: at ({l.Pos.X:0}, {l.Pos.Y:0}) radius {l.Radius:0} m");
        sb.AppendLine("[Bridge sites (road crosses river)]");
        foreach (var b in Bridges)
        {
            var road = KingdomData.Roads[b.Road];
            sb.AppendLine($"  ({b.Pos.X:0}, {b.Pos.Y:0})  {b.River}  road {KingdomData.All[road.A].Name} - {KingdomData.All[road.B].Name}");
        }
        sb.AppendLine();
        int filled = 0;
        for (int z = 0; z < CellCount; z++) for (int x = 0; x < CellCount; x++) if (Coverage[x, z] > 0) filled++;
        sb.AppendLine($"[Home forest audit] hand placed objects {Edits}, cells with objects {filled} / {CellCount * CellCount} ({100f * filled / (CellCount * CellCount):0}%)");
        sb.AppendLine("  grid: north at top, west at left, one cell = 100 m.  .=empty  o=1-9  O=10-39  #=40+  number after = buildings");
        for (int z = 0; z < CellCount; z++)
        {
            var row = new StringBuilder("  ");
            for (int x = 0; x < CellCount; x++)
            {
                int n = Coverage[x, z];
                row.Append(n == 0 ? "." : n < 10 ? "o" : n < 40 ? "O" : "#");
                row.Append(Buildings[x, z] > 0 ? Math.Min(9, Buildings[x, z]).ToString() : " ");
                row.Append(' ');
            }
            sb.AppendLine(row.ToString());
        }
        sb.AppendLine("  empty cells (centre x,z):");
        var empty = new List<string>();
        for (int z = 0; z < CellCount; z++)
            for (int x = 0; x < CellCount; x++)
                if (Coverage[x, z] == 0) empty.Add($"({-h + x * Cell + Cell * 0.5f:0},{-h + z * Cell + Cell * 0.5f:0})");
        sb.AppendLine("  " + string.Join(" ", empty));
        try { System.IO.File.WriteAllText(ProjectSettings.GlobalizePath("res://world_plan_report.txt"), sb.ToString()); }
        catch (Exception ex) { GD.PushWarning("[Plan] report: " + ex.Message); }
    }
}
'@

$waterCs = @'
using Godot;
using System;
using System.Collections.Generic;

// change2 - water: river ribbons, lake discs, and wooden bridges where roads and rails cross water.
// The ground under the water is carved by WorldPlan.Carve (called from FrontierTerrain.Height).
public partial class WaterBuilder : Node3D
{
    // >>> EDIT THESE <<<
    const float RoadDeckWidth = 7.5f;
    const float RailDeckWidth = 5.0f;
    const float RoadDeckTop = 0.35f;      // deck top above the water surface (m)
    const float RailDeckTop = 0.30f;      // rails sit 5 cm higher (WorldPlan.BridgeLevel)
    const float SampleStep = 4f;          // bridge pieces are about this long (m)
    const float WetT = 0.9f;              // how far from the water middle a bridge starts
    const int Margin = 3;                 // extra pieces on land at both ends

    FrontierTerrain Land => GetParent().GetNodeOrNull("Frontier") as FrontierTerrain;
    bool _built, _railDone;
    double _tick;
    ShaderMaterial _water;
    StandardMaterial3D _wood;

    const string Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled;
varying vec3 wpos;
void vertex() {
    wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}
void fragment() {
    float w1 = sin(wpos.x * 0.35 + TIME * 0.9) * sin(wpos.z * 0.28 - TIME * 0.7);
    float w2 = sin((wpos.x + wpos.z) * 0.9 + TIME * 1.7);
    float f = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
    vec3 deep = vec3(0.05, 0.22, 0.32);
    vec3 shallow = vec3(0.20, 0.50, 0.55);
    ALBEDO = mix(deep, shallow, f) + vec3(w1 * 0.025 + w2 * 0.015);
    ALPHA = mix(0.78, 0.95, f);
    ROUGHNESS = 0.08;
    SPECULAR = 0.8;
}
";

    public override void _Process(double delta)
    {
        var land = Land;
        if (land == null || !land.Ready_ || !WorldPlan.WaterReady) return;
        if (!_built)
        {
            _built = true;
            try { BuildWater(); BuildRoadBridges(); }
            catch (Exception ex) { GD.PushWarning("[Water] " + ex.Message); }
        }
        if (!_railDone)
        {
            _tick += delta;
            if (_tick < 1.0) return;
            _tick = 0;
            if (RailNetwork.Lines.Count == 0) return;
            _railDone = true;
            try { BuildRailBridges(); }
            catch (Exception ex) { GD.PushWarning("[Water] rail bridges: " + ex.Message); }
        }
    }

    // ------------------------------------------------------------ water surface
    static ArrayMesh MakeMesh(Vector3[] verts, Vector2[] uv, int[] index)
    {
        var normals = new Vector3[verts.Length];
        for (int i = 0; i < normals.Length; i++) normals[i] = Vector3.Up;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Mesh.ArrayType.Index] = index;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    void AddRibbon(WorldPlan.River rv)
    {
        int n = rv.Points.Length;
        var verts = new Vector3[n * 2];
        var uv = new Vector2[n * 2];
        var index = new int[(n - 1) * 6];
        float along = 0f, half = rv.Width * 0.62f;
        for (int i = 0; i < n; i++)
        {
            var a = rv.Points[Math.Max(0, i - 1)];
            var b = rv.Points[Math.Min(n - 1, i + 1)];
            var side = (b - a).Normalized().Orthogonal();
            if (i > 0) along += rv.Points[i].DistanceTo(rv.Points[i - 1]);
            var l = rv.Points[i] - side * half;
            var r = rv.Points[i] + side * half;
            verts[i * 2] = new Vector3(l.X, rv.Y[i], l.Y);
            verts[i * 2 + 1] = new Vector3(r.X, rv.Y[i], r.Y);
            uv[i * 2] = new Vector2(0f, along * 0.05f);
            uv[i * 2 + 1] = new Vector2(1f, along * 0.05f);
        }
        int w = 0;
        for (int i = 0; i + 1 < n; i++)
        {
            int a0 = i * 2, b0 = i * 2 + 1, a1 = i * 2 + 2, b1 = i * 2 + 3;
            index[w++] = a0; index[w++] = b0; index[w++] = a1;
            index[w++] = b0; index[w++] = b1; index[w++] = a1;
        }
        AddChild(new MeshInstance3D { Name = "River_" + rv.Name, Mesh = MakeMesh(verts, uv, index), MaterialOverride = _water, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    void AddDisc(WorldPlan.Lake lk)
    {
        const int Seg = 48;
        var verts = new Vector3[Seg + 1];
        var uv = new Vector2[Seg + 1];
        var index = new int[Seg * 3];
        verts[0] = new Vector3(lk.Pos.X, lk.Y, lk.Pos.Y);
        for (int k = 0; k < Seg; k++)
        {
            var p = lk.Pos + Vector2.FromAngle(Mathf.Tau * k / Seg) * (lk.Radius * 1.08f);
            verts[k + 1] = new Vector3(p.X, lk.Y, p.Y);
            uv[k + 1] = new Vector2(1f, 0f);
            index[k * 3] = 0; index[k * 3 + 1] = k + 1; index[k * 3 + 2] = (k + 1) % Seg + 1;
        }
        AddChild(new MeshInstance3D { Name = "Lake_" + lk.Name, Mesh = MakeMesh(verts, uv, index), MaterialOverride = _water, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    void BuildWater()
    {
        _water = new ShaderMaterial { Shader = new Shader { Code = Code } };
        _wood = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1f };
        foreach (var rv in WorldPlan.Rivers) if (rv.Y != null) AddRibbon(rv);
        foreach (var lk in WorldPlan.Lakes) AddDisc(lk);
        GD.Print($"[Water] built {WorldPlan.Rivers.Count} rivers, {WorldPlan.Lakes.Count} lakes");
    }

    // ------------------------------------------------------------ bridges
    void BuildRoadBridges()
    {
        var lines = new List<Vector2[]>();
        foreach (var road in KingdomData.Roads) lines.Add(road.Points);
        BuildBridges(lines, RoadDeckWidth, RoadDeckTop, 1.0f, "RoadBridges");
    }

    void BuildRailBridges()
    {
        var lines = new List<Vector2[]>();
        foreach (var l in RailNetwork.Lines) lines.Add(l.Points);
        BuildBridges(lines, RailDeckWidth, RailDeckTop, 0.8f, "RailBridges");
    }

    void BuildBridges(List<Vector2[]> lines, float width, float top, float railHeight, string name)
    {
        var root = new Node3D { Name = name };
        AddChild(root);
        var boxes = new List<(Transform3D t, Color c)>();
        var woodColor = new Color(0.42f, 0.30f, 0.18f);
        var darkColor = new Color(0.28f, 0.20f, 0.12f);
        int bridges = 0;

        void Box(Basis basis, Vector3 centre, Vector3 size, Color c) =>
            boxes.Add((new Transform3D(basis * Basis.FromScale(size), centre), c));

        foreach (var line in lines)
        {
            if (line == null || line.Length < 2) continue;
            var pts = new List<Vector2>();
            for (int i = 0; i + 1 < line.Length; i++)
            {
                int steps = Math.Max(1, Mathf.CeilToInt(line[i].DistanceTo(line[i + 1]) / SampleStep));
                for (int s = 0; s < steps; s++) pts.Add(line[i].Lerp(line[i + 1], s / (float)steps));
            }
            pts.Add(line[line.Length - 1]);
            int n = pts.Count;
            var wet = new bool[n];
            var ys = new float[n];
            bool any = false;
            for (int i = 0; i < n; i++) { wet[i] = WorldPlan.Wet(pts[i], WetT, out ys[i]); any |= wet[i]; }
            if (!any) continue;

            int at = 0;
            while (at < n)
            {
                if (!wet[at]) { at++; continue; }
                int first = at, last = at;
                for (int j = at + 1; j < n; j++)
                {
                    if (wet[j]) last = j;
                    else if (j - last > 3) break;
                }
                at = last + 1;
                int a = Math.Max(0, first - Margin), b = Math.Min(n - 1, last + Margin);
                var shapes = new List<(Basis basis, Vector3 centre, Vector3 size)>();
                float prev = ys[first];
                var level = new float[n];
                for (int k = a; k <= b; k++)
                {
                    if (wet[k]) prev = ys[k];
                    level[k] = k < first ? ys[first] : k > last ? ys[last] : prev;
                }
                for (int k = a; k < b; k++)
                {
                    var d = pts[k + 1] - pts[k];
                    float len = d.Length();
                    if (len < 0.01f) continue;
                    float yaw = Mathf.Atan2(d.X, d.Y);
                    var basis = new Basis(Vector3.Up, yaw);
                    var mid = (pts[k] + pts[k + 1]) * 0.5f;
                    float y = (level[k] + level[k + 1]) * 0.5f;
                    float deckY = y + top - 0.25f;
                    var deckSize = new Vector3(width, 0.5f, len + 0.3f);
                    Box(basis, new Vector3(mid.X, deckY, mid.Y), deckSize, woodColor);
                    shapes.Add((basis, new Vector3(mid.X, deckY, mid.Y), deckSize));
                    float off = width * 0.5f - 0.12f;
                    var railSize = new Vector3(0.25f, railHeight, len + 0.3f);
                    for (int sideSign = -1; sideSign <= 1; sideSign += 2)
                    {
                        var c = new Vector3(mid.X, y + top + railHeight * 0.5f, mid.Y) + new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw)) * (off * sideSign);
                        Box(basis, c, railSize, darkColor);
                        shapes.Add((basis, c, railSize));
                    }
                    if (k % 4 == 0 && wet[k])
                        Box(basis, new Vector3(mid.X, deckY - 0.25f - 1.6f, mid.Y), new Vector3(width * 0.7f, 3.2f, 1.2f), darkColor);
                }
                var body = new StaticBody3D { Name = "Bridge" + bridges };
                foreach (var sh in shapes)
                    body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = sh.size }, Transform = new Transform3D(sh.basis, sh.centre) });
                root.AddChild(body);
                bridges++;
            }
        }

        if (boxes.Count > 0)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = new BoxMesh { Size = Vector3.One, Material = _wood },
                InstanceCount = boxes.Count
            };
            for (int i = 0; i < boxes.Count; i++)
            {
                mm.SetInstanceTransform(i, boxes[i].t);
                mm.SetInstanceColor(i, boxes[i].c);
            }
            root.AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        GD.Print($"[Water] {name}: {bridges} bridges, {boxes.Count} parts");
    }
}
'@

$newFiles = @(
    @{ File = "scripts\Kingdoms\WorldPlan.cs";   Text = $planCs },
    @{ File = "scripts\Kingdoms\WaterBuilder.cs"; Text = $waterCs }
)

# ------------------------------------------------------------------ chhote badlav
$edits = @(
    @{ File = "scripts\Kingdoms\FrontierTerrain.cs"; Old = '    public float Height(float x, float z)'; New = ('    public float Height(float x, float z) => WorldPlan.Carve(x, z, HeightDry(x, z));   // change2' + "`n" + '' + "`n" + '    float HeightDry(float x, float z)') },
    @{ File = "scripts\Kingdoms\FrontierTerrain.cs"; Old = '        SampleEdges();'; New = ('        SampleEdges();' + "`n" + '        WorldPlan.PrepareWater(Raw);   // change2') },
    @{ File = "scripts\Kingdoms\KingdomBuilder.cs"; Old = '            if (blocked) continue;'; New = ('            if (!blocked && WorldPlan.NearWater(p, 6f)) blocked = true;   // change2' + "`n" + '            if (blocked) continue;') },
    @{ File = "scripts\Kingdoms\RailBuilder.cs"; Old = '        return _land.Height(p.X, p.Y);'; New = ('        float hy = _land.Height(p.X, p.Y);   // change2: rails run level over water' + "`n" + '        float bl = WorldPlan.BridgeLevel(p.X, p.Y);' + "`n" + '        return float.IsNaN(bl) ? hy : Mathf.Max(hy, bl);') },
    @{ File = "scripts\Main.cs"; Old = '        AddChild(new FrontierTerrain { Name = "Frontier" });'; New = ('        AddChild(new FrontierTerrain { Name = "Frontier" });' + "`n" + '        AddChild(new WaterBuilder { Name = "Water" });   // change2') }
)

$work = @{}    # path -> naya text
$orig = @{}    # path -> purana text (ya $null agar file nayi hai)
$crlf = @{}

foreach ($f in $newFiles) {
    $path = Join-Path $Root $f.File
    $text = (NL $f.Text) + "`n"
    if (Test-Path $path) { $orig[$path] = [IO.File]::ReadAllText($path) } else { $orig[$path] = $null }
    if ($null -ne $orig[$path] -and (NL $orig[$path]) -eq $text) { Write-Host "  pehle se: $($f.File)"; continue }
    $work[$path] = $text
}

foreach ($e in $edits) {
    $path = Join-Path $Root $e.File
    if (-not (Test-Path $path)) { throw "$($e.File) nahi mili" }
    if (-not $orig.ContainsKey($path)) {
        $orig[$path] = [IO.File]::ReadAllText($path)
        $crlf[$path] = $orig[$path].Contains("`r`n")
    }
    $text = if ($work.ContainsKey($path)) { $work[$path] } else { NL $orig[$path] }
    $old = NL $e.Old
    $new = NL $e.New
    if ($text.Contains($new)) { Write-Host "  pehle se: $($e.File)"; continue }
    $count = ([regex]::Matches($text, [regex]::Escape($old))).Count
    if ($count -ne 1) { throw "$($e.File): code $count baar mila (1 hona chahiye). Koi file change nahi hui." }
    $work[$path] = $text.Replace($old, $new)
}

if ($work.Count -eq 0) { Write-Host "Sab pehle se laga hua hai" -ForegroundColor Yellow; return }

foreach ($p in @($work.Keys)) {
    $t = $work[$p]
    if ($crlf.ContainsKey($p) -and $crlf[$p]) { $t = $t.Replace("`n", "`r`n") }
    [IO.File]::WriteAllText($p, $t, $Utf8)
    Write-Host "  likha: $p"
}

if (-not $SkipBuild) {
    Push-Location $Root
    $ErrorActionPreference = "Continue"
    & dotnet build KillUnderShowerII.sln
    $code = $LASTEXITCODE
    $ErrorActionPreference = "Stop"
    Pop-Location
    if ($code -ne 0) {
        foreach ($p in @($work.Keys)) {
            if ($null -eq $orig[$p]) { Remove-Item $p -Force } else { [IO.File]::WriteAllText($p, $orig[$p], $Utf8) }
        }
        throw "Build fail hua, purani files wapas rakh di hain. Upar wala error mujhe bhej dein."
    }
}

Write-Host ""
Write-Host "Done - change2 lag gaya." -ForegroundColor Green
Write-Host "  Game chalayein: 2 nadiyan (Silver Run = west, Dusk River = east) aur 5 jheelein bani hongi."
Write-Host "  Jahan sadak/rail paani se guzre wahan lakdi ka pul. Map (M) par neela rang wahi jagah hai."
Write-Host "  Console mein '[Water] built' aur '[Water] RoadBridges: N bridges' dikhna chahiye."

if ($Play) {
    $exe = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
    if (-not (Test-Path $exe)) { throw "Godot exe nahi mila: $exe" }
    Start-Process -FilePath $exe -ArgumentList @("--path", "`"$Root`"") -Wait -NoNewWindow
}