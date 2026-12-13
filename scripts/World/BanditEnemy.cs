using Godot;

// change5 - bandits come in three kinds:
//   Grunt   - sword, runs at you (the old bandit)
//   Archer  - keeps its distance and shoots arrows. Dodge sideways or raise the shield.
//   Captain - big and tough, hits hard, does not flinch much, drops bonus coins, respawns slowly
public partial class BanditEnemy : KnightActor, IHittable
{
    public enum Kind { Grunt, Archer, Captain }
    public Kind Role = Kind.Grunt;

    // >>> EDIT THESE (difficulty) <<<
    const int GruntHp = 80;
    const int GruntDamage = 12;
    const int ArcherHp = 55;
    const int ArcherDamage = 10;
    const int CaptainHp = 240;
    const int CaptainDamage = 22;
    const int CaptainBonusCoins = 40;
    const float AggroRadius = 12f;
    const float ArcherAggro = 22f;
    const float LeashRadius = 30f;      // gives up this far from the camp
    const float ChaseSpeed = 3.8f;      // you run at 5, so you can escape
    const float CaptainSpeed = 4.2f;
    const float AttackRange = 1.9f;
    const float AttackSeconds = 1.1f;   // slow swing = time to raise the shield
    const float AttackPause = 1.4f;
    const float RespawnSeconds = 45f;
    const float CaptainRespawn = 150f;
    const float ArcherMin = 6f;         // archer backs away when you are closer than this
    const float ArcherMax = 15f;        // ...and walks closer when you are further than this
    const float ArrowWindup = 0.9f;     // time between starting to draw and releasing
    const float ArrowPause = 1.6f;

    static ulong _nextAttackAt;         // only one melee bandit starts a swing at a time
    static ulong _nextShotAt;           // only one archer shoots at a time

    public Vector3 Camp;
    public bool Alive => _hp > 0; public bool Angry => _angry && _hp > 0;

    Label3D _label;
    string _title = "BANDIT";
    int _hp, _maxHp, _dmg;
    float _aggro, _speed, _respawn;
    Godot.Collections.Array<Node> _bandits;   // refreshed twice a second
    float _mates;
    float _pause = 0.8f, _stagger, _dead;
    bool _angry;

    public override void _Ready()
    {
        AddToGroup("hittable");
        AddToGroup("bandit");

        var tint = new Color(0.55f, 0.02f, 0.02f, 0.45f);
        var text = new Color(1f, 0.4f, 0.35f);
        float scale = 1f;
        _maxHp = GruntHp; _dmg = GruntDamage; _aggro = AggroRadius; _speed = ChaseSpeed; _respawn = RespawnSeconds;
        if (Role == Kind.Archer)
        {
            _maxHp = ArcherHp; _dmg = ArcherDamage; _aggro = ArcherAggro; _speed = 3.6f;
            tint = new Color(0.1f, 0.35f, 0.6f, 0.45f); text = new Color(0.55f, 0.8f, 1f); _title = "ARCHER";
        }
        else if (Role == Kind.Captain)
        {
            _maxHp = CaptainHp; _dmg = CaptainDamage; _speed = CaptainSpeed; _respawn = CaptainRespawn;
            tint = new Color(0.9f, 0.6f, 0.05f, 0.5f); text = new Color(1f, 0.85f, 0.3f); _title = "CAPTAIN"; scale = 1.2f;
        }
        _hp = _maxHp;

        BuildBody(tint);
        if (Visual != null && scale != 1f) Visual.Scale = Vector3.One * scale;
        _label = new Label3D { Position = new Vector3(0, BodyHeight * scale + 0.3f, 0), FontSize = 36, PixelSize = 0.005f, OutlineSize = 8, Modulate = text, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled };
        AddChild(_label);
        Refresh();
    }

    void Refresh() => _label.Text = _hp > 0 ? (_angry ? "! " : "") + _title + "  " + _hp : "";

    public void TakeHit(int damage, Vector3 dir)
    {
        if (!Alive) return;
        _hp = Mathf.Max(0, _hp - damage);
        _angry = true;
        bool boss = Role == Kind.Captain && _hp > 0;   // the captain keeps swinging when hit
        if (!boss) CancelSwing();
        _pause = Mathf.Max(_pause, boss ? 0.2f : 0.6f);
        if (_hp == 0)
        {
            _dead = _respawn; Play("death_sword"); Sfx.Play("enemy_die", GlobalPosition);
            if (!HitSource.Tribe)
            {
                Progress.Instance?.OnBanditKilled(GlobalPosition);
                Factions.BanditSlain();
                if (Role == Kind.Captain)
                {
                    Progress.Instance?.AddChild(new CoinDrop { Position = GlobalPosition + new Vector3(0.8f, 0f, 0f), Value = CaptainBonusCoins });
                    Interaction.Instance?.ShowToast("Captain defeated!", 2.2f);
                    Contracts.OnCaptainKilled();   // change7
                }
            }
        }
        else if (!boss) { _stagger = 0.35f; Play("hit", 1.6f); }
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
        if (Role == Kind.Archer) { FireArrow(); return; }
        var to = Hero.GlobalPosition - GlobalPosition;
        if (to.Length() < AttackRange + 0.6f) hp.TakeDamage(_dmg, GlobalPosition);
    }

    void FireArrow()
    {
        var parent = GetParent();
        if (parent == null) return;
        var from = GlobalPosition + Vector3.Up * 1.4f;
        var aim = Hero.GlobalPosition + Vector3.Up * 1.1f;
        var arrow = new BanditArrow { Dir = (aim - from).Normalized(), Damage = _dmg };
        parent.AddChild(arrow); Sfx.Play("bow", from);
        arrow.GlobalPosition = from;
    }

    void ArcherLogic(PlayerHealth hp, Vector3 to, float dist, float d)
    {
        var flat = new Vector3(to.X, 0f, to.Z);
        if (dist < ArcherMin && flat.LengthSquared() > 0.01f)
        {
            Step(GlobalPosition - flat.Normalized() * 3f, _speed, 0.2f, d, true);   // back away
            return;
        }
        if (dist > ArcherMax) { Step(Hero.GlobalPosition, _speed, ArcherMax - 1f, d, true); return; }
        Play("idle");
        Face(to, d);
        if (_pause <= 0f && hp != null && hp.CanBeAttacked && Time.GetTicksMsec() >= _nextShotAt)
        {
            _nextShotAt = Time.GetTicksMsec() + 900;
            _pause = ArrowWindup + ArrowPause + (float)GD.RandRange(0.0, 0.8);
            StartSwing(ArrowWindup, 0.75f, 1);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!FindHero() || !PrepareGear(d, false)) return;

        if (!Alive)
        {
            _dead -= d;
            if (_dead <= 0f && Hero.GlobalPosition.DistanceTo(Camp) > _aggro)
            {
                _hp = _maxHp; _angry = false; GlobalPosition = Camp; Play("idle"); Refresh();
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
        if (canSee && dist < _aggro) _angry = true;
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
        if (Role == Kind.Archer) { ArcherLogic(hp, to, dist, d); return; }
        if (dist > AttackRange) { Step(Hero.GlobalPosition, _speed, AttackRange - 0.3f, d, true); return; }
        Play("idle");
        Face(to, d);
        if (_pause <= 0f && Time.GetTicksMsec() >= _nextAttackAt)
        {
            _nextAttackAt = Time.GetTicksMsec() + 1500;
            _pause = AttackSeconds + AttackPause + (float)GD.RandRange(0.0, 0.6);
            StartSwing(AttackSeconds, 0.6f, Role == Kind.Captain ? 2 : 0);
        }
    }
}
