using Godot;

// change2 - bandit: stands at the camp, chases when you come close, swings after a short warning.
public partial class BanditEnemy : KnightActor, IHittable
{
    // >>> EDIT THESE (difficulty) <<<
    const int MaxHp = 80;
    const int Damage = 12;
    const float AggroRadius = 12f;
    const float LeashRadius = 30f;      // gives up this far from the camp
    const float ChaseSpeed = 3.8f;      // you run at 5, so you can escape
    const float AttackRange = 1.9f;
    const float AttackSeconds = 1.1f;   // slow swing = time to raise the shield
    const float AttackPause = 1.4f;
    const float RespawnSeconds = 45f;

    static ulong _nextAttackAt;         // only one bandit starts a swing at a time

    public Vector3 Camp;
    public bool Alive => _hp > 0;

    Label3D _label;
    int _hp = MaxHp;
    Godot.Collections.Array<Node> _bandits;   // change1-mates: refreshed twice a second
    float _mates;
    float _pause = 0.8f, _stagger, _dead;
    bool _angry;

    public override void _Ready()
    {
        AddToGroup("hittable");
        AddToGroup("bandit");
        BuildBody(new Color(0.55f, 0.02f, 0.02f, 0.45f));
        _label = new Label3D { Position = new Vector3(0, BodyHeight + 0.3f, 0), FontSize = 36, PixelSize = 0.005f, OutlineSize = 8, Modulate = new Color(1f, 0.4f, 0.35f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled };
        AddChild(_label);
        Refresh();
    }

    void Refresh() => _label.Text = _hp > 0 ? (_angry ? "! " : "") + "BANDIT  " + _hp : "";

    public void TakeHit(int damage, Vector3 dir)
    {
        if (!Alive) return;
        _hp = Mathf.Max(0, _hp - damage);
        _angry = true;
        CancelSwing();
        _pause = Mathf.Max(_pause, 0.6f);
        if (_hp == 0) { _dead = RespawnSeconds; Play("death_sword"); if (!HitSource.Tribe) { Progress.Instance?.OnBanditKilled(GlobalPosition); Factions.BanditSlain(); } }
        else { _stagger = 0.35f; Play("hit", 1.6f); }
        Refresh();

        var pop = new Label3D { Text = "-" + damage, FontSize = 64, PixelSize = 0.006f, OutlineSize = 12, Modulate = new Color(1f, 0.85f, 0.3f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true };
        AddChild(pop);
        pop.Position = new Vector3(0.4f, 1.8f, 0);
        var tw = pop.CreateTween();
        tw.TweenProperty(pop, "position", new Vector3(0.4f, 2.8f, 0), 0.7);
        tw.TweenCallback(Callable.From(pop.QueueFree));
    }

    public void Calm() { _angry = false; CancelSwing(); Refresh(); }

    protected override void Strike()
    {
        var hp = PlayerHealth.Instance;
        if (hp == null || Hero == null) return;
        var to = Hero.GlobalPosition - GlobalPosition;
        if (to.Length() < AttackRange + 0.6f) hp.TakeDamage(Damage, GlobalPosition);
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!FindHero() || !PrepareGear(d, false)) return;

        if (!Alive)
        {
            _dead -= d;
            if (_dead <= 0f && Hero.GlobalPosition.DistanceTo(Camp) > AggroRadius)
            {
                _hp = MaxHp; _angry = false; GlobalPosition = Camp; Play("idle"); Refresh();
            }
            return;
        }
        if (_stagger > 0f) { _stagger -= d; return; }
        _pause -= d;
        if (Swinging) return;

        var to = Hero.GlobalPosition - GlobalPosition;
        float dist = to.Length();
        var hp = PlayerHealth.Instance;
        bool canSee = hp != null && hp.CanBeAttacked;
        bool was = _angry;
        if (canSee && dist < AggroRadius) _angry = true;
        if (!canSee || GlobalPosition.DistanceTo(Camp) > LeashRadius) _angry = false;
        if (was != _angry) Refresh();

        // keep a little space between bandits (group list refreshed twice a second, not every frame)
        _mates -= d;
        if (_mates <= 0f) { _mates = 0.5f; _bandits = GetTree().GetNodesInGroup("bandit"); }
        if (_bandits != null) foreach (var n in _bandits)
        {
            if (n == this || !IsInstanceValid(n) || n is not BanditEnemy o || !o.Alive) continue;
            var away = GlobalPosition - o.GlobalPosition;
            away.Y = 0;
            float gap = away.Length();
            if (gap < 1.1f) GlobalPosition += (gap > 0.01f ? away / gap : Vector3.Right) * (1.1f - gap) * 3f * d;
        }

        if (!_angry) { Step(Camp, 2f, 0.4f, d, true); return; }
        if (dist > AttackRange) { Step(Hero.GlobalPosition, ChaseSpeed, AttackRange - 0.3f, d, true); return; }
        Play("idle");
        Face(to, d);
        if (_pause <= 0f && Time.GetTicksMsec() >= _nextAttackAt)
        {
            _nextAttackAt = Time.GetTicksMsec() + 1500;
            _pause = AttackSeconds + AttackPause + (float)GD.RandRange(0.0, 0.6);
            StartSwing(AttackSeconds, 0.6f, 0);
        }
    }
}