using Godot;
using System.Collections.Generic;

// change10 - seats houses while collision is still loading, then keeps correcting them
public partial class HouseGrounder : Node
{
    // >>> EDIT THESE <<<
    const int Grid = 5;               // 5 x 5 rays per house
    const float SinkRatio = 0.35f;    // part of the slope the house sinks into
    const float MaxSink = 0.45f;      // never sink more than this below the high side (m)
    const float PassSeconds = 2f;

    string _logPath;
    int pass_log;
    readonly Dictionary<Node3D, Aabb> _foot = new();
    readonly Dictionary<Node3D, string> _last = new();
    readonly Dictionary<Node3D, Node3D> _built = new();

    void Log(string msg)
    {
        GD.Print(msg);
        try { System.IO.File.AppendAllText(_logPath, msg + "\n"); } catch { }
    }

    public override async void _Ready()
    {
        _logPath = ProjectSettings.GlobalizePath("res://grounding.log");
        try { System.IO.File.WriteAllText(_logPath, ""); } catch { }

        Log("[Diag] grounder started");
        int pass = 0;
        while (IsInsideTree())
        {
            await ToSignal(GetTree().CreateTimer(PassSeconds), SceneTreeTimer.SignalName.Timeout);
            pass++;
            var found = GetTree().Root.FindChild("World", true, false);
            if (found is not WorldLoader world || !world.Loaded)
            {
                if (pass <= 10) Log($"[Diag] pass {pass}: world not ready, node = {(found == null ? "none" : found.GetPath().ToString())}");
                continue;
            }
            if (pass <= 10 || pass % 10 == 0)
                Log($"[Diag] pass {pass}: collision {world.Built}/{world.Total}, houses {GetTree().GetNodesInGroup("kus_house").Count}");
            bool final = world.CollisionReady;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

            foreach (var n in GetTree().GetNodesInGroup("kus_house"))
                if (n is Node3D house)
                {
                    try { Seat(house, world); }
                    catch (System.Exception ex) { if (pass <= 10) Log($"[Diag] ERROR in {house.Name}: {ex}"); }
                }

            if (final) { Log($"[Grounder] Done. foundations: {_built.Count}"); break; }
        }
    }

    // footprint from the lowest part of the model only, so the roof overhang is ignored
    static bool Footprint(Node3D root, out Aabb foot)
    {
        var pts = new List<Vector3>();
        foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            if (mi.Mesh == null) continue;
            var t = Transform3D.Identity;
            Node p = mi;
            while (p != null && p != root) { if (p is Node3D p3) t = p3.Transform * t; p = p.GetParent(); }
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                foreach (var v in mi.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                    pts.Add(t * v);
        }
        foot = new Aabb();
        if (pts.Count == 0) return false;
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (var v in pts) { minY = Mathf.Min(minY, v.Y); maxY = Mathf.Max(maxY, v.Y); }
        float limit = minY + (maxY - minY) * 0.12f;
        bool first = true;
        foreach (var v in pts)
        {
            if (v.Y > limit) continue;
            if (first) { foot = new Aabb(v, Vector3.Zero); first = false; }
            else foot = foot.Expand(v);
        }
        foot.Position = new Vector3(foot.Position.X, minY, foot.Position.Z);
        return true;
    }

    // terrain height at x,z: only WorldLoader bodies count, forest_* meshes are used only as last choice
    float TerrainY(float x, float z, WorldLoader world)
    {
        var space = GetViewport().World3D.DirectSpaceState;
        var exclude = new Godot.Collections.Array<Rid>();
        float lowestForest = float.NaN;
        for (int i = 0; i < 24; i++)
        {
            var q = PhysicsRayQueryParameters3D.Create(new Vector3(x, 300, z), new Vector3(x, -300, z));
            q.Exclude = exclude;
            var hit = space.IntersectRay(q);
            if (hit.Count == 0) break;
            var body = hit["collider"].As<Node>();
            float y = hit["position"].AsVector3().Y;
            if (body != null && world.IsAncestorOf(body))
            {
                if (!body.GetParent().Name.ToString().ToLower().StartsWith("forest")) return y;
                lowestForest = y;
            }
            exclude.Add(hit["rid"].AsRid());
        }
        return lowestForest;
    }

    void Seat(Node3D house, WorldLoader world)
    {
        if (!_foot.TryGetValue(house, out var box))
        {
            if (!Footprint(house, out box)) return;
            _foot[house] = box;
        }

        var ys = new List<float>();
        for (int i = 0; i < Grid; i++)
            for (int j = 0; j < Grid; j++)
            {
                var local = box.Position + new Vector3(box.Size.X * i / (Grid - 1f), 0, box.Size.Z * j / (Grid - 1f));
                var w = house.GlobalTransform * local;
                float y = TerrainY(w.X, w.Z, world);
                if (!float.IsNaN(y)) ys.Add(y);
            }
        if (pass_log < 24) { pass_log++; Log($"[Diag] {house.Name} at {house.GlobalPosition}: footprint {box.Size}, ground hits {ys.Count}/{Grid * Grid}"); }
        if (ys.Count < Grid * Grid / 2) return;   // ground not loaded here yet, next pass will retry

        ys.Sort();
        float min = ys[1], max = ys[ys.Count - 2];
        float baseY = max - Mathf.Min(MaxSink, (max - min) * SinkRatio);

        // rebuild only when the measured ground actually changed
        string signature = $"{baseY:0.0}|{ys[0]:0.0}";
        if (_last.TryGetValue(house, out var old) && old == signature) return;
        _last[house] = signature;

        var pos = house.GlobalPosition;
        float oldY = pos.Y;
        pos.Y = baseY - box.Position.Y * house.Scale.Y;
        house.GlobalPosition = pos;

        if (_built.TryGetValue(house, out var prev)) prev.QueueFree();
        _built[house] = HouseFoundation.Build(GetParent(), house, box, baseY, ys[0], (x, z) => TerrainY(x, z, world));

        Log($"[Grounder] {house.Name} at ({pos.X:0.0}, {pos.Z:0.0}): moved {pos.Y - oldY:+0.00;-0.00;0.00} m, gap below {baseY - ys[0]:0.00} m");
    }
}