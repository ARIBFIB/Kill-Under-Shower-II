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
