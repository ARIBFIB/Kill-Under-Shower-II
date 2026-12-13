using Godot;
using System.Collections.Generic;

// change3 - tribes: standing with the player, alliances, wars between tribes.
// Saved to user://kus2_factions.cfg
public static class HitSource
{
    public static bool Player;   // true while the hero's own sword hit is being delivered
    public static bool Tribe;    // true while a tribe warrior's hit is being delivered
}

public static class Factions
{
    // >>> EDIT THESE <<<
    public const int Count = 3;
    public const int MaxParty = 3;
    public const int AllianceStanding = 40;     // standing needed to form an alliance
    public const int FriendlyAt = 30;           // standing for "Friendly" (you can recruit)
    public const int HostileAt = -30;           // standing for "Hostile" (they attack you)

    public enum Status { Hostile, Neutral, Friendly, Allied }

    public static readonly string[] Names = { "Stag Clan", "Iron Legion", "Raven Tribe" };
    public static readonly Color[] Tints =
    {
        new Color(0.15f, 0.75f, 0.25f, 0.45f), new Color(0.30f, 0.50f, 1.00f, 0.45f), new Color(0.65f, 0.25f, 0.85f, 0.45f)
    };
    public static readonly Color[] Banner =
    {
        new Color(0.25f, 0.85f, 0.35f), new Color(0.40f, 0.60f, 1.00f), new Color(0.78f, 0.40f, 0.95f)
    };

    static readonly int[] Rep = { 10, 0, -20 };                 // starting standing
    static readonly bool[] Ally = new bool[Count];
    static readonly bool[,] War = new bool[Count, Count];       // Iron Legion and Raven Tribe hate each other
    public static readonly List<int> Recruits = new List<int>();  // tribe id of every recruit in your party

    const string SavePath = "user://kus2_factions.cfg";
    static bool _loaded;

    static Factions() { War[1, 2] = true; War[2, 1] = true; }

    public static void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var c = new ConfigFile();
        if (c.Load(SavePath) != Error.Ok) return;
        for (int i = 0; i < Count; i++)
        {
            Rep[i] = (int)c.GetValue("rep", i.ToString(), Rep[i]);
            Ally[i] = (bool)c.GetValue("ally", i.ToString(), false);
        }
        string list = (string)c.GetValue("party", "list", "");
        Recruits.Clear();
        foreach (var s in list.Split(','))
            if (int.TryParse(s, out int t) && t >= 0 && t < Count && Recruits.Count < MaxParty) Recruits.Add(t);
    }

    public static void Save()
    {
        var c = new ConfigFile();
        for (int i = 0; i < Count; i++)
        {
            c.SetValue("rep", i.ToString(), Rep[i]);
            c.SetValue("ally", i.ToString(), Ally[i]);
        }
        c.SetValue("party", "list", string.Join(",", Recruits));
        c.Save(SavePath);
    }

    static void Toast(string t) => Interaction.Instance?.ShowToast(t, 3.2f);

    public static int Reputation(int t) => Rep[t];
    public static bool AtWar(int a, int b) => a != b && War[a, b];

    public static Status StatusOf(int t)
    {
        if (Ally[t]) return Status.Allied;
        if (Rep[t] >= FriendlyAt) return Status.Friendly;
        if (Rep[t] <= HostileAt) return Status.Hostile;
        return Status.Neutral;
    }

    public static bool HostileToPlayer(int t) => StatusOf(t) == Status.Hostile;

    public static string StatusText(int t)
    {
        switch (StatusOf(t))
        {
            case Status.Allied: return "ALLIED";
            case Status.Friendly: return "Friendly";
            case Status.Hostile: return "HOSTILE";
            default: return "Neutral";
        }
    }

    public static void Add(int t, int n, bool quiet = false)
    {
        var before = StatusOf(t);
        Rep[t] = Mathf.Clamp(Rep[t] + n, -100, 100);
        if (Ally[t] && Rep[t] < 20)
        {
            Ally[t] = false;
            Toast("The " + Names[t] + " alliance is broken!");
        }
        else if (!quiet && before != Status.Allied && before != StatusOf(t))
            Toast(Names[t] + " are now " + StatusText(t));
        Save();
    }

    public static bool CanAlly(int t) => !Ally[t] && Rep[t] >= AllianceStanding;

    public static void FormAlliance(int t)
    {
        Ally[t] = true;
        for (int o = 0; o < Count; o++)
            if (o != t && War[t, o]) Add(o, -30, true);     // their enemies do not like it
        Toast("Alliance sealed with the " + Names[t] + "!");
        Save();
    }

    public static void BreakAlliance(int t)
    {
        Ally[t] = false;
        Toast("You left the " + Names[t] + " alliance");
        Save();
    }

    public static void DeclareWar(int t)
    {
        Ally[t] = false;
        Rep[t] = -80;
        for (int o = 0; o < Count; o++)
            if (o != t && War[t, o]) Add(o, 10, true);      // their enemies are pleased
        Toast("You declared war on the " + Names[t] + "!");
        Save();
    }

    // you struck down a warrior of this tribe
    public static void PlayerKilledWarrior(int victim)
    {
        Add(victim, -25);
        for (int o = 0; o < Count; o++)
            if (o != victim && War[victim, o]) Add(o, 8, true);
    }

    // everybody is a little more grateful when a bandit dies
    public static void BanditSlain()
    {
        for (int i = 0; i < Count; i++) Rep[i] = Mathf.Min(100, Rep[i] + 1);
        Save();
    }
}
