using Godot;
using System.Collections.Generic;

// change9 - village life: street lamps glow at night, villagers wander, greet you, go indoors at night / in rain.
// Finds the "Village" node built by WorldPopulator, so it needs no changes there.
public partial class VillageLife : Node
{
    // >>> EDIT THESE <<<
    const float WalkSpeed = 1.1f;        // metres per second
    const float WanderRadius = 6f;       // how far from their spot they stroll
    const float GoHomeAt = 0.75f;        // night amount (0..1) at which villagers go indoors
    const float ComeOutAt = 0.35f;       // ...and come out again when it is lighter than this
    const float LampEnergy = 1.6f;
    const float GreetRange = 3.2f;
    const float GreetEverySeconds = 25f;

    // lamp positions (metres from the village centre) - same as WorldPopulator: x = -5 / 5, z = -12 / 0 / 12
    static readonly float[] LampZ = { -12f, 0f, 12f };

    static readonly string[] FarmerDay =
    {
        "Fine day for the harvest!", "Bandits have been bothering the roads - keep your sword close.",
        "The Quest Board pays well, if you can fight."
    };
    static readonly string[] VillagerDay =
    {
        "Welcome to our village, traveller.", "Have you met the tribes in the hills? Choose your friends wisely.",
        "Take a potion with you - the bandits are not gentle."
    };
    static readonly string[] RainLines = { "This rain will not stop soon...", "Better get indoors, friend." };

    class Lamp { public OmniLight3D Light; public StandardMaterial3D Glow; public MeshInstance3D Flame; }

    class Npc
    {
        public Node3D Node;
        public AnimationPlayer Ap;
        public string IdleAnim, WalkAnim, Cur = "";
        public bool Farmer;
        public Vector3 Post, Target, Door;
        public int State;              // 0 idle, 1 wander, 2 go home, 3 inside, 4 back to post
        public float Timer = 2f, GreetCool = 3f, BubbleT;
        public Label3D Bubble;
    }

    readonly List<Lamp> _lamps = new List<Lamp>();
    readonly List<Npc> _npcs = new List<Npc>();
    Node3D _village;
    CharacterBody3D _hero;
    bool _ready;
    int _ticks;
    float _wait = 1f;

    // ------------------------------------------------------------ setup (waits until the village exists)
    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!_ready) { TrySetup(d); return; }
        float night = DayNight.Instance != null ? DayNight.Instance.Night : 0f;
        bool rainy = DayNight.Instance != null && DayNight.Instance.Rainy;
        UpdateLamps(night);
        foreach (var n in _npcs) UpdateNpc(n, d, night, rainy);
    }

    void TrySetup(float d)
    {
        _wait -= d;
        if (_wait > 0f) return;
        _wait = 1f;
        _village = GetTree().Root.FindChild("Village", true, false) as Node3D;
        _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_village == null || _hero == null || !_hero.IsOnFloor()) return;
        if (++_ticks < 4) return;   // give the village a few seconds to finish building
        Setup();
        _ready = true;
    }

    Vector3 GroundAt(Vector3 p, float fromY, float above, float below)
    {
        var q = PhysicsRayQueryParameters3D.Create(new Vector3(p.X, fromY + above, p.Z), new Vector3(p.X, fromY - below, p.Z));
        if (_hero != null) q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = _village.GetWorld3D().DirectSpaceState.IntersectRay(q);
        return hit.Count > 0 ? hit["position"].AsVector3() : p;
    }

    static string Pick(AnimationPlayer ap, string key)
    {
        string best = null;
        foreach (var a in ap.GetAnimationList())
        {
            string s = a.ToString();
            if (!s.ToLower().Contains(key)) continue;
            if (best == null || s.Length < best.Length) best = s;
        }
        return best;
    }

    void Setup()
    {
        var origin = _village.GlobalPosition;

        // lamps
        foreach (float z in LampZ)
            foreach (float x in new[] { -5f, 5f })
                AddLamp(origin + new Vector3(x, 0f, z), 3.0f);
        AddLamp(origin + new Vector3(3f, 0f, 5f), 0.6f);   // hanging lantern

        // houses (doors face the street at x = 0)
        var doors = new List<Vector3>();
        foreach (var h in GetTree().GetNodesInGroup("kus_house"))
        {
            if (h is not Node3D h3) continue;
            float side = Mathf.Sign(h3.GlobalPosition.X - origin.X);
            doors.Add(h3.GlobalPosition + new Vector3(-side * 4.5f, 0f, 0f));
        }

        // villagers: the two NPCs WorldPopulator put at (6, 12) and (-6, -8)
        foreach (var c in _village.GetChildren())
        {
            if (c is not Node3D n3) continue;
            var flat = new Vector2(n3.GlobalPosition.X - origin.X, n3.GlobalPosition.Z - origin.Z);
            bool farmer = flat.DistanceTo(new Vector2(6f, 12f)) < 0.8f;
            bool woman = flat.DistanceTo(new Vector2(-6f, -8f)) < 0.8f;
            if (!farmer && !woman) continue;
            var found = n3.FindChildren("*", "AnimationPlayer", true, false);
            if (found.Count == 0) continue;
            var ap = (AnimationPlayer)found[0];
            var npc = new Npc { Node = n3, Ap = ap, Farmer = farmer, Post = n3.GlobalPosition };
            npc.IdleAnim = Pick(ap, "idle");
            npc.WalkAnim = Pick(ap, "walk");
            if (npc.IdleAnim != null) ap.GetAnimation(npc.IdleAnim).LoopMode = Animation.LoopModeEnum.Linear;
            if (npc.WalkAnim != null) ap.GetAnimation(npc.WalkAnim).LoopMode = Animation.LoopModeEnum.Linear;
            npc.Door = npc.Post;
            float best = float.MaxValue;
            foreach (var dr in doors)
            {
                float dist = dr.DistanceTo(npc.Post);
                if (dist < best) { best = dist; npc.Door = new Vector3(dr.X, npc.Post.Y, dr.Z); }
            }
            npc.Bubble = new Label3D { Position = new Vector3(0f, 2.3f, 0f), FontSize = 40, PixelSize = 0.005f, OutlineSize = 10, Modulate = new Color(1f, 0.95f, 0.8f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, Visible = false };
            n3.AddChild(npc.Bubble);
            _npcs.Add(npc);
        }
        GD.Print("[VillageLife] lamps=" + _lamps.Count + " villagers=" + _npcs.Count);
    }

    void AddLamp(Vector3 at, float height)
    {
        var g = GroundAt(at, at.Y, 60f, 120f);
        var pos = g + Vector3.Up * height;
        var lamp = new Lamp();
        lamp.Light = new OmniLight3D { Position = pos, OmniRange = 9f, LightColor = new Color(1f, 0.75f, 0.45f), LightEnergy = 0f, Visible = false, ShadowEnabled = false };
        lamp.Glow = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.8f, 0.4f), EmissionEnabled = true, Emission = new Color(1f, 0.7f, 0.3f), EmissionEnergyMultiplier = 0f };
        lamp.Flame = new MeshInstance3D { Position = pos, Mesh = new SphereMesh { Radius = 0.12f, Height = 0.24f }, MaterialOverride = lamp.Glow, Visible = false };
        AddChild(lamp.Light);
        AddChild(lamp.Flame);
        _lamps.Add(lamp);
    }

    // ------------------------------------------------------------ lamps
    void UpdateLamps(float night)
    {
        float e = night * LampEnergy;
        foreach (var l in _lamps)
        {
            if (!IsInstanceValid(l.Light)) continue;
            l.Light.LightEnergy = e;
            l.Light.Visible = e > 0.03f;
            l.Glow.EmissionEnergyMultiplier = night * 3f;
            l.Flame.Visible = night > 0.05f;
        }
    }

    // ------------------------------------------------------------ villagers
    void Play(Npc n, string anim)
    {
        if (n.Ap == null || anim == null || n.Cur == anim) return;
        n.Ap.Play(anim, 0.25);
        n.Cur = anim;
    }

    void FaceTo(Npc n, Vector3 target, float d)
    {
        var dir = target - n.Node.GlobalPosition;
        dir.Y = 0f;
        if (dir.LengthSquared() < 0.01f) return;
        float yaw = Mathf.Atan2(dir.X, dir.Z);
        n.Node.GlobalRotation = new Vector3(0f, Mathf.LerpAngle(n.Node.GlobalRotation.Y, yaw, 1f - Mathf.Exp(-8f * d)), 0f);
    }

    bool MoveTo(Npc n, Vector3 target, float d)
    {
        var pos = n.Node.GlobalPosition;
        var to = target - pos;
        to.Y = 0f;
        float dist = to.Length();
        if (dist < 0.3f) return true;
        var dir = to / dist;
        Play(n, n.WalkAnim);
        var next = pos + dir * Mathf.Min(WalkSpeed * d, dist);
        var g = GroundAt(next, pos.Y, 1.5f, 4f);
        next.Y = Mathf.Lerp(pos.Y, g.Y, 1f - Mathf.Exp(-12f * d));
        n.Node.GlobalPosition = next;
        FaceTo(n, pos + dir, d);
        return false;
    }

    void Say(Npc n, bool rainy)
    {
        string[] set = rainy ? RainLines : n.Farmer ? FarmerDay : VillagerDay;
        n.Bubble.Text = set[(int)(GD.Randi() % (uint)set.Length)];
        n.Bubble.Visible = true;
        n.BubbleT = 4f;
    }

    void UpdateNpc(Npc n, float d, float night, bool rainy)
    {
        if (n.Node == null || !IsInstanceValid(n.Node)) return;
        n.GreetCool -= d;
        if (n.BubbleT > 0f) { n.BubbleT -= d; if (n.BubbleT <= 0f) n.Bubble.Visible = false; }

        bool shelter = night > GoHomeAt || rainy;
        bool clear = night < ComeOutAt && !rainy;

        if (n.State == 3)   // indoors
        {
            if (!clear) return;
            n.Node.GlobalPosition = n.Door;
            n.Node.Visible = true;
            n.State = 4;
            return;
        }
        if (shelter && n.State != 2) n.State = 2;

        float heroDist = _hero != null && IsInstanceValid(_hero) ? _hero.GlobalPosition.DistanceTo(n.Node.GlobalPosition) : 999f;
        if ((n.State == 0 || n.State == 1) && heroDist < GreetRange && n.GreetCool <= 0f)
        {
            n.GreetCool = GreetEverySeconds;
            n.State = 0;
            n.Timer = 4f;
            Say(n, rainy);
        }

        switch (n.State)
        {
            case 0:
                Play(n, n.IdleAnim);
                if (heroDist < GreetRange && _hero != null) FaceTo(n, _hero.GlobalPosition, d);
                n.Timer -= d;
                if (n.Timer <= 0f)
                {
                    float a = GD.Randf() * Mathf.Tau;
                    float r = 1.5f + GD.Randf() * (WanderRadius - 1.5f);
                    n.Target = n.Post + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    n.State = 1;
                }
                break;
            case 1:
                if (MoveTo(n, n.Target, d)) { n.State = 0; n.Timer = 3f + GD.Randf() * 5f; }
                break;
            case 2:
                if (MoveTo(n, n.Door, d)) { n.Node.Visible = false; n.State = 3; n.Bubble.Visible = false; }
                break;
            case 4:
                if (MoveTo(n, n.Post, d)) { n.State = 0; n.Timer = 2f; }
                break;
        }
    }
}
