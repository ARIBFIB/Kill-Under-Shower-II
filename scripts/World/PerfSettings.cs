using Godot;
using System;
using System.Collections.Generic;

// change22 - low-end PC settings menu. Esc or F1 = menu, F2 = next preset, F3 = FPS counter
public partial class PerfSettings : Node
{
    const int RES = 0, SHADOW = 1, VIEW = 2, SMALL = 3, ANIM = 4, CAP = 5, VSYNC = 6, FULL = 7, SHOWFPS = 8;

    // >>> EDIT THESE <<<
    static readonly string[] Keys = { "res", "shadows", "view", "objects", "anim", "fpslimit", "vsync", "fullscreen", "showfps" };
    static readonly string[] Titles = { "3D resolution", "Shadows", "View distance", "Small objects", "Animations", "FPS limit", "VSync", "Fullscreen", "FPS counter" };
    static readonly string[][] Labels =
    {
        new[] { "50%", "60%", "77%", "100%" },
        new[] { "Off", "Low", "High" },
        new[] { "100 m", "140 m", "220 m", "350 m", "Max" },
        new[] { "35 m", "55 m", "110 m", "All" },
        new[] { "15 m", "25 m", "50 m", "All" },
        new[] { "30", "45", "60", "No limit" },
        new[] { "Off", "On" },
        new[] { "Off", "On" },
        new[] { "Off", "On" },
    };
    static readonly float[] ResV = { 0.50f, 0.60f, 0.77f, 1.00f };
    static readonly float[] ViewV = { 100f, 140f, 220f, 350f, 2000f };
    static readonly float[] FogV = { 0.017f, 0.012f, 0.007f, 0.004f, 0.0008f };
    static readonly float[] SmallV = { 35f, 55f, 110f, 0f };
    static readonly float[] AnimV = { 15f, 25f, 50f, 100000f };
    static readonly int[] CapV = { 30, 45, 60, 0 };
    static readonly string[] PresetNames = { "VERY LOW", "LOW", "MEDIUM", "HIGH" };
    static readonly int[][] Presets =       // res, shadows, view, objects, anim, fps limit
    {
        new[] { 0, 0, 0, 0, 0, 0 },
        new[] { 1, 0, 1, 1, 1, 0 },
        new[] { 2, 1, 2, 2, 2, 2 },
        new[] { 3, 2, 4, 3, 3, 2 },
    };

    readonly int[] _v = { 1, 0, 1, 1, 1, 0, 1, 0, 1 };
    readonly Label[] _values = new Label[9];
    Label _presetValue, _fps;
    Control _menu;
    Button _gear;
    double _tick, _refresh, _logTick, _age, _worst;
    ulong _lastFrame;
    int _stage, _freezes;
    readonly List<AnimationPlayer> _anims = new();
    string _cfg, _log;
    Input.MouseModeEnum _mouseBefore;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _cfg = ProjectSettings.GlobalizePath("res://settings.cfg");
        _log = ProjectSettings.GlobalizePath("res://perf.log");
        Load();
        try { System.IO.File.WriteAllText(_log, "GPU: " + RenderingServer.GetVideoAdapterName() + " | CPU: " + OS.GetProcessorName() + "\n"); } catch { }
        Engine.MaxPhysicsStepsPerFrame = 4;
        BuildUi();
        Apply();
    }

    // ------------------------------------------------------------ save / load
    void Load()
    {
        try
        {
            if (!System.IO.File.Exists(_cfg)) return;
            foreach (var line in System.IO.File.ReadAllLines(_cfg))
            {
                var p = line.Split('=');
                if (p.Length != 2) continue;
                int i = Array.IndexOf(Keys, p[0].Trim());
                if (i >= 0 && int.TryParse(p[1].Trim(), out var n)) _v[i] = Mathf.Clamp(n, 0, Labels[i].Length - 1);
            }
        }
        catch { }
    }

    void Save()
    {
        var lines = new List<string>();
        for (int i = 0; i < Keys.Length; i++) lines.Add(Keys[i] + "=" + _v[i]);
        try { System.IO.File.WriteAllLines(_cfg, lines); } catch { }
    }

    int CurrentPreset()
    {
        for (int p = 0; p < Presets.Length; p++)
        {
            bool same = true;
            for (int i = 0; i < Presets[p].Length; i++) if (_v[i] != Presets[p][i]) { same = false; break; }
            if (same) return p;
        }
        return -1;
    }

    string PresetName() { int p = CurrentPreset(); return p < 0 ? "CUSTOM" : PresetNames[p]; }

    void SetPreset(int p)
    {
        for (int i = 0; i < Presets[p].Length; i++) _v[i] = Presets[p][i];
        Changed();
    }

    void StepPreset(int dir)
    {
        int p = CurrentPreset();
        SetPreset(p < 0 ? 1 : Mathf.PosMod(p + dir, Presets.Length));
    }

    void Step(int i, int dir)
    {
        _v[i] = Mathf.PosMod(_v[i] + dir, Labels[i].Length);
        Changed();
    }

    void Changed() { Save(); Apply(); }

    // ------------------------------------------------------------ UI
    static Texture2D Tex(string path)
    {
        if (path == null) return null;
        string abs = ProjectSettings.GlobalizePath(path);
        if (!System.IO.File.Exists(abs)) return null;
        var img = Image.LoadFromFile(abs);
        return img == null ? null : ImageTexture.CreateFromImage(img);
    }

    static string[] _iconFiles;   // change1: cache

    // finds an icon in assets/ui/icons by words in the file name (white icons are preferred)
    static Texture2D Icon(params string[] words)
    {
        string root = ProjectSettings.GlobalizePath("res://assets/ui/icons");
        if (!System.IO.Directory.Exists(root)) return null;
        if (_iconFiles == null)
        {
            _iconFiles = System.IO.Directory.GetFiles(root, "*.png", System.IO.SearchOption.AllDirectories);
            Array.Sort(_iconFiles, StringComparer.OrdinalIgnoreCase);
        }
        var all = _iconFiles;
        foreach (var w in words)
        {
            string best = null; int bestScore = int.MaxValue;
            foreach (var f in all)
            {
                string n = System.IO.Path.GetFileNameWithoutExtension(f).ToLower();
                if (!n.Contains(w)) continue;
                int score = n.Length * 10 + (f.ToLower().Contains("white") ? 0 : 5);
                if (score < bestScore) { best = f; bestScore = score; }
            }
            if (best != null)
            {
                var img = Image.LoadFromFile(best);
                if (img != null) return ImageTexture.CreateFromImage(img);
            }
        }
        return null;
    }

    static StyleBox Box(string file, float margin, Color fallback, Color tint)
    {
        var tex = Tex("res://assets/ui/skin/" + file + ".png");
        if (tex == null) { var flat = new StyleBoxFlat { BgColor = fallback * tint }; flat.SetContentMarginAll(8); return flat; }
        var sb = new StyleBoxTexture { Texture = tex, ModulateColor = tint };
        sb.SetTextureMarginAll(margin);
        sb.SetContentMarginAll(8);
        return sb;
    }

    static Button MakeButton(string text, string skin, Color fallback, Vector2 size, Action onPress, Texture2D icon = null)
    {
        var b = new Button { Text = text, CustomMinimumSize = size, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeStyleboxOverride("normal", Box(skin, 18, fallback, Colors.White));
        b.AddThemeStyleboxOverride("hover", Box(skin, 18, fallback, new Color(1.15f, 1.15f, 1.15f)));
        b.AddThemeStyleboxOverride("pressed", Box(skin, 18, fallback, new Color(0.8f, 0.8f, 0.8f)));
        Outline(b, 18);
        if (icon != null) { b.Icon = icon; b.ExpandIcon = true; b.AddThemeConstantOverride("icon_max_width", 24); }
        b.Pressed += () => onPress();
        return b;
    }

    static void Outline(Control c, int size)
    {
        c.AddThemeColorOverride("font_color", Colors.White);
        c.AddThemeColorOverride("font_outline_color", Colors.Black);
        c.AddThemeConstantOverride("outline_size", 5);
        c.AddThemeFontSizeOverride("font_size", size);
    }

    static Label MakeLabel(string text, int size, float width = 0)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        if (width > 0) { l.CustomMinimumSize = new Vector2(width, 0); l.HorizontalAlignment = HorizontalAlignment.Center; }
        Outline(l, size);
        return l;
    }

    Label Row(VBoxContainer list, string title, Texture2D icon, Action<int> step)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(new TextureRect
        {
            Texture = icon, CustomMinimumSize = new Vector2(30, 30),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        });
        var name = MakeLabel(title, 18);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(MakeButton("<", "yellow", new Color(0.9f, 0.6f, 0.1f), new Vector2(46, 38), () => step(-1)));
        var value = MakeLabel("", 18, 120);
        row.AddChild(value);
        row.AddChild(MakeButton(">", "yellow", new Color(0.9f, 0.6f, 0.1f), new Vector2(46, 38), () => step(1)));
        list.AddChild(row);
        return value;
    }

    void BuildUi()
    {
        var layer = new CanvasLayer { Layer = 50 };
        AddChild(layer);

        _fps = MakeLabel("", 16);
        _fps.Position = new Vector2(12, 36);
        _fps.MouseFilter = Control.MouseFilterEnum.Ignore;
        layer.AddChild(_fps);

        _gear = new Button { FocusMode = Control.FocusModeEnum.None, TooltipText = "Settings (Esc)", Flat = true, ExpandIcon = true };
        _gear.Icon = Icon("setting", "gear", "cog") ?? Tex("res://assets/ui/skin/gear.png");
        if (_gear.Icon == null) _gear.Text = "Esc";
        layer.AddChild(_gear);
        _gear.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        _gear.OffsetLeft = -64; _gear.OffsetRight = -12; _gear.OffsetTop = 10; _gear.OffsetBottom = 62;
        _gear.Pressed += () => SetMenu(true);

        _menu = new Control { Visible = false };
        layer.AddChild(_menu);
        _menu.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.55f) };
        _menu.AddChild(dim);
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        _menu.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(600, 0) };
        panel.AddThemeStyleboxOverride("panel", Box("window", 20, new Color(0.17f, 0.3f, 0.75f), Colors.White));
        center.AddChild(panel);
        var pad = new MarginContainer();
        foreach (var side in new[] { "margin_left", "margin_right" }) pad.AddThemeConstantOverride(side, 24);
        foreach (var side in new[] { "margin_top", "margin_bottom" }) pad.AddThemeConstantOverride(side, 8);
        panel.AddChild(pad);
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 7);
        pad.AddChild(list);

        var head = new PanelContainer { CustomMinimumSize = new Vector2(0, 50) };
        head.AddThemeStyleboxOverride("panel", Box("title", 20, new Color(0.2f, 0.25f, 0.7f), Colors.White));
        var headText = MakeLabel("SETTINGS", 26, 300);
        head.AddChild(headText);
        list.AddChild(head);

        _presetValue = Row(list, "Quality preset", Icon("star", "setting", "gear"), StepPreset);
        string[][] words =
        {
            new[] { "monitor", "screen", "display", "image" },
            new[] { "moon", "shadow", "sun" },
            new[] { "eye", "view", "search", "zoom" },
            new[] { "tree", "leaf", "box", "cube" },
            new[] { "run", "film", "video", "person", "user" },
            new[] { "timer", "clock", "time", "speed" },
            new[] { "sync", "refresh", "repeat" },
            new[] { "fullscreen", "full", "expand", "maximize" },
            new[] { "info", "chart", "stat" },
        };
        for (int i = 0; i < Keys.Length; i++)
        {
            int id = i;
            _values[i] = Row(list, Titles[i], Icon(words[i]), d => Step(id, d));
        }

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 12);
        buttons.AddChild(MakeButton("Resume", "green", new Color(0.1f, 0.7f, 0.1f), new Vector2(160, 50), () => SetMenu(false), Icon("play", "resume", "check")));
        buttons.AddChild(MakeButton("Low-end PC", "yellow", new Color(0.9f, 0.6f, 0.1f), new Vector2(180, 50), () => { _v[VSYNC] = 0; SetPreset(0); }, Icon("refresh", "restart", "reset")));
        buttons.AddChild(MakeButton("Quit game", "red", new Color(0.8f, 0.15f, 0.1f), new Vector2(160, 50), () => GetTree().Quit(), Icon("exit", "power", "quit", "close")));
        list.AddChild(buttons);
    }

    void SetMenu(bool open)
    {
        if (_menu.Visible == open) return;
        _menu.Visible = open;
        _gear.Visible = !open;
        if (open) { _mouseBefore = Input.MouseMode; Input.MouseMode = Input.MouseModeEnum.Visible; }
        else Input.MouseMode = _mouseBefore;
        GetTree().Paused = open;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            // handled here, so Esc no longer only frees the mouse in the player script
            if (k.Keycode == Key.Escape || k.Keycode == Key.F1) SetMenu(!_menu.Visible);
            else if (k.Keycode == Key.F2) StepPreset(1);
            else if (k.Keycode == Key.F3) Step(SHOWFPS, 1);
            else return;
            GetViewport().SetInputAsHandled();
        }
        else if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left
                 && !_menu.Visible && Input.MouseMode == Input.MouseModeEnum.Visible
                 && _gear.GetGlobalRect().HasPoint(mb.Position))
        {
            // handled here so the player script does not grab the mouse first
            SetMenu(true);
            GetViewport().SetInputAsHandled();
        }
    }

    // ------------------------------------------------------------ apply
    void Apply()
    {
        var vp = GetViewport();
        vp.Msaa3D = Viewport.Msaa.Disabled;
        vp.ScreenSpaceAA = CurrentPreset() == 3 ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        vp.Scaling3DScale = ResV[_v[RES]];

        int sh = _v[SHADOW];
        if (GetParent().GetNodeOrNull("Sun") is DirectionalLight3D sun)
        {
            sun.ShadowEnabled = sh > 0;
            sun.DirectionalShadowMode = sh == 2 ? DirectionalLight3D.ShadowMode.Parallel4Splits : DirectionalLight3D.ShadowMode.Orthogonal;
            sun.DirectionalShadowMaxDistance = sh == 2 ? 150f : 45f;
        }
        RenderingServer.DirectionalShadowAtlasSetSize(sh == 2 ? 4096 : 1024, true);

        if (GetParent().GetNodeOrNull("WorldEnv") is WorldEnvironment we && we.Environment != null)
        {
            we.Environment.FogDensity = FogV[_v[VIEW]];
            we.Environment.FogSkyAffect = _v[VIEW] == 4 ? 1.0f : 0.35f;
        }

        Engine.MaxFps = CapV[_v[CAP]];
        DisplayServer.WindowSetVsyncMode(_v[VSYNC] == 1 ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        bool isFull = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
        if (isFull != (_v[FULL] == 1))
            DisplayServer.WindowSetMode(_v[FULL] == 1 ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);

        _fps.Visible = _v[SHOWFPS] == 1;
        _presetValue.Text = PresetName();
        for (int i = 0; i < _values.Length; i++) _values[i].Text = Labels[i][_v[i]];
        Refresh();
    }

    // camera is created later; the value is written only when it is different
    void CameraFar()
    {
        var cam = GetViewport().GetCamera3D();
        if (cam != null && !Mathf.IsEqualApprox(cam.Far, ViewV[_v[VIEW]])) cam.Far = ViewV[_v[VIEW]];
    }

    // full scene scan: only after a settings change and a few times while the game starts.
    // A value is written only when it differs, because every write makes the renderer rebuild that mesh.
    void Refresh()
    {
        ulong start = Time.GetTicksMsec();
        int changed = 0;
        CameraFar();

        var world = GetParent().GetNodeOrNull("World");
        if (world != null)
        {
            var want = _v[SHADOW] == 2 ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            foreach (var n in world.FindChildren("*", "MeshInstance3D", true, false))
                if (n is MeshInstance3D m && m.CastShadow != want && m.Name.ToString().ToLower().StartsWith("forest"))
                { m.CastShadow = want; changed++; }
        }

        _anims.Clear();
        var village = GetTree().Root.FindChild("Village", true, false);
        if (village != null)
        {
            float end = SmallV[_v[SMALL]];
            foreach (var n in village.FindChildren("*", "MeshInstance3D", true, false))
                if (n is MeshInstance3D m && m.Mesh != null && !Mathf.IsEqualApprox(m.VisibilityRangeEnd, end))
                {
                    var size = m.GetAabb().Size * m.GlobalTransform.Basis.Scale.Abs();
                    if (Mathf.Max(size.X, Mathf.Max(size.Y, size.Z)) < 2.0f) { m.VisibilityRangeEnd = end; changed++; }
                }
            foreach (var n in village.FindChildren("*", "AnimationPlayer", true, false))
                if (n is AnimationPlayer ap) _anims.Add(ap);
        }
        Note($"scan: {Time.GetTicksMsec() - start} ms, changed {changed}");
    }

    void Note(string line)
    {
        try { System.IO.File.AppendAllText(_log, line + "\n"); } catch { }
    }

    // a few extra scans for things that load late: at 5 s, 20 s and when collision is finished
    void Housekeeping()
    {
        CameraFar();
        _age += 2.0;
        bool ready = GetParent().GetNodeOrNull("World") is WorldLoader w && w.CollisionReady;
        if (_stage == 0 && _age >= 4.0) { _stage = 1; Refresh(); }
        else if (_stage == 1 && _age >= 20.0) { _stage = 2; Refresh(); }
        else if (_stage == 2 && ready) { _stage = 3; Refresh(); Note("loading finished"); }
    }

    void Animations()
    {
        var cam = GetViewport().GetCamera3D();
        if (cam == null) return;
        foreach (var ap in _anims)
            if (GodotObject.IsInstanceValid(ap) && ap.GetParent() is Node3D body)
            {
                bool near = body.GlobalPosition.DistanceTo(cam.GlobalPosition) < AnimV[_v[ANIM]];
                if (ap.Active != near) ap.Active = near;
            }
    }

    public override void _Process(double delta)
    {
        _tick += delta; _refresh += delta; _logTick += delta;
        ulong nowUs = Time.GetTicksUsec();
        double frameMs = _lastFrame == 0 ? 0 : (nowUs - _lastFrame) / 1000.0;
        _lastFrame = nowUs;
        if (frameMs > _worst) _worst = frameMs;
        if (frameMs > 250) _freezes++;
        if (_refresh >= 2.0) { _refresh = 0; Housekeeping(); }
        if (_tick < 0.5) return;
        _tick = 0;
        Animations();
        double fps = Engine.GetFramesPerSecond();
        _fps.Text = $"FPS {fps}  |  {PresetName()}  (Esc settings)";
        if (_logTick >= 5.0 && !_menu.Visible)
        {
            _logTick = 0;
            long ram = 0;
            try { ram = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 / 1048576; } catch { }
            string line = $"{Time.GetTicksMsec() / 1000}s {PresetName()} fps={fps}"
                + $" drawcalls={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}"
                + $" tris={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)}"
                + $" vramMB={Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576.0:0}"
                + $" ramMB={ram} worstMs={_worst:0} freezes={_freezes}";
            _worst = 0; _freezes = 0;
            try { System.IO.File.AppendAllText(_log, line + "\n"); } catch { }
        }
    }
}