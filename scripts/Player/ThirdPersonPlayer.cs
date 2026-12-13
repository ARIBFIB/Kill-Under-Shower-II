using Godot;
using System.Collections.Generic;

// change_player1 - fixed third-person player (same node names: HeroBody / Visual / HeroCamRig, HorseMount compatible)
public partial class ThirdPersonPlayer : Node
{
    const string PlayerDir = "res://assets/player";

    // >>> EDIT THESE <<<
    const string PreferName = "knight";      // is naam wali model file ko character banao (baqi files load hi nahi hongi)
    const float PlayerHeight = 1.8f;
    const float ModelYawOffsetDeg = 0f;      // 180 karo agar character ulta chalta ha
    const float WalkSpeed = 2.0f;            // Ctrl
    const float RunSpeed = 5.0f;             // default
    const float SprintSpeed = 8.0f;          // Shift
    const float JumpVelocity = 7.0f;
    const float Gravity = 22f;
    const float CoyoteTime = 0.12f;          // kinare se girne ke baad bhi itni der jump chal jata ha
    const float JumpBuffer = 0.12f;          // landing se pehle space daba do to jump yaad rehta ha
    const float JumpAnimSeconds = 0.8f;      // jump animation itne seconds ma khatam
    const bool StripRootMotion = true;       // animation ka Hips aage/peeche khisakna band (in-place)
    const float CamDistance = 3.6f;
    const float CamHeight = 1.6f;
    const float ShoulderX = 0.45f;
    const float MouseSens = 0.0025f;
    const bool DisableOldPlayer = true;
    static readonly Vector3 VillageSpawn = new Vector3(0, 0, 25);

    CharacterBody3D _body;
    Node3D _visual, _model, _rig, _pitchNode;
    SpringArm3D _arm;
    Camera3D _cam;
    AnimationPlayer _ap;
    float _yaw, _pitch = -0.25f;
    string _idle, _walk, _run, _jump, _fall;
    string _cur = "";
    bool _jumpHeld, _justJumped, _started, _groundPending, _jumpFlag;
    float _coyote, _jumpBuf, _airT, _pendT, _jumpSpeed = 1f;
    Vector3 _spawn;

    public override async void _Ready()
    {
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);

        var cs = GetTree().CurrentScene;
        if (cs != null && cs.SceneFilePath.Contains("AssetCatalog")) return;   // catalog tool ma hero nahi chahiye

        Vector3? oldPos = null;
        if (DisableOldPlayer) DisableOld(GetTree().Root, ref oldPos);

        var parent = cs ?? GetTree().Root;
        _body = new CharacterBody3D
        {
            Name = "HeroBody",
            FloorSnapLength = 0.5f,
            FloorMaxAngle = Mathf.DegToRad(55f),
            FloorConstantSpeed = true
        };
        _body.AddChild(new CollisionShape3D
        {
            Position = new Vector3(0, 0.9f, 0),
            Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f }
        });
        _visual = new Node3D { Name = "Visual" };
        _body.AddChild(_visual);
        parent.AddChild(_body);

        // spawn: terrain ready hone ka intezar (10 sec tak), phir purana player ki jagah, warna "ground pending" mode
        var g = FindGround(VillageSpawn.X, VillageSpawn.Z);
        for (int i = 0; i < 20 && !g.HasValue; i++)
        {
            await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
            g = FindGround(VillageSpawn.X, VillageSpawn.Z);
        }
        if (g.HasValue) _spawn = g.Value + Vector3.Up * 0.2f;
        else if (oldPos.HasValue) _spawn = oldPos.Value + Vector3.Up * 0.2f;
        else
        {
            _spawn = new Vector3(VillageSpawn.X, 60f, VillageSpawn.Z);
            _groundPending = true;
            GD.Print("[Player] ground abhi nahi mila - hero ruka hua ha, terrain banne par neeche aayega");
        }
        _body.GlobalPosition = _spawn;

        BuildModel();
        BuildCamera(parent);
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _started = true;
        GD.Print($"[Player] Ready at {_spawn}");
    }

    Vector3? FindGround(float x, float z)
    {
        var space = _body.GetWorld3D().DirectSpaceState;
        var q = PhysicsRayQueryParameters3D.Create(new Vector3(x, 1500, z), new Vector3(x, -500, z));
        q.Exclude = new Godot.Collections.Array<Rid> { _body.GetRid() };
        var hit = space.IntersectRay(q);
        if (hit.Count > 0) return (Vector3)hit["position"];
        return null;
    }

    // ------------------------------------------------------------ old player
    void DisableOld(Node n, ref Vector3? pos)
    {
        var sv = n.GetScript();
        if (sv.VariantType == Variant.Type.Object)
        {
            var s = sv.As<Script>();
            string rp = s?.ResourcePath ?? "";
            if (rp.Contains("PlayerController") || rp.Contains("FreeCamera"))
            {
                n.SetProcess(false);
                n.SetPhysicsProcess(false);
                n.SetProcessInput(false);
                n.SetProcessUnhandledInput(false);
                n.SetProcessUnhandledKeyInput(false);
                if (n is Node3D n3)
                {
                    if (!pos.HasValue && rp.Contains("PlayerController")) pos = n3.GlobalPosition;
                    n3.Visible = false;
                }
                if (n is CollisionObject3D co) { co.CollisionLayer = 0; co.CollisionMask = 0; }
                if (n is Camera3D oc) oc.Current = false;
                GD.Print($"[Player] disabled old node {n.Name} ({rp})");
            }
        }
        foreach (var c in n.GetChildren()) DisableOld(c, ref pos);
    }

    // ------------------------------------------------------------ model
    static int Rank(string ext) => ext switch { "glb" => 0, "gltf" => 1, "fbx" => 2, "dae" => 3, "obj" => 4, _ => 9 };

    void Scan(string dir, Dictionary<string, string> found)
    {
        foreach (var d in DirAccess.GetDirectoriesAt(dir)) Scan($"{dir}/{d}", found);
        foreach (var raw in DirAccess.GetFilesAt(dir))
        {
            var n = raw;
            if (n.EndsWith(".import")) n = n[..^7];
            if (n.EndsWith(".remap")) n = n[..^6];
            int dot = n.LastIndexOf('.');
            if (dot < 0) continue;
            var ext = n[(dot + 1)..].ToLower();
            if (Rank(ext) > 4) continue;
            var key = n[..dot].ToLower();
            if (key.Contains("lod")) continue;
            var path = $"{dir}/{n}";
            if (found.TryGetValue(key, out var old) && Rank(old[(old.LastIndexOf('.') + 1)..]) <= Rank(ext)) continue;
            found[key] = path;
        }
    }

    void BuildModel()
    {
        var cands = new Dictionary<string, string>();
        Scan(PlayerDir, cands);
        GD.Print($"[Player] model files: {cands.Count}");

        string mainKey = null;
        if (PreferName != "")
        {
            string pn = PreferName.ToLower();
            foreach (var kv in cands)
                if (kv.Key.Contains(pn) && (mainKey == null || kv.Key.Length < mainKey.Length)) mainKey = kv.Key;
        }
        if (mainKey == null)
        {
            int best = 0;
            foreach (var kv in cands)
            {
                var ps = ResourceLoader.Load<PackedScene>(kv.Value);
                if (ps == null) { GD.PushWarning($"[Player] cannot load {kv.Value}"); continue; }
                var inst = ps.Instantiate();
                int meshes = inst.FindChildren("*", "MeshInstance3D", true, false).Count;
                inst.Free();
                GD.Print($"  {kv.Key}: {meshes} meshes");
                if (meshes > best) { best = meshes; mainKey = kv.Key; }
            }
        }
        if (mainKey == null) { GD.PushWarning("[Player] No character model with meshes found."); return; }
        GD.Print($"[Player] Character = {mainKey}");

        _model = ResourceLoader.Load<PackedScene>(cands[mainKey]).Instantiate<Node3D>();
        _visual.AddChild(_model);

        var aps = _model.FindChildren("*", "AnimationPlayer", true, false);
        if (aps.Count > 0) _ap = (AnimationPlayer)aps[0];
        else { _ap = new AnimationPlayer { Name = "HeroAnim" }; _model.AddChild(_ap); }
        if (!_ap.HasAnimationLibrary(""))
            _ap.AddAnimationLibrary("", new AnimationLibrary());
        var lib = _ap.GetAnimationLibrary("");

        // dusri files se animation sirf tab lo jab model ki apni animations na hon
        bool ownAnims = false;
        foreach (var a in _ap.GetAnimationList()) if (a.ToString() != "RESET") { ownAnims = true; break; }
        if (!ownAnims)
        {
            foreach (var kv in cands)
            {
                if (kv.Key == mainKey) continue;
                var ps = ResourceLoader.Load<PackedScene>(kv.Value);
                if (ps == null) continue;
                var inst = ps.Instantiate();
                foreach (var n in inst.FindChildren("*", "AnimationPlayer", true, false))
                {
                    var src = (AnimationPlayer)n;
                    foreach (var name in src.GetAnimationList())
                    {
                        string nm = name.ToString();
                        if (nm == "RESET") continue;
                        string l = nm.ToLower();
                        bool generic = l == "" || l.Contains("mixamo") || l.Contains("take") || l.Contains("default");
                        string key = generic ? kv.Key : nm;
                        if (lib.HasAnimation(key)) key = key + "_" + kv.Key;
                        lib.AddAnimation(key, (Animation)src.GetAnimation(nm).Duplicate());
                    }
                }
                inst.Free();
            }
        }

        if (StripRootMotion)
            foreach (var an in _ap.GetAnimationList())
                if (an.ToString() != "RESET") StripRoot(_ap.GetAnimation(an));

        FitModel();
        MapAnimations();
    }

    // Hips ki X/Z position pehle frame par lock (animation jagah par rahe, body physics se chale)
    static void StripRoot(Animation a)
    {
        for (int t = 0; t < a.GetTrackCount(); t++)
        {
            if (a.TrackGetType(t) != Animation.TrackType.Position3D) continue;
            if (!a.TrackGetPath(t).ToString().EndsWith("Hips")) continue;
            int n = a.TrackGetKeyCount(t);
            if (n < 2) continue;
            var first = a.TrackGetKeyValue(t, 0).AsVector3();
            for (int k = 1; k < n; k++)
            {
                var v = a.TrackGetKeyValue(t, k).AsVector3();
                a.TrackSetKeyValue(t, k, new Vector3(first.X, v.Y, first.Z));
            }
        }
    }

    void FitModel()
    {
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
        if (first) return;
        float s = box.Size.Y > 0.01f ? PlayerHeight / box.Size.Y : 1f;
        _model.Scale = Vector3.One * s;
        var c = box.GetCenter();
        _model.Position = new Vector3(-c.X * s, -box.Position.Y * s, -c.Z * s);
        GD.Print($"[Player] model height {box.Size.Y:0.00} -> scaled x{s:0.000}");
    }

    static string Pick(List<string> all, string[] keys, string[] avoid)
    {
        string best = null;
        foreach (var a in all)
        {
            string l = a.ToLower();
            bool ok = false;
            foreach (var k in keys) if (l.Contains(k)) { ok = true; break; }
            if (!ok) continue;
            foreach (var v in avoid) if (l.Contains(v)) { ok = false; break; }
            if (ok && (best == null || a.Length < best.Length)) best = a;
        }
        return best;
    }

    void MapAnimations()
    {
        var all = new List<string>();
        foreach (var a in _ap.GetAnimationList()) { var s = a.ToString(); if (s != "RESET") all.Add(s); }
        GD.Print("[Player] animations: " + (all.Count == 0 ? "NONE" : string.Join(", ", all)));
        var moveAvoid = new[] { "turn", "jump", "back", "left", "right", "strafe", "stop", "start", "combat" };
        _idle = Pick(all, new[] { "idle", "stand", "breath", "rest" }, new[] { "walk", "run", "combat" });
        if (_idle == null) _idle = Pick(all, new[] { "idle", "stand", "breath", "rest" }, new[] { "walk", "run" });
        _walk = Pick(all, new[] { "walk" }, moveAvoid);
        _run  = Pick(all, new[] { "run", "jog", "sprint" }, moveAvoid);
        _jump = Pick(all, new[] { "jump", "leap" }, new string[0]);
        _fall = Pick(all, new[] { "fall" }, new string[0]);
        if (_idle == null && all.Count > 0) _idle = all[0];
        if (_run == null) _run = _walk;
        if (_walk == null) _walk = _run;
        foreach (var n in new[] { _idle, _walk, _run, _fall })
            if (n != null) _ap.GetAnimation(n).LoopMode = Animation.LoopModeEnum.Linear;
        if (_jump != null)
        {
            var ja = _ap.GetAnimation(_jump);
            ja.LoopMode = Animation.LoopModeEnum.None;
            _jumpSpeed = Mathf.Max(1f, ja.Length / JumpAnimSeconds);
        }
        GD.Print($"[Player] idle={_idle} walk={_walk} run={_run} jump={_jump} fall={_fall}");
    }

    // ------------------------------------------------------------ camera
    void BuildCamera(Node parent)
    {
        _rig = new Node3D { Name = "HeroCamRig", TopLevel = true };
        _pitchNode = new Node3D { Name = "Pitch", Position = new Vector3(ShoulderX, 0, 0) };
        _arm = new SpringArm3D
        {
            SpringLength = CamDistance,
            Margin = 0.25f,
            CollisionMask = 1,
            Shape = new SphereShape3D { Radius = 0.25f }   // camera patli deewar/pillar ke andar nahi ghusta
        };
        _cam = new Camera3D { Fov = 70f, Near = 0.05f, Far = 2000f };
        _arm.AddChild(_cam);
        _pitchNode.AddChild(_arm);
        _rig.AddChild(_pitchNode);
        parent.AddChild(_rig);
        _rig.GlobalPosition = _spawn + new Vector3(0, CamHeight, 0);
        _arm.AddExcludedObject(_body.GetRid());
        _cam.MakeCurrent();
    }

    // ------------------------------------------------------------ input (UI ne jo click kha liya wo camera ko nahi chhune dega)
    public override void _UnhandledInput(InputEvent e)
    {
        if (!_started) return;
        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            _yaw -= mm.Relative.X * MouseSens;
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSens, -1.2f, 0.5f);
        }
        else if (e is InputEventMouseButton mb && mb.Pressed)
        {
            bool cap = Input.MouseMode == Input.MouseModeEnum.Captured;
            if (cap && mb.ButtonIndex == MouseButton.WheelUp) _arm.SpringLength = Mathf.Clamp(_arm.SpringLength - 0.3f, 1.2f, 8f);
            else if (cap && mb.ButtonIndex == MouseButton.WheelDown) _arm.SpringLength = Mathf.Clamp(_arm.SpringLength + 0.3f, 1.2f, 8f);
            else if (mb.ButtonIndex == MouseButton.Left && !cap) Input.MouseMode = Input.MouseModeEnum.Captured;
        }
        else if (e is InputEventKey k && k.Pressed && !k.Echo && k.Keycode == Key.Escape)
        {
            Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
        }
    }

    // ------------------------------------------------------------ movement
    public override void _PhysicsProcess(double delta)
    {
        if (!_started || !_body.CanProcess()) return;   // change4: editor mein body band hoti hai
        float d = (float)delta;

        if (_groundPending)
        {
            _pendT += d;
            if (_pendT > 0.5f)
            {
                _pendT = 0;
                var g = FindGround(_spawn.X, _spawn.Z);
                if (g.HasValue)
                {
                    _spawn = g.Value + Vector3.Up * 0.2f;
                    _body.GlobalPosition = _spawn;
                    _body.Velocity = Vector3.Zero;
                    _groundPending = false;
                    GD.Print($"[Player] ground mil gaya, spawn {_spawn}");
                }
            }
            return;
        }

        var v = _body.Velocity;
        bool floor = _body.IsOnFloor();
        if (floor && v.Y <= 0f) _jumpFlag = false;
        if (floor) { _coyote = CoyoteTime; _airT = 0f; }
        else { _coyote -= d; _airT += d; }

        if (!floor) v.Y -= Gravity * d;
        else if (v.Y < 0) v.Y = 0;

        float x = (Input.IsPhysicalKeyPressed(Key.D) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) ? 1 : 0);
        float z = (Input.IsPhysicalKeyPressed(Key.S) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.W) ? 1 : 0);
        var dir = new Basis(Vector3.Up, _yaw) * new Vector3(x, 0, z);
        if (dir.LengthSquared() > 1f) dir = dir.Normalized();

        // change4: sprint costs stamina; tired = no sprint
        bool sprint = Input.IsPhysicalKeyPressed(Key.Shift) && dir.LengthSquared() > 0.01f
                      && (Stamina.Instance == null || Stamina.Instance.CanSprint);
        if (sprint) Stamina.Instance?.Drain(Stamina.SprintDrain, d);
        float spd = sprint ? SprintSpeed
                  : Input.IsPhysicalKeyPressed(Key.Ctrl) ? WalkSpeed : RunSpeed;
        float acc = floor ? 45f : 12f;
        v.X = Mathf.MoveToward(v.X, dir.X * spd, acc * d);
        v.Z = Mathf.MoveToward(v.Z, dir.Z * spd, acc * d);

        bool jh = Input.IsPhysicalKeyPressed(Key.Space);
        if (jh && !_jumpHeld) _jumpBuf = JumpBuffer;
        _jumpHeld = jh;
        if (_jumpBuf > 0f && _coyote > 0f)
        {
            v.Y = JumpVelocity;
            _justJumped = true; _jumpFlag = true;
            _jumpBuf = 0f; _coyote = 0f;
        }
        if (_jumpBuf > 0f) _jumpBuf -= d;

        _body.Velocity = v;
        _body.MoveAndSlide();

        if (dir.LengthSquared() > 0.01f)
        {
            float target = Mathf.Atan2(dir.X, dir.Z) + Mathf.DegToRad(ModelYawOffsetDeg);
            float yawNow = Mathf.LerpAngle(_visual.Rotation.Y, target, 1f - Mathf.Exp(-14f * d));
            _visual.Rotation = new Vector3(0, yawNow, 0);
        }

        // spawn ki height ke hisab se (terrain y~47 par ha, purana -80 galat tha)
        if (_body.GlobalPosition.Y < _spawn.Y - 200f) { _body.GlobalPosition = _spawn; _body.Velocity = Vector3.Zero; }
    }

    public override void _Process(double delta)
    {
        if (!_started) return;
        float d = (float)delta;
        var target = _body.GlobalPosition + new Vector3(0, CamHeight, 0);
        _rig.GlobalPosition = _rig.GlobalPosition.Lerp(target, 1f - Mathf.Exp(-20f * d));
        _rig.Rotation = new Vector3(0, _yaw, 0);
        _pitchNode.Rotation = new Vector3(_pitch, 0, 0);
        UpdateAnim();
    }

    void PlayAnim(string name, float speed)
    {
        if (name == null) return;
        if (_cur != name) { _ap.Play(name, 0.2); _cur = name; }
        _ap.SpeedScale = speed;
    }

    void UpdateAnim()
    {
        if (_ap == null) return;
        if (_justJumped) { _cur = ""; _justJumped = false; }
        bool floor = _body.IsOnFloor();
        if (!floor)
        {
            // chhote step/dhalan par 0.15s tak air animation nahi (flicker band)
            if (_airT > 0.15f || _jumpFlag)
            {
                if (_jump != null && (_jumpFlag || _fall == null || _body.Velocity.Y > -2f)) PlayAnim(_jump, _jumpSpeed);
                else if (_fall != null) PlayAnim(_fall, 1f);
            }
            return;
        }
        float sp = new Vector2(_body.Velocity.X, _body.Velocity.Z).Length();
        if (sp > 0.3f)
        {
            if (sp > WalkSpeed * 1.3f && _run != null) PlayAnim(_run, Mathf.Clamp(sp / RunSpeed, 0.7f, 1.6f));
            else if (_walk != null) PlayAnim(_walk, Mathf.Clamp(sp / WalkSpeed, 0.6f, 1.5f));
        }
        else PlayAnim(_idle, 1f);
    }
}