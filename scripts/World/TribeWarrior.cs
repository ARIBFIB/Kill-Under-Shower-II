using Godot;

// change3 - a knight of one tribe.
//   Hostile to you  -> chases and fights you.      Neutral / Friendly -> stands at camp, press E to talk.
//   Allied          -> also defends you against bandits and hostile tribes near you.
//   Tribes at war   -> their warriors fight each other.   Bandits are everybody's enemy.
public partial class TribeWarrior : KnightActor, IHittable
{
    // >>> EDIT THESE (difficulty) <<<
    const int MaxHp = 75;
    const int Damage = 11;
    const float AggroRadius = 13f;
    const float LeashRadius = 32f;      // gives up this far from the camp
    const float GuardHero = 10f;        // allied: helps against enemies this close to you
    const float ChaseSpeed = 3.6f;      // you run at 5, so you can escape
    const float AttackRange = 1.9f;
    const float AttackSeconds = 1.0f;
    const float AttackPause = 1.3f;
    const float RespawnSeconds = 60f;

    public int Tribe;
    public Vector3 Camp;
    public bool Temporary;              // war party: no respawn, leaves after a while
    public Vector3? March;              // war party: where it is heading
    public bool Alive => _hp > 0;
    public bool HostileToPlayer => _angryT > 0f || Factions.HostileToPlayer(Tribe);

    Label3D _label;
    Interaction.Entry _entry;
    Node3D _target;
    int _hp = MaxHp;
    float _pause = 0.8f, _stagger, _dead, _scan, _angryT, _life = 85f;
    string _shown = "";

    public override void _Ready()
    {
        AddToGroup("hittable");
        AddToGroup("tribe_warrior");
        BuildBody(Factions.Tints[Tribe]);
        _label = new Label3D { Position = new Vector3(0, BodyHeight + 0.3f, 0), FontSize = 36, PixelSize = 0.005f, OutlineSize = 8, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled };
        AddChild(_label);
        RefreshLabel();
        if (!Temporary)
        {
            _entry = new Interaction.Entry
            {
                Position = () => GlobalPosition,
                Prompt = () => Alive && !HostileToPlayer ? "Talk to the " + Factions.Names[Tribe] : null,
                OnUse = () => TribeMenu.Instance?.OpenTalk(Tribe),
                Range = 2.6f
            };
            Interaction.Register(_entry);
        }
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_entry);
    }

    void RefreshLabel()
    {
        string t = Alive ? Factions.Names[Tribe] + (HostileToPlayer ? " !  " : "  ") + _hp : "";
        if (t != _shown) { _shown = t; _label.Text = t; }
        var s = Factions.StatusOf(Tribe);
        _label.Modulate = HostileToPlayer ? new Color(1f, 0.4f, 0.35f)
                        : s == Factions.Status.Allied ? new Color(1f, 0.85f, 0.3f)
                        : s == Factions.Status.Friendly ? new Color(0.5f, 1f, 0.55f)
                        : new Color(0.9f, 0.9f, 0.9f);
    }

    public void TakeHit(int damage, Vector3 dir)
    {
        if (!Alive) return;
        bool byPlayer = HitSource.Player;
        if (byPlayer)
        {
            if (!HostileToPlayer) Factions.Add(Tribe, -8);   // you struck someone who was not your enemy
            _angryT = 40f;
        }
        _hp = Mathf.Max(0, _hp - damage);
        CancelSwing();
        _pause = Mathf.Max(_pause, 0.6f);
        if (_hp == 0)
        {
            _dead = Temporary ? 3f : RespawnSeconds;
            Play("death_sword");
            if (byPlayer) Factions.PlayerKilledWarrior(Tribe);
        }
        else { _stagger = 0.35f; Play("hit", 1.6f); }
        RefreshLabel();

        var pop = new Label3D { Text = "-" + damage, FontSize = 64, PixelSize = 0.006f, OutlineSize = 12, Modulate = new Color(1f, 0.85f, 0.3f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true };
        AddChild(pop);
        pop.Position = new Vector3(0.4f, 1.8f, 0);
        var tw = pop.CreateTween();
        tw.TweenProperty(pop, "position", new Vector3(0.4f, 2.8f, 0), 0.7);
        tw.TweenCallback(Callable.From(pop.QueueFree));
    }

    protected override void Strike()
    {
        if (_target == null || !IsInstanceValid(_target)) return;
        var to = _target.GlobalPosition - GlobalPosition;
        if (to.Length() > AttackRange + 0.7f) return;
        HitSource.Tribe = true;
        try
        {
            if (_target == Hero) PlayerHealth.Instance?.TakeDamage(Damage, GlobalPosition);
            else if (_target is IHittable h) h.TakeHit(Damage, to.Normalized());
        }
        finally { HitSource.Tribe = false; }
    }

    static bool TargetAlive(Node3D n)
    {
        switch (n)
        {
            case BanditEnemy b: return b.Alive;
            case TribeWarrior w: return w.Alive;
            case PartyMember p: return p.Alive;
            default: return PlayerHealth.Instance != null && PlayerHealth.Instance.CanBeAttacked;
        }
    }

    void Consider(Node3D n, float radius, bool defend, ref Node3D best, ref float bestD)
    {
        float d = GlobalPosition.DistanceTo(n.GlobalPosition);
        bool near = d < radius || (defend && n.GlobalPosition.DistanceTo(Hero.GlobalPosition) < GuardHero);
        if (near && d < bestD) { bestD = d; best = n; }
    }

    Node3D PickTarget()
    {
        if (!Temporary && GlobalPosition.DistanceTo(Camp) > LeashRadius) return null;
        bool defend = Factions.StatusOf(Tribe) == Factions.Status.Allied && Hero.GlobalPosition.DistanceTo(Camp) < 60f;
        Node3D best = null;
        float bestD = float.MaxValue;

        foreach (var n in GetTree().GetNodesInGroup("bandit"))
            if (n is BanditEnemy b && b.Alive) Consider(b, AggroRadius, defend, ref best, ref bestD);

        foreach (var n in GetTree().GetNodesInGroup("tribe_warrior"))
        {
            if (n is not TribeWarrior o || o == this || !o.Alive || o.Tribe == Tribe) continue;
            if (Factions.AtWar(Tribe, o.Tribe) || (defend && o.HostileToPlayer)) Consider(o, AggroRadius, defend, ref best, ref bestD);
        }

        if (HostileToPlayer)
        {
            foreach (var n in GetTree().GetNodesInGroup("party"))
                if (n is PartyMember p && p.Alive) Consider(p, AggroRadius, false, ref best, ref bestD);
            var php = PlayerHealth.Instance;
            if (php != null && php.CanBeAttacked) Consider(Hero, AggroRadius, false, ref best, ref bestD);
        }
        return best;
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!FindHero() || !PrepareGear(d, true)) return;

        if (Temporary && Alive)
        {
            _life -= d;
            if (_life <= 0f) { QueueFree(); return; }
        }
        if (!Alive)
        {
            _dead -= d;
            if (_dead <= 0f)
            {
                if (Temporary) { QueueFree(); return; }
                if (Hero.GlobalPosition.DistanceTo(Camp) > AggroRadius + 6f)
                {
                    _hp = MaxHp; _angryT = 0f; _target = null;
                    GlobalPosition = Camp; Play("idle"); RefreshLabel();
                }
            }
            return;
        }
        if (_angryT > 0f) _angryT -= d;
        if (_stagger > 0f) { _stagger -= d; return; }
        _pause -= d;
        if (Swinging) return;

        _scan -= d;
        if (_scan <= 0f || (_target != null && (!IsInstanceValid(_target) || !TargetAlive(_target))))
        {
            _scan = 0.4f;
            _target = PickTarget();
            RefreshLabel();
        }

        if (_target != null)
        {
            var to = _target.GlobalPosition - GlobalPosition;
            if (to.Length() > AttackRange) { Step(_target.GlobalPosition, ChaseSpeed, AttackRange - 0.3f, d, true); return; }
            Play("idle");
            Face(to, d);
            if (_pause <= 0f)
            {
                _pause = AttackSeconds + AttackPause + (float)GD.RandRange(0.0, 0.5);
                StartSwing(AttackSeconds, 0.6f, (int)(GD.Randi() % 3));
            }
            return;
        }

        if (March.HasValue && GlobalPosition.DistanceTo(March.Value) > 3f) { Step(March.Value, 3.2f, 2f, d, true); return; }
        if (Temporary) { Play("idle"); return; }
        Step(Camp, 2f, 0.6f, d, true);
    }
}
