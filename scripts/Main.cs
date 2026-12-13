using Godot;

public partial class Main : Node3D
{
    private WorldLoader _world;
    private FreeCamera _cam;
    private Label _hud;

    public override void _Ready()
    {
        CompanionKnight.Spawn(this);
        SetupEnvironment();
        SetupSun();
        LoadWorld();
        SetupOverviewCamera();
        SetupHud();
        AddChild(new KingdomMap { Name = "KingdomMap" });
        AddChild(new FrontierTerrain { Name = "Frontier" });
        AddChild(new WaterBuilder { Name = "Water" });   // change2
        AddChild(new KingdomBuilder { Name = "Kingdoms" });
        AddChild(new HorseMount { Name = "Horse" });
        AddChild(new HorseHerd { Name = "Herd" });
        AddChild(new KnightFeature { Name = "KnightFeature" });
    }

    private void SetupEnvironment()
    {
        var sky = new ProceduralSkyMaterial();
        sky.SkyTopColor = new Color(0.25f, 0.45f, 0.75f);
        sky.SkyHorizonColor = new Color(0.65f, 0.75f, 0.85f);
        sky.GroundHorizonColor = new Color(0.55f, 0.6f, 0.55f);

        var env = new Godot.Environment();
        env.BackgroundMode = Godot.Environment.BGMode.Sky;
        env.Sky = new Sky { SkyMaterial = sky };
        env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
        env.TonemapMode = Godot.Environment.ToneMapper.Filmic;
        env.FogEnabled = true;
        env.FogLightColor = new Color(0.7f, 0.78f, 0.85f);
        env.FogDensity = 0.0008f;

        AddChild(new WorldEnvironment { Environment = env, Name = "WorldEnv" });
    }

    private void SetupSun()
    {
        var sun = new DirectionalLight3D();
        sun.Name = "Sun";
        sun.RotationDegrees = new Vector3(-50, -30, 0);
        sun.ShadowEnabled = true;
        sun.DirectionalShadowMaxDistance = 300f;
        sun.LightEnergy = 1.2f;
        AddChild(sun);
    }

    private void LoadWorld()
    {
        _world = new WorldLoader { Name = "World" };
        AddChild(_world);
    }

    private void SetupOverviewCamera()
    {
        Aabb b = _world.Bounds;
        Vector3 center = b.Position + b.Size * 0.5f;
        float diag = Mathf.Max(b.Size.Length(), 20f);

        _cam = new FreeCamera { Name = "FreeCam", Far = 10000f, Near = 0.1f };
        AddChild(_cam);
        _cam.Speed = Mathf.Max(5f, diag * 0.05f);
        _cam.GlobalPosition = center + new Vector3(0, Mathf.Max(b.Size.Y, 10f) + diag * 0.1f, diag * 0.3f);
        _cam.LookAt(center, Vector3.Up);
        _cam.SyncAnglesFromRotation();
        _cam.Current = true;
    }

    private void SetupHud()
    {
        var layer = new CanvasLayer();
        _hud = new Label { Position = new Vector2(12, 8), Text = "Collision: ..." };
        _hud.AddThemeColorOverride("font_color", Colors.White);
        _hud.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hud.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_hud);
        AddChild(layer);
    }

    public override void _Process(double delta)
    {
        if (_hud == null || _world == null) return;
        _hud.Visible = !_world.CollisionReady;
        _hud.Text = "Collision: " + _world.Built + " / " + _world.Total;
    }

    // change1: player sirf ThirdPersonPlayer banata hai, yahan bas overview camera hatate hain
    public override void _PhysicsProcess(double delta)
    {
        if (GetTree().Root.FindChild("HeroCamRig", true, false) == null) return;
        if (_cam != null) { _cam.QueueFree(); _cam = null; }
        SetPhysicsProcess(false);
    }
}
