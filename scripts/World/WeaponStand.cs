using Godot;

// change2 (knight step 1) - a table with a Sword and a Shield, placed a few metres from where the hero spawns.
public partial class WeaponStand : Node3D
{
    // >>> EDIT THESE <<<
    static readonly Vector3 OffsetFromSpawn = new Vector3(3f, 0f, 3f);   // from the hero's first standing position
    const float SwordLen = 1.1f;
    const float ShieldLen = 0.7f;

    CharacterBody3D _hero;
    double _poll;
    bool _built;
    Node3D _swordDisplay, _shieldDisplay;
    Interaction.Entry _swordEntry, _shieldEntry;

    public override void _Ready()
    {
        Visible = false;   // hidden until the ground below is known
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_swordEntry);
        Interaction.Unregister(_shieldEntry);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_built) return;
        _poll -= delta;
        if (_poll > 0) return;
        _poll = 0.5;

        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_hero == null || !_hero.IsOnFloor()) return;

        var anchor = _hero.GlobalPosition + OffsetFromSpawn;
        var q = PhysicsRayQueryParameters3D.Create(anchor + Vector3.Up * 15f, anchor + Vector3.Down * 40f);
        q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count == 0) return;

        GlobalPosition = hit["position"].AsVector3();
        Build();
        _built = true;
        Visible = true;
        GearKit.Log("weapon stand placed at " + GlobalPosition);
    }

    void AddBox(Vector3 size, Vector3 pos, Color c)
    {
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = c, Roughness = 0.9f } },
            Position = pos
        });
    }

    void Build()
    {
        var wood = new Color(0.36f, 0.24f, 0.13f);
        var dark = new Color(0.25f, 0.16f, 0.09f);
        float top = 0.94f;

        // table: top + 4 legs + one collision box
        AddBox(new Vector3(2.0f, 0.08f, 0.8f), new Vector3(0, top - 0.04f, 0), wood);
        foreach (float lx in new[] { -0.92f, 0.92f })
            foreach (float lz in new[] { -0.34f, 0.34f })
                AddBox(new Vector3(0.09f, top - 0.08f, 0.09f), new Vector3(lx, (top - 0.08f) * 0.5f, lz), dark);
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(2.0f, top, 0.8f) },
            Position = new Vector3(0, top * 0.5f, 0)
        });
        AddChild(body);

        AddChild(new OmniLight3D
        {
            Position = new Vector3(0, 2.2f, 0.6f),
            LightColor = new Color(1f, 0.85f, 0.6f),
            OmniRange = 5f,
            LightEnergy = 0.8f
        });
        AddChild(new Label3D
        {
            Text = "KNIGHT GEAR",
            Position = new Vector3(0, 1.75f, 0),
            FontSize = 48,
            PixelSize = 0.006f,
            OutlineSize = 10,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(1f, 0.82f, 0.4f)
        });

        // Sword: lying flat on the table
        var sp = GearKit.Load("Sword.Asset/Sword.obj", "Sword.Asset/Sword.png");
        if (sp != null)
        {
            float k = SwordLen / sp.Box.Size[sp.L];
            float thick = sp.Box.Size[sp.S] * k;
            _swordDisplay = GearKit.Display(sp, SwordLen, Vector3.Right, Vector3.Up);
            _swordDisplay.Position = new Vector3(-0.35f, top + thick * 0.5f + 0.01f, 0f);
            AddChild(_swordDisplay);
        }

        // Shield: standing on the table, leaning back a little
        var hp = GearKit.Load("Shield.Asset/Shield.obj", "Shield.Asset/Shield.png");
        if (hp != null)
        {
            var up = new Vector3(0f, 0.97f, -0.26f).Normalized();
            var face = new Vector3(0f, 0.26f, 0.97f).Normalized();
            _shieldDisplay = GearKit.Display(hp, ShieldLen, up, face);
            _shieldDisplay.Position = new Vector3(0.6f, top + ShieldLen * 0.5f * 0.97f + 0.03f, -0.05f);
            AddChild(_shieldDisplay);
        }

        _swordEntry = new Interaction.Entry
        {
            Position = () => _swordDisplay != null ? _swordDisplay.GlobalPosition : GlobalPosition,
            Prompt = () => (_swordDisplay != null && PlayerGear.Instance != null && !PlayerGear.Instance.HasSword) ? "Pick up Sword" : null,
            OnUse = PickSword,
            Range = 2.4f
        };
        _shieldEntry = new Interaction.Entry
        {
            Position = () => _shieldDisplay != null ? _shieldDisplay.GlobalPosition : GlobalPosition,
            Prompt = () => (_shieldDisplay != null && PlayerGear.Instance != null && !PlayerGear.Instance.HasShield) ? "Pick up Shield" : null,
            OnUse = PickShield,
            Range = 2.4f
        };
        Interaction.Register(_swordEntry);
        Interaction.Register(_shieldEntry);
    }

    void PickSword()
    {
        if (PlayerGear.Instance == null || !PlayerGear.Instance.GiveSword()) return;
        if (_swordDisplay != null) _swordDisplay.QueueFree();
        _swordDisplay = null;
        if (Interaction.Instance != null) Interaction.Instance.ShowToast("Picked up Sword - Left click to attack");
    }

    void PickShield()
    {
        if (PlayerGear.Instance == null || !PlayerGear.Instance.GiveShield()) return;
        if (_shieldDisplay != null) _shieldDisplay.QueueFree();
        _shieldDisplay = null;
        if (Interaction.Instance != null) Interaction.Instance.ShowToast("Picked up Shield - hold Right click to block");
    }
}