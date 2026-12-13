using Godot;

// change2 (companion) - follows you, and fights bandits that come close.
// Walk up to him and press E: Follow me / Wait here / Come here.
public partial class CompanionKnight : KnightActor
{
    // >>> EDIT THESE <<<
    const float FollowDistance = 2.8f;
    const float GuardRadius = 8f;       // attacks bandits this close to you or to him
    const int Damage = 12;
    const float AttackPause = 0.9f;
    const float TeleportDistance = 45f;
    static readonly Vector3 SpawnOffset = new Vector3(2f, 0f, 0f);

    public bool AutoPlace;

    PanelContainer _menu;
    Interaction.Entry _entry;
    BanditEnemy _target;
    bool _placed, _follow;
    float _pause;
    int _combo;

    public static void Spawn(Node parent)
    {
        if (FileAccess.FileExists("res://world_edits.json") && FileAccess.GetFileAsString("res://world_edits.json").Contains("knight_companion.tscn")) return;
        parent.AddChild(new CompanionKnight { Name = "KnightCompanion", AutoPlace = true });
    }

    public override void _Ready()
    {
        AddToGroup("companion");
        BuildBody(null);
        AddChild(new Label3D { Text = "SIR COMPANION", Position = new Vector3(0, BodyHeight + 0.3f, 0), FontSize = 36, PixelSize = 0.005f, OutlineSize = 8, Modulate = new Color(0.6f, 0.85f, 1f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled });
        BuildMenu();
        _entry = new Interaction.Entry
        {
            Position = () => GlobalPosition,
            Prompt = () => _placed && !_menu.Visible ? "Knight orders" : null,
            OnUse = OpenMenu,
            Range = 2.6f
        };
        Interaction.Register(_entry);
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_entry);
        if (_menu != null && _menu.Visible) Interaction.Locked = false;
    }

    void BuildMenu()
    {
        var layer = new CanvasLayer { Layer = 45 };
        AddChild(layer);
        _menu = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _menu.AnchorLeft = _menu.AnchorRight = 0.5f;
        _menu.AnchorTop = _menu.AnchorBottom = 0.5f;
        _menu.GrowHorizontal = Control.GrowDirection.Both;
        _menu.GrowVertical = Control.GrowDirection.Both;
        var l = new Label { Text = "  KNIGHT ORDERS  \n\n  [1]  Follow me\n  [2]  Wait here\n  [3]  Come here\n\n  [E]  Close  " };
        l.AddThemeFontSizeOverride("font_size", 24);
        _menu.AddChild(l);
        layer.AddChild(_menu);
    }

    void OpenMenu() { _menu.Visible = true; Interaction.Locked = true; }

    void CloseMenu(string toast)
    {
        _menu.Visible = false;
        Interaction.Locked = false;
        if (toast != null) Interaction.Instance?.ShowToast(toast);
    }

    public override void _Input(InputEvent e)
    {
        if (_menu == null || !_menu.Visible) return;
        if (e is not InputEventKey k || !k.Pressed || k.Echo) return;
        if (k.PhysicalKeycode == Key.Key1) { _follow = true; CloseMenu("Knight: I will follow you"); }
        else if (k.PhysicalKeycode == Key.Key2) { _follow = false; CloseMenu("Knight: I will wait here"); }
        else if (k.PhysicalKeycode == Key.Key3) { TeleportToHero(); CloseMenu("Knight: At your side"); }
        else if (k.PhysicalKeycode == Key.E) CloseMenu(null);
        else return;
        GetViewport().SetInputAsHandled();
    }

    void TeleportToHero()
    {
        if (!FindHero()) return;
        var at = Hero.GlobalPosition - Hero.GetNode<Node3D>("Visual").GlobalTransform.Basis.Z.Normalized() * 2f;
        Ground(at, out var g);
        GlobalPosition = g;
    }

    BanditEnemy FindTarget()
    {
        BanditEnemy best = null;
        float bestD = float.MaxValue;
        foreach (var n in GetTree().GetNodesInGroup("bandit"))
        {
            if (n is not BanditEnemy b || !b.Alive) continue;
            float mine = b.GlobalPosition.DistanceTo(GlobalPosition);
            bool near = mine < GuardRadius || (_follow && b.GlobalPosition.DistanceTo(Hero.GlobalPosition) < GuardRadius);
            if (near && mine < bestD) { bestD = mine; best = b; }
        }
        return best;
    }

    protected override void Strike()
    {
        if (_target == null || !IsInstanceValid(_target) || !_target.Alive) return;
        var to = _target.GlobalPosition - GlobalPosition;
        if (to.Length() < 2.6f) _target.TakeHit(Damage, to.Normalized());
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!FindHero()) return;

        if (!_placed)
        {
            if (AutoPlace)
            {
                if (!Hero.IsOnFloor() || !Ground(Hero.GlobalPosition + SpawnOffset, out var start)) return;
                GlobalPosition = start;
            }
            _placed = true;
            return;
        }
        if (!PrepareGear(d, true)) return;

        _pause -= d;
        if (_follow && GlobalPosition.DistanceTo(Hero.GlobalPosition) > TeleportDistance) { TeleportToHero(); return; }
        if (Swinging) return;

        _target = FindTarget();
        if (_target != null)
        {
            var to = _target.GlobalPosition - GlobalPosition;
            if (to.Length() > 2.0f) Step(_target.GlobalPosition, 5f, 1.8f, d, true);
            else
            {
                Play("idle");
                Face(to, d);
                if (_pause <= 0f) { _pause = AttackPause + 0.6f; StartSwing(0.6f, 0.58f, _combo = (_combo + 1) % 3); }
            }
            return;
        }

        if (!_follow) { Play("idle"); return; }
        float dist = GlobalPosition.DistanceTo(Hero.GlobalPosition);
        float speed = dist > 12f ? 16f : dist > 4.5f ? 6f : 2f;
        Step(Hero.GlobalPosition, speed, FollowDistance, d, false);
    }
}