using Godot;

// change3 - a recruit. Follows you, fights bandits and hostile tribe warriors, falls and gets back up.
// Walk up to a recruit and press E for orders (follow / wait / come here / dismiss).
public partial class PartyMember : KnightActor, IHittable
{
    // >>> EDIT THESE <<<
    const int MaxHp = 90;
    const int Damage = 13;
    const float GuardRadius = 9f;       // attacks enemies this close to you or to him
    const float TeleportDistance = 50f;
    const float AttackPause = 0.9f;
    const float ReviveSeconds = 25f;

    public int Tribe;
    public int Slot;
    public bool Follow = true;
    public bool Alive => _hp > 0;
    public int Hp => _hp;

    Label3D _label;
    Interaction.Entry _entry;
    Node3D _target;
    int _hp = MaxHp, _combo;
    float _pause, _scan, _dead, _stagger;
    bool _placed;
    string _shown = "";

    public override void _Ready()
    {
        AddToGroup("party");
        BuildBody(Factions.Tints[Tribe]);
        _label = new Label3D { Position = new Vector3(0, BodyHeight + 0.3f, 0), FontSize = 36, PixelSize = 0.005f, OutlineSize = 8, Modulate = new Color(0.6f, 0.85f, 1f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled };
        AddChild(_label);
        RefreshLabel();
        _entry = new Interaction.Entry
        {
            Position = () => GlobalPosition,
            Prompt = () => Alive ? "Orders: " + Factions.Names[Tribe] + " recruit" : null,
            OnUse = () => TribeMenu.Instance?.OpenOrders(this),
            Range = 2.6f
        };
        Interaction.Register(_entry);
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_entry);
    }

    void RefreshLabel()
    {
        string t = Alive ? "RECRUIT  " + _hp : "";
        if (t != _shown) { _shown = t; _label.Text = t; }
    }

    public void TakeHit(int damage, Vector3 dir)
    {
        if (!Alive) return;
        _hp = Mathf.Max(0, _hp - damage);
        CancelSwing();
        if (_hp == 0)
        {
            _dead = ReviveSeconds;
            Play("death_sword");
            Interaction.Instance?.ShowToast("A recruit has fallen - he will get up again");
        }
        else { _stagger = 0.3f; Play("hit", 1.6f); }
        RefreshLabel();
    }

    public void ComeHere() { if (FindHero()) Teleport(); }

    public void Dismiss()
    {
        Factions.Recruits.Remove(Tribe);
        Factions.Save();
        QueueFree();
    }

    void Teleport()
    {
        float a = Slot * 2.1f;
        var at = Hero.GlobalPosition + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 2.5f;
        Ground(at, out var g);
        GlobalPosition = g;
    }

    static bool IsLive(Node3D n)
    {
        switch (n)
        {
            case BanditEnemy b: return b.Alive;
            case TribeWarrior w: return w.Alive;
            default: return false;
        }
    }

    void Consider(Node3D n, ref Node3D best, ref float bestD)
    {
        float mine = GlobalPosition.DistanceTo(n.GlobalPosition);
        bool near = mine < GuardRadius || (Follow && n.GlobalPosition.DistanceTo(Hero.GlobalPosition) < GuardRadius);
        if (near && mine < bestD) { bestD = mine; best = n; }
    }

    Node3D PickTarget()
    {
        Node3D best = null;
        float bestD = float.MaxValue;
        foreach (var n in GetTree().GetNodesInGroup("bandit"))
            if (n is BanditEnemy b && b.Alive) Consider(b, ref best, ref bestD);
        foreach (var n in GetTree().GetNodesInGroup("tribe_warrior"))
            if (n is TribeWarrior w && w.Alive && w.HostileToPlayer) Consider(w, ref best, ref bestD);
        return best;
    }

    protected override void Strike()
    {
        if (_target == null || !IsInstanceValid(_target) || !IsLive(_target)) return;
        var to = _target.GlobalPosition - GlobalPosition;
        if (to.Length() > 2.6f) return;
        HitSource.Player = false;
        HitSource.Tribe = false;
        if (_target is IHittable h) h.TakeHit(Damage, to.Normalized());
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!FindHero()) return;

        if (!_placed)
        {
            if (!Hero.IsOnFloor()) return;
            Teleport();
            _placed = true;
            return;
        }
        if (!PrepareGear(d, true)) return;

        if (!Alive)
        {
            _dead -= d;
            if (_dead <= 0f) { _hp = MaxHp; _target = null; Teleport(); Play("idle"); RefreshLabel(); }
            return;
        }
        if (_stagger > 0f) { _stagger -= d; return; }
        _pause -= d;
        if (Follow && GlobalPosition.DistanceTo(Hero.GlobalPosition) > TeleportDistance) { Teleport(); return; }
        if (Swinging) return;

        _scan -= d;
        if (_scan <= 0f || (_target != null && (!IsInstanceValid(_target) || !IsLive(_target))))
        {
            _scan = 0.4f;
            _target = PickTarget();
        }

        if (_target != null)
        {
            var to = _target.GlobalPosition - GlobalPosition;
            if (to.Length() > 2.0f) Step(_target.GlobalPosition, 5f, 1.8f, d, true);
            else
            {
                Play("idle");
                Face(to, d);
                if (_pause <= 0f) { _pause = AttackPause + 0.6f; _combo = (_combo + 1) % 3; StartSwing(0.6f, 0.58f, _combo); }
            }
            return;
        }

        if (!Follow) { Play("idle"); return; }
        float dist = GlobalPosition.DistanceTo(Hero.GlobalPosition);
        float speed = dist > 12f ? 16f : dist > 5f ? 6f : 2f;
        Step(Hero.GlobalPosition, speed, 3.0f + Slot * 0.6f, d, false);
    }
}
