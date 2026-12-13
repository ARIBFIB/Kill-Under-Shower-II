using Godot;

// change3 - the quest board in the village + quest / coin HUD.
public partial class QuestBoard : Node3D
{
    static readonly Vector3 OffsetFromSpawn = new Vector3(-5f, 0f, -3f);

    Node3D _post;
    Label _hud;
    PanelContainer _menu;
    Label _menuText;
    Interaction.Entry _entry;
    Vector3? _anchor;
    bool _built;
    int _misses;
    double _poll;

    public override void _Ready()
    {
        var layer = new CanvasLayer { Layer = 46 };
        AddChild(layer);
        _hud = new Label { Position = new Vector2(16, 92), MouseFilter = Control.MouseFilterEnum.Ignore };
        _hud.AddThemeFontSizeOverride("font_size", 18);
        _hud.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.35f));
        _hud.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hud.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_hud);

        _menu = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _menu.AnchorLeft = _menu.AnchorRight = 0.5f;
        _menu.AnchorTop = _menu.AnchorBottom = 0.5f;
        _menu.GrowHorizontal = Control.GrowDirection.Both;
        _menu.GrowVertical = Control.GrowDirection.Both;
        _menuText = new Label();
        _menuText.AddThemeFontSizeOverride("font_size", 22);
        _menu.AddChild(_menuText);
        layer.AddChild(_menu);
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_entry);
        if (_menu != null && _menu.Visible) Interaction.Locked = false;
    }

    public override void _Process(double delta)
    {
        if (Progress.Instance == null) return;
        _hud.Text = Progress.Instance.HudText;
        if (_menu.Visible) _menuText.Text = Progress.Instance.MenuText();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_built) return;
        _poll -= delta;
        if (_poll > 0) return;
        _poll = 0.5;
        var hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (hero == null || !hero.IsOnFloor()) return;
        _anchor ??= hero.GlobalPosition + OffsetFromSpawn;
        var at = _anchor.Value;
        var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 2f, at + Vector3.Down * 40f);
        q.Exclude = new Godot.Collections.Array<Rid> { hero.GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count == 0 && ++_misses < 20) return;
        Build(hit.Count > 0 ? hit["position"].AsVector3() : at);
        _built = true;
    }

    void Build(Vector3 pos)
    {
        _post = new Node3D { Position = pos };
        AddChild(_post);
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.24f, 0.13f), Roughness = 0.9f };
        void Box(Vector3 size, Vector3 at) => _post.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = wood });
        Box(new Vector3(0.1f, 1.7f, 0.1f), new Vector3(-0.55f, 0.85f, 0));
        Box(new Vector3(0.1f, 1.7f, 0.1f), new Vector3(0.55f, 0.85f, 0));
        Box(new Vector3(1.3f, 0.8f, 0.06f), new Vector3(0, 1.25f, 0));
        _post.AddChild(new Label3D { Text = "QUEST BOARD", Position = new Vector3(0, 1.95f, 0), FontSize = 48, PixelSize = 0.005f, OutlineSize = 10, Modulate = new Color(1f, 0.82f, 0.4f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled });
        _entry = new Interaction.Entry
        {
            Position = () => _post.GlobalPosition,
            Prompt = () => _menu.Visible ? null : "Quest Board",
            OnUse = () => { _menu.Visible = true; Sfx.Play("ui"); Interaction.Locked = true; },
            Range = 2.4f
        };
        Interaction.Register(_entry);
    }

    public override void _Input(InputEvent e)
    {
        if (!_menu.Visible || Progress.Instance == null) return;
        if (e is not InputEventKey k || !k.Pressed || k.Echo) return;
        if (k.PhysicalKeycode == Key.Key1) Progress.Instance.TakeOrClaimQuest();
        else if (k.PhysicalKeycode == Key.Key2) Progress.Instance.BuyPotion();
        else if (k.PhysicalKeycode == Key.Key3) Progress.Instance.UpgradeSword();
        else if (k.PhysicalKeycode == Key.Key4) Progress.Instance.UpgradeArmor();
        else if (k.PhysicalKeycode == Key.Key5) Contracts.Take();   // change7
        else if (k.PhysicalKeycode == Key.Key6) Contracts.Abandon();
        else if (k.PhysicalKeycode == Key.E) { _menu.Visible = false; Interaction.Locked = false; }
        else return;
        GetViewport().SetInputAsHandled();
    }
}