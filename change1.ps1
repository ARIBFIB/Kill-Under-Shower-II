# =====================================================================
# change2.ps1  -  STEP 1 : "Press E" system + Sword/Shield pickup
# Kill Under Shower II - Knight feature
#
# Adds (new files):
#   scripts\World\Interaction.cs   - one Press-E system for the whole game
#   scripts\World\GearKit.cs       - loads Sword/Shield models, fits them into the hand
#   scripts\World\PlayerGear.cs    - pickup, equip, centre dot
#   scripts\World\WeaponStand.cs   - table with Sword + Shield near the spawn point
#   scripts\World\KnightFeature.cs - starts the above
# Changes (1 line):
#   scripts\Main.cs                - adds KnightFeature
# Backup:  _backup\knight_step1_<time>\   (auto restore if the build fails)
# Usage:   powershell -ExecutionPolicy Bypass -File .\change2.ps1
#          add -SkipBuild if you only want to write the files
# =====================================================================
param([switch]$SkipBuild)

$ErrorActionPreference = 'Continue'

$root = $PSScriptRoot
if (-not $root) { $root = (Get-Location).Path }
if (-not (Test-Path (Join-Path $root 'project.godot'))) {
    Write-Host "ERROR: project.godot not found in $root" -ForegroundColor Red
    exit 1
}
$mainCs = Join-Path $root 'scripts\Main.cs'
if (-not (Test-Path $mainCs)) {
    Write-Host "ERROR: scripts\Main.cs not found" -ForegroundColor Red
    exit 1
}
Write-Host "Project root: $root" -ForegroundColor Cyan

function Write-Utf8([string]$path, [string]$text) {
    $dir = Split-Path $path -Parent
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    [System.IO.File]::WriteAllText($path, $text, (New-Object System.Text.UTF8Encoding($false)))
}

# ---------------------------------------------------------------------
# C# sources
# ---------------------------------------------------------------------
$src_Interaction = @'
using Godot;
using System;
using System.Collections.Generic;

// change2 (knight step 1) - ONE "Press E" system for the whole game.
// Anything usable registers an Entry. The nearest available entry shows a prompt, E uses it.
public partial class Interaction : Node
{
    public static Interaction Instance;
    public static bool Locked;   // set to true while a menu is open (later steps)

    public class Entry
    {
        public Func<Vector3> Position;   // where the thing is (world)
        public Func<string> Prompt;      // text after "Press E - ", null or "" = not available now
        public Action OnUse;
        public float Range = 2.4f;
    }

    static readonly List<Entry> Entries = new List<Entry>();
    public static void Register(Entry e) { if (e != null && !Entries.Contains(e)) Entries.Add(e); }
    public static void Unregister(Entry e) { if (e != null) Entries.Remove(e); }

    CharacterBody3D _hero;
    Node _tpp;
    Panel _panel;
    Label _label;
    Label _toast;
    Entry _current;
    string _currentText;
    double _findTimer, _toastTime;

    public override void _Ready()
    {
        Instance = this;
        BuildUi();
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        Entries.Clear();
        Locked = false;
    }

    public void ShowToast(string text, float seconds = 2.2f)
    {
        if (_toast == null) return;
        _toast.Text = text;
        _toastTime = seconds;
    }

    void BuildUi()
    {
        var layer = new CanvasLayer { Layer = 40 };
        AddChild(layer);

        _panel = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(0.06f, 0.06f, 0.09f, 0.78f),
            BorderColor = new Color(0.92f, 0.76f, 0.35f)
        };
        sb.SetBorderWidthAll(2);
        sb.SetCornerRadiusAll(8);
        _panel.AddThemeStyleboxOverride("panel", sb);
        _label = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _label.AddThemeFontSizeOverride("font_size", 22);
        _panel.AddChild(_label);
        layer.AddChild(_panel);

        _toast = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(600, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        _toast.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.5f));
        _toast.AddThemeColorOverride("font_outline_color", Colors.Black);
        _toast.AddThemeConstantOverride("outline_size", 8);
        _toast.AddThemeFontSizeOverride("font_size", 24);
        layer.AddChild(_toast);
    }

    void FindHero(float d)
    {
        if (_hero != null && IsInstanceValid(_hero)) return;
        _hero = null;
        _findTimer -= d;
        if (_findTimer > 0) return;
        _findTimer = 0.5;
        _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        _tpp = GetTree().Root.GetNodeOrNull("ThirdPersonPlayer");
    }

    bool CanInteract()
    {
        if (Locked) return false;
        if (Input.MouseMode != Input.MouseModeEnum.Captured) return false;       // menu / map / editor open
        if (_tpp != null && !_tpp.IsPhysicsProcessing()) return false;           // riding a horse
        return true;
    }

    void PickNearest()
    {
        var hp = _hero.GlobalPosition;
        float bestD = float.MaxValue;
        foreach (var e in Entries)
        {
            if (e.Prompt == null || e.Position == null) continue;
            string p = e.Prompt();
            if (string.IsNullOrEmpty(p)) continue;
            var ep = e.Position();
            float dx = hp.X - ep.X, dz = hp.Z - ep.Z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist > e.Range || Mathf.Abs(hp.Y - ep.Y) > 3f) continue;
            if (dist < bestD) { bestD = dist; _current = e; _currentText = p; }
        }
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        var size = GetViewport().GetVisibleRect().Size;

        if (_toastTime > 0) _toastTime -= d;
        _toast.Visible = _toastTime > 0;
        _toast.Position = new Vector2(size.X * 0.5f - 300f, size.Y * 0.14f);

        FindHero(d);
        _current = null;
        _currentText = null;
        if (_hero != null && CanInteract()) PickNearest();

        if (_current == null) { _panel.Visible = false; return; }
        _label.Text = "Press E - " + _currentText;
        var ms = _label.GetMinimumSize();
        _panel.Size = new Vector2(ms.X + 44f, 46f);
        _label.Position = Vector2.Zero;
        _label.Size = _panel.Size;
        _panel.Position = new Vector2(size.X * 0.5f - _panel.Size.X * 0.5f, size.Y - 150f);
        _panel.Visible = true;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey k && k.Pressed && !k.Echo && k.PhysicalKeycode == Key.E)
        {
            if (_current == null || !CanInteract()) return;
            var use = _current.OnUse;
            GetViewport().SetInputAsHandled();
            if (use != null) use();
        }
    }
}
'@

$src_GearKit = @'
using Godot;
using System.Collections.Generic;

// change2 (knight step 1) - helper: loads the Knight Medieval Pack models and fits them
// on a display table or into the hero's hand.
public static class GearKit
{
    public const string Pack = "res://assets/knight_gear/";

    public class Part
    {
        public Node3D Node;     // the loaded model (not in the tree yet)
        public Aabb Box;        // bounds in the model's own space
        public int L, M, S;     // axis index of longest / middle / shortest side (0=X,1=Y,2=Z)
    }

    public static void Log(string m)
    {
        GD.Print("[Gear] " + m);
        try
        {
            var p = ProjectSettings.GlobalizePath("res://Output/Logs/gear.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            System.IO.File.AppendAllText(p, m + "\n");
        }
        catch { }
    }

    static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        if (n is MeshInstance3D mi) yield return mi;
        foreach (var c in n.GetChildren())
            foreach (var x in Meshes(c)) yield return x;
    }

    static Transform3D Chain(Node n, Node root)
    {
        var t = Transform3D.Identity;
        while (n != null && n != root)
        {
            if (n is Node3D n3) t = n3.Transform * t;
            n = n.GetParent();
        }
        return t;
    }

    public static Part Load(string rel, string texRel)
    {
        string path = Pack + rel;
        if (!ResourceLoader.Exists(path)) { Log("missing " + path); return null; }
        var res = GD.Load(path);
        Node3D node;
        if (res is PackedScene ps) node = ps.Instantiate() as Node3D;
        else if (res is Mesh m) node = new MeshInstance3D { Mesh = m, Name = "GearMesh" };
        else { Log("cannot load " + path); return null; }
        if (node == null) return null;

        var mat = new StandardMaterial3D { Roughness = 0.7f };
        string tp = Pack + texRel;
        if (ResourceLoader.Exists(tp)) mat.AlbedoTexture = GD.Load<Texture2D>(tp);
        foreach (var mi in Meshes(node)) mi.MaterialOverride = mat;

        bool has = false;
        Aabb box = new Aabb();
        foreach (var mi in Meshes(node))
        {
            var a = Chain(mi, node) * mi.GetAabb();
            box = has ? box.Merge(a) : a;
            has = true;
        }
        if (!has) { Log("no mesh in " + path); node.Free(); return null; }

        var s = box.Size;
        int[] idx = { 0, 1, 2 };
        System.Array.Sort(idx, (a, b) => s[b].CompareTo(s[a]));
        return new Part { Node = node, Box = box, L = idx[0], M = idx[1], S = idx[2] };
    }

    // Basis that maps the model's longest axis to longDir and its shortest axis to normalDir
    public static Basis AxesBasis(Part p, Vector3 longDir, Vector3 normalDir)
    {
        Vector3 l = longDir.Normalized();
        Vector3 n = (normalDir - l * normalDir.Dot(l)).Normalized();
        var cols = new Vector3[3];
        cols[p.L] = l;
        cols[p.S] = n;
        cols[p.M] = n.Cross(l);
        var b = new Basis(cols[0], cols[1], cols[2]);
        if (b.Determinant() < 0f)
        {
            cols[p.M] = -cols[p.M];
            b = new Basis(cols[0], cols[1], cols[2]);
        }
        return b;
    }

    // true = the handle (crossguard is the widest part) is at the low end of the longest axis
    public static bool DetectHandleAtMin(Part p)
    {
        const int N = 12;
        var lo = new float[N];
        var hi = new float[N];
        for (int i = 0; i < N; i++) { lo[i] = float.MaxValue; hi[i] = float.MinValue; }
        float start = p.Box.Position[p.L];
        float len = Mathf.Max(0.0001f, p.Box.Size[p.L]);
        int count = 0;
        foreach (var mi in Meshes(p.Node))
        {
            if (mi.Mesh == null) continue;
            var t = Chain(mi, p.Node);
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var arr = mi.Mesh.SurfaceGetArrays(s);
                var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                foreach (var v0 in verts)
                {
                    var v = t * v0;
                    int b = Mathf.Clamp((int)((v[p.L] - start) / len * N), 0, N - 1);
                    float w = v[p.M];
                    if (w < lo[b]) lo[b] = w;
                    if (w > hi[b]) hi[b] = w;
                    count++;
                }
            }
        }
        if (count < 30) return true;
        int widest = 0;
        float best = -1f;
        for (int i = 0; i < N; i++)
        {
            if (hi[i] < lo[i]) continue;
            float w = hi[i] - lo[i];
            if (w > best) { best = w; widest = i; }
        }
        return widest < N / 2;
    }

    // Model centred at the origin, scaled so its longest side = length, rotated by AxesBasis
    public static Node3D Display(Part part, float length, Vector3 longDir, Vector3 normalDir)
    {
        var root = new Node3D { Name = "Display" };
        float sc = length / Mathf.Max(0.0001f, part.Box.Size[part.L]);
        part.Node.Scale = Vector3.One * sc;
        part.Node.Position = -part.Box.GetCenter() * sc;
        root.AddChild(part.Node);
        root.Basis = AxesBasis(part, longDir, normalDir);
        return root;
    }

    // Puts the model in the hand of the character.
    //   farDirChar  : direction (character space: +Z forward, +Y up, -X right) the far end (blade tip / shield top) points to
    //   normalChar  : direction of the thin side (flat of the blade / outer face of the shield)
    //   grip        : 0..1, where the hand holds the model, measured from the handle end
    //   handleAtMin : which end of the longest axis is the handle
    // The hold orientation is measured from the CURRENT pose (so call it while the hero stands still).
    public static Node3D Hold(Skeleton3D sk, Node3D visual, string handBone, string midBone, Part part,
                              Vector3 farDirChar, Vector3 normalChar, float length, float grip, bool handleAtMin,
                              Vector3 offsetChar, float rollDeg, string name)
    {
        int hi = sk.FindBone(handBone);
        if (hi < 0) { Log("bone not found: " + handBone); return null; }
        int mi = midBone != null ? sk.FindBone(midBone) : -1;

        var att = new BoneAttachment3D { Name = name + "Attach" };
        sk.AddChild(att);
        att.BoneName = handBone;

        var skT = sk.GlobalTransform;
        var handG = skT * sk.GetBoneGlobalPose(hi);
        Vector3 palm = handG.Origin;
        if (mi >= 0) palm = (handG.Origin + (skT * sk.GetBoneGlobalPose(mi)).Origin) * 0.5f;

        var sc = handG.Basis.Scale;
        var fix = new Node3D { Name = "ScaleFix", Scale = new Vector3(1f / sc.X, 1f / sc.Y, 1f / sc.Z) };
        att.AddChild(fix);

        var handRot = handG.Basis.Orthonormalized();
        var charRot = visual.GlobalTransform.Basis.Orthonormalized();
        var inv = handRot.Inverse();

        Vector3 n = normalChar.Normalized();
        Vector3 d = farDirChar.Normalized();
        d = (d - n * d.Dot(n)).Normalized();
        if (Mathf.Abs(rollDeg) > 0.01f) d = d.Rotated(n, Mathf.DegToRad(rollDeg));
        if (!handleAtMin) d = -d;

        var root = new Node3D { Name = name };
        fix.AddChild(root);
        root.Basis = inv * charRot * AxesBasis(part, d, n);
        root.Position = inv * (palm - handG.Origin + charRot * offsetChar);

        float k = length / Mathf.Max(0.0001f, part.Box.Size[part.L]);
        float lo = part.Box.Position[part.L];
        float len = part.Box.Size[part.L];
        float gripL = handleAtMin ? lo + grip * len : lo + (1f - grip) * len;
        Vector3 gp = part.Box.GetCenter();
        gp[part.L] = gripL;
        part.Node.Scale = Vector3.One * k;
        part.Node.Position = -gp * k;
        root.AddChild(part.Node);

        Log("held " + name + " on " + handBone + " (skeleton scale " + sc + ")");
        return root;
    }
}
'@

$src_PlayerGear = @'
using Godot;
using System;

// change2 (knight step 1) - what the hero carries.
// Step 1: pick up Sword / Shield -> they appear in the hands. Centre dot while the Sword is in hand.
// Step 2 will add the Inventory (equip / unequip / drop).
public partial class PlayerGear : Node
{
    public static PlayerGear Instance;

    // >>> TUNE THESE if the Sword / Shield sits wrongly in the hand <<<
    // character space: +Z = forward, +Y = up, -X = the character's right side
    const float SwordLength = 1.05f;       // metres
    const float SwordGrip = 0.18f;         // where the hand holds the sword, 0 = pommel, 1 = tip
    static readonly Vector3 SwordDirChar = new Vector3(0f, 0.75f, 0.66f);   // direction the blade points
    static readonly Vector3 SwordFlatChar = new Vector3(1f, 0f, 0f);        // flat of the blade faces sideways
    static readonly bool SwordFlip = false;                                  // true = swap which end is held
    const float ShieldSize = 0.75f;        // metres
    static readonly Vector3 ShieldUpChar = new Vector3(0f, 1f, 0f);
    static readonly Vector3 ShieldFaceChar = new Vector3(0f, 0f, 1f);        // outer face looks forward
    static readonly Vector3 ShieldOffsetChar = new Vector3(0.05f, 0f, 0.12f);
    const float ShieldRollDeg = 0f;        // turn the shield in its own plane (try 90)
    static readonly bool ShieldFlipFace = false;                             // true = turn the shield around

    public bool HasSword { get; private set; }
    public bool HasShield { get; private set; }
    public bool SwordEquipped { get; private set; }
    public bool ShieldEquipped { get; private set; }
    public event Action Changed;

    CharacterBody3D _hero;
    Node3D _swordNode, _shieldNode;
    bool _pendSword, _pendShield;
    float _still;
    Panel _dot;

    public override void _Ready()
    {
        Instance = this;
        BuildDot();
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------ public API
    public bool GiveSword()
    {
        if (HasSword) return false;
        if (FindSkeleton() == null)
        {
            if (Interaction.Instance != null) Interaction.Instance.ShowToast("Cannot hold the Sword right now");
            return false;
        }
        HasSword = true;
        _pendSword = true;
        if (Changed != null) Changed();
        return true;
    }

    public bool GiveShield()
    {
        if (HasShield) return false;
        if (FindSkeleton() == null)
        {
            if (Interaction.Instance != null) Interaction.Instance.ShowToast("Cannot hold the Shield right now");
            return false;
        }
        HasShield = true;
        _pendShield = true;
        if (Changed != null) Changed();
        return true;
    }

    // ------------------------------------------------------------ helpers
    CharacterBody3D Hero()
    {
        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        return _hero;
    }

    Skeleton3D FindSkeleton()
    {
        var hero = Hero();
        if (hero == null) return null;
        var vis = hero.GetNodeOrNull<Node3D>("Visual");
        if (vis == null) return null;
        var l = vis.FindChildren("*", "Skeleton3D", true, false);
        return l.Count > 0 ? l[0] as Skeleton3D : null;
    }

    void BuildDot()
    {
        var layer = new CanvasLayer { Layer = 30 };
        AddChild(layer);
        _dot = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _dot.AnchorLeft = 0.5f; _dot.AnchorRight = 0.5f;
        _dot.AnchorTop = 0.5f; _dot.AnchorBottom = 0.5f;
        _dot.OffsetLeft = -4; _dot.OffsetRight = 4;
        _dot.OffsetTop = -4; _dot.OffsetBottom = 4;
        var sb = new StyleBoxFlat
        {
            BgColor = new Color(1f, 1f, 1f, 0.95f),
            BorderColor = new Color(0f, 0f, 0f, 0.9f)
        };
        sb.SetCornerRadiusAll(4);
        sb.SetBorderWidthAll(1);
        _dot.AddThemeStyleboxOverride("panel", sb);
        layer.AddChild(_dot);
    }

    // ------------------------------------------------------------ loop
    public override void _Process(double delta)
    {
        _dot.Visible = SwordEquipped && Input.MouseMode == Input.MouseModeEnum.Captured && !Interaction.Locked;

        if (!_pendSword && !_pendShield) return;
        var hero = Hero();
        if (hero == null) return;

        // wait until the hero stands still, so the hand pose is the relaxed idle pose
        float hv = new Vector2(hero.Velocity.X, hero.Velocity.Z).Length();
        if (hv < 0.3f && hero.IsOnFloor()) _still += (float)delta; else _still = 0f;
        if (_still < 0.4f) return;

        if (_pendSword) { _pendSword = false; AttachSword(); }
        if (_pendShield) { _pendShield = false; AttachShield(); }
    }

    // ------------------------------------------------------------ attach
    void AttachSword()
    {
        var hero = Hero();
        var vis = hero != null ? hero.GetNodeOrNull<Node3D>("Visual") : null;
        var sk = FindSkeleton();
        var part = GearKit.Load("Sword.Asset/Sword.obj", "Sword.Asset/Sword.png");
        if (vis == null || sk == null || part == null)
        {
            GearKit.Log("sword: cannot attach (visual / skeleton / model missing)");
            return;
        }
        bool handleMin = GearKit.DetectHandleAtMin(part);
        if (SwordFlip) handleMin = !handleMin;
        GearKit.Log("sword axes L=" + part.L + " M=" + part.M + " S=" + part.S + " size=" + part.Box.Size + " handleAtMin=" + handleMin);
        _swordNode = GearKit.Hold(sk, vis, "RightHand", "RightHandMiddle1", part,
            SwordDirChar, SwordFlatChar, SwordLength, SwordGrip, handleMin, Vector3.Zero, 0f, "HeldSword");
        SwordEquipped = _swordNode != null;
        if (Changed != null) Changed();
    }

    void AttachShield()
    {
        var hero = Hero();
        var vis = hero != null ? hero.GetNodeOrNull<Node3D>("Visual") : null;
        var sk = FindSkeleton();
        var part = GearKit.Load("Shield.Asset/Shield.obj", "Shield.Asset/Shield.png");
        if (vis == null || sk == null || part == null)
        {
            GearKit.Log("shield: cannot attach (visual / skeleton / model missing)");
            return;
        }
        Vector3 face = ShieldFlipFace ? -ShieldFaceChar : ShieldFaceChar;
        GearKit.Log("shield axes L=" + part.L + " M=" + part.M + " S=" + part.S + " size=" + part.Box.Size);
        _shieldNode = GearKit.Hold(sk, vis, "LeftHand", "LeftHandMiddle1", part,
            ShieldUpChar, face, ShieldSize, 0.5f, true, ShieldOffsetChar, ShieldRollDeg, "HeldShield");
        ShieldEquipped = _shieldNode != null;
        if (Changed != null) Changed();
    }
}
'@

$src_WeaponStand = @'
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
        if (Interaction.Instance != null) Interaction.Instance.ShowToast("Picked up Sword");
    }

    void PickShield()
    {
        if (PlayerGear.Instance == null || !PlayerGear.Instance.GiveShield()) return;
        if (_shieldDisplay != null) _shieldDisplay.QueueFree();
        _shieldDisplay = null;
        if (Interaction.Instance != null) Interaction.Instance.ShowToast("Picked up Shield");
    }
}
'@

$src_KnightFeature = @'
using Godot;

// change2 (knight step 1) - starts the knight feature. Later steps add more children here.
public partial class KnightFeature : Node
{
    public override void _Ready()
    {
        AddChild(new Interaction { Name = "Interaction" });
        AddChild(new PlayerGear { Name = "PlayerGear" });
        AddChild(new WeaponStand { Name = "WeaponStand" });
    }
}
'@

# ---------------------------------------------------------------------
# Backup
# ---------------------------------------------------------------------
$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$bk = Join-Path $root "_backup\knight_step1_$stamp"
New-Item -ItemType Directory -Force -Path $bk | Out-Null

$newFiles = [ordered]@{
    'scripts\World\Interaction.cs'   = $src_Interaction
    'scripts\World\GearKit.cs'       = $src_GearKit
    'scripts\World\PlayerGear.cs'    = $src_PlayerGear
    'scripts\World\WeaponStand.cs'   = $src_WeaponStand
    'scripts\World\KnightFeature.cs' = $src_KnightFeature
}

Copy-Item $mainCs (Join-Path $bk 'Main.cs.bak') -Force
$existedBefore = @{}
foreach ($rel in $newFiles.Keys) {
    $full = Join-Path $root $rel
    if (Test-Path $full) {
        $existedBefore[$rel] = $true
        Copy-Item $full (Join-Path $bk (($rel -replace '\\', '_') + '.bak')) -Force
    }
}
Write-Host "Backup: $bk" -ForegroundColor Cyan

function Restore-All {
    Write-Host "Restoring the previous state..." -ForegroundColor Yellow
    Copy-Item (Join-Path $bk 'Main.cs.bak') $mainCs -Force
    foreach ($rel in $newFiles.Keys) {
        $full = Join-Path $root $rel
        $b = Join-Path $bk (($rel -replace '\\', '_') + '.bak')
        if ($existedBefore.ContainsKey($rel)) { Copy-Item $b $full -Force }
        elseif (Test-Path $full) { Remove-Item $full -Force }
    }
    Write-Host "Restored. Nothing was changed." -ForegroundColor Yellow
}

# ---------------------------------------------------------------------
# Write new files
# ---------------------------------------------------------------------
foreach ($rel in $newFiles.Keys) {
    Write-Utf8 (Join-Path $root $rel) $newFiles[$rel]
    Write-Host ("  wrote " + $rel) -ForegroundColor Green
}

# ---------------------------------------------------------------------
# Patch Main.cs (one line)
# ---------------------------------------------------------------------
$txt = [System.IO.File]::ReadAllText($mainCs)
if ($txt.Contains('KnightFeature')) {
    Write-Host "  Main.cs already has KnightFeature (skipped)" -ForegroundColor Yellow
} else {
    $anchor = 'AddChild(new HorseHerd { Name = "Herd" });'
    if (-not $txt.Contains($anchor)) {
        Write-Host "ERROR: anchor line not found in Main.cs (it was edited?)" -ForegroundColor Red
        Restore-All
        exit 1
    }
    $nl = "`n"
    if ($txt.Contains("`r`n")) { $nl = "`r`n" }
    $txt = $txt.Replace($anchor, $anchor + $nl + '        AddChild(new KnightFeature { Name = "KnightFeature" });')
    [System.IO.File]::WriteAllText($mainCs, $txt, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "  patched scripts\Main.cs" -ForegroundColor Green
}

# ---------------------------------------------------------------------
# Build check
# ---------------------------------------------------------------------
if ($SkipBuild) {
    Write-Host "Build skipped (-SkipBuild). Open the game / Godot to compile." -ForegroundColor Yellow
} else {
    $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        Write-Host "dotnet not found - build check skipped. Files are written; Godot will compile them." -ForegroundColor Yellow
    } else {
        $csproj = Join-Path $root 'KillUnderShowerII.csproj'
        Write-Host "Building (dotnet build)..." -ForegroundColor Cyan
        $out = & dotnet build $csproj --nologo -v q 2>&1
        $code = $LASTEXITCODE
        if ($code -ne 0) {
            Write-Host "BUILD FAILED:" -ForegroundColor Red
            $out | Select-String -Pattern ': error ' | Select-Object -First 20 | ForEach-Object { Write-Host $_.Line }
            $logFile = Join-Path $root 'Output\Logs\change2_build.txt'
            New-Item -ItemType Directory -Force -Path (Split-Path $logFile -Parent) | Out-Null
            $out | Out-File -FilePath $logFile -Encoding utf8
            Write-Host "Full build log: $logFile" -ForegroundColor Yellow
            Restore-All
            exit 1
        }
        Write-Host "Build OK." -ForegroundColor Green
    }
}

Write-Host ""
Write-Host "STEP 1 DONE." -ForegroundColor Green
Write-Host "Now run the game (play.ps1). Walk ~4 m from where you spawn: a table 'KNIGHT GEAR' with a Sword and a Shield."
Write-Host "Go near it -> 'Press E - Pick up Sword' -> press E -> stand still for a moment -> the Sword appears in your right hand."
Write-Host "Log: Output\Logs\gear.log"