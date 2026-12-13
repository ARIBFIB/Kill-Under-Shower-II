using Godot;
using System;
using System.Collections.Generic;

public partial class WorldLoader : Node3D
{
    [Export] public string GlbPath = "res://assets/world/world_forest_hq_5.glb";
    [Export] public int MaxTrisPerSurface = 3000000;

    // forest collision only near the village (metres from 0,0). Smaller = less memory
    const float ForestColRadius = 70f;
    private readonly Dictionary<(Rid, int), ConcavePolygonShape3D> _shapeCache = new();
    private int _skipFar, _reused;

    public Aabb Bounds { get; private set; } = new Aabb(Vector3.Zero, Vector3.One);
    public bool Loaded { get; private set; } = false;
    public bool CollisionReady { get; private set; } = false;
    public int Built => _built;
    public int Total => _total;

    private readonly List<(MeshInstance3D mi, int surf, float pri)> _list = new List<(MeshInstance3D, int, float)>();
    private readonly Queue<(MeshInstance3D mi, int surf)> _queue = new Queue<(MeshInstance3D, int)>();
    private int _total, _built, _skipAlpha, _skipWater, _skipBig, _skipEmpty;
    private string _logPath;

    private void Log(string msg)
    {
        GD.Print(msg);
        try { System.IO.File.AppendAllText(_logPath, msg + "\n"); } catch { }
    }

    public override void _Ready()
    {
        if (!OS.HasFeature("editor"))
            System.IO.Directory.SetCurrentDirectory(System.IO.Path.GetDirectoryName(OS.GetExecutablePath()));
        _logPath = ProjectSettings.GlobalizePath("res://collision.log");
        try { System.IO.File.WriteAllText(_logPath, ""); } catch { }

        string abs = ProjectSettings.GlobalizePath(GlbPath);
        if (!System.IO.File.Exists(abs)) { GD.PushError("World GLB not found: " + abs); return; }

        var doc = new GltfDocument();
        var state = new GltfState();
        var err = doc.AppendFromFile(abs, state);
        if (err != Error.Ok) { GD.PushError("GLB load failed: " + err); return; }

        Node scene = doc.GenerateScene(state);
        if (scene == null) { GD.PushError("GenerateScene null"); return; }

        scene.Name = "Terrain";
        AddChild(scene);

        bool first = true;
        Aabb total = new Aabb();
        Walk(scene, ref total, ref first);
        if (!first) Bounds = total;

        // order: big non-forest surfaces first (terrain, rocks), forest_* last
        _list.Sort((a, b) => a.pri.CompareTo(b.pri));
        foreach (var it in _list) _queue.Enqueue((it.mi, it.surf));
        _total = _queue.Count;
        Loaded = true;

        Log("World loaded. Bounds pos=" + Bounds.Position + " size=" + Bounds.Size);
        Log("Collision queue: " + _total + " (skip alpha=" + _skipAlpha + ", water=" + _skipWater + ")");
        int n = 0;
        foreach (var it in _list) { if (n++ < 8) Log("  first: " + it.mi.Name + " surf " + it.surf + " pri=" + it.pri); }
    }

    private void Walk(Node n, ref Aabb total, ref bool first)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            Aabb a = mi.GlobalTransform * mi.GetAabb();
            if (first) { total = a; first = false; }
            else total = total.Merge(a);

            string lname = mi.Name.ToString().ToLower();
            bool isWater = lname.Contains("water");
            float area = a.Size.X * a.Size.Z;
            float pri = -area;
            if (lname.StartsWith("forest")) pri += 1e12f;

            int sc = mi.Mesh.GetSurfaceCount();
            for (int s = 0; s < sc; s++)
            {
                if (isWater) { _skipWater++; continue; }
                var mat = mi.GetActiveMaterial(s);
                if (mat is BaseMaterial3D bm && bm.Transparency != BaseMaterial3D.TransparencyEnum.Disabled)
                { _skipAlpha++; continue; }
                _list.Add((mi, s, pri));
            }
        }

        foreach (Node c in n.GetChildren())
            Walk(c, ref total, ref first);
    }

    public override void _Process(double delta)
    {
        if (!Loaded || CollisionReady) return;

        ulong start = Time.GetTicksMsec();
        while (_queue.Count > 0 && Time.GetTicksMsec() - start < 8)
        {
            var (mi, s) = _queue.Dequeue();
            BuildSurface(mi, s);
        }

        if (_queue.Count == 0)
        {
            CollisionReady = true;
            SetProcess(false);
            Log("Collision done. farForestSkipped=" + _skipFar + " reused=" + _reused + " built=" + _built + " skipBig=" + _skipBig + " skipEmpty=" + _skipEmpty);
        }
    }

    private void BuildSurface(MeshInstance3D mi, int s)
    {
        // Log("col: " + mi.Name + " surf " + s + " (" + (_built + 1) + "/" + _total + ")");

        var mesh = mi.Mesh;
        if (mi.Name.ToString().ToLower().StartsWith("forest"))
        {
            Aabb wb = mi.GlobalTransform * mi.GetAabb();
            float dx = Mathf.Max(Mathf.Max(wb.Position.X, -wb.End.X), 0f);
            float dz = Mathf.Max(Mathf.Max(wb.Position.Z, -wb.End.Z), 0f);
            if (dx * dx + dz * dz > ForestColRadius * ForestColRadius) { _skipFar++; return; }
        }
        var key = (mesh.GetRid(), s);
        if (_shapeCache.TryGetValue(key, out var cached))
        {
            var reuseBody = new StaticBody3D { Name = "AutoCol" + s };
            reuseBody.AddChild(new CollisionShape3D { Shape = cached });
            mi.AddChild(reuseBody);
            _built++; _reused++;
            return;
        }
        if (mesh is not ArrayMesh am || am.SurfaceGetPrimitiveType(s) != Mesh.PrimitiveType.Triangles) { _skipEmpty++; return; }

        var arrays = mesh.SurfaceGetArrays(s);
        var vVar = arrays[(int)Mesh.ArrayType.Vertex];
        if (vVar.VariantType == Variant.Type.Nil) { _skipEmpty++; return; }
        var verts = vVar.AsVector3Array();

        var iVar = arrays[(int)Mesh.ArrayType.Index];
        int[] idx = iVar.VariantType == Variant.Type.Nil ? new int[0] : iVar.AsInt32Array();

        int count = idx.Length > 0 ? idx.Length : verts.Length;
        int tris = count / 3;
        if (tris <= 0) { _skipEmpty++; return; }
        if (tris > MaxTrisPerSurface)
        {
            Log("  skip (bohat bada): tris=" + tris);
            _skipBig++;
            return;
        }

        var faces = new Vector3[tris * 3];
        if (idx.Length > 0)
            for (int i = 0; i < tris * 3; i++) faces[i] = verts[idx[i]];
        else
            for (int i = 0; i < tris * 3; i++) faces[i] = verts[i];

        var shape = new ConcavePolygonShape3D();
        shape.Data = faces;
        shape.BackfaceCollision = true;
        _shapeCache[key] = shape;

        var body = new StaticBody3D { Name = "AutoCol" + s };
        body.AddChild(new CollisionShape3D { Shape = shape });
        mi.AddChild(body);
        _built++;
    }
}