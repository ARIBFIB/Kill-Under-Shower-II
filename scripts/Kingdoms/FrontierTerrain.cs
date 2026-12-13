using Godot;
using System.Collections.Generic;

// change26 - ground outside the home forest, built in pieces around the player
public partial class FrontierTerrain : Node3D
{
    // >>> EDIT THESE <<<
    const float ChunkSize = 120f;
    const int Cells = 24;                 // 24 x 24 squares of 5 m in one piece
    const float BlendDistance = 330f;     // forest edge height fades into the new land over this distance
    const float RoadHalfWidth = 4.5f;
    const float Hills = 16f;              // hill height in the plains
    const float NorthHills = 34f;         // extra hill height in the north

    const float Home = KingdomData.HomeForestHalf;
    const int EdgeSamples = 241;          // every 5 m on each side

    readonly Dictionary<Vector2I, Node3D> _chunks = new();
    readonly float[][] _edge = new float[4][];       // north, south, west, east
    readonly float[][] _sum = new float[4][];
    readonly Dictionary<int, float> _flat = new();
    readonly FastNoiseLite _big = new(), _small = new();
    ShaderMaterial _material;
    Node3D _hero;
    Vector3 _safe;
    bool _hasSafe, _sampling;
    float _base = 40f;
    double _tick;
    public bool Ready_ { get; private set; }

    public override void _Ready()
    {
        _big.Seed = KingdomData.Seed; _big.Frequency = 0.0016f;
        _small.Seed = KingdomData.Seed + 1; _small.Frequency = 0.009f;
    }

    // ------------------------------------------------------------ height of the new land
    float Raw(float x, float z)
    {
        float north = Mathf.SmoothStep(600f, 1700f, -z);
        float h = _base + _big.GetNoise2D(x, z) * (Hills + north * NorthHills) + _small.GetNoise2D(x, z) * 2.5f;
        var c = new Vector2(Mathf.Clamp(x, -Home, Home), Mathf.Clamp(z, -Home, Home));
        float d = c.DistanceTo(new Vector2(x, z));
        if (d >= BlendDistance) return h;
        // which side of the forest is closest
        float dx = Mathf.Abs(x) - Home, dz = Mathf.Abs(z) - Home;
        int side; float along;
        if (dz >= dx) { side = z < 0 ? 0 : 1; along = c.X; }
        else { side = x < 0 ? 2 : 3; along = c.Y; }
        return Mathf.Lerp(Edge(side, along, d * 0.5f), h, Mathf.SmoothStep(0f, BlendDistance, d));
    }

    // average forest edge height; the window grows with distance so there are no long stripes
    float Edge(int side, float along, float window)
    {
        float f = Mathf.Clamp((along + Home) / (Home * 2f) * (EdgeSamples - 1), 0, EdgeSamples - 1);
        int w = (int)(window / 5f);
        if (w == 0)
        {
            int i = Mathf.Min((int)f, EdgeSamples - 2);
            return Mathf.Lerp(_edge[side][i], _edge[side][i + 1], f - i);
        }
        int a = Mathf.Max(0, Mathf.RoundToInt(f) - w), b = Mathf.Min(EdgeSamples - 1, Mathf.RoundToInt(f) + w);
        return (_sum[side][b + 1] - _sum[side][a]) / (b - a + 1);
    }

    float KingdomGround(int i)
    {
        if (!_flat.TryGetValue(i, out var y)) { var p = KingdomData.All[i].Pos; _flat[i] = y = Raw(p.X, p.Y); }
        return y;
    }

    // final height: kingdoms get flat ground for their buildings
    public float Height(float x, float z) => WorldPlan.Carve(x, z, HeightDry(x, z));   // change2

    float HeightDry(float x, float z)
    {
        float h = Raw(x, z);
        var p = new Vector2(x, z);
        for (int i = 1; i < KingdomData.All.Count; i++)
        {
            var k = KingdomData.All[i];
            float reach = k.Radius + 90f;
            if (Mathf.Abs(x - k.Pos.X) > reach || Mathf.Abs(z - k.Pos.Y) > reach) continue;
            float d = p.DistanceTo(k.Pos);
            if (d < reach) h = Mathf.Lerp(KingdomGround(i), h, Mathf.SmoothStep(k.Radius, reach, d));
        }
        return h;
    }

    // height of the original forest ground, NaN when nothing is there
    float ForestGround(float x, float z)
    {
        var space = GetWorld3D().DirectSpaceState;
        var exclude = new Godot.Collections.Array<Rid>();
        for (int i = 0; i < 16; i++)
        {
            var q = PhysicsRayQueryParameters3D.Create(new Vector3(x, 400, z), new Vector3(x, -400, z));
            q.Exclude = exclude;
            var hit = space.IntersectRay(q);
            if (hit.Count == 0) break;
            var body = hit["collider"].As<Node>();
            if (body != null && body.GetParent() != null && body.GetParent().Name.ToString().ToLower().StartsWith("terrain"))
                return hit["position"].AsVector3().Y;
            exclude.Add(hit["rid"].AsRid());
        }
        return float.NaN;
    }

    void SampleEdges()
    {
        float total = 0; int found = 0;
        for (int side = 0; side < 4; side++)
        {
            _edge[side] = new float[EdgeSamples];
            for (int i = 0; i < EdgeSamples; i++)
            {
                float along = -Home + i * (Home * 2f / (EdgeSamples - 1));
                float y = float.NaN;
                for (float inset = 0.5f; inset < 40f && float.IsNaN(y); inset += 4f)
                {
                    float a = Mathf.Clamp(along, -Home + inset, Home - inset);
                    float fixedAt = (side == 0 || side == 2) ? -Home + inset : Home - inset;
                    y = side < 2 ? ForestGround(a, fixedAt) : ForestGround(fixedAt, a);
                }
                _edge[side][i] = y;
                if (!float.IsNaN(y)) { total += y; found++; }
            }
        }
        if (found > 0) _base = total / found;
        for (int side = 0; side < 4; side++)
        {
            float last = _base;
            _sum[side] = new float[EdgeSamples + 1];
            for (int i = 0; i < EdgeSamples; i++)
            {
                if (float.IsNaN(_edge[side][i])) _edge[side][i] = last; else last = _edge[side][i];
                _sum[side][i + 1] = _sum[side][i] + _edge[side][i];
            }
        }
        GD.Print($"[Frontier] edge points found {found}/{EdgeSamples * 4}, base height {_base:0.0}");
    }

    // ------------------------------------------------------------ mesh
    static bool InsideHome(Vector2I c)
    {
        int n = Mathf.RoundToInt(Home / ChunkSize);
        return c.X >= -n && c.X < n && c.Y >= -n && c.Y < n;
    }

    static Vector2I ChunkAt(float x, float z) => new(Mathf.FloorToInt(x / ChunkSize), Mathf.FloorToInt(z / ChunkSize));

    void Build(Vector2I c)
    {
        if (_chunks.ContainsKey(c) || InsideHome(c)) return;
        float limit = KingdomData.WorldHalf + ChunkSize;
        float x0 = c.X * ChunkSize, z0 = c.Y * ChunkSize, step = ChunkSize / Cells;
        if (x0 > limit || z0 > limit || x0 + ChunkSize < -limit || z0 + ChunkSize < -limit) return;

        // only the road pieces close to this chunk
        var area = new Rect2(x0, z0, ChunkSize, ChunkSize).Grow(25f);
        var near = new List<(Vector2 a, Vector2 b, float kind)>();
        foreach (var road in KingdomData.Roads)
            for (int i = 0; i + 1 < road.Points.Length; i++)
            {
                Vector2 a = road.Points[i], b = road.Points[i + 1];
                if (area.Intersects(new Rect2(a, Vector2.Zero).Expand(b).Grow(1f)))
                    near.Add((a, b, (int)road.Kind * 0.5f));
            }

        int n = Cells + 1, wide = Cells + 3;
        var h = new float[wide * wide];                  // one extra ring for smooth normals
        for (int j = 0; j < wide; j++)
            for (int i = 0; i < wide; i++)
                h[j * wide + i] = Height(x0 + (i - 1) * step, z0 + (j - 1) * step);

        var verts = new Vector3[n * n];
        var norms = new Vector3[n * n];
        var colors = new Color[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int k = j * n + i, m = (j + 1) * wide + i + 1;
                float x = x0 + i * step, z = z0 + j * step;
                verts[k] = new Vector3(x, h[m], z);
                norms[k] = new Vector3(h[m - 1] - h[m + 1], step * 2f, h[m - wide] - h[m + wide]).Normalized();
                float best = 20f, kind = 1f;
                var p = new Vector2(x, z);
                foreach (var s in near)
                {
                    float d = Geometry2D.GetClosestPointToSegment(p, s.a, s.b).DistanceTo(p);
                    if (d < best) { best = d; kind = s.kind; }
                }
                float town = 0f;
                for (int t = 1; t < KingdomData.All.Count; t++)
                {
                    var kd = KingdomData.All[t];
                    float d = p.DistanceTo(kd.Pos);
                    if (d < kd.Radius) town = Mathf.Max(town, 1f - Mathf.SmoothStep(kd.Radius * 0.35f, kd.Radius * 0.55f, d));
                }
                colors[k] = new Color(kind, town, 0f, best / 20f);
            }

        var index = new int[Cells * Cells * 6];
        int w = 0;
        for (int j = 0; j < Cells; j++)
            for (int i = 0; i < Cells; i++)
            {
                int a = j * n + i, b = a + 1, d = a + n, e = d + 1;
                index[w++] = a; index[w++] = b; index[w++] = d;
                index[w++] = b; index[w++] = e; index[w++] = d;
            }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = index;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        var node = new Node3D { Name = $"Land_{c.X}_{c.Y}" };
        node.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = _material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        var faces = new Vector3[index.Length];
        for (int i = 0; i < index.Length; i++) faces[i] = verts[index[i]];
        var shape = new ConcavePolygonShape3D { Data = faces, BackfaceCollision = true };
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = shape });
        node.AddChild(body);
        AddSeam(node, c, x0, z0, step);
        AddChild(node);
        _chunks[c] = node;
    }

    // a hidden strip that reaches a little under the forest edge, so no crack stays open
    void AddSeam(Node3D node, Vector2I c, float x0, float z0, float step)
    {
        var faces = new List<Vector3>();
        void Strip(int side, Vector2 from, Vector2 dir, Vector2 inward)
        {
            for (int i = 0; i < Cells; i++)
            {
                Vector2 a = from + dir * (step * i), b = from + dir * (step * (i + 1));
                if (Mathf.Abs(a.Dot(dir)) > Home + 0.1f || Mathf.Abs(b.Dot(dir)) > Home + 0.1f) continue;
                var a0 = new Vector3(a.X, Height(a.X, a.Y), a.Y);
                var b0 = new Vector3(b.X, Height(b.X, b.Y), b.Y);
                var a1 = a0 + new Vector3(inward.X * 6f, -0.8f, inward.Y * 6f);
                var b1 = b0 + new Vector3(inward.X * 6f, -0.8f, inward.Y * 6f);
                faces.AddRange(new[] { a0, b0, a1, b0, b1, a1 });
            }
        }
        float x1 = x0 + ChunkSize, z1 = z0 + ChunkSize;
        if (Mathf.IsEqualApprox(z1, -Home)) Strip(0, new Vector2(x0, z1), Vector2.Right, new Vector2(0, 1));
        if (Mathf.IsEqualApprox(z0, Home)) Strip(1, new Vector2(x0, z0), Vector2.Right, new Vector2(0, -1));
        if (Mathf.IsEqualApprox(x1, -Home)) Strip(2, new Vector2(x1, z0), Vector2.Down, new Vector2(1, 0));
        if (Mathf.IsEqualApprox(x0, Home)) Strip(3, new Vector2(x0, z0), Vector2.Down, new Vector2(-1, 0));
        if (faces.Count == 0) return;
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = faces.ToArray(), BackfaceCollision = true } });
        node.AddChild(body);
    }

    // ------------------------------------------------------------ material
    const string Code = @"
shader_type spatial;
render_mode cull_disabled, specular_disabled;
uniform sampler2D grass : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D dirt : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D stone : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D rock : source_color, filter_linear_mipmap, repeat_enable;
varying vec3 wpos;
varying vec3 wnrm;
void vertex() {
    wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    wnrm = NORMAL;
}
void fragment() {
    vec2 uv = wpos.xz * 0.3;
    vec3 col = texture(grass, uv).rgb;
    col *= 0.9 + 0.2 * sin(wpos.x * 0.021) * sin(wpos.z * 0.017);
    col = mix(col, texture(rock, uv * 0.6).rgb, smoothstep(0.12, 0.30, 1.0 - normalize(wnrm).y));
    col = mix(col, texture(dirt, uv).rgb, COLOR.g);
    float dist = COLOR.a * 20.0;
    float road = 1.0 - smoothstep(ROAD_HALF - 0.8, ROAD_HALF + 0.8, dist);
    if (road > 0.0) {
        vec3 paved = texture(stone, uv).rgb;
        vec3 brick = paved * vec3(1.15, 0.72, 0.58);
        vec3 earth = texture(dirt, uv).rgb * vec3(0.95, 0.80, 0.60);
        vec3 surface = COLOR.r < 0.25 ? paved : (COLOR.r < 0.75 ? brick : earth);
        col = mix(col, surface, road);
    }
    ALBEDO = col;
    ROUGHNESS = 1.0;
}
";

    static Texture2D Load(string name, Color fallback)
    {
        string abs = ProjectSettings.GlobalizePath($"res://assets/ground_tex/{name}_color.png");
        Image img = System.IO.File.Exists(abs) ? Image.LoadFromFile(abs) : null;
        if (img == null) { img = Image.CreateEmpty(8, 8, false, Image.Format.Rgb8); img.Fill(fallback); }
        else img.Resize(512, 512);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    void MakeMaterial()
    {
        var shader = new Shader { Code = Code.Replace("ROAD_HALF", RoadHalfWidth.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)) };
        _material = new ShaderMaterial { Shader = shader };
        _material.SetShaderParameter("grass", Load("grass_a", new Color(0.30f, 0.45f, 0.22f)));
        _material.SetShaderParameter("dirt", Load("pebbles_a", new Color(0.45f, 0.38f, 0.28f)));
        _material.SetShaderParameter("stone", Load("sidewalk_a", new Color(0.55f, 0.55f, 0.52f)));
        _material.SetShaderParameter("rock", Load("rock", new Color(0.42f, 0.40f, 0.38f)));
    }

    // ------------------------------------------------------------ streaming
    async void Start()
    {
        _sampling = true;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        SampleEdges();
        WorldPlan.PrepareWater(Raw);   // change2
        MakeMaterial();
        // the ring that touches the forest is built first
        int n = Mathf.RoundToInt(Home / ChunkSize);
        for (int i = -n - 1; i <= n; i++)
        {
            foreach (var c in new[] { new Vector2I(i, -n - 1), new Vector2I(i, n), new Vector2I(-n - 1, i), new Vector2I(n, i) })
                Build(c);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        Ready_ = true;
        GD.Print("[Frontier] ready");
    }

    int Radius()
    {
        var cam = GetViewport().GetCamera3D();
        float far = cam == null ? 200f : cam.Far;
        return Mathf.Clamp(Mathf.CeilToInt(far / ChunkSize) + 1, 2, 4);
    }

    // builds at most one missing piece per call, removes pieces that are far away
    void Stream(Vector3 at)
    {
        var centre = ChunkAt(at.X, at.Z);
        int r = Radius();
        Vector2I? best = null;
        int bestD = int.MaxValue;
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                var c = centre + new Vector2I(dx, dz);
                if (_chunks.ContainsKey(c) || InsideHome(c)) continue;
                int d = dx * dx + dz * dz;
                if (d < bestD && Mathf.Abs(c.X + 0.5f) * ChunkSize < KingdomData.WorldHalf + ChunkSize && Mathf.Abs(c.Y + 0.5f) * ChunkSize < KingdomData.WorldHalf + ChunkSize)
                { best = c; bestD = d; }
            }
        if (best != null) Build(best.Value);

        var gone = new List<Vector2I>();
        foreach (var key in _chunks.Keys)
            if (Mathf.Max(Mathf.Abs(key.X - centre.X), Mathf.Abs(key.Y - centre.Y)) > r + 1) gone.Add(key);
        foreach (var key in gone) { _chunks[key].QueueFree(); _chunks.Remove(key); }
    }

    void BuildAround(Vector3 at)
    {
        var centre = ChunkAt(at.X, at.Z);
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                Build(centre + new Vector2I(dx, dz));
    }

    static bool InForest(float x, float z) => Mathf.Abs(x) < Home && Mathf.Abs(z) < Home;

    void Place(Vector3 pos)
    {
        if (_hero is CharacterBody3D body) body.Velocity = Vector3.Zero;
        _hero.GlobalPosition = pos;
    }

    public void Teleport(Vector2 target)
    {
        if (!Ready_ || _hero == null || !IsInstanceValid(_hero)) return;
        float edge = KingdomData.WorldHalf - 20f;
        target = target.Clamp(new Vector2(-edge, -edge), new Vector2(edge, edge));
        if (target.Length() < 60f) target = new Vector2(0, 25);          // home village spawn
        float y;
        if (InForest(target.X, target.Y))
        {
            y = ForestGround(target.X, target.Y);
            if (float.IsNaN(y)) { target = new Vector2(0, 25); y = ForestGround(0, 25); }
            if (float.IsNaN(y)) return;
        }
        else y = Height(target.X, target.Y);
        var pos = new Vector3(target.X, y + 1.5f, target.Y);
        BuildAround(pos);
        _hasSafe = false;
        Place(pos);
        GD.Print($"[Frontier] travel to {pos}");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (GetParent().GetNodeOrNull("World") is not WorldLoader world) return;
        if (!_sampling) { if (world.Loaded && (world.CollisionReady || world.Built >= 3)) Start(); return; }
        if (!Ready_) return;
        if (_hero == null || !IsInstanceValid(_hero))
        {
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as Node3D;
            if (_hero == null) return;
        }

        var p = _hero.GlobalPosition;
        // invisible wall at the end of the world
        float limit = KingdomData.WorldHalf - 5f;
        if (Mathf.Abs(p.X) > limit || Mathf.Abs(p.Z) > limit)
        {
            p.X = Mathf.Clamp(p.X, -limit, limit);
            p.Z = Mathf.Clamp(p.Z, -limit, limit);
            _hero.GlobalPosition = p;
        }

        if (!InForest(p.X, p.Z))
        {
            if (!_chunks.ContainsKey(ChunkAt(p.X, p.Z))) BuildAround(p);
            float ground = Height(p.X, p.Z);
            if (p.Y < ground - 4f) Place(new Vector3(p.X, ground + 1.5f, p.Z));
        }
        else if (_hero is CharacterBody3D body)
        {
            // a hole in the old map: go back to the last good spot instead of the start
            if (body.IsOnFloor()) { if (!_hasSafe || p.DistanceTo(_safe) > 4f) { _safe = p; _hasSafe = true; } }
            else if (_hasSafe && p.Y < _safe.Y - 45f) Place(_safe + Vector3.Up * 1.5f);
        }

        _tick += delta;
        if (_tick >= 0.12) { _tick = 0; Stream(_hero.GlobalPosition); }
    }
}