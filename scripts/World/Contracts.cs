using Godot;

// change7 - CONTRACTS: a second quest line. At the Quest Board: [5] take the next contract, [6] drop it.
// Contracts rotate: delivery -> captain -> purge. The reward is paid at once when you finish.
public partial class Contracts : Node
{
    public static Contracts Instance;

    // >>> EDIT THESE <<<
    const int DeliverReward = 70;      // doubled when the tribe is hostile to you
    const int DeliverStanding = 8;     // standing gained with that tribe
    const float ArriveRadius = 6f;     // metres from the camp flag
    const int CaptainReward = 120;
    const int PurgeReward = 80;
    const int PurgeKills = 5;
    const string SavePath = "user://kus2_contracts.cfg";

    enum Kind { None, Deliver, Captain, Purge }

    Kind _kind = Kind.None;
    int _tribe, _kills, _next, _done, _reward;
    CharacterBody3D _hero;
    double _t;

    public static string MenuLine() => Instance == null ? "" : Instance.Menu();
    public static string HudLine() => Instance == null ? "" : Instance.Hud();
    public static void OnBanditKilled() => Instance?.Killed();
    public static void OnCaptainKilled() => Instance?.CaptainDown();
    public static void Take() => Instance?.TakeContract();
    public static void Abandon() => Instance?.Drop();

    public override void _Ready() { Instance = this; Load(); }
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    static void Toast(string t) => Interaction.Instance?.ShowToast(t, 3f);

    void Load()
    {
        var c = new ConfigFile();
        if (c.Load(SavePath) != Error.Ok) return;
        int Get(string k) => (int)c.GetValue("c", k, 0);
        _kind = (Kind)Mathf.Clamp(Get("kind"), 0, 3);
        _tribe = Mathf.Clamp(Get("tribe"), 0, Factions.Count - 1);
        _kills = Get("kills"); _next = Get("next"); _done = Get("done"); _reward = Get("reward");
    }

    void Save()
    {
        var c = new ConfigFile();
        c.SetValue("c", "kind", (int)_kind); c.SetValue("c", "tribe", _tribe); c.SetValue("c", "kills", _kills);
        c.SetValue("c", "next", _next); c.SetValue("c", "done", _done); c.SetValue("c", "reward", _reward);
        c.Save(SavePath);
    }

    CharacterBody3D Hero()
    {
        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        return _hero;
    }

    string Dist()
    {
        var camp = TribeSystem.Instance?.CampPosition(_tribe);
        var hero = Hero();
        if (camp == null || hero == null) return "";
        return "  " + Mathf.RoundToInt(hero.GlobalPosition.DistanceTo(camp.Value)) + " m";
    }

    string Short()
    {
        switch (_kind)
        {
            case Kind.Deliver: return "deliver the parcel to the " + Factions.Names[_tribe] + " camp" + Dist();
            case Kind.Captain: return "slay the bandit CAPTAIN";
            case Kind.Purge: return "defeat bandits  " + _kills + " / " + PurgeKills;
            default: return "";
        }
    }

    string Menu()
    {
        string c = _kind == Kind.None ? "take a contract (delivery / captain / purge)  [" + _done + " done]" : Short() + "  (" + _reward + " coins)";
        return "\n  [5]  Contract: " + c + "\n  [6]  Drop contract";
    }

    string Hud() => _kind == Kind.None ? "" : "\nContract: " + Short();

    void TakeContract()
    {
        if (_kind != Kind.None) { Toast("Contract running: " + Short()); return; }
        _kind = (Kind)(1 + _next % 3);
        _next++;
        _kills = 0;
        switch (_kind)
        {
            case Kind.Deliver:
                _tribe = (int)(GD.Randi() % (uint)Factions.Count);
                bool hostile = Factions.HostileToPlayer(_tribe);
                _reward = DeliverReward * (hostile ? 2 : 1);
                Toast("Deliver the parcel to the " + Factions.Names[_tribe] + " camp" + (hostile ? " - they are hostile, reward doubled!" : ""));
                break;
            case Kind.Captain:
                _reward = CaptainReward;
                Toast("Contract: slay the bandit captain at the camp");
                break;
            default:
                _reward = PurgeReward;
                Toast("Contract: defeat " + PurgeKills + " bandits");
                break;
        }
        Save();
    }

    void Drop()
    {
        if (_kind == Kind.None) return;
        _kind = Kind.None;
        Toast("Contract dropped");
        Save();
    }

    void Complete()
    {
        int r = _reward;
        _kind = Kind.None;
        _done++;
        Progress.Instance?.AddCoins(r);
        Toast("Contract complete!  +" + r + " coins");
        Save();
    }

    void Killed()
    {
        if (_kind != Kind.Purge) return;
        _kills++;
        Save();
        if (_kills >= PurgeKills) Complete();
    }

    void CaptainDown()
    {
        if (_kind == Kind.Captain) Complete();
    }

    public override void _Process(double delta)
    {
        if (_kind != Kind.Deliver) return;
        _t -= delta;
        if (_t > 0.0) return;
        _t = 0.25;
        var camp = TribeSystem.Instance?.CampPosition(_tribe);
        var hero = Hero();
        if (camp == null || hero == null) return;
        var to = hero.GlobalPosition - camp.Value;
        if (new Vector2(to.X, to.Z).Length() > ArriveRadius) return;
        Factions.Add(_tribe, DeliverStanding);
        Complete();
    }
}
