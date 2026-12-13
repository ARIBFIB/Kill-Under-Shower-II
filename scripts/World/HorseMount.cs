using Godot;

// change1 (horse step 2) - Warhorse vehicle: H = ride / dismount, WASD move, Shift gallop
public partial class HorseMount : Node
{
    // >>> EDIT THESE <<<
    public string ModelPath = "res://assets/vehicles/warhorse/Warhorse_Lite/Warhorse_Lite.glb";
    public float HorseHeight = 2.4f;          // horse (sar tak) is height tak scale hoga
    const float ModelYawOffsetDeg = 0f;      // 180 karo agar horse ulta chalta hai
    const float RiderY = 0.85f;               // hero ke pair ki height horse origin se (floating/sinking ho to badlo)
    public float WalkSpeed = 6f;
    public float GallopSpeed = 15f;           // Shift
    const float MountRange = 3.5f;
    const float Gravity = 22f;
    public Vector3 SpawnOffset = new Vector3(3f, 0f, -4f);   // hero ke start point se

    CharacterBody3D _horse, _hero;
    Node3D _visual, _model, _rig;
    Node _tpp;
    Label _hint;
    AnimationPlayer _ap;
    string _idle, _walk, _run, _cur = "";
    bool _mounted, _hDown; public static CharacterBody3D Riding => Active != null && Active._mounted ? Active._horse : null;
    uint _heroLayer, _heroMask;
    float _bobT;

    public override async void _Ready()
    {
        BuildHud();
        for (int i = 0; i < 80 && _hero == null; i++)
        {
            await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        }
        if (_hero == null) { GD.PushWarning("[Horse] HeroBody nahi mila"); return; } _origin = _hero.GlobalPosition;
        await ToSignal(GetTree().CreateTimer(1.5 + SpawnDelay), SceneTreeTimer.SignalName.Timeout);
        _tpp = GetTree().Root.GetNodeOrNull("ThirdPersonPlayer");
        SpawnHorse();
    }

    void BuildHud()
    {
        var layer = new CanvasLayer { Layer = 50 };
        _hint = new Label { HorizontalAlignment = HorizontalAlignment.Center, CustomMinimumSize = new Vector2(500, 0) };
        _hint.AddThemeColorOverride("font_color", Colors.White);
        _hint.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hint.AddThemeConstantOverride("outline_size", 8);
        _hint.AddThemeFontSizeOverride("font_size", 22);
        layer.AddChild(_hint);
        AddChild(layer);
    }

    // ------------------------------------------------------------ spawn
    Vector3? Ground(Vector3 p)
    {
        var space = _hero.GetWorld3D().DirectSpaceState;
        var q = PhysicsRayQueryParameters3D.Create(new Vector3(p.X, p.Y + 40f, p.Z), new Vector3(p.X, p.Y - 100f, p.Z));
        q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = space.IntersectRay(q);
        if (hit.Count > 0) return (Vector3)hit["position"];
        return null;
    }

    void SpawnHorse()
    {
        Vector3 p = _origin + SpawnOffset;
        var g = Ground(p);
        p = g.HasValue ? g.Value + Vector3.Up * 0.3f : p + Vector3.Up * 0.5f;

        _horse = new CharacterBody3D { Name = "HorseBody", FloorSnapLength = 0.4f, FloorMaxAngle = Mathf.DegToRad(55f) };
        _horse.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0, HorseHeight * 0.4f, 0),
            Shape = new BoxShape3D { Size = new Vector3(0.9f, HorseHeight * 0.8f, 2.2f) }
        });
        _visual = new Node3D { Name = "Visual" };
        _horse.AddChild(_visual);
        (GetTree().CurrentScene ?? GetTree().Root).AddChild(_horse);
        _horse.GlobalPosition = p;

        BuildModel();
        DumpHorse(); GD.Print($"[Horse] spawned at {p}");
    }

    Node3D LoadModel()
    {
        if (ResourceLoader.Exists(ModelPath))
        {
            var ps = ResourceLoader.Load<PackedScene>(ModelPath);
            if (ps != null) return ps.Instantiate<Node3D>();
        }
        string abs = ProjectSettings.GlobalizePath(ModelPath);
        if (System.IO.File.Exists(abs))
        {
            var doc = new GltfDocument();
            var st = new GltfState();
            if (doc.AppendFromFile(abs, st) == Error.Ok) return doc.GenerateScene(st) as Node3D;
        }
        return null;
    }

    void BuildModel()
    {
        _model = LoadModel();
        if (_model == null)
        {
            GD.PushWarning("[Horse] model load nahi hua - box use kar raha hun");
            var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.8f, 1.6f, 2.0f) }, Position = new Vector3(0, 0.8f, 0) };
            _visual.AddChild(mi);
            return;
        }
        _visual.AddChild(_model);

        Aabb box = new Aabb();
        bool first = true;
        foreach (var n in _model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            if (mi.Mesh == null) continue;
            var t = Transform3D.Identity;
            Node p = mi;
            while (p != null && p != _model) { if (p is Node3D p3) t = p3.Transform * t; p = p.GetParent(); }
            var a = t * mi.Mesh.GetAabb();
            box = first ? a : box.Merge(a);
            first = false;
        }
        if (!first)
        {
            float s = box.Size.Y > 0.01f ? HorseHeight / box.Size.Y : 1f;
            _model.Scale = Vector3.One * s;
            var c = box.GetCenter();
            _model.Position = new Vector3(-c.X * s, -box.Position.Y * s, -c.Z * s);
            GD.Print($"[Horse] model height {box.Size.Y:0.00} -> x{s:0.000}");
        }
        _model.Rotation = new Vector3(0, Mathf.DegToRad(ModelYawOffsetDeg), 0);

        var aps = _model.FindChildren("*", "AnimationPlayer", true, false);
        if (aps.Count > 0)
        {
            _ap = (AnimationPlayer)aps[0];
            _idle = Find("idle", "stand");
            _walk = Find("walk");
            _run = Find("gallop", "run", "canter", "trot") ?? _walk;
            foreach (var n in new[] { _idle, _walk, _run })
                if (n != null) _ap.GetAnimation(n).LoopMode = Animation.LoopModeEnum.Linear;
            GD.Print($"[Horse] anims idle={_idle} walk={_walk} run={_run}");
        }
        else GD.Print("[Horse] model me animation nahi - halka bounce use hoga");
    }

    string Find(params string[] keys)
    {
        foreach (var a in _ap.GetAnimationList())
        {
            string l = a.ToString().ToLower();
            foreach (var k in keys) if (l.Contains(k)) return a.ToString();
        }
        return null;
    }

    // ------------------------------------------------------------ mount / dismount
    void Mount()
    {
        _mounted = true; Active = this;
        _rig = GetTree().Root.FindChild("HeroCamRig", true, false) as Node3D;
        if (_rig != null)
        {
            var arms = _rig.FindChildren("*", "SpringArm3D", true, false);
            if (arms.Count > 0) ((SpringArm3D)arms[0]).AddExcludedObject(_horse.GetRid());
        }
        _heroLayer = _hero.CollisionLayer;
        _heroMask = _hero.CollisionMask;
        _hero.CollisionLayer = 0;
        _hero.CollisionMask = 0;
        _tpp?.SetPhysicsProcess(false);
        _hopping = true; _hopT = 0f; _hopFrom = _hero.GlobalPosition; _sockInit = false; GD.Print("[Horse] mounted"); SetupSit();
    }

    // ------------------------------------------------------------ baithne ki pose
    // >>> EDIT THESE <<<
    const float ThighPitch = 75f;   // ran aage (zyada = zyada uthi hui)
    const float Splay = 18f;        // taangein bahar ki taraf
    const float KneeBend = 80f;     // ghutne neeche ki taraf mudte hain

    Skeleton3D _sk;
    Node3D _vis;
    AnimationPlayer _hap;
    Animation _origIdle;
    static readonly string[] LegBones = { "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase" };

    void SetupSit()
    {
        _vis = _hero.GetNodeOrNull<Node3D>("Visual");
        if (_vis == null) return;
        var sks = _vis.FindChildren("*", "Skeleton3D", true, false);
        var aps = _vis.FindChildren("*", "AnimationPlayer", true, false);
        if (sks.Count == 0 || aps.Count == 0) return;
        _sk = (Skeleton3D)sks[0];
        _hap = (AnimationPlayer)aps[0];

        // idle animation ki taang wali tracks hata do taake animation hamari pose ko overwrite na kare
        var lib = _hap.GetAnimationLibrary("");
        if (lib == null || !lib.HasAnimation("idle")) return;
        _origIdle = lib.GetAnimation("idle");
        var dup = (Animation)_origIdle.Duplicate();
        for (int i = dup.GetTrackCount() - 1; i >= 0; i--)
        {
            string p = dup.TrackGetPath(i).ToString();
            string b = p.Substring(p.LastIndexOf(':') + 1);
            if (System.Array.IndexOf(LegBones, b) >= 0) dup.RemoveTrack(i);
        }
        dup.LoopMode = Animation.LoopModeEnum.Linear;
        _hap.Stop();
        lib.RemoveAnimation("idle");
        lib.AddAnimation("idle", dup);
        _hap.Play("idle");
    }

    void EndSit()
    {
        if (_hap != null && _origIdle != null)
        {
            var lib = _hap.GetAnimationLibrary("");
            _hap.Stop();
            if (lib.HasAnimation("idle")) lib.RemoveAnimation("idle");
            lib.AddAnimation("idle", _origIdle);
            _hap.Play("idle");
        }
        if (_sk != null)
            foreach (var b in LegBones) { int i = _sk.FindBone(b); if (i >= 0) _sk.ResetBonePose(i); }
        _origIdle = null;
    }

    Basis Rot(Vector3 localAxis, float deg)
    {
        var vb = _vis.GlobalTransform.Basis.Orthonormalized();
        var sbi = _sk.GlobalTransform.Basis.Orthonormalized().Inverse();
        var ax = (sbi * vb * localAxis).Normalized();
        return new Basis(ax, Mathf.DegToRad(deg));
    }

    void SitBone(string bone, Basis r)
    {
        int i = _sk.FindBone(bone);
        if (i < 0) return;
        int p = _sk.GetBoneParent(i);
        var pg = _sk.GetBoneGlobalPose(p).Basis.Orthonormalized();
        var lr = _sk.GetBoneRest(i).Basis.Orthonormalized();
        var nl = pg.Inverse() * r * pg * lr;
        _sk.SetBonePoseRotation(i, nl.GetRotationQuaternion());
    }

#pragma warning disable CS0618   // change2: ForceUpdateAllBoneTransforms is "obsolete" but the sit pose needs it
    void ApplySit()
    {
        if (_sk == null || _vis == null) return;
        var X = new Vector3(1, 0, 0);
        var Z = new Vector3(0, 0, 1);
        SitBone("LeftUpLeg", Rot(X, -ThighPitch) * Rot(Z, Splay));
        SitBone("RightUpLeg", Rot(X, -ThighPitch) * Rot(Z, -Splay));
        _sk.ForceUpdateAllBoneTransforms();
        SitBone("LeftLeg", Rot(X, KneeBend));
        SitBone("RightLeg", Rot(X, KneeBend));
        _sk.ForceUpdateAllBoneTransforms();
    }
#pragma warning restore CS0618

    // ------------------------------------------------------------ gait (procedural)
    float _bobY, _riderLean, _lastYaw, _roll, _pitchSm;

    void Gait(float d, float sp)
    {
        float k = Mathf.Clamp(sp / GallopSpeed, 0f, 1f);
        bool moving = sp > 0.3f;
        _bobT += d * (moving ? Mathf.Lerp(7f, 15f, k) : 1.2f);
        float amp = moving ? Mathf.Lerp(0.035f, 0.13f, k) : 0.006f;
        _bobY = Mathf.Abs(Mathf.Sin(_bobT)) * amp;

        float yawRate = Mathf.AngleDifference(_lastYaw, _horse.Rotation.Y) / Mathf.Max(d, 0.0001f);
        _lastYaw = _horse.Rotation.Y;
        float rollT = Mathf.Clamp(-yawRate * 0.05f * k, -0.18f, 0.18f);
        _roll = Mathf.Lerp(_roll, rollT, 1f - Mathf.Exp(-6f * d));

        float lean = Mathf.Lerp(0f, 0.12f, k);
        float rock = Mathf.Sin(_bobT) * (moving ? Mathf.Lerp(0.015f, 0.05f, k) : 0.004f);
        _pitchSm = Mathf.Lerp(_pitchSm, lean + rock, 1f - Mathf.Exp(-10f * d));

        _visual.Position = new Vector3(0, _bobY, 0);
        _visual.Rotation = new Vector3(_pitchSm, 0, _roll);
        _riderLean = _mounted ? Mathf.Lerp(_riderLean, k * 0.14f, 1f - Mathf.Exp(-5f * d)) : 0f;
    }

    void DumpHorse()
    {
        if (_model == null) return;
        var sb = new System.Text.StringBuilder();
        foreach (var n in _model.FindChildren("*", "Skeleton3D", true, false))
        {
            var sk = (Skeleton3D)n;
            sb.AppendLine("SKELETON " + sk.Name + " bones=" + sk.GetBoneCount());
            for (int i = 0; i < sk.GetBoneCount(); i++)
                sb.AppendLine(i + " " + sk.GetBoneName(i) + " parent=" + sk.GetBoneParent(i));
        }
        foreach (var a in _model.FindChildren("*", "AnimationPlayer", true, false))
            foreach (var an in ((AnimationPlayer)a).GetAnimationList()) sb.AppendLine("ANIM " + an);
        sb.AppendLine("done");
        System.IO.File.WriteAllText(ProjectSettings.GlobalizePath("res://horse_bones.txt"), sb.ToString());
    }

    // ------------------------------------------------------------ rear + saddle sync + hop
    float _rearT;
    string _rear;
    bool _rDown;
    Skeleton3D _hsk;
    int _sock = -1;
    Vector3 _sockBase;
    bool _sockInit;
    bool _hopping, _dismounting;
    float _hopT, _disT;
    Vector3 _hopFrom, _disFrom, _disTo;

    void TryRear()
    {
        bool r = Input.IsPhysicalKeyPressed(Key.R);
        bool press = r && !_rDown;
        _rDown = r;
        if (!press || _rearT > 0f || _ap == null) return;
        if (_rear == null) _rear = Find("rear");
        if (_rear == null) return;
        _rearT = (float)_ap.GetAnimation(_rear).Length;
        _cur = "";
    }

    // saddle_socket bone ki halka-halka hilti position (walk/canter ke saath rider bhi hile)
    Vector3 SaddleDelta(float d)
    {
        if (_hsk == null && _model != null)
        {
            var l = _model.FindChildren("*", "Skeleton3D", true, false);
            if (l.Count > 0) { _hsk = (Skeleton3D)l[0]; _sock = _hsk.FindBone("saddle_socket"); }
        }
        if (_hsk == null || _sock < 0) return Vector3.Zero;
        var world = _hsk.GlobalTransform * _hsk.GetBoneGlobalPose(_sock).Origin;
        var local = _horse.ToLocal(world);
        if (!_sockInit) { _sockBase = local; _sockInit = true; }
        _sockBase = _sockBase.Lerp(local, 1f - Mathf.Exp(-0.6f * d));
        return _horse.GlobalTransform.Basis * (local - _sockBase);
    }

    Vector3 RiderPos(float d)
    {
        Vector3 seat = _horse.GlobalPosition + Vector3.Up * (RiderY * HorseHeight / 2.4f) + SaddleDelta(d);
        if (_dismounting)
        {
            _disT += d / 0.55f;
            float t = Mathf.Clamp(_disT, 0f, 1f);
            float e = 1f - (1f - t) * (1f - t);
            var p = _disFrom.Lerp(_disTo, e) + Vector3.Up * Mathf.Sin(Mathf.Pi * t) * 0.7f;
            if (_disT >= 1f) { _dismounting = false; Dismount(); }
            return p;
        }
        if (_hopping)
        {
            _hopT += d / 0.7f;
            float t = Mathf.Clamp(_hopT, 0f, 1f);
            float e = t * t * (3f - 2f * t);
            var p = _hopFrom.Lerp(seat, e) + Vector3.Up * Mathf.Sin(Mathf.Pi * t) * 0.9f;
            if (_hopT >= 1f) _hopping = false;
            return p;
        }
        return seat;
    }

    void StartDismount()
    {
        _dismounting = true;
        _disT = 0f;
        _disFrom = _hero.GlobalPosition;
        Vector3 p = _horse.GlobalPosition + _horse.GlobalTransform.Basis.X * 2.0f;
        var g = Ground(p);
        _disTo = g.HasValue ? g.Value + Vector3.Up * 0.2f : p + Vector3.Up * 0.5f;
    }

    // ------------------------------------------------------------ multi-horse
    public string BreedName = "Warhorse";
    public bool Rideable = true;
    public float SpawnDelay = 0f;
    static HorseMount Active;
    Vector3 _origin;

    void DumpBones()
    {
        var vis = _hero.GetNodeOrNull<Node3D>("Visual");
        if (vis == null) return;
        var sb = new System.Text.StringBuilder();
        foreach (var n in vis.FindChildren("*", "Skeleton3D", true, false))
        {
            var sk = (Skeleton3D)n;
            sb.AppendLine("SKELETON " + sk.Name + " bones=" + sk.GetBoneCount());
            for (int i = 0; i < sk.GetBoneCount(); i++)
                sb.AppendLine(i + " " + sk.GetBoneName(i) + " parent=" + sk.GetBoneParent(i));
        }
        foreach (var a in vis.FindChildren("*", "AnimationPlayer", true, false))
            foreach (var an in ((AnimationPlayer)a).GetAnimationList()) sb.AppendLine("ANIM " + an);
        System.IO.File.WriteAllText(ProjectSettings.GlobalizePath("res://knight_bones.txt"), sb.ToString());
    }

    void Dismount()
    {
        _mounted = false; if (Active == this) Active = null;
        Vector3 p = _horse.GlobalPosition + _horse.GlobalTransform.Basis.X * 2.0f;
        var g = Ground(p);
        _hero.GlobalPosition = g.HasValue ? g.Value + Vector3.Up * 0.2f : p + Vector3.Up * 0.5f;
        _hero.Velocity = Vector3.Zero;
        _hero.CollisionLayer = _heroLayer;
        _hero.CollisionMask = _heroMask;
        _tpp?.SetPhysicsProcess(true);
        _dismounting = false; _hopping = false; _riderLean = 0f; EndSit(); GD.Print("[Horse] dismounted");
    }

    // ------------------------------------------------------------ loop
    public override void _PhysicsProcess(double delta)
    {
        if (_horse == null || _hero == null) return;
        float d = (float)delta;

        bool h = Input.IsPhysicalKeyPressed(Key.F) || Input.IsPhysicalKeyPressed(Key.Enter) || Input.IsPhysicalKeyPressed(Key.KpEnter);
        bool press = h && !_hDown;
        _hDown = h;

        if (_horse.GlobalPosition.Y < -80f)
        {
            _horse.GlobalPosition = _hero.GlobalPosition + new Vector3(2, 2, 0);
            _horse.Velocity = Vector3.Zero;
        }

        var v = _horse.Velocity;
        if (!_horse.IsOnFloor()) v.Y -= Gravity * d; else if (v.Y < 0) v.Y = 0;

        if (!_mounted)
        {
            v.X = Mathf.MoveToward(v.X, 0, 30f * d);
            v.Z = Mathf.MoveToward(v.Z, 0, 30f * d);
            _horse.Velocity = v;
            _horse.MoveAndSlide();

            bool near = _hero.GlobalPosition.DistanceTo(_horse.GlobalPosition) < MountRange;
            _hint.Text = (near && Active == null && Rideable) ? "F / Enter - " + BreedName + " par baitho" : "";
            if (press && near && Active == null && Rideable) Mount();
            return;
        }

        TryRear(); float yaw = _rig != null ? _rig.Rotation.Y : 0f;
        float x = (Input.IsPhysicalKeyPressed(Key.D) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) ? 1 : 0);
        float z = (Input.IsPhysicalKeyPressed(Key.S) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.W) ? 1 : 0);
        var dir = new Basis(Vector3.Up, yaw) * new Vector3(x, 0, z);
        if (dir.LengthSquared() > 1f) dir = dir.Normalized();
        float spd = Input.IsPhysicalKeyPressed(Key.Shift) ? GallopSpeed : WalkSpeed; if (_rearT > 0f || _dismounting || _hopping) { dir = Vector3.Zero; }
        v.X = Mathf.MoveToward(v.X, dir.X * spd, 30f * d);
        v.Z = Mathf.MoveToward(v.Z, dir.Z * spd, 30f * d);
        _horse.Velocity = v;
        _horse.MoveAndSlide();

        if (dir.LengthSquared() > 0.01f)
        {
            float target = Mathf.Atan2(dir.X, dir.Z);
            float now = Mathf.LerpAngle(_horse.Rotation.Y, target, 1f - Mathf.Exp(-8f * d));
            _horse.Rotation = new Vector3(0, now, 0);
        }

        // hero ko saddle par rakho (camera usi ko follow karta hai)
        _hero.GlobalPosition = RiderPos(d);
        _hero.Velocity = Vector3.Zero;
        var hv = _hero.GetNodeOrNull<Node3D>("Visual");
        if (hv != null) hv.Rotation = new Vector3(_riderLean, _horse.Rotation.Y, 0);

        _hint.Text = "WASD chalo  |  Shift tez dauro  |  R rear  |  F / Enter utro";
        if (press && !_dismounting && !_hopping) StartDismount();
    }

    public override void _Process(double delta)
    {
        if (_horse == null) return;
        float d = (float)delta;
        if (_mounted) ApplySit();
        var size = GetViewport().GetVisibleRect().Size;
        _hint.Position = new Vector2(size.X * 0.5f - 250f, size.Y - 90f);

        float sp = new Vector2(_horse.Velocity.X, _horse.Velocity.Z).Length();
        if (_ap != null && _walk != null)
        {
            if (_rearT > 0f) _rearT -= d; if (_rear == null) _rear = Find("rear"); string want = (_rearT > 0f && _rear != null) ? _rear : (sp > 0.3f ? (sp > WalkSpeed * 1.3f ? _run : _walk) : _idle); _riderLean = _mounted ? Mathf.Lerp(_riderLean, _rearT > 0f ? -0.35f : (sp > WalkSpeed * 1.3f ? 0.12f : 0f), 1f - Mathf.Exp(-6f * d)) : 0f;
            if (want != null && want != _cur) { _ap.Play(want, 0.25); _cur = want; }
            _ap.SpeedScale = (_rearT > 0f) ? 1f : (sp > 0.3f ? (want == _run && _run != _walk ? Mathf.Clamp(sp / 12f, 0.8f, 1.5f) : Mathf.Clamp(sp / WalkSpeed, 0.6f, 1.4f)) : 1f);
        }
        else if (_visual != null)
        {
            Gait(d, sp);
            
        }
    }
}