using Godot;
using System.Collections.Generic;

// change3 - builds the three tribe camps, the standings HUD, saved recruits, and sends war parties.
public partial class TribeSystem : Node3D
{
    public static TribeSystem Instance;

    // >>> EDIT THESE <<<
    static readonly Vector3[] CampOffset =       // metres from where you start (x, 0, z); north is -z
    {
        new Vector3(48f, 0f, -40f), new Vector3(-52f, 0f, -46f), new Vector3(58f, 0f, 56f)
    };
    const int WarriorsPerCamp = 3;
    const float WarEverySeconds = 120f;          // a war party leaves roughly this often
    const int WarPartySize = 3;

    CharacterBody3D _hero;
    WorldLoader _world;
    Label _hud;
    readonly Vector3[] _camps = new Vector3[Factions.Count];
    bool _built, _recruitsDone;
    int _waits;
    double _poll, _hudT, _warT = 90.0;

    public override void _Ready()
    {
        Instance = this;
        Factions.Load();
        AddChild(new TribeMenu { Name = "TribeMenu" });

        var layer = new CanvasLayer { Layer = 29 };
        AddChild(layer);
        _hud = new Label { Position = new Vector2(16, 178), MouseFilter = Control.MouseFilterEnum.Ignore };
        _hud.AddThemeFontSizeOverride("font_size", 16);
        _hud.AddThemeColorOverride("font_color", new Color(0.85f, 0.95f, 1f));
        _hud.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hud.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_hud);
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public Vector3? CampPosition(int i) => _built && i >= 0 && i < Factions.Count ? _camps[i] : (Vector3?)null;   // change7

    public void SpawnRecruit(int tribe)
    {
        var m = new PartyMember { Tribe = tribe, Slot = GetTree().GetNodesInGroup("party").Count };
        AddChild(m);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_hero == null) return;

        if (!_built) { TryBuild(delta); return; }

        if (!_recruitsDone)
        {
            _recruitsDone = true;
            foreach (int t in Factions.Recruits.ToArray()) SpawnRecruit(t);
        }

        _warT -= delta;
        if (_warT <= 0.0)
        {
            _warT = WarEverySeconds + GD.RandRange(0.0, 60.0);
            LaunchWar();
        }
    }

    void TryBuild(double delta)
    {
        _poll -= delta;
        if (_poll > 0.0 || !_hero.IsOnFloor()) return;
        _poll = 0.5;
        if (_world == null) _world = GetTree().Root.FindChild("World", true, false) as WorldLoader;
        if (_world != null && !_world.CollisionReady && ++_waits < 60) return;   // wait for the ground (max ~30 s)

        var anchor = _hero.GlobalPosition;
        for (int i = 0; i < Factions.Count; i++)
        {
            var at = anchor + CampOffset[i];
            var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 80f, at + Vector3.Down * 160f);
            q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
            _camps[i] = hit.Count > 0 ? hit["position"].AsVector3() : new Vector3(at.X, anchor.Y, at.Z);
            BuildCamp(i, _camps[i]);
            GD.Print("[Tribes] " + Factions.Names[i] + " camp at " + _camps[i]);
        }
        _built = true;
    }

    void BuildCamp(int i, Vector3 c)
    {
        var banner = Factions.Banner[i];
        AddChild(new MeshInstance3D { Position = c + Vector3.Up * 2.5f, Mesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.09f, Height = 5f, Material = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.25f, 0.15f) } } });
        AddChild(new MeshInstance3D { Position = c + new Vector3(0.8f, 4.3f, 0f), Mesh = new BoxMesh { Size = new Vector3(1.5f, 1.0f, 0.06f), Material = new StandardMaterial3D { AlbedoColor = banner, EmissionEnabled = true, Emission = banner * 0.35f } } });
        AddChild(new MeshInstance3D { Position = c + new Vector3(1.5f, 0.2f, 1.5f), Mesh = new SphereMesh { Radius = 0.25f, Height = 0.4f, Material = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.4f, 0.05f), EmissionEnabled = true, Emission = new Color(1f, 0.35f, 0f) } } });
        AddChild(new Label3D { Text = Factions.Names[i].ToUpper() + " CAMP", Position = c + Vector3.Up * 5.8f, FontSize = 64, PixelSize = 0.01f, OutlineSize = 12, Modulate = banner, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled });

        for (int k = 0; k < WarriorsPerCamp; k++)
        {
            float a = k * Mathf.Tau / WarriorsPerCamp;
            var spot = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 3f;
            AddChild(new TribeWarrior { Name = Factions.Names[i].Replace(" ", "") + k, Tribe = i, Camp = spot, Position = spot });
        }
    }

    // a battle: warriors of one tribe march on the camp of a tribe they are at war with
    void LaunchWar()
    {
        var pairs = new List<Vector2I>();
        for (int a = 0; a < Factions.Count; a++)
            for (int b = 0; b < Factions.Count; b++)
                if (Factions.AtWar(a, b)) pairs.Add(new Vector2I(a, b));
        if (pairs.Count == 0) return;

        var p = pairs[(int)(GD.Randi() % (uint)pairs.Count)];
        int from = p.X, to = p.Y;
        for (int i = 0; i < WarPartySize; i++)
        {
            float ang = i * 2.1f;
            var at = _camps[from] + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 4f;
            AddChild(new TribeWarrior { Tribe = from, Camp = _camps[from], Position = at, Temporary = true, March = _camps[to] });
        }

        bool allyUnderAttack = Factions.StatusOf(to) == Factions.Status.Allied;
        Interaction.Instance?.ShowToast(allyUnderAttack
            ? "Your allies, the " + Factions.Names[to] + ", are under attack by the " + Factions.Names[from] + "!"
            : "The " + Factions.Names[from] + " march on the " + Factions.Names[to] + "!", 4f);
    }

    public override void _Process(double delta)
    {
        _hudT -= delta;
        if (_hudT > 0.0) return;
        _hudT = 0.25;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Factions.Count; i++)
        {
            sb.Append(Factions.Names[i]).Append(": ").Append(Factions.StatusText(i)).Append(" (").Append(Factions.Reputation(i)).Append(")");
            if (_built && _hero != null && IsInstanceValid(_hero)) sb.Append("   ").Append(Mathf.RoundToInt(_hero.GlobalPosition.DistanceTo(_camps[i]))).Append(" m");
            sb.Append('\n');
        }
        sb.Append("Party ").Append(Factions.Recruits.Count).Append('/').Append(Factions.MaxParty);
        _hud.Text = sb.ToString();
    }
}
