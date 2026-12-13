using Godot;
using System.Collections.Generic;

// change19 - AK Weapons Shop: the tools pack is split into pieces and hung on the walls
public partial class WeaponShop : Node
{
    // >>> EDIT THESE <<<
    static readonly Vector3 ShopPos = new(-11f, 0f, 46f);
    const float ShopYawDeg = 90f;            // door faces local +Z; try 0 / 90 / 180 / 270
    const float WallH = 3.2f;
    const float MedianToolLength = 0.45f;    // typical tool size in metres (all tools scale together)
    const float MaxToolLength = 1.3f;        // the biggest tool is never longer than this
    const bool ShowSign = true;              // 3D name board above the door
    const float FloorTop = 0.03f;
    const float Half = 3f;                   // room is 6 x 6 m

    Node3D _root, _shop;
    CharacterBody3D _hero;
    string _logPath;

    void Log(string m)
    {
        GD.Print(m);
        try { System.IO.File.AppendAllText(_logPath, m + "\n"); } catch { }
    }

    public override async void _Ready()
    {
        _logPath = ProjectSettings.GlobalizePath("res://weaponshop.log");
        try { System.IO.File.WriteAllText(_logPath, ""); } catch { }
        while (IsInsideTree())
        {
            await ToSignal(GetTree().CreateTimer(1.5), SceneTreeTimer.SignalName.Timeout);
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (_hero != null && !float.IsNaN(GroundY(ShopPos.X, ShopPos.Z))) break;
        }
        if (!IsInsideTree()) return;
        try { Build(); } catch (System.Exception ex) { Log("[Weapons] ERROR: " + ex); }
    }

    // ------------------------------------------------------------ helpers
    float GroundY(float x, float z)
    {
        var q = PhysicsRayQueryParameters3D.Create(new Vector3(x, 300, z), new Vector3(x, -300, z));
        if (_hero != null) q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = GetViewport().World3D.DirectSpaceState.IntersectRay(q);
        return hit.Count > 0 ? hit["position"].AsVector3().Y : float.NaN;
    }

    static string FindModel(string resDir)
    {
        string abs = ProjectSettings.GlobalizePath(resDir);
        if (!System.IO.Directory.Exists(abs)) return null;
        foreach (var ext in new[] { ".glb", ".gltf" })
            foreach (var f in System.IO.Directory.GetFiles(abs, "*", System.IO.SearchOption.AllDirectories))
                if (f.ToLower().EndsWith(ext) && !f.Contains("__MACOSX")) return f.Replace('\\', '/');
        return null;
    }

    Node3D LoadModel(string path)
    {
        var doc = new GltfDocument();
        var state = new GltfState();
        var err = doc.AppendFromFile(path, state);
        if (err != Error.Ok) { Log($"[Weapons] load failed {path}: {err}"); return null; }
        return doc.GenerateScene(state) as Node3D;
    }

    static StandardMaterial3D Mat(Color c) => new StandardMaterial3D { AlbedoColor = c, Roughness = 0.85f };

    static Aabb Rot(Basis b, Aabb a) => new Transform3D(b, Vector3.Zero) * a;

    // bounds of a node (itself + all children) in the space of its parent
    static void Accum(Node3D n, Transform3D t, ref Aabb box, ref bool first)
    {
        var tt = t * n.Transform;
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            var a = tt * mi.Mesh.GetAabb();
            box = first ? a : box.Merge(a);
            first = false;
        }
        foreach (var ch in n.GetChildren())
            if (ch is Node3D c) Accum(c, tt, ref box, ref first);
    }

    void AddBlock(Node3D parent, Vector3 size, Vector3 pos, Color color)
    {
        var body = new StaticBody3D { Position = pos };
        body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = Mat(color) } });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        parent.AddChild(body);
    }

    void Prop(string res, Vector3 local, float yawDeg)
    {
        var ps = ResourceLoader.Load<PackedScene>(res);
        if (ps == null) { Log("[Weapons] missing " + res); return; }
        var n = ps.Instantiate<Node3D>();
        _shop.AddChild(n);
        var w = _shop.GlobalTransform * local;
        float g = GroundY(w.X, w.Z);
        n.GlobalPosition = new Vector3(w.X, float.IsNaN(g) ? _shop.GlobalPosition.Y : g, w.Z);
        n.RotationDegrees = new Vector3(0, ShopYawDeg + yawDeg, 0);
    }

    // ------------------------------------------------------------ build
    void Build()
    {
        float y = GroundY(ShopPos.X, ShopPos.Z);
        _root = new Node3D { Name = "WeaponShopArea" };
        GetParent().AddChild(_root);
        _shop = new Node3D { Name = "AKWeaponsShop" };
        _root.AddChild(_shop);
        _shop.GlobalPosition = new Vector3(ShopPos.X, y, ShopPos.Z);
        _shop.RotationDegrees = new Vector3(0, ShopYawDeg, 0);

        // level the ground: floor at the highest terrain point, stone foundation fills below
        float hi = y, lo = y;
        for (int a = -3; a <= 3; a++)
            for (int b = -3; b <= 3; b++)
            {
                var wp = _shop.GlobalTransform * new Vector3(a * 1.1f, 0, b * 1.1f);
                float g = GroundY(wp.X, wp.Z);
                if (float.IsNaN(g)) continue;
                hi = Mathf.Max(hi, g);
                lo = Mathf.Min(lo, g);
            }
        _shop.GlobalPosition = new Vector3(ShopPos.X, hi, ShopPos.Z);
        float depth = (hi - lo) + 0.8f;

        var stone = new Color(0.55f, 0.52f, 0.48f);
        var wood = new Color(0.33f, 0.22f, 0.13f);
        var plaster = new Color(0.66f, 0.58f, 0.46f);

        AddBlock(_shop, new Vector3(6.6f, depth, 6.6f), new Vector3(0, FloorTop - depth * 0.5f, 0), stone);
        _shop.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(6f, 0.02f, 6f), Material = Mat(new Color(0.30f, 0.20f, 0.12f)) },
            Position = new Vector3(0, FloorTop + 0.01f, 0)
        });

        // ramp from the door down to the terrain
        var rampWorld = _shop.GlobalTransform * new Vector3(0, 0, 5.4f);
        float rampGround = GroundY(rampWorld.X, rampWorld.Z);
        float step = float.IsNaN(rampGround) ? 0f : (hi + FloorTop - rampGround);
        if (step > 0.05f)
        {
            float run = 2.1f;
            float len = Mathf.Sqrt(run * run + step * step);
            var ramp = new StaticBody3D
            {
                Position = new Vector3(0, FloorTop - step * 0.5f - 0.05f, 3.3f + run * 0.5f),
                RotationDegrees = new Vector3(Mathf.RadToDeg(Mathf.Atan2(step, run)), 0, 0)
            };
            var rs = new Vector3(2.4f, 0.1f, len);
            ramp.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = rs, Material = Mat(stone) } });
            ramp.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = rs } });
            _shop.AddChild(ramp);
        }

        // walls (door gap 2 m wide in the middle of the front wall, local +Z)
        AddBlock(_shop, new Vector3(6.3f, WallH, 0.3f), new Vector3(0, WallH * 0.5f, -Half), plaster);
        AddBlock(_shop, new Vector3(0.3f, WallH, 6.3f), new Vector3(-Half, WallH * 0.5f, 0), plaster);
        AddBlock(_shop, new Vector3(0.3f, WallH, 6.3f), new Vector3(Half, WallH * 0.5f, 0), plaster);
        AddBlock(_shop, new Vector3(2f, WallH, 0.3f), new Vector3(-2f, WallH * 0.5f, Half), plaster);
        AddBlock(_shop, new Vector3(2f, WallH, 0.3f), new Vector3(2f, WallH * 0.5f, Half), plaster);
        float lintel = WallH - 2.4f;
        AddBlock(_shop, new Vector3(2f, lintel, 0.3f), new Vector3(0, 2.4f + lintel * 0.5f, Half), wood);

        // counter in the middle
        AddBlock(_shop, new Vector3(2.0f, 1.0f, 0.7f), new Vector3(0, 0.5f, -0.2f), wood);

        // tool boards on back, left and right walls
        var holders = new Node3D[3];
        var wpos = new[] { new Vector3(0, 0, -2.85f), new Vector3(-2.85f, 0, 0), new Vector3(2.85f, 0, 0) };
        var wyaw = new[] { 0f, 90f, -90f };
        for (int i = 0; i < 3; i++)
        {
            holders[i] = new Node3D { Position = wpos[i], RotationDegrees = new Vector3(0, wyaw[i], 0) };
            _shop.AddChild(holders[i]);
            holders[i].AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(5.5f, 2.3f, 0.05f), Material = Mat(wood) },
                Position = new Vector3(0, 1.55f, 0.025f)
            });
        }
        string file = FindModel("res://assets/weapons/tools");
        if (file == null) Log("[Weapons] tools model not found in assets/weapons/tools");
        else HangTools(file, holders);

        // light
        _shop.AddChild(new OmniLight3D { Position = new Vector3(0, WallH - 0.5f, -1.0f), LightColor = new Color(1f, 0.8f, 0.55f), OmniRange = 9f, LightEnergy = 1.6f });
        _shop.AddChild(new OmniLight3D { Position = new Vector3(0, WallH - 0.5f, 1.8f), LightColor = new Color(1f, 0.8f, 0.55f), OmniRange = 9f, LightEnergy = 1.2f });

        if (ShowSign)
            _shop.AddChild(new Label3D
            {
                Text = "AK WEAPONS SHOP", Position = new Vector3(0, WallH + 0.5f, Half + 0.2f), FontSize = 96, PixelSize = 0.006f,
                OutlineSize = 18, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, Modulate = new Color(1f, 0.8f, 0.35f)
            });

        // props
        Prop("res://assets/shared/barrel.glb", new Vector3(-2.3f, 0, 2.4f), 0f);
        Prop("res://assets/shared/barrel.glb", new Vector3(2.3f, 0, 2.4f), 40f);
        Prop("res://assets/shared/training_dummy.glb", new Vector3(-4.4f, 0, 4.2f), 200f);
        Prop("res://assets/shared/barrel.glb", new Vector3(4.2f, 0, 3.8f), 15f);

        Log($"[Weapons] shop built at {_shop.GlobalPosition}");
    }

    // ------------------------------------------------------------ tools
    void HangTools(string file, Node3D[] holders)
    {
        var root = LoadModel(file);
        if (root == null) return;

        // go down through single-child wrapper nodes
        Node3D cont = root;
        while (cont.GetChildCount() == 1 && cont.GetChild(0) is Node3D only && only is not MeshInstance3D) cont = only;

        var pieces = new List<(Node3D node, Aabb box)>();
        foreach (var ch in cont.GetChildren())
        {
            if (ch is not Node3D n) continue;
            var box = new Aabb();
            bool first = true;
            Accum(n, Transform3D.Identity, ref box, ref first);
            if (first || box.GetLongestAxisSize() < 0.001f) continue;
            pieces.Add((n, box));
        }
        Log($"[Weapons] tools model: {pieces.Count} pieces under '{cont.Name}'");
        foreach (var p in pieces) Log($"[Weapons]   piece {p.node.Name} size {p.box.Size}");

        // find which way the pack is laid out and stand it up facing +Z
        var whole = new Aabb();
        bool f2 = true;
        foreach (var p in pieces) { whole = f2 ? p.box : whole.Merge(p.box); f2 = false; }
        if (f2) { var b0 = new Aabb(); bool fa = true; Accum(root, Transform3D.Identity, ref b0, ref fa); whole = b0; }
        var ws = whole.Size;
        Basis R = Basis.Identity;
        if (ws.Y <= ws.X && ws.Y <= ws.Z) R = new Basis(Vector3.Right, Mathf.Pi / 2f);
        else if (ws.X <= ws.Y && ws.X <= ws.Z) R = new Basis(Vector3.Up, -Mathf.Pi / 2f);
        Log($"[Weapons] whole size {ws}");

        if (pieces.Count < 3 || pieces.Count > 80)
        {
            Log("[Weapons] using single wall display");
            WholeDisplay(root, R, holders[0]);
            return;
        }

        // one scale for every tool so their relative sizes stay right
        var lens = new List<float>();
        float maxLen = 0.001f;
        foreach (var p in pieces)
        {
            float l = Rot(R, p.box).GetLongestAxisSize();
            lens.Add(l);
            maxLen = Mathf.Max(maxLen, l);
        }
        lens.Sort();
        float median = Mathf.Max(0.001f, lens[lens.Count / 2]);
        float s = Mathf.Min(MedianToolLength / median, MaxToolLength / maxLen);
        Log($"[Weapons] scale {s:0.0000}");

        var basisRS = R.Scaled(Vector3.One * s);
        pieces.Sort((a, b) => Rot(R, b.box).Size.Y.CompareTo(Rot(R, a.box).Size.Y));

        int wall = 0, placed = 0;
        float x = -2.55f, rowTop = 2.55f, rowH = 0f;
        foreach (var p in pieces)
        {
            var rb = Rot(R, p.box);
            var sz = rb.Size * s;
            if (wall > 2) { p.node.QueueFree(); continue; }
            if (x + sz.X > 2.6f) { x = -2.55f; rowTop -= rowH + 0.12f; rowH = 0f; }
            if (rowTop - sz.Y < 0.45f)
            {
                wall++;
                x = -2.55f; rowTop = 2.55f; rowH = 0f;
                if (wall > 2) continue;
            }
            var target = new Vector3(x + sz.X * 0.5f, rowTop - sz.Y * 0.5f, 0.05f + sz.Z * 0.5f);
            var h = new Node3D { Basis = basisRS };
            h.Position = target - h.Basis * p.box.GetCenter();
            p.node.Owner = null;   // change4
            cont.RemoveChild(p.node);
            h.AddChild(p.node);
            holders[wall].AddChild(h);
            x += sz.X + 0.12f;
            rowH = Mathf.Max(rowH, sz.Y);
            placed++;
        }
        Log($"[Weapons] placed {placed} of {pieces.Count} tools");
        root.Free();
    }

    void WholeDisplay(Node3D root, Basis R, Node3D holder)
    {
        var box = new Aabb();
        bool first = true;
        Accum(root, Transform3D.Identity, ref box, ref first);
        if (first) return;
        var rb = Rot(R, box);
        float s = Mathf.Min(5.2f / rb.Size.X, 2.3f / rb.Size.Y);
        var h = new Node3D { Basis = R.Scaled(Vector3.One * s) };
        h.Position = new Vector3(0, 1.55f, 0.05f + rb.Size.Z * s * 0.5f) - h.Basis * box.GetCenter();
        h.AddChild(root);
        holder.AddChild(h);
    }
}