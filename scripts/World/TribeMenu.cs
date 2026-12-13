using Godot;

// change3 - talk menu (tribe warrior) and orders menu (recruit). Keyboard only, like the quest board.
public partial class TribeMenu : Node
{
    public static TribeMenu Instance;

    // >>> EDIT THESE (prices) <<<
    const int RecruitPrice = 40;
    const int GiftPrice = 20;
    const int GiftStanding = 10;
    const int AlliancePrice = 100;

    PanelContainer _panel;
    Label _text;
    int _mode;              // 0 closed, 1 talking to a tribe, 2 orders for a recruit
    int _tribe;
    PartyMember _member;

    public override void _Ready()
    {
        Instance = this;
        var layer = new CanvasLayer { Layer = 47 };
        AddChild(layer);
        _panel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _panel.AnchorLeft = _panel.AnchorRight = 0.5f;
        _panel.AnchorTop = _panel.AnchorBottom = 0.5f;
        _panel.GrowHorizontal = Control.GrowDirection.Both;
        _panel.GrowVertical = Control.GrowDirection.Both;
        _text = new Label();
        _text.AddThemeFontSizeOverride("font_size", 22);
        _panel.AddChild(_text);
        layer.AddChild(_panel);
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
        if (_mode != 0) Interaction.Locked = false;
    }

    static void Toast(string t) => Interaction.Instance?.ShowToast(t, 3f);

    public void OpenTalk(int tribe) { _mode = 1; _tribe = tribe; _member = null; Open(); }
    public void OpenOrders(PartyMember m) { _mode = 2; _member = m; Open(); }

    void Open() { _panel.Visible = true; Interaction.Locked = true; Refresh(); }

    void Close()
    {
        _mode = 0;
        _panel.Visible = false;
        Interaction.Locked = false;
    }

    public override void _Process(double delta)
    {
        if (_mode == 0) return;
        if (_mode == 2 && (_member == null || !IsInstanceValid(_member))) { Close(); return; }
        Refresh();
    }

    void Refresh() { _text.Text = _mode == 1 ? TalkText() : OrdersText(); }

    string TalkText()
    {
        int t = _tribe;
        var st = Factions.StatusOf(t);
        int coins = Progress.Instance != null ? Progress.Instance.Coins : 0;
        string ally = st == Factions.Status.Allied
            ? "[3]  Break the alliance"
            : "[3]  Form an alliance - " + AlliancePrice + " coins (needs standing " + Factions.AllianceStanding + ")";
        string war = "";
        for (int o = 0; o < Factions.Count; o++)
            if (Factions.AtWar(t, o)) war += (war == "" ? "" : ", ") + Factions.Names[o];
        return "  " + Factions.Names[t].ToUpper() + "  -  " + Factions.StatusText(t) + "  (standing " + Factions.Reputation(t) + ")  \n"
             + "  " + (war == "" ? "At peace with everyone" : "At war with: " + war) + "  \n\n"
             + "  [1]  Recruit a warrior - " + RecruitPrice + " coins   (party " + Factions.Recruits.Count + "/" + Factions.MaxParty + ")\n"
             + "  [2]  Gift " + GiftPrice + " coins  (+" + GiftStanding + " standing)\n"
             + "  " + ally + "\n"
             + "  [4]  Declare war on them\n\n"
             + "  [E]  Leave          Coins: " + coins + "  ";
    }

    string OrdersText()
    {
        return "  " + Factions.Names[_member.Tribe].ToUpper() + " RECRUIT   HP " + _member.Hp + "  \n\n"
             + "  [1]  Follow me\n  [2]  Wait here\n  [3]  Come here\n  [4]  Dismiss\n\n  [E]  Close  ";
    }

    public override void _Input(InputEvent e)
    {
        if (_mode == 0) return;
        if (e is not InputEventKey k || !k.Pressed || k.Echo) return;
        var key = k.PhysicalKeycode;
        bool used = true;
        if (key == Key.E || key == Key.Escape) Close();
        else if (_mode == 1) used = Talk(key);
        else used = Orders(key);
        if (used) GetViewport().SetInputAsHandled();
    }

    bool Talk(Key key)
    {
        var pg = Progress.Instance;
        if (pg == null) return false;
        var st = Factions.StatusOf(_tribe);
        if (key == Key.Key1)
        {
            if (st < Factions.Status.Friendly) Toast("They do not trust you yet (need Friendly)");
            else if (Factions.Recruits.Count >= Factions.MaxParty) Toast("Your party is full (" + Factions.MaxParty + ")");
            else if (pg.TrySpend(RecruitPrice))
            {
                Factions.Recruits.Add(_tribe);
                Factions.Save();
                TribeSystem.Instance?.SpawnRecruit(_tribe);
                Toast("A warrior of the " + Factions.Names[_tribe] + " joins you!");
                Close();
            }
        }
        else if (key == Key.Key2)
        {
            if (pg.TrySpend(GiftPrice)) { Factions.Add(_tribe, GiftStanding); Toast("They accept your gift"); }
        }
        else if (key == Key.Key3)
        {
            if (st == Factions.Status.Allied) Factions.BreakAlliance(_tribe);
            else if (!Factions.CanAlly(_tribe)) Toast("They want more proof of friendship (standing " + Factions.AllianceStanding + ", now " + Factions.Reputation(_tribe) + ")");
            else if (pg.TrySpend(AlliancePrice)) Factions.FormAlliance(_tribe);
        }
        else if (key == Key.Key4)
        {
            Factions.DeclareWar(_tribe);
            Close();
        }
        else return false;
        return true;
    }

    bool Orders(Key key)
    {
        if (key == Key.Key1) { _member.Follow = true; Toast("Recruit: I will follow you"); Close(); }
        else if (key == Key.Key2) { _member.Follow = false; Toast("Recruit: I will wait here"); Close(); }
        else if (key == Key.Key3) { _member.ComeHere(); Toast("Recruit: At your side"); Close(); }
        else if (key == Key.Key4) { _member.Dismiss(); Toast("Recruit dismissed"); Close(); }
        else return false;
        return true;
    }
}
