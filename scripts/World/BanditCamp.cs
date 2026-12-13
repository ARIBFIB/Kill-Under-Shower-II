using Godot;

// change2 - places the bandit camp once the hero is standing, and shows where it is.
public partial class BanditCamp : Node3D
{
    static readonly Vector3 OffsetFromSpawn = new Vector3(-18f, 0f, 22f);
    const int Count = 3;

    CharacterBody3D _hero;
    Label _info;
    Vector3? _anchor;
    Vector3 _camp;
    bool _built;
    int _misses;
    double _poll;

    public override void _Ready()
    {
        var layer = new CanvasLayer { Layer = 29 };
        AddChild(layer);
        _info = new Label { Position = new Vector2(16, 66) };
        _info.AddThemeFontSizeOverride("font_size", 18);
        _info.AddThemeColorOverride("font_color", new Color(1f, 0.6f, 0.5f));
        _info.AddThemeColorOverride("font_outline_color", Colors.Black);
        _info.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_info);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_hero == null) return;
        if (_built) { ShowDirection(); return; }

        _poll -= delta;
        if (_poll > 0 || !_hero.IsOnFloor()) return;
        _poll = 0.5;
        _anchor ??= _hero.GlobalPosition + OffsetFromSpawn;
        var at = _anchor.Value;
        var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 30f, at + Vector3.Down * 60f);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count == 0 && ++_misses < 20) return;
        _camp = hit.Count > 0 ? hit["position"].AsVector3() : at;
        _built = true;

        for (int i = 0; i < Count; i++)
        {
            var spot = _camp + new Vector3(Mathf.Cos(i * Mathf.Tau / Count), 0, Mathf.Sin(i * Mathf.Tau / Count)) * 2.5f;
            var b = new BanditEnemy { Name = "Bandit" + i, Camp = spot, Position = spot };
            AddChild(b);
        }
        // change5: an archer behind the fire and a captain guarding it
        var archerSpot = _camp + new Vector3(-3.5f, 0f, -3.5f);
        AddChild(new BanditEnemy { Name = "Archer0", Role = BanditEnemy.Kind.Archer, Camp = archerSpot, Position = archerSpot });
        var captainSpot = _camp + new Vector3(0f, 0f, -1.2f);
        AddChild(new BanditEnemy { Name = "Captain0", Role = BanditEnemy.Kind.Captain, Camp = captainSpot, Position = captainSpot });
        // camp fire
        AddChild(new MeshInstance3D { Position = _camp + Vector3.Up * 0.2f, Mesh = new SphereMesh { Radius = 0.25f, Height = 0.4f, Material = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.4f, 0.05f), EmissionEnabled = true, Emission = new Color(1f, 0.35f, 0f) } } });
        AddChild(new OmniLight3D { Position = _camp + Vector3.Up * 1.2f, LightColor = new Color(1f, 0.55f, 0.2f), OmniRange = 8f });
        GD.Print("[Bandits] camp at " + _camp); Sfx.Fire(this, _camp);
    }

    void ShowDirection()
    {
        var cam = GetViewport().GetCamera3D();
        if (cam == null) return;
        var to = _camp - _hero.GlobalPosition;
        to.Y = 0;
        var local = cam.GlobalTransform.Basis.Inverse() * to;
        float a = Mathf.RadToDeg(Mathf.Atan2(local.X, -local.Z));
        string dir = Mathf.Abs(a) < 40 ? "ahead" : Mathf.Abs(a) > 140 ? "behind" : a > 0 ? "right" : "left";
        _info.Text = "Bandit camp: " + Mathf.RoundToInt(to.Length()) + " m " + dir;
    }
}