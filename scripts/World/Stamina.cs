using Godot;

// change4 - stamina: sprinting, sword swings and holding the shield cost stamina.
// Hit 0 and you are "tired" (red bar): no sprint, no shield, no swing until it recovers a bit.
public partial class Stamina : Node
{
    public static Stamina Instance;

    // >>> EDIT THESE <<<
    public const float SprintDrain = 16f;     // per second while sprinting
    public const float BlockDrain = 6f;       // per second while the shield is raised
    public const float SwingCost = 14f;       // per sword swing
    const float MaxStamina = 100f;
    const float RegenPerSecond = 24f;
    const float RegenDelay = 0.9f;            // seconds after the last use before it starts refilling
    const float RecoverTo = 25f;              // after hitting 0 you must regain this much before acting again

    float _value = MaxStamina, _since = 99f;
    bool _tired;
    ProgressBar _bar;
    StyleBoxFlat _fill;

    public bool CanSprint => !_tired;
    public bool CanBlock => !_tired;

    public override void _Ready()
    {
        Instance = this;
        var layer = new CanvasLayer { Layer = 28 };
        AddChild(layer);
        _bar = new ProgressBar { Position = new Vector2(16, 59), Size = new Vector2(240, 6), MaxValue = MaxStamina, ShowPercentage = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.6f) });
        _fill = new StyleBoxFlat { BgColor = new Color(0.95f, 0.8f, 0.2f) };
        _bar.AddThemeStyleboxOverride("fill", _fill);
        layer.AddChild(_bar);
    }

    public override void _ExitTree() { if (Instance == this) Instance = null; }

    // one-off cost (a sword swing). false = too tired, do not do it.
    public bool TryUse(float cost)
    {
        if (_tired) return false;
        Spend(cost);
        return true;
    }

    // continuous cost (sprint, shield). Call every frame while it is happening.
    public void Drain(float perSecond, float d)
    {
        if (!_tired) Spend(perSecond * d);
    }

    void Spend(float amount)
    {
        _value = Mathf.Max(0f, _value - amount);
        _since = 0f;
        if (_value <= 0f) _tired = true;
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        _since += d;
        if (_since > RegenDelay) _value = Mathf.Min(MaxStamina, _value + RegenPerSecond * d * (_tired ? 0.7f : 1f));
        if (_tired && _value >= RecoverTo) _tired = false;
        _bar.Value = _value;
        _fill.BgColor = _tired ? new Color(0.85f, 0.25f, 0.2f) : new Color(0.95f, 0.8f, 0.2f);
    }
}
