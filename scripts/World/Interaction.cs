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