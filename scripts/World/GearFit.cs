using Godot;
using System.Collections.Generic;

// change20 - Knight gear wrapper helper.
// Model ko TargetSize meter par laata hai, seedha (upright) karta hai, neeche (y=0) zameen par rakhta hai.
// AutoGround: terrain collision load hone par zameen par baith jata hai (sirf jab tak aap isay hilate nahi).
public partial class GearFit : Node3D
{
    [Export] public float TargetSize = 1f;
    [Export] public string TexturePath = "";
    [Export] public bool AutoGround = true;

    double _t, _life;
    bool _hasLast;
    Vector3 _last;

    public override void _Ready()
    {
        var model = GetNodeOrNull<Node3D>("Model");
        if (model == null) { GD.PushWarning("[GearFit] Model node nahi mili: " + Name); SetPhysicsProcess(false); return; }

        if (TexturePath != "" && ResourceLoader.Exists(TexturePath))
        {
            var mat = new StandardMaterial3D { Roughness = 0.7f, AlbedoTexture = GD.Load<Texture2D>(TexturePath) };
            foreach (var mi in AllMeshes(model)) mi.MaterialOverride = mat;
        }
        Fit(model);
        SetPhysicsProcess(AutoGround);
    }

    void Fit(Node3D model)
    {
        model.Transform = Transform3D.Identity;
        Aabb box = Measure(model, out bool has);
        if (!has) { GD.PushWarning("[GearFit] mesh nahi mila: " + Name); return; }

        // sabse lamba side X ya Z ho to Y (upar) ki taraf ghumao
        if (box.Size.X >= box.Size.Y && box.Size.X >= box.Size.Z) model.RotationDegrees = new Vector3(0, 0, 90);
        else if (box.Size.Z >= box.Size.Y && box.Size.Z >= box.Size.X) model.RotationDegrees = new Vector3(90, 0, 0);
        box = Measure(model, out has);

        float longest = Mathf.Max(box.Size.X, Mathf.Max(box.Size.Y, box.Size.Z));
        float sc = longest > 0.0001f ? TargetSize / longest : 1f;
        model.Scale = Vector3.One * sc;
        Vector3 c = box.Position + box.Size * 0.5f;
        model.Position = new Vector3(-c.X * sc, -box.Position.Y * sc, -c.Z * sc);
        GD.Print("[GearFit] " + Name + " longest=" + longest.ToString("0.###") + " scale=" + sc.ToString("0.####"));
    }

    Aabb Measure(Node3D model, out bool has)
    {
        has = false;
        Aabb box = new Aabb();
        foreach (var mi in AllMeshes(model))
        {
            Transform3D t = Transform3D.Identity;
            Node n = mi;
            while (n != null && n != this)
            {
                if (n is Node3D n3) t = n3.Transform * t;
                n = n.GetParent();
            }
            Aabb a = t * mi.GetAabb();
            box = has ? box.Merge(a) : a;
            has = true;
        }
        return box;
    }

    static IEnumerable<MeshInstance3D> AllMeshes(Node n)
    {
        if (n is MeshInstance3D mi) yield return mi;
        foreach (var c in n.GetChildren())
            foreach (var x in AllMeshes(c)) yield return x;
    }

    static void CollectBodies(Node n, Godot.Collections.Array<Rid> list)
    {
        if (n is CollisionObject3D co) list.Add(co.GetRid());
        foreach (var c in n.GetChildren()) CollectBodies(c, list);
    }

    public override void _PhysicsProcess(double delta)
    {
        _life += delta;
        if (_life > 300.0) { SetPhysicsProcess(false); return; }
        _t += delta;
        if (_t < 1.0) return;
        _t = 0;

        // aap ne hila diya (World Editor) -> auto snap band
        if (_hasLast && (GlobalPosition - _last).Length() > 0.05f) { SetPhysicsProcess(false); return; }

        Vector3 p = GlobalPosition;
        var q = PhysicsRayQueryParameters3D.Create(p + Vector3.Up * 30f, p + Vector3.Down * 60f);
        var ex = new Godot.Collections.Array<Rid>();
        CollectBodies(this, ex);
        q.Exclude = ex;
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count == 0) return;

        Vector3 g = (Vector3)hit["position"];
        GlobalPosition = new Vector3(p.X, g.Y, p.Z);
        _last = GlobalPosition;
        _hasLast = true;
    }
}