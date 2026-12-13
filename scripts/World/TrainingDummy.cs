using Godot;

// change1 (combat) - a wooden practice dummy a few metres from the spawn point.
public partial class TrainingDummy : Node3D, IHittable
{
    static readonly Vector3 OffsetFromSpawn = new Vector3(-3f, 0f, 4f);
    const int MaxHp = 100;

    CharacterBody3D _hero;
    Node3D _pivot;
    Label3D _label;
    StandardMaterial3D _straw;
    double _poll;
    Vector3? _anchor;
    bool _built;
    int _misses;
    int _hp = MaxHp;
    float _shake, _down, _flash;
    Vector3 _axis = Vector3.Right;

    public override void _Ready() { Visible = false; }

    public override void _PhysicsProcess(double delta)
    {
        if (_built) return;
        _poll -= delta;
        if (_poll > 0) return;
        _poll = 0.5;
        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_hero == null || !_hero.IsOnFloor()) return;
        _anchor ??= _hero.GlobalPosition + OffsetFromSpawn;   // fixed at the first standing position
        var at = _anchor.Value;
        var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 15f, at + Vector3.Down * 40f);
        q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count == 0 && ++_misses < 20) return;          // terrain still loading
        GlobalPosition = hit.Count > 0 ? hit["position"].AsVector3() : at;
        Build();
        _built = true;
        Visible = true;
        AddToGroup("hittable");
    }

    void Build()
    {
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.24f, 0.13f), Roughness = 0.9f };
        _straw = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.62f, 0.3f), Roughness = 1f };
        _pivot = new Node3D();
        AddChild(_pivot);
        Part(new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.1f, Height = 1.0f }, new Vector3(0, 0.5f, 0), wood);
        Part(new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.24f, Height = 0.75f }, new Vector3(0, 1.2f, 0), _straw);
        Part(new SphereMesh { Radius = 0.2f, Height = 0.4f }, new Vector3(0, 1.75f, 0), _straw);
        Part(new BoxMesh { Size = new Vector3(1.1f, 0.1f, 0.1f) }, new Vector3(0, 1.4f, 0), wood);

        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Position = new Vector3(0, 0.95f, 0), Shape = new CylinderShape3D { Radius = 0.3f, Height = 1.9f } });
        AddChild(body);

        _label = new Label3D { Position = new Vector3(0, 2.3f, 0), FontSize = 48, PixelSize = 0.005f, OutlineSize = 10, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled };
        AddChild(_label);
        Refresh();
    }

    void Part(Mesh m, Vector3 pos, Material mat) => _pivot.AddChild(new MeshInstance3D { Mesh = m, Position = pos, MaterialOverride = mat });

    void Refresh() => _label.Text = _hp > 0 ? "TRAINING DUMMY  " + _hp + " / " + MaxHp : "KNOCKED DOWN";

    public void TakeHit(int damage, Vector3 dir)
    {
        if (!_built || _down > 0f) return;
        _hp = Mathf.Max(0, _hp - damage);
        _axis = Vector3.Up.Cross(dir).Normalized();
        if (_axis.LengthSquared() < 0.5f) _axis = Vector3.Right;
        _shake = 1f; _flash = 0.15f;
        if (_hp == 0) _down = 3f;
        Refresh();
        var pop = new Label3D { Text = "-" + damage, FontSize = 64, PixelSize = 0.006f, OutlineSize = 12, Modulate = new Color(1f, 0.4f, 0.3f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true };
        AddChild(pop);
        pop.Position = new Vector3(0.4f, 1.8f, 0);
        var tw = pop.CreateTween();
        tw.TweenProperty(pop, "position", new Vector3(0.4f, 2.8f, 0), 0.7);
        tw.TweenCallback(Callable.From(pop.QueueFree));
    }

    public override void _Process(double delta)
    {
        if (!_built) return;
        float d = (float)delta;
        _flash -= d;
        _straw.AlbedoColor = _flash > 0 ? new Color(1f, 0.35f, 0.25f) : new Color(0.78f, 0.62f, 0.3f);
        _shake = Mathf.MoveToward(_shake, 0f, d * 2f);
        float ang = Mathf.Sin(_shake * 18f) * _shake * 0.25f;
        if (_down > 0f)
        {
            _down -= d;
            ang = 1.4f;
            if (_down <= 0f) { _hp = MaxHp; _down = 0f; ang = 0f; Refresh(); }
        }
        _pivot.Basis = new Basis(_axis, ang);
    }
}