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