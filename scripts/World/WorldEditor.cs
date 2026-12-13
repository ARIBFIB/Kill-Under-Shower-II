using Godot;
using System.Collections.Generic;

// In-game world editor (autoload).
//  Tab (configurable) or the on-screen button toggles it.
//  Camera : hold RIGHT mouse = look, W A S D = move, Space = up, C = down, Shift = fast, mouse wheel = speed
//  Place  : pick a model in the list, click in the world to place copies, Esc to stop
//  Select : left click an object, drag to move on the ground
//  Keys   : arrows = move selected (relative to camera), PageUp/PageDown = height, R / Shift+R = rotate,
//           = / - = scale, Ctrl+D = duplicate, Delete = remove
//  Save   : "Save" button writes res://world_edits.json, loaded automatically at game start.
public partial class WorldEditor : Node
{
    class Placed { public Node3D Node; public string Path; public StaticBody3D Body; }
    enum Mode { Select, Place, Stamp }

    const string SaveRes = "res://world_edits.json";
    const string SaveUser = "user://world_edits.json";
    const float PanelW = 340f;

    readonly List<Placed> _objs = new List<Placed>();
    readonly Dictionary<string, PackedScene> _cache = new Dictionary<string, PackedScene>();
    readonly List<KeyValuePair<string, string>> _assets = new List<KeyValuePair<string, string>>();

    Key _toggleKey = Key.Tab;
    int _frames;
    bool _ready, _editing, _looking, _dragging, _suppress;
    Mode _mode = Mode.Select;
    Placed _sel;
    Node3D _root, _ghost;
    string _ghostPath;
    float _ghostYaw, _ghostScale = 1f;

    Camera3D _cam, _prevCam;
    float _yaw, _pitch, _speed = 20f, _planeY;
    CharacterBody3D _player;
    Node.ProcessModeEnum _prevPM;
    Input.MouseModeEnum _prevMouse = Input.MouseModeEnum.Visible;
    MeshInstance3D _hl;

    // UI
    CanvasLayer _layer;
    PanelContainer _panel;
    Button _toggleBtn;
    OptionButton _cat;
    LineEdit _search;
    ItemList _list;
    Label _selLabel, _modeLabel, _status;
    SpinBox _px, _py, _pz, _rx, _ry, _rz, _sc, _stepMove, _stepRot, _snap;
    CheckBox _solid, _newSolid;

    // ------------------------------------------------------------------ lifecycle
    public override void _Process(double delta)
    {
        if (!_ready)
        {
            _frames++;
            if (_frames < 60) return;
            var scene = GetTree().CurrentScene;
            if (scene == null) return;
            _ready = true;
            if (scene.Name == "AssetCatalog") { SetProcess(false); return; }
            Init(scene);
            return;
        }
        if (!_editing || _cam == null) return;
        KeepCursor();
        CameraMove((float)delta);
        UpdateGhost(); UpdateStamp();
        UpdateHighlight();
    }

    void Init(Node scene)
    {
        LoadConfig();
        ProcessPriority = 10000;
        ProcessPhysicsPriority = 10000;
        _root = new Node3D { Name = "WorldEdits", TopLevel = true };
        scene.AddChild(_root);

        _hl = new MeshInstance3D { Mesh = new BoxMesh { Size = Vector3.One }, TopLevel = true, Visible = false };
        _hl.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _hl.MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.9f, 0.2f, 0.25f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        _root.AddChild(_hl);

        ScanAssets();
        BuildUi();
        LoadEdits();
        GD.Print("[WorldEditor] Ready (" + _assets.Count + " models). Toggle key: " + _toggleKey);
    }

    void LoadConfig()
    {
        const string cfg = "res://editor_cfg.txt";
        if (!FileAccess.FileExists(cfg)) return;
        string txt = FileAccess.GetFileAsString(cfg).Trim();
        if (txt.Length > 0 && System.Enum.TryParse<Key>(txt, true, out Key k)) _toggleKey = k;
    }

    // ------------------------------------------------------------------ assets
    void ScanAssets()
    {
        var seen = new HashSet<string>();
        string[] roots = { "res://assets/wildwest", "res://assets/shared", "res://assets/kingdom", "res://assets/vehicles", "res://assets/shop", "res://assets/companions", "res://assets/knight_gear" };
        foreach (var r in roots) ScanDir(r, seen);
        _assets.Sort((a, b) =>
        {
            int c = string.CompareOrdinal(a.Key, b.Key);
            return c != 0 ? c : string.CompareOrdinal(a.Value, b.Value);
        });
    }

    void ScanDir(string dir, HashSet<string> seen)
    {
        foreach (var f in DirAccess.GetFilesAt(dir))
        {
            string name = f;
            if (name.EndsWith(".import")) name = name.Substring(0, name.Length - 7);
            else if (name.EndsWith(".remap")) name = name.Substring(0, name.Length - 6);
            string low = name.ToLowerInvariant();
            if (!(low.EndsWith(".glb") || low.EndsWith(".gltf") || (low.EndsWith(".tscn") && (dir.StartsWith("res://assets/companions") || dir.StartsWith("res://assets/knight_gear"))))) continue;
            string path = dir + "/" + name;
            if (!seen.Add(path)) continue;
            _assets.Add(new KeyValuePair<string, string>(Category(path, name), path));
        }
        foreach (var d in DirAccess.GetDirectoriesAt(dir))
        {
            if (d.StartsWith("__") || d.StartsWith(".")) continue;
            ScanDir(dir + "/" + d, seen);
        }
    }

    string Category(string path, string name)
    {
        string rel = path.Substring("res://assets/".Length);
        var parts = rel.Split('/');
        string c = parts[0];
        if (c == "kingdom" && parts.Length > 2) c = "kingdom/" + parts[1];
        if (c == "wildwest" && name.ToLowerInvariant().StartsWith("sm_rail")) c = "wildwest/rails";
        return c;
    }

    Node3D Instance(string path)
    {
        if (!_cache.TryGetValue(path, out var ps))
        {
            ps = ResourceLoader.Exists(path) ? GD.Load<PackedScene>(path) : null;
            _cache[path] = ps;
        }
        return ps != null ? ps.Instantiate<Node3D>() : null;
    }

    // ------------------------------------------------------------------ UI
    Button Btn(string text, System.Action a)
    {
        var b = new Button { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
        b.Pressed += a;
        return b;
    }

    SpinBox Spin(GridContainer grid, string label, double min, double max, double step, double val)
    {
        grid.AddChild(new Label { Text = label });
        var s = new SpinBox
        {
            MinValue = min, MaxValue = max, Step = step, Value = val,
            AllowGreater = true, AllowLesser = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        grid.AddChild(s);
        return s;
    }

    void BuildUi()
    {
        _layer = new CanvasLayer { Layer = 100 };
        AddChild(_layer);

        _toggleBtn = new Button { Text = "World Editor (" + _toggleKey + ")", Position = new Vector2(10f, 10f), FocusMode = Control.FocusModeEnum.None };
        _toggleBtn.Pressed += Toggle;
        _layer.AddChild(_toggleBtn);
        _toast = new Label { Position = new Vector2(PanelW + 10f, 52f), Text = "" };
        _toast.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.3f));
        _toast.AddThemeColorOverride("font_outline_color", Colors.Black);
        _toast.AddThemeConstantOverride("outline_size", 8);
        _layer.AddChild(_toast);

        _panel = new PanelContainer { Visible = false };
        _panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.LeftWide);
        _panel.OffsetRight = PanelW;
        _layer.AddChild(_panel);

        var scroll = new ScrollContainer();
        _panel.AddChild(scroll);
        var vb = new VBoxContainer { CustomMinimumSize = new Vector2(PanelW - 28f, 0f) };
        scroll.AddChild(vb);

        vb.AddChild(new Label { Text = "WORLD EDITOR" });
        _modeLabel = new Label { Text = "Mode: Select" };
        vb.AddChild(_modeLabel);
        vb.AddChild(Btn("Select mode (Esc)", () => { SetMode(Mode.Select); Select(null); }));

        // ---- palette
        _cat = new OptionButton();
        _cat.AddItem("All");
        var cats = new SortedSet<string>();
        foreach (var a in _assets) cats.Add(a.Key);
        foreach (var c in cats) _cat.AddItem(c);
        _cat.ItemSelected += i => Filter();
        vb.AddChild(_cat);

        _search = new LineEdit { PlaceholderText = "Search (e.g. rail, tree, house)" };
        _search.TextChanged += t => Filter();
        vb.AddChild(_search);

        _list = new ItemList { CustomMinimumSize = new Vector2(0f, 260f), AllowReselect = true };
        _list.ItemSelected += OnPick;
        vb.AddChild(_list);
        Filter();

        vb.AddChild(new HSeparator());

        // ---- selected object
        BuildDesignUi(vb);
        _selLabel = new Label { Text = "(nothing selected)", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        vb.AddChild(_selLabel);

        var g = new GridContainer { Columns = 2 };
        vb.AddChild(g);
        _px = Spin(g, "Pos X", -1000000, 1000000, 0.01, 0);
        _py = Spin(g, "Pos Y", -1000000, 1000000, 0.01, 0);
        _pz = Spin(g, "Pos Z", -1000000, 1000000, 0.01, 0);
        _rx = Spin(g, "Rot X", -360, 360, 0.1, 0);
        _ry = Spin(g, "Rot Y", -360, 360, 0.1, 0);
        _rz = Spin(g, "Rot Z", -360, 360, 0.1, 0);
        _sc = Spin(g, "Scale", 0.01, 1000, 0.01, 1);
        foreach (var s in new[] { _px, _py, _pz, _rx, _ry, _rz, _sc }) s.ValueChanged += v => ApplyFromSpins();

        _solid = new CheckBox { Text = "Solid collision (selected)", FocusMode = Control.FocusModeEnum.None };
        _solid.Toggled += on => { if (_suppress || _sel == null) return; SetSolid(_sel, on); };
        vb.AddChild(_solid);
        _newSolid = new CheckBox { Text = "New objects solid", FocusMode = Control.FocusModeEnum.None };
        vb.AddChild(_newSolid);

        var g2 = new GridContainer { Columns = 2 };
        vb.AddChild(g2);
        _stepMove = Spin(g2, "Move step (m)", 0.01, 1000, 0.01, 1);
        _stepRot = Spin(g2, "Rotate step (deg)", 0.1, 360, 0.1, 90);
        _snap = Spin(g2, "Grid snap (0 = off)", 0, 100, 0.5, 0);

        var r1 = new HBoxContainer(); vb.AddChild(r1);
        r1.AddChild(Btn("Fwd", () => Nudge(0, 1, 0)));
        r1.AddChild(Btn("Back", () => Nudge(0, -1, 0)));
        r1.AddChild(Btn("Left", () => Nudge(-1, 0, 0)));
        r1.AddChild(Btn("Right", () => Nudge(1, 0, 0)));
        var r2 = new HBoxContainer(); vb.AddChild(r2);
        r2.AddChild(Btn("Up", () => Nudge(0, 0, 1)));
        r2.AddChild(Btn("Down", () => Nudge(0, 0, -1)));
        r2.AddChild(Btn("Rot -", () => RotateStep(true)));
        r2.AddChild(Btn("Rot +", () => RotateStep(false)));
        var r3 = new HBoxContainer(); vb.AddChild(r3);
        r3.AddChild(Btn("Scale -", () => ScaleBy(1f / 1.1f)));
        r3.AddChild(Btn("Scale +", () => ScaleBy(1.1f)));
        r3.AddChild(Btn("To ground", SnapToGround));
        var r4 = new HBoxContainer(); vb.AddChild(r4);
        r4.AddChild(Btn("Duplicate", Duplicate));
        r4.AddChild(Btn("Delete", DeleteSel));

        vb.AddChild(new HSeparator());
        var r5 = new HBoxContainer(); vb.AddChild(r5);
        r5.AddChild(Btn("SAVE", SaveEdits));
        r5.AddChild(Btn("Reload", LoadEdits));

        _status = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        vb.AddChild(_status);
        vb.AddChild(new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "Camera: hold RIGHT mouse = look, WASD = move, Space = up, C = down, Shift = fast, wheel = speed.\n" +
                   "Place: pick a model, click world; Esc stops.\n" +
                   "Select: click object, drag to move.\n" +
                   "Keys: arrows / PageUp / PageDown = move, R (Shift+R) = rotate, = and - = scale, Ctrl+D = duplicate, Delete = remove."
        });
    }

    void Filter()
    {
        _list.Clear();
        string cat = _cat.Selected >= 0 ? _cat.GetItemText(_cat.Selected) : "All";
        string q = _search.Text.Trim().ToLowerInvariant();
        int shown = 0;
        foreach (var a in _assets)
        {
            if (cat != "All" && a.Key != cat) continue;
            string name = System.IO.Path.GetFileNameWithoutExtension(a.Value);
            if (q.Length > 0 && !name.ToLowerInvariant().Contains(q)) continue;
            int i = _list.AddItem(name);
            _list.SetItemMetadata(i, a.Value);
            if (++shown >= 500) break;
        }
    }

    void OnPick(long idx)
    {
        _ghostPath = _list.GetItemMetadata((int)idx).AsString();
        _list.ReleaseFocus();
        Select(null);
        SetMode(Mode.Place);
    }

    Label _toast;
    Label _genToast;
    void Status(string s)
    {
        if (_status != null) _status.Text = s;
        try
        {
            if (_genToast == null && _layer != null)
            {
                _genToast = new Label { Position = new Vector2(PanelW + 10f, 52f) };
                _genToast.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.3f));
                _genToast.AddThemeColorOverride("font_outline_color", Colors.Black);
                _genToast.AddThemeConstantOverride("outline_size", 8);
                _layer.AddChild(_genToast);
            }
            if (_genToast != null) _genToast.Text = s;
        }
        catch (System.Exception) { }
        GD.Print("[WorldEditor] " + s);
    }

    // ------------------------------------------------------------------ toggle
    public override void _Input(InputEvent e)
    {
        if (!_ready || _root == null) return;
        if (_editing && e is InputEventKey gk && gk.Pressed && !gk.Echo && gk.Keycode == Key.G && !(GetViewport().GuiGetFocusOwner() is LineEdit))
        {
            StartStamp();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventKey k && k.Pressed && !k.Echo && k.Keycode == _toggleKey)
        {
            if (GetViewport().GuiGetFocusOwner() is LineEdit) return;
            Toggle();
            GetViewport().SetInputAsHandled();
        }
    }

    // Editor open = cursor always visible (unless holding RIGHT mouse to look around).
    void KeepCursor()
    {
        if (!_editing) return;
        var want = _looking ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
        if (Input.MouseMode != want) Input.MouseMode = want;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_ready && _editing) KeepCursor();
    }
        // ======================= RANDOM DESIGN GENERATOR (change12) =======================
    class G { public string[] N; public int A, B; public float R0, R1, S0, S1; public bool Face; }
    class SP { public string Path; public Vector3 Pos; public float Yaw, Scale; public Node3D Node; }

    static G Gp(string names, int a, int b, float r0, float r1, bool face, float s0 = 1f, float s1 = 1f)
    {
        return new G { N = names.Split(','), A = a, B = b, R0 = r0, R1 = r1, Face = face, S0 = s0, S1 = s1 };
    }

    static readonly string[] ThemeNames = { "Random mix", "Western town", "Farm", "Village", "Forest grove", "Camp", "Military outpost", "Medieval hamlet", "Mining site" };

    static G[] ThemeGroups(string t)
    {
        switch (t)
        {
            case "Western town": return new[] {
                Gp("sm_facade_saloon,sm_facade_bank,sm_facade_general_store,sm_facade_sheriff", 3, 4, 0.55f, 0.8f, true),
                Gp("sm_well,sm_water_tower", 1, 1, 0f, 0.15f, false),
                Gp("sm_hitching_post,sm_water_trough", 2, 4, 0.3f, 0.55f, false),
                Gp("sm_barrel,sm_crate,sm_crate_stack", 3, 6, 0.2f, 0.9f, false),
                Gp("sm_signpost,sm_telegraph_pole", 2, 3, 0.5f, 1f, false),
                Gp("sm_cactus_saguaro_a,sm_cactus_saguaro_b,sm_cactus_barrel,sm_rock_group,sm_tumbleweed", 4, 7, 0.7f, 1f, false, 0.8f, 1.3f),
                Gp("sm_stagecoach,sm_buckboard_wagon", 0, 1, 0.2f, 0.5f, false) };
            case "Farm": return new[] {
                Gp("barn", 1, 1, 0.4f, 0.7f, true),
                Gp("cottage", 1, 1, 0.5f, 0.8f, true),
                Gp("windmill", 0, 1, 0.7f, 1f, false),
                Gp("chicken_coop", 1, 1, 0.3f, 0.6f, false),
                Gp("hay_bales", 2, 4, 0.2f, 0.8f, false),
                Gp("fence_kit,hedge", 2, 4, 0.6f, 1f, true),
                Gp("scarecrow", 1, 1, 0.3f, 0.9f, false),
                Gp("cow,sheep,pig,goat", 5, 8, 0.2f, 0.9f, false),
                Gp("apple_tree,oak_tree", 2, 4, 0.7f, 1f, false),
                Gp("wheelbarrow,horse_cart,water_trough", 2, 3, 0.2f, 0.6f, false) };
            case "Village": return new[] {
                Gp("cottage", 3, 5, 0.45f, 0.85f, true),
                Gp("stone_well", 1, 1, 0f, 0.1f, false),
                Gp("market_stall", 2, 3, 0.15f, 0.4f, true),
                Gp("lamp_post", 2, 4, 0.2f, 0.6f, false),
                Gp("bench,barrel,notice_board", 3, 5, 0.1f, 0.6f, false),
                Gp("oak_tree,birch_tree", 3, 5, 0.7f, 1f, false),
                Gp("bush,hedge", 3, 6, 0.4f, 1f, false),
                Gp("villager_woman", 1, 2, 0.1f, 0.4f, false) };
            case "Forest grove": return new[] {
                Gp("oak_tree,birch_tree,fir_tree,willow_tree", 8, 14, 0.1f, 1f, false, 0.8f, 1.3f),
                Gp("bush", 5, 8, 0.1f, 1f, false),
                Gp("mushroom_cluster,tree_stump", 3, 6, 0.1f, 0.9f, false),
                Gp("stag,wolf_grey", 0, 2, 0.1f, 0.8f, false),
                Gp("standing_stones", 0, 1, 0f, 0.3f, false) };
            case "Camp": return new[] {
                Gp("sm_campfire", 1, 1, 0f, 0.05f, false),
                Gp("sm_tent,fair_tent", 2, 3, 0.4f, 0.8f, true),
                Gp("sm_barrel,sm_crate,sm_hay_bale,tree_stump,bench", 3, 6, 0.2f, 0.7f, false),
                Gp("sm_horse_brown,sm_hitching_post", 1, 2, 0.6f, 0.9f, false),
                Gp("sm_rock_group,bush,sm_dead_tree", 3, 5, 0.8f, 1f, false) };
            case "Military outpost": return new[] {
                Gp("guard-tower", 1, 2, 0.6f, 0.9f, false),
                Gp("army-tent", 2, 3, 0.2f, 0.6f, true),
                Gp("sandbag-position", 3, 5, 0.6f, 0.95f, true),
                Gp("camouflage-net", 1, 1, 0.2f, 0.5f, false),
                Gp("razor-wire-fence,blast-barrier-wall", 3, 5, 0.85f, 1f, true),
                Gp("anti-tank-hedgehog,shell-crater", 2, 4, 0.5f, 1f, false),
                Gp("field-howitzer,bombed-ruin", 0, 1, 0.3f, 0.7f, false) };
            case "Medieval hamlet": return new[] {
                Gp("avonmere_house_ii,wolfhold_barracks_ii", 2, 3, 0.45f, 0.8f, true),
                Gp("granite_legion_watchtower_iii", 0, 1, 0.8f, 1f, false),
                Gp("barrel,crates,grain_sacks,hay_bale", 4, 7, 0.2f, 0.8f, false),
                Gp("oak_tree,fir_tree,bush", 3, 6, 0.7f, 1f, false),
                Gp("stone_well,lamp_post,notice_board", 1, 3, 0f, 0.4f, false) };
            case "Mining site": return new[] {
                Gp("sm_mine_entrance", 1, 1, 0.7f, 0.9f, true),
                Gp("sm_mine_cart,sm_ore_pile,sm_pickaxe,sm_shovel", 3, 5, 0.2f, 0.7f, false),
                Gp("sm_dynamite_crate,sm_crate,sm_barrel", 3, 5, 0.2f, 0.7f, false),
                Gp("sm_lantern,sm_tent", 1, 3, 0.3f, 0.6f, false),
                Gp("sm_rock_boulder,sm_rock_group,sm_dead_tree", 4, 7, 0.6f, 1f, false, 0.8f, 1.4f) };
        }
        return new G[0];
    }

    readonly System.Random _rng = new System.Random();
    Dictionary<string, string> _byName;
    Node3D _stamp;
    readonly List<SP> _sp = new List<SP>();
    float _stampYaw;
    OptionButton _themeOpt;
    SpinBox _areaR;
    CheckBox _autoRegen, _flipFace;
    Label _stampInfo;

    void BuildDesignUi(VBoxContainer vb)
    {
        vb.AddChild(new HSeparator());
        vb.AddChild(new Label { Text = "RANDOM DESIGN (G)" });
        _themeOpt = new OptionButton();
        foreach (var t in ThemeNames) _themeOpt.AddItem(t);
        _themeOpt.ItemSelected += i => { if (_mode == Mode.Stamp) StartStamp(); };
        vb.AddChild(_themeOpt);
        var g = new GridContainer { Columns = 2 };
        vb.AddChild(g);
        _areaR = Spin(g, "Area radius (m)", 3, 500, 1, 25);
        _autoRegen = new CheckBox { Text = "New design after each stamp", FocusMode = Control.FocusModeEnum.None };
        vb.AddChild(_autoRegen);
        _flipFace = new CheckBox { Text = "Flip facing 180 (agar ghar ulta ho)", FocusMode = Control.FocusModeEnum.None };
        vb.AddChild(_flipFace);
        vb.AddChild(Btn("GENERATE / REGENERATE", StartStamp));
        vb.AddChild(Btn("SNAP ALL TO GROUND (H)", SnapAllToGround));
        _stampInfo = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        vb.AddChild(_stampInfo);
        vb.AddChild(new HSeparator());
    }

    void StartStamp()
    {
        GD.Print("[WorldEditor] StartStamp called, editing=" + _editing + " mode=" + _mode);
        Status("Generate dabaya...");
        try { StartStampInner(); }
        catch (System.Exception ex)
        {
            GD.PrintErr("[WorldEditor] StartStamp fail: " + ex);
            Status("ERROR: " + ex.Message);
        }
    }

    void StartStampInner()
    {
        if (!_editing) return;
        SetMode(Mode.Stamp);
        Select(null);
        GenerateStamp();
    }

    // ======================= GROUND SNAP (change17) =======================
    int SnapRange(int from, int to, out int miss)
    {
        miss = 0;
        int ok = 0;
        if (_root == null || !_root.IsInsideTree()) return 0;
        var space = _root.GetWorld3D().DirectSpaceState;
        var ex = new Godot.Collections.Array<Rid>();
        foreach (var o in _objs) if (o.Body != null && IsInstanceValid(o.Body)) ex.Add(o.Body.GetRid());
        if (_player != null && IsInstanceValid(_player)) ex.Add(_player.GetRid());

        for (int i = Mathf.Max(from, 0); i < to && i < _objs.Count; i++)
        {
            var o = _objs[i];
            if (o == null || o.Node == null || !IsInstanceValid(o.Node)) continue;
            Vector3 p = o.Node.GlobalPosition;
            bool done = false;
            for (int attempt = 0; attempt < 4 && !done; attempt++)
            {
                var q = PhysicsRayQueryParameters3D.Create(p + new Vector3(0f, 80f, 0f), p + new Vector3(0f, -400f, 0f));
                q.Exclude = ex;
                var r = space.IntersectRay(q);
                if (r.Count == 0) break;
                var col = r["collider"].AsGodotObject();
                if (col is CharacterBody3D cb) { ex.Add(cb.GetRid()); continue; }
                Vector3 hp = (Vector3)r["position"];
                o.Node.GlobalPosition = new Vector3(p.X, hp.Y, p.Z);
                done = true;
            }
            if (done) ok++; else miss++;
        }
        return ok;
    }

    void SnapAllToGround()
    {
        if (!_editing) return;
        int miss;
        int ok = SnapRange(0, _objs.Count, out miss);
        Status("Ground snap: " + ok + " objects zameen par. (miss " + miss + "). Save dabana mat bhoolna.");
    }

    void ClearStampNodes()
    {
        foreach (var s in _sp) if (s.Node != null && IsInstanceValid(s.Node)) s.Node.QueueFree();
        _sp.Clear();
    }

    void ClearStamp()
    {
        ClearStampNodes();
        if (_stamp != null && IsInstanceValid(_stamp)) _stamp.QueueFree();
        _stamp = null;
        if (_stampInfo != null) _stampInfo.Text = "";
    }

    void GenerateStamp()
    {
        try { GenerateStampInner(); }
        catch (System.Exception ex)
        {
            GD.PrintErr("[WorldEditor] generate fail: " + ex);
            Status("Generate error: " + ex.Message);
        }
    }

    void GenerateStampInner()
    {
        ClearStampNodes();
        if (_byName == null)
        {
            _byName = new Dictionary<string, string>();
            foreach (var a in _assets)
            {
                string n = System.IO.Path.GetFileNameWithoutExtension(a.Value).ToLowerInvariant();
                if (!_byName.ContainsKey(n)) _byName[n] = a.Value;
            }
        }
        string theme = _themeOpt.GetItemText(_themeOpt.Selected);
        if (theme == "Random mix") theme = ThemeNames[1 + _rng.Next(ThemeNames.Length - 1)];
        if (_stamp == null || !IsInstanceValid(_stamp)) { _stamp = new Node3D(); _root.AddChild(_stamp); }

        float R = (float)_areaR.Value;
        float flip = _flipFace.ButtonPressed ? 180f : 0f;
        var circles = new List<Vector3>();   // x, z, radius
        foreach (var g in ThemeGroups(theme))
        {
            int count = g.A + _rng.Next(g.B - g.A + 1);
            for (int i = 0; i < count; i++)
            {
                string key = g.N[_rng.Next(g.N.Length)].Trim().ToLowerInvariant();
                if (!_byName.TryGetValue(key, out string path)) { GD.Print("[WorldEditor] model nahi mila: " + key); continue; }
                var node = Instance(path);
                if (node == null) continue;
                _stamp.AddChild(node);
                float sc = g.S0 + (float)_rng.NextDouble() * (g.S1 - g.S0);
                node.Scale = Vector3.One * sc;
                float rad = 1f;
                if (GetAabb(node, out Aabb box)) rad = Mathf.Min(Mathf.Max(box.Size.X, box.Size.Z) * 0.4f, R * 0.5f);

                bool ok = false;
                Vector3 lp = Vector3.Zero;
                for (int tries = 0; tries < 30 && !ok; tries++)
                {
                    float ang = (float)_rng.NextDouble() * Mathf.Tau;
                    float d = Mathf.Lerp(g.R0, g.R1, (float)_rng.NextDouble()) * R;
                    lp = new Vector3(Mathf.Sin(ang) * d, 0f, Mathf.Cos(ang) * d);
                    ok = true;
                    foreach (var c in circles)
                    {
                        float dx = c.X - lp.X, dz = c.Y - lp.Z, m = c.Z + rad;
                        if (dx * dx + dz * dz < m * m) { ok = false; break; }
                    }
                }
                if (!ok) { _stamp.RemoveChild(node); node.QueueFree(); continue; }
                circles.Add(new Vector3(lp.X, lp.Z, rad));

                float yaw = g.Face
                    ? Mathf.RadToDeg(Mathf.Atan2(-lp.X, -lp.Z)) + flip + ((float)_rng.NextDouble() * 12f - 6f)
                    : (float)_rng.NextDouble() * 360f;
                node.Position = lp;
                node.RotationDegrees = new Vector3(0f, yaw, 0f);
                _sp.Add(new SP { Path = path, Pos = lp, Yaw = yaw, Scale = sc, Node = node });
            }
        }
        StampToCenter();
        GD.Print("[WorldEditor] design '" + theme + "': " + _sp.Count + " objects, stamp at " + (_stamp != null ? _stamp.Position.ToString() : "null"));
        if (_modeLabel != null) _modeLabel.Text = "Mode: STAMP (" + theme + ")";
        if (_stampInfo != null) _stampInfo.Text = theme + ": " + _sp.Count + " objects. Click = yahan place, G = naya design, R = rotate, Esc = band.";
    }

    void StampToCenter()
    {
        if (_stamp == null || _cam == null) return;
        Vector2 vs = GetViewport().GetVisibleRect().Size;
        Vector2 c = new Vector2(PanelW + (vs.X - PanelW) * 0.5f, vs.Y * 0.5f);
        if (GroundHit(c, out Vector3 p, null)) _stamp.Position = Snap(p);
        else _stamp.Position = _cam.GlobalPosition - _cam.GlobalTransform.Basis.Z * 15f;
        _stamp.RotationDegrees = new Vector3(0f, _stampYaw, 0f);
    }

    void UpdateStamp()
    {
        if (_mode != Mode.Stamp || _stamp == null || _looking) return;
        Vector2 mp = GetViewport().GetMousePosition();
        if (mp.X < PanelW) return;
        if (GroundHit(mp, out Vector3 p, null))
        {
            _stamp.Position = Snap(p);
            _stamp.RotationDegrees = new Vector3(0f, _stampYaw, 0f);
        }
    }

    void PlaceStamp()
    {
        if (_stamp == null || _sp.Count == 0) return;
        var basis = new Basis(Vector3.Up, Mathf.DegToRad(_stampYaw));
        var ex = new Godot.Collections.Array<Rid>();
        foreach (var o in _objs) if (o.Body != null) ex.Add(o.Body.GetRid());
        var space = _cam.GetWorld3D().DirectSpaceState;
        float baseY = _stamp.Position.Y;
        int n = 0;
        foreach (var s in _sp)
        {
            Vector3 wp = _stamp.Position + basis * s.Pos;
            var q = PhysicsRayQueryParameters3D.Create(wp + new Vector3(0f, 30f, 0f), wp + new Vector3(0f, -60f, 0f));
            q.Exclude = ex;
            var r = space.IntersectRay(q);
            if (r.Count > 0)
            {
                Vector3 hp = (Vector3)r["position"];
                wp.Y = Mathf.Abs(hp.Y - baseY) < 3f ? hp.Y : baseY;
            }
            if (AddPlaced(s.Path, wp, new Vector3(0f, _stampYaw + s.Yaw, 0f), Vector3.One * s.Scale, _newSolid.ButtonPressed) != null) n++;
        }
        int snapMiss;
        int snapOk = SnapRange(_objs.Count - n, _objs.Count, out snapMiss);
        Status("Design place hua: " + n + " objects (zameen par " + snapOk + "). Save dabana mat bhoolna.");
        if (_autoRegen.ButtonPressed) GenerateStamp();
    }
    void Toggle() { if (_editing) Exit(); else Enter(); }

    void Enter()
    {
        var scene = GetTree().CurrentScene;
        if (scene == null || _root == null) return;
        _prevCam = GetViewport().GetCamera3D();
        if (_cam == null)
        {
            _cam = new Camera3D { Far = 4000f, Fov = 75f };
            scene.AddChild(_cam);
        }
        _player = FindBody(scene);
        _planeY = _player != null ? _player.GlobalPosition.Y : 0f;

        if (_prevCam != null && _prevCam != _cam) _cam.GlobalTransform = _prevCam.GlobalTransform;
        else if (_player != null) _cam.GlobalPosition = _player.GlobalPosition + new Vector3(0f, 6f, 10f);
        _yaw = _cam.GlobalRotation.Y;
        _pitch = _cam.GlobalRotation.X;
        _cam.Rotation = new Vector3(_pitch, _yaw, 0f);
        _cam.Current = true;

        if (_player != null)
        {
            _prevPM = _player.ProcessMode;
            _player.ProcessMode = Node.ProcessModeEnum.Disabled;
        }
        _prevMouse = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;

        _editing = true;
        _panel.Visible = true;
        _toggleBtn.Position = new Vector2(PanelW + 10f, 10f);
        Status("Editor ON");
    }

    void Exit()
    {
        SetMode(Mode.Select);
        Select(null);
        _editing = false;
        _looking = false;
        _dragging = false;
        _panel.Visible = false;
        _toggleBtn.Position = new Vector2(10f, 10f);
        _hl.Visible = false;
        if (_prevCam != null && IsInstanceValid(_prevCam)) _prevCam.Current = true;
        if (_player != null && IsInstanceValid(_player)) _player.ProcessMode = _prevPM;
        Input.MouseMode = _prevMouse;
    }

    CharacterBody3D FindBody(Node n)
    {
        if (n == null) return null;
        if (n is CharacterBody3D cb) return cb;
        foreach (var c in n.GetChildren())
        {
            var r = FindBody(c);
            if (r != null) return r;
        }
        return null;
    }

    // ------------------------------------------------------------------ camera
    void CameraMove(float dt)
    {
        var focus = GetViewport().GuiGetFocusOwner();
        if (focus is LineEdit) return;
        if (Input.IsKeyPressed(Key.Ctrl)) return;
        Vector3 dir = Vector3.Zero;
        var b = _cam.GlobalTransform.Basis;
        if (Input.IsKeyPressed(Key.W)) dir -= b.Z;
        if (Input.IsKeyPressed(Key.S)) dir += b.Z;
        if (Input.IsKeyPressed(Key.A)) dir -= b.X;
        if (Input.IsKeyPressed(Key.D)) dir += b.X;
        if (Input.IsKeyPressed(Key.Space)) dir += Vector3.Up;
        if (Input.IsKeyPressed(Key.C)) dir -= Vector3.Up;
        if (dir.LengthSquared() < 0.0001f) return;
        float sp = _speed * (Input.IsKeyPressed(Key.Shift) ? 3f : 1f);
        _cam.GlobalPosition += dir.Normalized() * sp * dt;
    }

    // ------------------------------------------------------------------ input
    public override void _UnhandledInput(InputEvent e)
    {
        if (!_ready || !_editing || _cam == null) return;

        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right)
            {
                _looking = mb.Pressed;
                Input.MouseMode = mb.Pressed ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
                return;
            }
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed) { _speed = Mathf.Min(_speed * 1.2f, 500f); Status("Camera speed " + Mathf.Round(_speed)); return; }
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed) { _speed = Mathf.Max(_speed / 1.2f, 1f); Status("Camera speed " + Mathf.Round(_speed)); return; }
            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    GetViewport().GuiReleaseFocus();
                    if (_mode == Mode.Stamp) PlaceStamp(); else if (_mode == Mode.Place && _ghost != null) PlaceGhost();
                    else
                    {
                        var p = PickObject(mb.Position);
                        Select(p);
                        _dragging = p != null;
                    }
                }
                else _dragging = false;
            }
            return;
        }

        if (e is InputEventMouseMotion mm)
        {
            if (_looking)
            {
                _yaw -= mm.Relative.X * 0.003f;
                _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * 0.003f, -1.5f, 1.5f);
                _cam.Rotation = new Vector3(_pitch, _yaw, 0f);
            }
            else if (_dragging && _sel != null)
            {
                var ex = new Godot.Collections.Array<Rid>();
                if (_sel.Body != null) ex.Add(_sel.Body.GetRid());
                if (GroundHit(mm.Position, out Vector3 hp, ex))
                {
                    _sel.Node.GlobalPosition = Snap(hp);
                    Refresh();
                }
            }
            return;
        }

        if (e is InputEventKey k && k.Pressed) HandleKey(k);
    }

    void HandleKey(InputEventKey k)
    {
        switch (k.Keycode)
        {
            case Key.Escape: SetMode(Mode.Select); Select(null); break;
            case Key.G: if (!k.Echo) StartStamp(); break;
            case Key.H: if (!k.Echo) SnapAllToGround(); break;
            case Key.R: if (!k.Echo) RotateStep(k.ShiftPressed); break;
            case Key.Delete: case Key.Backspace: if (!k.Echo) DeleteSel(); break;
            case Key.D: if (k.CtrlPressed && !k.Echo) Duplicate(); break;
            case Key.Up: Nudge(0, 1, 0); break;
            case Key.Down: Nudge(0, -1, 0); break;
            case Key.Left: Nudge(-1, 0, 0); break;
            case Key.Right: Nudge(1, 0, 0); break;
            case Key.Pageup: Nudge(0, 0, 1); break;
            case Key.Pagedown: Nudge(0, 0, -1); break;
            case Key.Equal: case Key.KpAdd: ScaleBy(1.1f); break;
            case Key.Minus: case Key.KpSubtract: ScaleBy(1f / 1.1f); break;
        }
    }

    // ------------------------------------------------------------------ picking / ground
    bool GroundHit(Vector2 mp, out Vector3 pos, Godot.Collections.Array<Rid> exclude)
    {
        Vector3 from = _cam.ProjectRayOrigin(mp);
        Vector3 dir = _cam.ProjectRayNormal(mp);
        var q = PhysicsRayQueryParameters3D.Create(from, from + dir * 4000f);
        if (exclude != null) q.Exclude = exclude;
        var r = _cam.GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (r.Count > 0) { pos = (Vector3)r["position"]; return true; }
        var plane = new Plane(Vector3.Up, _planeY);
        var h = plane.IntersectsRay(from, dir);
        if (h.HasValue) { pos = h.Value; return true; }
        pos = Vector3.Zero;
        return false;
    }

    Vector3 Snap(Vector3 p)
    {
        float s = _snap != null ? (float)_snap.Value : 0f;
        if (s <= 0.001f) return p;
        return new Vector3(Mathf.Round(p.X / s) * s, p.Y, Mathf.Round(p.Z / s) * s);
    }

    void Collect(Node n, ref Aabb box, ref bool has)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            Aabb a = mi.GlobalTransform * mi.GetAabb();
            if (!has) { box = a; has = true; } else box = box.Merge(a);
        }
        foreach (var c in n.GetChildren()) Collect(c, ref box, ref has);
    }

    void CollectLocal(Node n, Transform3D inv, ref Aabb box, ref bool has)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            Aabb a = (inv * mi.GlobalTransform) * mi.GetAabb();
            if (!has) { box = a; has = true; } else box = box.Merge(a);
        }
        foreach (var c in n.GetChildren()) CollectLocal(c, inv, ref box, ref has);
    }

    bool GetAabb(Node3D n, out Aabb box)
    {
        bool has = false; box = new Aabb();
        Collect(n, ref box, ref has);
        return has;
    }

    // Ray vs AABB (slab method). Returns hit point or null.
    Vector3? RayAabb(Aabb box, Vector3 from, Vector3 dir)
    {
        float tmin = 0f, tmax = float.MaxValue;
        Vector3 mn = box.Position, mx = box.Position + box.Size;
        for (int i = 0; i < 3; i++)
        {
            float o = from[i], d = dir[i];
            if (Mathf.Abs(d) < 1e-8f)
            {
                if (o < mn[i] || o > mx[i]) return null;
            }
            else
            {
                float t1 = (mn[i] - o) / d;
                float t2 = (mx[i] - o) / d;
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                tmin = Mathf.Max(tmin, t1);
                tmax = Mathf.Min(tmax, t2);
                if (tmin > tmax) return null;
            }
        }
        return from + dir * tmin;
    }
    Placed PickObject(Vector2 mp)
    {
        Vector3 from = _cam.ProjectRayOrigin(mp);
        Vector3 dir = _cam.ProjectRayNormal(mp);
        Placed best = null; float bd = float.MaxValue;
        foreach (var o in _objs)
        {
            if (!GetAabb(o.Node, out Aabb a)) continue;
            var hit = RayAabb(a.Grow(0.2f), from, dir);
            if (hit.HasValue)
            {
                float d = (hit.Value - from).Length();
                if (d < bd) { bd = d; best = o; }
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ ghost / placing
    void SetMode(Mode m)
    {
        _mode = m; if (m != Mode.Stamp) ClearStamp();
        if (m != Mode.Place) ClearGhost();
        else
        {
            ClearGhost();
            _ghost = Instance(_ghostPath);
            if (_ghost != null) _root.AddChild(_ghost);
        }
        if (_modeLabel != null)
            _modeLabel.Text = m == Mode.Place ? "Mode: PLACE  (" + System.IO.Path.GetFileNameWithoutExtension(_ghostPath ?? "") + ")" : "Mode: Select";
    }

    void ClearGhost()
    {
        if (_ghost != null && IsInstanceValid(_ghost)) _ghost.QueueFree();
        _ghost = null;
    }

    void UpdateGhost()
    {
        if (_ghost == null || _looking) return;
        Vector2 mp = GetViewport().GetMousePosition();
        if (mp.X < PanelW) return;
        if (GroundHit(mp, out Vector3 p, null))
        {
            _ghost.Position = Snap(p);
            _ghost.RotationDegrees = new Vector3(0f, _ghostYaw, 0f);
            _ghost.Scale = Vector3.One * _ghostScale;
        }
    }

    void PlaceGhost()
    {
        if (_ghost == null) return;
        AddPlaced(_ghostPath, _ghost.Position, new Vector3(0f, _ghostYaw, 0f), Vector3.One * _ghostScale, _newSolid.ButtonPressed);
        Status("Placed. (" + _objs.Count + " objects)");
    }

    Placed AddPlaced(string path, Vector3 pos, Vector3 rotDeg, Vector3 scale, bool solid)
    {
        var node = Instance(path);
        if (node == null) { Status("Model nahi mila: " + path); return null; }
        _root.AddChild(node);
        node.Position = pos;
        node.RotationDegrees = rotDeg;
        node.Scale = scale;
        var p = new Placed { Node = node, Path = path };
        _objs.Add(p);
        if (solid) SetSolid(p, true);
        return p;
    }

    void SetSolid(Placed p, bool on)
    {
        if (on && p.Body == null)
        {
            bool has = false; Aabb box = new Aabb();
            CollectLocal(p.Node, p.Node.GlobalTransform.AffineInverse(), ref box, ref has);
            if (!has) return;
            Vector3 s = box.Size;
            s = new Vector3(Mathf.Max(s.X, 0.1f), Mathf.Max(s.Y, 0.1f), Mathf.Max(s.Z, 0.1f));
            var body = new StaticBody3D();
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = s }, Position = box.GetCenter() });
            p.Node.AddChild(body);
            p.Body = body;
        }
        else if (!on && p.Body != null)
        {
            p.Body.QueueFree();
            p.Body = null;
        }
    }

    // ------------------------------------------------------------------ selection / edits
    void Select(Placed p)
    {
        _sel = p;
        Refresh();
    }

    void Refresh()
    {
        if (_selLabel == null) return;
        _suppress = true;
        if (_sel == null)
        {
            _selLabel.Text = "(nothing selected)";
            _hl.Visible = false;
        }
        else
        {
            var n = _sel.Node;
            _selLabel.Text = System.IO.Path.GetFileNameWithoutExtension(_sel.Path);
            _px.Value = n.Position.X; _py.Value = n.Position.Y; _pz.Value = n.Position.Z;
            _rx.Value = n.RotationDegrees.X; _ry.Value = n.RotationDegrees.Y; _rz.Value = n.RotationDegrees.Z;
            _sc.Value = n.Scale.X;
            _solid.ButtonPressed = _sel.Body != null;
        }
        _suppress = false;
    }

    void ApplyFromSpins()
    {
        if (_suppress || _sel == null) return;
        var n = _sel.Node;
        n.Position = new Vector3((float)_px.Value, (float)_py.Value, (float)_pz.Value);
        n.RotationDegrees = new Vector3((float)_rx.Value, (float)_ry.Value, (float)_rz.Value);
        n.Scale = Vector3.One * (float)_sc.Value;
    }

    void UpdateHighlight()
    {
        if (_sel != null && IsInstanceValid(_sel.Node) && GetAabb(_sel.Node, out Aabb a))
        {
            _hl.Visible = true;
            _hl.GlobalPosition = a.GetCenter();
            _hl.Scale = a.Size + Vector3.One * 0.05f;
        }
        else _hl.Visible = false;
    }

    Vector3 RightVec() { return new Vector3(Mathf.Cos(_yaw), 0f, -Mathf.Sin(_yaw)); }
    Vector3 FwdVec() { return new Vector3(-Mathf.Sin(_yaw), 0f, -Mathf.Cos(_yaw)); }

    void Nudge(float right, float fwd, float up)
    {
        if (_sel == null) return;
        float step = (float)_stepMove.Value;
        _sel.Node.Position += (RightVec() * right + FwdVec() * fwd + Vector3.Up * up) * step;
        Refresh();
    }

    void RotateStep(bool negative)
    {
        float step = (float)_stepRot.Value;
        if (negative) step = -step;
        if (_mode == Mode.Stamp) { _stampYaw += step; return; } if (_mode == Mode.Place) { _ghostYaw += step; return; }
        if (_sel == null) return;
        _sel.Node.RotationDegrees += new Vector3(0f, step, 0f);
        Refresh();
    }

    void ScaleBy(float f)
    {
        if (_mode == Mode.Place) { _ghostScale = Mathf.Clamp(_ghostScale * f, 0.05f, 100f); return; }
        if (_sel == null) return;
        _sel.Node.Scale *= f;
        Refresh();
    }

    void SnapToGround()
    {
        if (_sel == null) return;
        var ex = new Godot.Collections.Array<Rid>();
        if (_sel.Body != null) ex.Add(_sel.Body.GetRid());
        Vector3 p = _sel.Node.GlobalPosition;
        var q = PhysicsRayQueryParameters3D.Create(p + new Vector3(0f, 200f, 0f), p + new Vector3(0f, -500f, 0f));
        q.Exclude = ex;
        var r = _sel.Node.GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (r.Count > 0)
        {
            _sel.Node.GlobalPosition = (Vector3)r["position"];
            Refresh();
        }
        else Status("Neeche zameen nahi mili.");
    }

    void Duplicate()
    {
        if (_sel == null) return;
        var o = _sel;
        float off = Mathf.Max(2f, (float)_stepMove.Value);
        var n = AddPlaced(o.Path, o.Node.Position + RightVec() * off, o.Node.RotationDegrees, o.Node.Scale, o.Body != null);
        if (n != null) Select(n);
    }

    void DeleteSel()
    {
        if (_sel == null) return;
        _objs.Remove(_sel);
        _sel.Node.QueueFree();
        _sel = null;
        _dragging = false;
        Refresh();
        Status("Deleted. (" + _objs.Count + " objects)");
    }

    // ------------------------------------------------------------------ save / load
    void SaveEdits()
    {
        var arr = new Godot.Collections.Array();
        foreach (var o in _objs)
        {
            var d = new Godot.Collections.Dictionary();
            d["path"] = o.Path;
            Vector3 p = o.Node.Position, r = o.Node.RotationDegrees, s = o.Node.Scale;
            d["pos"] = new Godot.Collections.Array { p.X, p.Y, p.Z };
            d["rot"] = new Godot.Collections.Array { r.X, r.Y, r.Z };
            d["scale"] = new Godot.Collections.Array { s.X, s.Y, s.Z };
            d["solid"] = o.Body != null;
            arr.Add(d);
        }
        string text = Json.Stringify(arr, "  ");
        if (WriteText(SaveRes, text)) Status("Saved " + _objs.Count + " objects -> world_edits.json");
        else if (WriteText(SaveUser, text)) Status("Saved (user folder): " + _objs.Count + " objects");
        else Status("SAVE FAIL - file likh nahi saka.");
    }

    bool WriteText(string path, string text)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (f == null) return false;
        f.StoreString(text);
        return true;
    }

    Vector3 V3(Godot.Collections.Array a)
    {
        return new Vector3(a[0].AsSingle(), a[1].AsSingle(), a[2].AsSingle());
    }

    void LoadEdits()
    {
        Select(null);
        foreach (var o in _objs) if (IsInstanceValid(o.Node)) o.Node.QueueFree();
        _objs.Clear();

        string file = FileAccess.FileExists(SaveRes) ? SaveRes : (FileAccess.FileExists(SaveUser) ? SaveUser : null);
        if (file == null) { Status("Koi saved file nahi."); return; }
        var v = Json.ParseString(FileAccess.GetFileAsString(file));
        if (v.VariantType != Variant.Type.Array) { Status("Saved file kharab hai."); return; }

        int n = 0;
        foreach (var item in v.AsGodotArray())
        {
            var d = item.AsGodotDictionary();
            if (!d.ContainsKey("path") || !d.ContainsKey("pos")) continue;
            bool solid = d.ContainsKey("solid") && d["solid"].AsBool();
            Vector3 rot = d.ContainsKey("rot") ? V3(d["rot"].AsGodotArray()) : Vector3.Zero;
            Vector3 sc = d.ContainsKey("scale") ? V3(d["scale"].AsGodotArray()) : Vector3.One;
            if (AddPlaced(d["path"].AsString(), V3(d["pos"].AsGodotArray()), rot, sc, solid) != null) n++;
        }
        Status("Loaded " + n + " objects.");
    }
}


