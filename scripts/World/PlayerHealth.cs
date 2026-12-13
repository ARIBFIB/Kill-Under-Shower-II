using Godot;

// change2 - hero health, shield block, healing and respawn.
public partial class PlayerHealth : Node
{
    public static PlayerHealth Instance; public float HpRatio => _hp / MaxHp;

    // >>> EDIT THESE <<<
    const int MaxHp = 100;
    const float BlockArc = 75f;         // degrees in front that the shield covers
    const float BlockedPart = 0.1f;     // this much damage still gets through
    const float HealDelay = 6f;
    const float HealPerSecond = 6f;
    const float DownSeconds = 3f;
    const float DeathCoinLoss = 0.2f;   // change6: part of your coins you lose when you fall

    float _hp = MaxHp, _sinceHit = 99f, _down, _flash, _safe;
    Vector3? _spawn;
    float _pointT;   // change6: timer for the moving respawn point
    CharacterBody3D _hero;
    Node _tpp;
    ProgressBar _bar;
    ColorRect _red;
    Label _big;

    public bool CanBeAttacked => _down <= 0f && _safe <= 0f && _tpp != null && _tpp.IsPhysicsProcessing();

    public override void _Ready()
    {
        Instance = this;
        var layer = new CanvasLayer { Layer = 28 };
        AddChild(layer);
        _red = new ColorRect { Color = new Color(0.7f, 0f, 0f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _red.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_red);
        _bar = new ProgressBar { Position = new Vector2(16, 38), Size = new Vector2(240, 20), MaxValue = MaxHp, ShowPercentage = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.6f) });
        _bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(0.8f, 0.15f, 0.12f) });
        layer.AddChild(_bar);
        _big = new Label { Visible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore, Text = "YOU FELL" };
        _big.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _big.AddThemeFontSizeOverride("font_size", 56);
        layer.AddChild(_big);
    }

    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public void TakeDamage(int damage, Vector3 from)
    {
        if (_hero == null || !CanBeAttacked) return;
        bool blocked = false;
        var vis = _hero.GetNodeOrNull<Node3D>("Visual");
        if (vis != null && MeleeCombat.Instance != null && MeleeCombat.Instance.Blocking)
        {
            var to = from - _hero.GlobalPosition;
            to.Y = 0;
            blocked = vis.GlobalTransform.Basis.Z.Normalized().AngleTo(to.Normalized()) < Mathf.DegToRad(BlockArc);
        }
        _hp -= (blocked ? damage * BlockedPart : damage) * Progress.DamageTaken;
        _sinceHit = 0f;
        Sfx.Play(blocked ? "block" : "hurt"); if (!blocked) Sfx.Shake(0.09f); if (blocked) Interaction.Instance?.ShowToast("Blocked!", 0.7f);
        else _flash = 0.45f;
        if (_hp <= 0f) Fall();
    }

    public bool Heal(float amount)   // change3
    {
        if (_down > 0f || _hp >= MaxHp) return false;
        _hp = Mathf.Min(MaxHp, _hp + amount); Sfx.Play("potion");
        return true;
    }

    bool NoBanditsNear(float r)   // change6
    {
        foreach (var n in GetTree().GetNodesInGroup("bandit"))
            if (n is BanditEnemy b && b.Alive && b.GlobalPosition.DistanceTo(_hero.GlobalPosition) < r) return false;
        return true;
    }

    void Fall()
    {
        _hp = 0f;
        _down = DownSeconds; Sfx.Play("death");
        int lost = Progress.Instance?.LoseCoinsPercent(DeathCoinLoss) ?? 0;   // change6
        _big.Text = lost > 0 ? "YOU FELL\n-" + lost + " coins" : "YOU FELL";
        _big.Visible = true;
        _tpp.SetPhysicsProcess(false);
        foreach (var n in GetTree().GetNodesInGroup("bandit")) if (n is BanditEnemy b) b.Calm();
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_hero == null) return;
        _tpp ??= GetTree().Root.GetNodeOrNull("ThirdPersonPlayer");
        if (_spawn == null && _hero.IsOnFloor()) _spawn = _hero.GlobalPosition;

        // change6: the respawn point follows you - the last quiet place where you stood on the ground
        _pointT -= d;
        if (_pointT <= 0f)
        {
            _pointT = 10f;
            if (_down <= 0f && _hero.IsOnFloor() && _sinceHit > 8f && _tpp != null && _tpp.IsPhysicsProcessing() && NoBanditsNear(30f))
                _spawn = _hero.GlobalPosition;
        }
        // change6: fell through the world / off a huge cliff -> back to the safe spot
        if (_down <= 0f && _spawn.HasValue && _hero.GlobalPosition.Y < _spawn.Value.Y - 150f)
        {
            _hero.GlobalPosition = _spawn.Value + Vector3.Up * 0.5f;
            _hero.Velocity = Vector3.Zero;
            Interaction.Instance?.ShowToast("Back on solid ground", 1.5f);
        }

        _safe -= d;
        _sinceHit += d;
        _flash = Mathf.Max(0f, _flash - d);
        _red.Color = new Color(0.7f, 0f, 0f, _down > 0f ? 0.6f : _flash);

        if (_down > 0f)
        {
            _down -= d;
            if (_down <= 0f)
            {
                if (_spawn.HasValue) _hero.GlobalPosition = _spawn.Value + Vector3.Up * 0.3f;
                _hero.Velocity = Vector3.Zero;
                _tpp.SetPhysicsProcess(true);
                _hp = MaxHp; _safe = 3f; _big.Visible = false;
            }
        }
        else if (_sinceHit > HealDelay) _hp = Mathf.Min(MaxHp, _hp + HealPerSecond * d);
        _bar.Value = _hp;
    }
}