using Godot;

// change2 - shared by the companion and the bandits: knight body, gear, walking and sword swing.
public interface IHittable { void TakeHit(int damage, Vector3 dir); }

// Poses arm bones on top of the running animation (the model has no sword clips).
public static class ArmPose
{
    public const float BladeRest = 41f;
    public struct Key5
    {
        public float T, Arm, Turn, Blade, Torso;
        public Key5(float t, float a, float y, float b, float s) { T = t; Arm = a; Turn = y; Blade = b; Torso = s; }
    }
    public static readonly Key5[][] Swings =
    {
        new[] { new Key5(0f, 0, 0, 41, 0), new Key5(0.35f, -135, -30, -40, -20), new Key5(0.60f, -55, 25, 120, 20), new Key5(1f, 0, 0, 41, 0) },
        new[] { new Key5(0f, 0, 0, 41, 0), new Key5(0.35f, -90, -80, 80, -30), new Key5(0.65f, -85, 50, 95, 30), new Key5(1f, 0, 0, 41, 0) },
        new[] { new Key5(0f, 0, 0, 41, 0), new Key5(0.45f, -165, -5, -70, 0), new Key5(0.62f, -40, 5, 125, 0), new Key5(1f, 0, 0, 41, 0) },
    };

    // rotate a bone (and everything below it) around an axis given in character space
    public static void Turn(Skeleton3D sk, Node3D visual, string bone, Vector3 charAxis, float deg)
    {
        if (Mathf.Abs(deg) < 0.01f) return;
        int i = sk.FindBone(bone);
        if (i < 0) return;
        var vb = visual.GlobalTransform.Basis.Orthonormalized();
        var sb = sk.GlobalTransform.Basis.Orthonormalized();
        var axis = (sb.Inverse() * vb * charAxis).Normalized();
        var r = new Basis(axis, Mathf.DegToRad(deg));
        int p = sk.GetBoneParent(i);
        var pg = p >= 0 ? sk.GetBoneGlobalPose(p).Basis.Orthonormalized() : Basis.Identity;
        var g = sk.GetBoneGlobalPose(i).Basis.Orthonormalized();
        sk.SetBonePoseRotation(i, (pg.Inverse() * r * g).Orthonormalized().GetRotationQuaternion());
    }

    public static void Swing(Skeleton3D sk, Node3D visual, int combo, float t)
    {
        var k = Swings[combo];
        int i = 0;
        while (i < k.Length - 2 && t > k[i + 1].T) i++;
        Key5 a = k[i], b = k[i + 1];
        float u = Mathf.Clamp((t - a.T) / (b.T - a.T), 0f, 1f);
        u = u * u * (3f - 2f * u);
        float arm = Mathf.Lerp(a.Arm, b.Arm, u), turn = Mathf.Lerp(a.Turn, b.Turn, u);
        float blade = Mathf.Lerp(a.Blade, b.Blade, u), torso = Mathf.Lerp(a.Torso, b.Torso, u);
        Turn(sk, visual, "Spine1", Vector3.Up, torso);
        Turn(sk, visual, "RightArm", Vector3.Right, arm);
        Turn(sk, visual, "RightArm", Vector3.Up, turn);
        Turn(sk, visual, "RightHand", Vector3.Right, blade - BladeRest - arm);
    }
}

public abstract partial class KnightActor : Node3D
{
    static readonly string[] BodyPaths = { "res://assets/player/knight.glb", "res://assets/shared/knight.glb" };
    protected const float BodyHeight = 1.85f;

    protected Node3D Visual;
    protected Skeleton3D Sk;
    protected AnimationPlayer Ap;
    protected CharacterBody3D Hero;
    string _cur = "";
    float _gearWait = 0.4f;
    float _swing = -1f;
    bool _struck;
    int _combo;
    float _swingTime = 0.6f, _hitAt = 0.58f;

    protected bool Swinging => _swing >= 0f;
    protected bool GearReady => _gearWait <= 0f;

    protected bool FindHero()
    {
        if (Hero == null || !IsInstanceValid(Hero))
            Hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        return Hero != null;
    }

    protected void BuildBody(Color? tint)
    {
        ProcessPriority = 100;   // pose arms after the AnimationPlayer
        Node3D model = null;
        foreach (var p in BodyPaths)
        {
            if (!ResourceLoader.Exists(p)) continue;
            model = GD.Load<PackedScene>(p)?.Instantiate() as Node3D;
            if (model != null) break;
        }
        if (model == null) { GD.PushWarning("[Knight] body not found"); return; }
        Visual = new Node3D { Name = "Visual" };
        AddChild(Visual);
        Visual.AddChild(model);
        Fit(model);

        if (tint.HasValue)
        {
            var overlay = new StandardMaterial3D { AlbedoColor = tint.Value, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
            foreach (var n in model.FindChildren("*", "MeshInstance3D", true, false)) ((MeshInstance3D)n).MaterialOverlay = overlay;
        }

        var sks = model.FindChildren("*", "Skeleton3D", true, false);
        if (sks.Count > 0) Sk = (Skeleton3D)sks[0];
        var aps = model.FindChildren("*", "AnimationPlayer", true, false);
        if (aps.Count == 0) return;
        Ap = (AnimationPlayer)aps[0];

        // own copy of the animations, so the hero (same model file) can never change ours
        var src = Ap.GetAnimationLibrary("");
        var lib = new AnimationLibrary();
        foreach (var name in src.GetAnimationList())
        {
            var a = (Animation)src.GetAnimation(name).Duplicate(true);
            for (int t = 0; t < a.GetTrackCount(); t++)
            {
                if (a.TrackGetType(t) != Animation.TrackType.Position3D || !a.TrackGetPath(t).ToString().EndsWith("Hips")) continue;
                if (a.TrackGetKeyCount(t) < 2) continue;
                var first = a.TrackGetKeyValue(t, 0).AsVector3();
                for (int k = 1; k < a.TrackGetKeyCount(t); k++)
                {
                    var v = a.TrackGetKeyValue(t, k).AsVector3();
                    a.TrackSetKeyValue(t, k, new Vector3(first.X, v.Y, first.Z));
                }
            }
            string n = name.ToString();
            a.LoopMode = n == "idle" || n == "walk" || n == "jog" ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            lib.AddAnimation(name, a);
        }
        Ap.RemoveAnimationLibrary("");
        Ap.AddAnimationLibrary("", lib);
        Play("idle");
    }

    static void Fit(Node3D model)
    {
        Aabb box = new Aabb();
        bool first = true;
        foreach (var n in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            if (mi.Mesh == null) continue;
            var t = Transform3D.Identity;
            Node p = mi;
            while (p != null && p != model) { if (p is Node3D p3) t = p3.Transform * t; p = p.GetParent(); }
            var a = t * mi.Mesh.GetAabb();
            box = first ? a : box.Merge(a);
            first = false;
        }
        if (first || box.Size.Y < 0.01f) return;
        float s = BodyHeight / box.Size.Y;
        var c = box.GetCenter();
        model.Scale = Vector3.One * s;
        model.Position = new Vector3(-c.X * s, -box.Position.Y * s, -c.Z * s);
    }

    // gear is fitted once, while the knight stands in the idle pose. false = not ready yet
    protected bool PrepareGear(float d, bool withShield)
    {
        if (_gearWait <= 0f) return true;
        _gearWait -= d;
        if (_gearWait > 0f || Sk == null) return false;
        var sword = GearKit.Load("Sword.Asset/Sword.obj", "Sword.Asset/Sword.png");
        if (sword != null)
            GearKit.Hold(Sk, Visual, "RightHand", "RightHandMiddle1", sword, new Vector3(0f, 0.75f, 0.66f), Vector3.Right,
                1.05f, 0.18f, GearKit.DetectHandleAtMin(sword), Vector3.Zero, 0f, "ActorSword");
        var shield = withShield ? GearKit.Load("Shield.Asset/Shield.obj", "Shield.Asset/Shield.png") : null;
        if (shield != null)
            GearKit.Hold(Sk, Visual, "LeftHand", "LeftHandMiddle1", shield, Vector3.Up, new Vector3(0f, 0f, 1f),
                0.75f, 0.5f, true, new Vector3(0.05f, 0f, 0.12f), 0f, "ActorShield");
        return true;
    }

    protected void Play(string name, float speed = 1f)
    {
        if (Ap == null || !Ap.HasAnimation(name)) return;
        if (_cur != name) { Ap.Play(name, 0.2); _cur = name; }
        Ap.SpeedScale = speed;
    }

    protected bool Ground(Vector3 at, out Vector3 ground)
    {
        var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 1.8f, at + Vector3.Down * 60f);
        if (Hero != null) q.Exclude = new Godot.Collections.Array<Rid> { Hero.GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        ground = hit.Count > 0 ? hit["position"].AsVector3() : at;
        return hit.Count > 0;
    }

    protected void Face(Vector3 dir, float d)
    {
        if (Visual == null || dir.LengthSquared() < 0.0001f) return;
        float yaw = Mathf.Atan2(dir.X, dir.Z) - GlobalRotation.Y;
        Visual.Rotation = new Vector3(0, Mathf.LerpAngle(Visual.Rotation.Y, yaw, 1f - Mathf.Exp(-12f * d)), 0);
    }

    // walk towards a point; stops at walls
    protected void Step(Vector3 target, float speed, float stopAt, float d, bool avoidWalls)
    {
        var to = target - GlobalPosition;
        to.Y = 0;
        float dist = to.Length();
        if (dist <= stopAt) { Play("idle"); Face(to, d); return; }
        var dir = to / dist;
        Face(dir, d);
        var next = GlobalPosition + dir * Mathf.Min(speed * d, dist - stopAt);
        if (avoidWalls)
        {
            var from = GlobalPosition + Vector3.Up * 0.9f;
            var q = PhysicsRayQueryParameters3D.Create(from, from + dir * 0.6f);
            if (Hero != null) q.Exclude = new Godot.Collections.Array<Rid> { Hero.GetRid() };
            if (GetWorld3D().DirectSpaceState.IntersectRay(q).Count > 0) { Play("idle"); return; }
        }
        if (Ground(next, out var g)) next.Y = Mathf.Lerp(GlobalPosition.Y, g.Y, 1f - Mathf.Exp(-15f * d));
        GlobalPosition = next;
        if (speed > 2.5f) Play("jog", Mathf.Clamp(speed / 5f, 0.7f, 1.6f));
        else Play("walk");
    }

    protected void StartSwing(float seconds, float hitAt, int combo)
    {
        _swing = 0f; _struck = false; _swingTime = seconds; _hitAt = hitAt; _combo = combo;
        Play("idle");
    }

    protected void CancelSwing() => _swing = -1f;

    protected virtual void Strike() { }

    public override void _Process(double delta)
    {
        if (_swing < 0f || Sk == null) return;
        _swing += (float)delta / _swingTime;
        if (!_struck && _swing >= _hitAt) { _struck = true; Strike(); }
        if (_swing >= 1f) { _swing = -1f; return; }
        ArmPose.Swing(Sk, Visual, _combo, _swing);
    }
}