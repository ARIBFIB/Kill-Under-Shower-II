using Godot;

// change8 - day/night cycle + weather.
// Moves the "Sun" light and recolours the sky of "WorldEnv" (both made in Main.cs). Fog on/off and density stay
// under QualityMenu; only the fog COLOUR is tinted here.
// Test keys: F6 = skip 2 hours, F7 = change the weather.
public partial class DayNight : Node
{
    public static DayNight Instance;

    // change9: read by VillageLife (lamps, villagers going indoors)
    public float Night { get; private set; }
    public bool Rainy => _w == Weather.Rain && _gloom > 0.3f; public bool Cloudy => _w == Weather.Cloudy;

    // >>> EDIT THESE <<<
    const float DayMinutes = 12f;         // real minutes for one full 24 h day
    const float StartHour = 9f;           // hour when you start a brand new game
    const float NightLight = 0.14f;       // moonlight strength (daylight is 1.2)
    const float TorchEnergy = 1.1f;       // light that follows you at night
    const float WeatherMin = 100f;        // seconds between weather changes (random between min and max)
    const float WeatherMax = 260f;
    const float RainChance = 0.30f;
    const float CloudyChance = 0.25f;
    const string SavePath = "user://kus2_time.cfg";

    enum Weather { Clear, Cloudy, Rain }

    float _hour = StartHour, _wT = 90f, _gloom, _saveT = 20f;
    int _day = 1;
    Weather _w = Weather.Clear;

    DirectionalLight3D _sun;
    Godot.Environment _env;
    ProceduralSkyMaterial _sky;
    OmniLight3D _torch;
    GpuParticles3D _rain;
    CharacterBody3D _hero;
    Label _clock;
    double _find;

    public override void _Ready()
    {
        Instance = this;
        Load();
        var layer = new CanvasLayer { Layer = 29 };
        AddChild(layer);
        _clock = new Label { MouseFilter = Control.MouseFilterEnum.Ignore, HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new Vector2(220f, 0f) };
        _clock.AddThemeFontSizeOverride("font_size", 18);
        _clock.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.8f));
        _clock.AddThemeColorOverride("font_outline_color", Colors.Black);
        _clock.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_clock);

        var mat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(18f, 0.5f, 18f),
            Direction = new Vector3(0f, -1f, 0f),
            Spread = 2f,
            InitialVelocityMin = 20f,
            InitialVelocityMax = 26f,
            Gravity = Vector3.Zero
        };
        var drop = new BoxMesh
        {
            Size = new Vector3(0.012f, 0.5f, 0.012f),
            Material = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0.75f, 0.82f, 0.95f, 0.45f)
            }
        };
        _rain = new GpuParticles3D
        {
            Amount = 1800,
            Lifetime = 0.9,
            ProcessMaterial = mat,
            DrawPass1 = drop,
            VisibilityAabb = new Aabb(new Vector3(-30f, -30f, -30f), new Vector3(60f, 60f, 60f)),
            Emitting = false
        };
        AddChild(_rain);
    }

    public override void _ExitTree() { if (Instance == this) Instance = null; }

    static void Toast(string t) => Interaction.Instance?.ShowToast(t, 2.5f);

    void Load()
    {
        var c = new ConfigFile();
        if (c.Load(SavePath) != Error.Ok) return;
        _hour = Mathf.Clamp((float)(double)c.GetValue("t", "hour", (double)StartHour), 0f, 23.99f);
        _day = Mathf.Max(1, (int)c.GetValue("t", "day", 1));
    }

    void Save()
    {
        var c = new ConfigFile();
        c.SetValue("t", "hour", (double)_hour);
        c.SetValue("t", "day", _day);
        c.Save(SavePath);
    }

    void FindParts(float d)
    {
        if (_sun != null && IsInstanceValid(_sun) && _sky != null) return;
        _find -= d;
        if (_find > 0.0) return;
        _find = 1.0;
        _sun = GetTree().Root.FindChild("Sun", true, false) as DirectionalLight3D;
        var we = GetTree().Root.FindChild("WorldEnv", true, false) as WorldEnvironment;
        _env = we?.Environment;
        _sky = _env?.Sky?.SkyMaterial as ProceduralSkyMaterial;
    }

    void FindHero()
    {
        if (_hero != null && IsInstanceValid(_hero)) return;
        _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_hero == null) return;
        _torch = new OmniLight3D { Name = "NightTorch", Position = new Vector3(0f, 2.4f, 0f), OmniRange = 11f, LightColor = new Color(1f, 0.74f, 0.45f), LightEnergy = 0f, Visible = false };
        _hero.AddChild(_torch);
    }

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey k || !k.Pressed || k.Echo) return;
        if (k.PhysicalKeycode == Key.F6) { _hour += 2f; Toast("Time skipped +2 h"); }
        else if (k.PhysicalKeycode == Key.F7) { _w = (Weather)(((int)_w + 1) % 3); _wT = WeatherMin + 40f; Toast("Weather: " + _w); }
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;

        // clock
        _hour += d * 24f / (DayMinutes * 60f);
        while (_hour >= 24f) { _hour -= 24f; _day++; }

        // weather
        _wT -= d;
        if (_wT <= 0f)
        {
            _wT = (float)GD.RandRange(WeatherMin, WeatherMax);
            float r = GD.Randf();
            var next = r < RainChance ? Weather.Rain : r < RainChance + CloudyChance ? Weather.Cloudy : Weather.Clear;
            if (next != _w)
            {
                _w = next;
                Toast(next == Weather.Rain ? "Rain is coming..." : next == Weather.Cloudy ? "Clouds roll in" : "The sky clears");
            }
        }
        float goal = _w == Weather.Rain ? 0.8f : _w == Weather.Cloudy ? 0.45f : 0f;
        _gloom = Mathf.MoveToward(_gloom, goal, d * 0.15f);

        _saveT -= d;
        if (_saveT <= 0f) { _saveT = 20f; Save(); }

        FindParts(d);
        FindHero();

        float elev = Mathf.Sin((_hour - 6f) / 24f * Mathf.Tau);          // -1 midnight .. +1 noon
        float day = Smooth(-0.12f, 0.30f, elev);                         // 0 night .. 1 full day
        float dusk = Mathf.Clamp(1f - Mathf.Abs(elev - 0.02f) / 0.28f, 0f, 1f);   // 1 at sunrise / sunset

        if (_sun != null && IsInstanceValid(_sun))
        {
            _sun.RotationDegrees = new Vector3(-(8f + 62f * Mathf.Abs(elev)), -30f + (_hour - 12f) * 12f, 0f);
            var col = new Color(0.55f, 0.65f, 1f).Lerp(new Color(1f, 0.96f, 0.88f), day).Lerp(new Color(1f, 0.55f, 0.28f), dusk * 0.85f);
            _sun.LightColor = col;
            _sun.LightEnergy = Mathf.Lerp(NightLight, 1.2f, day) * (1f - 0.55f * _gloom) * Mathf.Lerp(1f, 0.7f, dusk);
        }

        if (_sky != null && _env != null)
        {
            var top = new Color(0.01f, 0.02f, 0.07f).Lerp(new Color(0.25f, 0.45f, 0.75f), day);
            var hor = new Color(0.04f, 0.06f, 0.13f).Lerp(new Color(0.65f, 0.75f, 0.85f), day);
            var gnd = new Color(0.02f, 0.03f, 0.05f).Lerp(new Color(0.55f, 0.6f, 0.55f), day);
            hor = hor.Lerp(new Color(0.95f, 0.5f, 0.28f), dusk * 0.7f);
            top = top.Lerp(new Color(0.22f, 0.22f, 0.4f), dusk * 0.4f);
            float lit = Mathf.Lerp(0.15f, 1f, day);
            var grey = new Color(0.42f * lit, 0.45f * lit, 0.5f * lit);
            top = top.Lerp(grey, _gloom * 0.85f);
            hor = hor.Lerp(grey, _gloom * 0.85f);
            _sky.SkyTopColor = top;
            _sky.SkyHorizonColor = hor;
            _sky.GroundHorizonColor = gnd.Lerp(hor, 0.3f);
            _sky.GroundBottomColor = new Color(gnd.R * 0.6f, gnd.G * 0.6f, gnd.B * 0.6f);
            _env.AmbientLightEnergy = Mathf.Lerp(0.35f, 1f, day) * (1f - 0.25f * _gloom);
            _env.FogLightColor = new Color(0.03f, 0.04f, 0.08f).Lerp(new Color(0.72f, 0.8f, 0.9f), day).Lerp(new Color(0.9f, 0.6f, 0.45f), dusk * 0.4f).Lerp(grey, _gloom * 0.6f);
        }

        float night = 1f - day;
        Night = night;   // change9
        if (_torch != null && IsInstanceValid(_torch))
        {
            _torch.LightEnergy = TorchEnergy * night;
            _torch.Visible = night > 0.05f;
        }

        var cam = GetViewport().GetCamera3D();
        bool raining = _w == Weather.Rain && _gloom > 0.3f;
        if (_rain.Emitting != raining) _rain.Emitting = raining;
        if (cam != null) _rain.GlobalPosition = cam.GlobalPosition + Vector3.Up * 14f;

        int h = (int)_hour;
        int m = (int)((_hour - h) * 60f);
        _clock.Text = "Day " + _day + "   " + h.ToString("00") + ":" + m.ToString("00") + "   " + _w;
        _clock.Position = new Vector2(GetViewport().GetVisibleRect().Size.X - 236f, 10f);
    }
}
