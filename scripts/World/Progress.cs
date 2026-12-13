using Godot;

// change3 - coins, potions, upgrades, bandit quest. Saved to user://kus2_progress.cfg
public partial class Progress : Node3D
{
    public static Progress Instance;

    // >>> EDIT THESE <<<
    const int QuestKills = 3;
    const int QuestReward = 60;
    const int PotionPrice = 20;
    const int PotionHeal = 45;
    const int SwordPrice = 50;          // x level
    const int ArmorPrice = 60;          // x level
    const int MaxLevel = 3;
    const int DamagePerSwordLevel = 6;
    const float ArmorPerLevel = 0.15f;  // part of damage removed per level
    const string SavePath = "user://kus2_progress.cfg";

    int _coins, _potions, _sword, _armor, _quest, _kills, _done;   // _quest: 0 none, 1 active, 2 reward ready

    public static int SwordBonus => Instance == null ? 0 : Instance._sword * DamagePerSwordLevel;
    public static float DamageTaken => Instance == null ? 1f : 1f - Instance._armor * ArmorPerLevel;

    public override void _Ready() { Instance = this; Load(); }
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    void Load()
    {
        var c = new ConfigFile();
        if (c.Load(SavePath) != Error.Ok) return;
        int Get(string k) => (int)c.GetValue("p", k, 0);
        _coins = Get("coins"); _potions = Get("potions"); _sword = Get("sword"); _armor = Get("armor");
        _quest = Get("quest"); _kills = Get("kills"); _done = Get("done");
    }

    void Save()
    {
        var c = new ConfigFile();
        c.SetValue("p", "coins", _coins); c.SetValue("p", "potions", _potions);
        c.SetValue("p", "sword", _sword); c.SetValue("p", "armor", _armor);
        c.SetValue("p", "quest", _quest); c.SetValue("p", "kills", _kills); c.SetValue("p", "done", _done);
        c.Save(SavePath);
    }

    static void Toast(string t) => Interaction.Instance?.ShowToast(t);

    public string HudText
    {
        get
        {
            string q = _quest == 0 ? "Quest: visit the QUEST BOARD in the village"
                     : _quest == 1 ? "Quest: defeat bandits  " + _kills + " / " + QuestKills
                     : "Quest done! Return to the QUEST BOARD";
            return "Coins " + _coins + "    Potions " + _potions + "  [H]\n" + q + Contracts.HudLine();
        }
    }

    public void OnBanditKilled(Vector3 at)
    {
        AddChild(new CoinDrop { Position = at, Value = (int)GD.RandRange(8, 15) });
        Contracts.OnBanditKilled();   // change7
        if (_quest == 1 && ++_kills >= QuestKills) { _quest = 2; Toast("Quest complete - return to the board"); Sfx.Play("quest"); }
        Save();
    }

    public void AddCoins(int n) { Sfx.Play("coin"); _coins += n; Toast("+" + n + " coins"); Save(); }

    // change3-spend: used by the tribes (recruit, gifts, alliance)
    public int Coins => _coins;
    public int LoseCoinsPercent(float part)   // change6: death penalty, returns how many coins were lost
    {
        int lost = Mathf.FloorToInt(_coins * Mathf.Clamp(part, 0f, 1f));
        if (lost <= 0) return 0;
        _coins -= lost;
        Save();
        return lost;
    }
    public bool TrySpend(int price) { if (!Pay(price)) return false; Save(); return true; }

    public void TakeOrClaimQuest()
    {
        if (_quest == 0) { _quest = 1; _kills = 0; Toast("Quest taken: defeat " + QuestKills + " bandits"); }
        else if (_quest == 1) Toast("Bandits left: " + (QuestKills - _kills));
        else { _quest = 0; _done++; _coins += QuestReward; Sfx.Play("quest"); Toast("Reward: " + QuestReward + " coins"); }
        Save();
    }

    bool Pay(int price)
    {
        if (_coins < price) { Toast("Not enough coins (need " + price + ")"); return false; }
        _coins -= price; Sfx.Play("buy");
        return true;
    }

    public void BuyPotion() { if (Pay(PotionPrice)) { _potions++; Toast("Potion bought"); Save(); } }

    public void UpgradeSword()
    {
        if (_sword >= MaxLevel) { Toast("Sword is at max level"); return; }
        if (Pay(SwordPrice * (_sword + 1))) { _sword++; Toast("Sword level " + _sword); Save(); }
    }

    public void UpgradeArmor()
    {
        if (_armor >= MaxLevel) { Toast("Armor is at max level"); return; }
        if (Pay(ArmorPrice * (_armor + 1))) { _armor++; Toast("Armor level " + _armor); Save(); }
    }

    public string MenuText()
    {
        string quest = _quest == 0 ? "Take quest: defeat " + QuestKills + " bandits (" + QuestReward + " coins)"
                     : _quest == 1 ? "Quest running " + _kills + " / " + QuestKills : "CLAIM REWARD (" + QuestReward + " coins)";
        string sword = _sword >= MaxLevel ? "max" : (SwordPrice * (_sword + 1)) + " coins";
        string armor = _armor >= MaxLevel ? "max" : (ArmorPrice * (_armor + 1)) + " coins";
        return "  QUEST BOARD          Coins: " + _coins + "  \n\n  [1]  " + quest
             + "\n  [2]  Health potion - " + PotionPrice + " coins"
             + "\n  [3]  Sharpen sword (level " + _sword + ") - " + sword
             + "\n  [4]  Better armor (level " + _armor + ") - " + armor
             + Contracts.MenuLine()
             + "\n\n  [E]  Close  ";
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey k || !k.Pressed || k.Echo || k.PhysicalKeycode != Key.H) return;
        var hp = PlayerHealth.Instance;
        if (Interaction.Locked || Input.MouseMode != Input.MouseModeEnum.Captured || hp == null) return;
        if (_potions <= 0) { Toast("No potions - buy at the Quest Board"); return; }
        if (!hp.Heal(PotionHeal)) { Toast("Health is full"); return; }
        _potions--; Toast("Potion used"); Save();
    }
}

public partial class CoinDrop : Node3D
{
    public int Value = 10;

    // change1-coin: cached hero + lifetime
    const float CoinLifeSeconds = 120f;   // >>> EDIT: uncollected coins vanish after this many seconds
    Node3D _hero;
    float _find, _life = CoinLifeSeconds;

    public override void _Ready()
    {
        var gold = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.8f, 0.2f), Metallic = 0.8f, Roughness = 0.3f, EmissionEnabled = true, Emission = new Color(0.5f, 0.35f, 0f) };
        AddChild(new MeshInstance3D { Position = Vector3.Up * 0.5f, RotationDegrees = new Vector3(90, 0, 0), Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 0.06f, Material = gold } });
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        RotateY(d * 3f);
        _life -= d;
        if (_life <= 0f) { QueueFree(); return; }
        if (_hero == null || !IsInstanceValid(_hero))
        {
            _find -= d;
            if (_find > 0f) return;
            _find = 0.5f;   // search the scene tree twice a second at most (it was every frame)
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as Node3D;
        }
        var hero = _hero;
        if (hero == null || PlayerHealth.Instance == null || Progress.Instance == null) return;
        var to = hero.GlobalPosition - GlobalPosition;
        if (new Vector2(to.X, to.Z).Length() > 1.4f || Mathf.Abs(to.Y) > 2.5f) return;
        Progress.Instance.AddCoins(Value);
        QueueFree();
    }
}