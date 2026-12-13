using Godot;
using System;
using System.Collections.Generic;

// change31 - builds the rails of RailNetwork in 3D, only near the player, plus a marker at every station
public partial class RailBuilder : Node
{
    // >>> EDIT THESE <<<
    const string PieceModel = "res://assets/wildwest/sm_rail_straight_4m.glb";
    const int PiecesPerBlock = 20;             // one block = one draw call per model part
    const float Sink = 0.04f;                  // rail bed is pressed this deep into the ground (m)
    const float MinView = 150f, MaxView = 400f;
    const float MarkerRange = 300f;
    const float Home = KingdomData.HomeForestHalf;

    class Part { public Mesh Mesh; public Transform3D Local; }
    class Block { public int Line, First, Count; public Vector2 Centre; public Node3D Holder; public int Tries; }

    readonly List<Part> _parts = new();
    readonly List<Block> _blocks = new();
    readonly Queue<Block> _queue = new();
    readonly Dictionary<int, Node3D> _markers = new();
    readonly Dictionary<Color, StandardMaterial3D> _paint = new();
    float[][] _cum;
    float[] _plen;                      // length of one piece on each line (m)
    float _modelLength = 4f;
    float _view = 200f;
    FrontierTerrain _land;
    bool _init, _ready;
    double _tick, _find;

    // ------------------------------------------------------------ used by KingdomBuilder: keep trees off the rails
    public static bool NearRail(Vector2 p, float r)
    {
        foreach (var l in RailNetwork.Lines)
        {
            if (!l.Box.Grow(r).HasPoint(p)) continue;
            var pts = l.Points;
            for (int i = 0; i + 1 < pts.Length; i++)
                if (Geometry2D.GetClosestPointToSegment(p, pts[i], pts[i + 1]).DistanceTo(p) < r) return true;
        }
        return false;
    }

    // ------------------------------------------------------------ set up
    static void Collect(Node n, Transform3D parent, List<Part> parts)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        if (n is MeshInstance3D mi && mi.Mesh != null) parts.Add(new Part { Mesh = mi.Mesh, Local = t });
        foreach (var c in n.GetChildren()) Collect(c, t, parts);
    }

    bool LoadModel()
    {
        var ps = ResourceLoader.Exists(PieceModel) ? ResourceLoader.Load<PackedScene>(PieceModel) : null;
        if (ps == null) { GD.PushWarning("[RailBuilder] rail model missing/not imported: " + PieceModel); return false; }
        var scene = ps.Instantiate();
        Collect(scene, Transform3D.Identity, _parts);
        scene.Free();
        if (_parts.Count == 0) { GD.PushWarning("[RailBuilder] rail model has no mesh"); return false; }

        Aabb Box()
        {
            bool first = true; Aabb box = new Aabb();
            foreach (var p in _parts) { var b = p.Local * p.Mesh.GetAabb(); box = first ? b : box.Merge(b); first = false; }
            return box;
        }
        var bx = Box();
        if (bx.Size.X > bx.Size.Z)       // model runs along X: turn it so that it runs along Z
        {
            var fix = new Transform3D(new Basis(Vector3.Up, Mathf.Pi * 0.5f), Vector3.Zero);
            foreach (var p in _parts) p.Local = fix * p.Local;
            bx = Box();
        }
        var c = bx.GetCenter();
        foreach (var p in _parts) p.Local = new Transform3D(Basis.Identity, new Vector3(-c.X, 0f, -c.Z)) * p.Local;
        _modelLength = bx.Size.Z;
        GD.Print($"[RailBuilder] rail piece: {_parts.Count} parts, length {bx.Size.Z:0.00} m, width {bx.Size.X:0.00} m");
        return _modelLength > 0.5f;
    }

    void Setup()
    {
        int lines = RailNetwork.Lines.Count;
        _cum = new float[lines][];
        _plen = new float[lines];
        int pieces = 0;
        for (int li = 0; li < lines; li++)
        {
            var pts = RailNetwork.Lines[li].Points;
            var cum = new float[pts.Length];
            for (int i = 1; i < pts.Length; i++) cum[i] = cum[i - 1] + pts[i].DistanceTo(pts[i - 1]);
            _cum[li] = cum;
            float len = cum[cum.Length - 1];
            int count = Mathf.Max(1, Mathf.RoundToInt(len / _modelLength));
            _plen[li] = len / count;
            pieces += count;
            for (int first = 0; first < count; first += PiecesPerBlock)
            {
                int n = Mathf.Min(PiecesPerBlock, count - first);
                _blocks.Add(new Block { Line = li, First = first, Count = n, Centre = PointAt(li, (first + n * 0.5f) * _plen[li]) });
            }
        }
        GD.Print($"[RailBuilder] lines {lines}, rail pieces {pieces}, blocks {_blocks.Count}");
    }

    Vector2 PointAt(int li, float s)
    {
        var pts = RailNetwork.Lines[li].Points;
        var cum = _cum[li];
        s = Mathf.Clamp(s, 0f, cum[cum.Length - 1]);
        int idx = Array.BinarySearch(cum, s);
        if (idx < 0) idx = ~idx - 1;
        idx = Mathf.Clamp(idx, 0, pts.Length - 2);
        float seg = cum[idx + 1] - cum[idx];
        float t = seg > 0.0001f ? (s - cum[idx]) / seg : 0f;
        return pts[idx].Lerp(pts[idx + 1], t);
    }

    // ------------------------------------------------------------ ground height
    static bool InForest(Vector2 p) => Mathf.Abs(p.X) < Home && Mathf.Abs(p.Y) < Home;

    // same idea as FrontierTerrain: only the original forest terrain counts, trees and props are skipped
    float ForestGround(float x, float z)
    {
        var space = GetTree().Root.GetWorld3D().DirectSpaceState;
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

    // NaN = the old forest ground is not ready there yet
    float Ground(Vector2 p, bool allowFallback)
    {
        if (InForest(p))
        {
            float y = ForestGround(p.X, p.Y);
            if (!float.IsNaN(y)) return y;
            if (!allowFallback) return float.NaN;
        }
        float hy = _land.Height(p.X, p.Y);   // change2: rails run level over water
        float bl = WorldPlan.BridgeLevel(p.X, p.Y);
        return float.IsNaN(bl) ? hy : Mathf.Max(hy, bl);
    }

    // ------------------------------------------------------------ rails
    bool BuildBlock(Block b)
    {
        float pl = _plen[b.Line];
        int n = b.Count;
        bool giveUp = b.Tries >= 20;
        var pb = new Vector2[n + 1];
        var h = new float[n + 1];
        for (int k = 0; k <= n; k++)
        {
            pb[k] = PointAt(b.Line, (b.First + k) * pl);
            h[k] = Ground(pb[k], giveUp);
            if (float.IsNaN(h[k])) { b.Tries++; return false; }      // forest collision not ready: try again later
        }

        var xf = new Transform3D[n];
        for (int k = 0; k < n; k++)
        {
            Vector2 a = pb[k], c = pb[k + 1];
            var f = new Vector3(c.X - a.X, h[k + 1] - h[k], c.Y - a.Y);
            float flen = f.Length();
            if (flen < 0.01f) { xf[k] = Transform3D.Identity; continue; }
            var z = f / flen;
            var x = Vector3.Up.Cross(z).Normalized();
            var y = z.Cross(x);
            var mid = (a + c) * 0.5f;
            xf[k] = new Transform3D(new Basis(x, y, z * (flen / _modelLength)), new Vector3(mid.X, (h[k] + h[k + 1]) * 0.5f - Sink, mid.Y));
        }

        var centre = xf[n / 2].Origin;
        var holder = new Node3D { Name = $"Rail_{b.Line}_{b.First}" };
        foreach (var part in _parts)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = part.Mesh, InstanceCount = n };
            for (int k = 0; k < n; k++)
            {
                var t = xf[k] * part.Local;
                t.Origin -= centre;
                mm.SetInstanceTransform(k, t);
            }
            holder.AddChild(new MultiMeshInstance3D
            {
                Multimesh = mm, Position = centre,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                VisibilityRangeEnd = _view + 120f
            });
        }
        AddChild(holder);
        b.Holder = holder;
        return true;
    }

    // ------------------------------------------------------------ station markers
    StandardMaterial3D Paint(Color c)
    {
        if (!_paint.TryGetValue(c, out var m)) _paint[c] = m = new StandardMaterial3D { AlbedoColor = c, Roughness = 1f };
        return m;
    }

    Node3D Marker(RailNetwork.Station st)
    {
        var line = RailNetwork.Lines[st.Line];
        var pts = line.Points;
        bool isA = line.StationA == st.Id;
        Vector2 dir = (isA ? pts[1] - pts[0] : pts[pts.Length - 1] - pts[pts.Length - 2]).Normalized();
        Vector2 side = dir.Orthogonal();
        float yaw = Mathf.Atan2(-dir.Y, dir.X);                 // local X axis points along the track
        var k = KingdomData.All[st.Kingdom];
        var root = new Node3D { Name = "Station_" + st.Id };

        Vector2 pPlat = st.Pos + side * 3.4f;
        float gy = Ground(pPlat, true);
        var wood = Paint(new Color(0.45f, 0.30f, 0.17f));
        var dark = Paint(new Color(0.14f, 0.10f, 0.08f));
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(16f, 0.5f, 3.2f) }, MaterialOverride = wood, Position = new Vector3(pPlat.X, gy + 0.2f, pPlat.Y), Rotation = new Vector3(0, yaw, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        Vector2 pPole = st.Pos + side * 4.6f + dir * 6.5f;
        float py = Ground(pPole, true);
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.35f, 6.5f, 0.35f) }, MaterialOverride = wood, Position = new Vector3(pPole.X, py + 3.25f, pPole.Y), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.6f, 1.1f, 0.16f) }, MaterialOverride = dark, Position = new Vector3(pPole.X, py + 5.6f, pPole.Y), Rotation = new Vector3(0, yaw + Mathf.Pi * 0.5f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.2f, 0.7f, 0.06f) }, MaterialOverride = Paint(KingdomData.StyleColors[(int)k.Style]), Position = new Vector3(pPole.X, py + 6.9f, pPole.Y), Rotation = new Vector3(0, yaw + Mathf.Pi * 0.5f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        root.AddChild(new Label3D
        {
            Text = st.Name,
            Position = new Vector3(pPole.X, py + 8.2f, pPole.Y),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 64, PixelSize = 0.014f, OutlineSize = 16, VisibilityRangeEnd = 320f
        });
        AddChild(root);
        return root;
    }

    // ------------------------------------------------------------ streaming
    void UpdateStreaming()
    {
        var cam = GetTree().Root.GetCamera3D();
        if (cam == null) return;
        var here = new Vector2(cam.GlobalPosition.X, cam.GlobalPosition.Z);
        _view = Mathf.Clamp(cam.Far, MinView, MaxView);

        var want = new List<(float d, Block b)>();
        foreach (var b in _blocks)
        {
            float d = b.Centre.DistanceTo(here);
            if (b.Holder != null)
            {
                if (d > _view + 300f) { b.Holder.QueueFree(); b.Holder = null; b.Tries = 0; }
            }
            else if (d < _view + 100f) want.Add((d, b));
        }
        want.Sort((x, y) => x.d.CompareTo(y.d));
        _queue.Clear();
        foreach (var w in want) _queue.Enqueue(w.b);

        foreach (var st in RailNetwork.Stations)
        {
            float d = st.Pos.DistanceTo(here);
            bool has = _markers.TryGetValue(st.Id, out var node);
            if (!has && d < MarkerRange) _markers[st.Id] = Marker(st);
            else if (has && d > MarkerRange + 200f) { node.QueueFree(); _markers.Remove(st.Id); }
        }
    }

        // ------------------------------------------------------------ change32: status line + F8 (jump to a station)
    double _beat;

    void Heartbeat(double delta)
    {
        _beat += delta;
        if (_beat < 12.0) return;
        _beat = 0;
        int built = 0;
        foreach (var b in _blocks) if (b.Holder != null) built++;
        var cam = GetTree().Root.GetCamera3D();
        string near = "-";
        if (cam != null && RailNetwork.Stations.Count > 0)
        {
            var here = new Vector2(cam.GlobalPosition.X, cam.GlobalPosition.Z);
            RailNetwork.Station best = RailNetwork.Stations[0];
            foreach (var s in RailNetwork.Stations) if (s.Pos.DistanceTo(here) < best.Pos.DistanceTo(here)) best = s;
            float rail = float.MaxValue;
            foreach (var l in RailNetwork.Lines)
                foreach (var p in l.Points) rail = Mathf.Min(rail, p.DistanceTo(here));
            near = $"{best.Name} {best.Pos.DistanceTo(here):0} m, nearest rail {rail:0} m";
        }
        GD.Print($"[RailBuilder] status: frontier={(_land != null)} ready={_ready} parts={_parts.Count} blocks built {built}/{_blocks.Count} markers {_markers.Count} view {_view:0} | {near}");
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey k || !k.Pressed || k.Echo || k.Keycode != Key.F8) return;
        if (GetTree().Paused || _land == null || !_land.Ready_ || RailNetwork.Stations.Count == 0) { GD.Print("[RailBuilder] F8: abhi tayyar nahi"); return; }
        var cam = GetTree().Root.GetCamera3D();
        if (cam == null) return;
        var here = new Vector2(cam.GlobalPosition.X, cam.GlobalPosition.Z);
        var list = new List<RailNetwork.Station>(RailNetwork.Stations);
        list.Sort((x, y) => x.Pos.DistanceTo(here).CompareTo(y.Pos.DistanceTo(here)));
        RailNetwork.Station pick = list[0];
        foreach (var s in list) if (s.Pos.DistanceTo(here) > 60f) { pick = s; break; }
        var line = RailNetwork.Lines[pick.Line];
        var pts = line.Points;
        bool isA = line.StationA == pick.Id;
        Vector2 dir = (isA ? pts[1] - pts[0] : pts[pts.Length - 1] - pts[pts.Length - 2]).Normalized();
        Vector2 target = pick.Pos + dir.Orthogonal() * 9f;          // beside the platform
        GD.Print($"[RailBuilder] F8 -> {pick.Name}");
        _land.Teleport(target);
    }
    public override void _PhysicsProcess(double delta)
    {
        Heartbeat(delta);  // change32
        if (!_ready)
        {
            _find += delta;
            if (_find < 1.0) return;
            _find = 0;
            if (_init) return;
            _land = GetTree().Root.FindChild("Frontier", true, false) as FrontierTerrain;
            if (_land == null || !_land.Ready_) return;
            _init = true;
            if (RailNetwork.Lines.Count == 0 || !LoadModel()) return;
            Setup();
            _ready = true;
            return;
        }

        _tick += delta;
        if (_tick >= 0.5) { _tick = 0; UpdateStreaming(); }
        if (_queue.Count > 0)
        {
            var b = _queue.Dequeue();
            if (b.Holder == null) BuildBlock(b);
        }
    }
}