# change3.ps1 - TRIBES, RECRUITS, ALLIANCES, WARS
#
#   Module 1  Factions.cs      3 tribes (Stag Clan, Iron Legion, Raven Tribe): standing with you, alliances,
#                              wars between tribes. Saved to user://kus2_factions.cfg
#   Module 2  TribeWarrior.cs  tribe knights. Hostile = they attack you. Neutral/Friendly = you can talk (E).
#                              Allied = they help you against bandits and enemy tribes. Tribes at war fight each other.
#   Module 3  PartyMember.cs   recruits who follow you, fight for you, can fall and get back up (max 3)
#   Module 4  TribeMenu.cs     talk menu: recruit, gift, alliance, declare war. Orders menu for recruits.
#   Module 5  TribeSystem.cs   builds the 3 tribe camps, shows standings HUD, sends war parties (battles) every ~2 min
#   Module 6  small patches    KnightFeature (start it), Progress (spend coins), MeleeCombat + BanditEnemy
#                              (so the game knows WHO hit WHOM: striking a friendly tribe costs standing)
#
# No backup files are created. If anything fails (patch or build) every file is put back / removed.
#
# Run from the project folder (after change2):
#   powershell -ExecutionPolicy Bypass -File .\change3.ps1 -Play
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [switch]$Play,
    [switch]$SkipBuild
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
function Full([string]$rel) { return (Join-Path $Root $rel) }
function NL([string]$s) { return $s.Replace("`r`n", "`n") }
if (-not (Test-Path (Full "project.godot"))) { throw "Put this script in the project root (where project.godot is)." }
foreach ($need in "scripts\World\KnightActor.cs", "scripts\World\KnightFeature.cs", "scripts\World\Progress.cs", "scripts\World\MeleeCombat.cs", "scripts\World\BanditEnemy.cs", "scripts\World\Interaction.cs", "scripts\World\PlayerHealth.cs") {
    if (-not (Test-Path (Full $need))) { throw "Missing file: $need (run change1.ps1 / change2.ps1 first)" }
}

$script:OrigBytes = @{}     # rel -> original bytes (patched files)
$script:NewFiles  = @()     # rel of files this run created
$script:Applied = 0
$script:Skipped = 0
$Utf8 = New-Object System.Text.UTF8Encoding($false)

function Read-Src([string]$rel) {
    $b = [System.IO.File]::ReadAllBytes((Full $rel))
    $bom = ($b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF)
    if ($bom) { $s = [System.Text.Encoding]::UTF8.GetString($b, 3, $b.Length - 3) } else { $s = [System.Text.Encoding]::UTF8.GetString($b) }
    return [pscustomobject]@{ Text = $s.Replace("`r`n", "`n"); Bom = $bom; Crlf = $s.Contains("`r`n"); Bytes = $b }
}
function Write-Src([string]$rel, $src, [string]$text) {
    if ($src.Crlf) { $text = $text.Replace("`n", "`r`n") }
    [System.IO.File]::WriteAllText((Full $rel), $text, (New-Object System.Text.UTF8Encoding($src.Bom)))
}
function Patch([string]$label, [string]$rel, [string]$old, [string]$new, [string]$marker) {
    $src = Read-Src $rel
    if ($src.Text.Contains($marker)) { Write-Host ("  [skip] " + $label + " (already applied)") -ForegroundColor DarkGray; $script:Skipped++; return }
    $old = NL $old; $new = NL $new
    $n = ([regex]::Matches($src.Text, [regex]::Escape($old))).Count
    if ($n -ne 1) { throw ("[" + $label + "] expected exactly 1 match in " + $rel + " but found " + $n) }
    if (-not $script:OrigBytes.ContainsKey($rel)) { $script:OrigBytes[$rel] = $src.Bytes }
    Write-Src $rel $src ($src.Text.Replace($old, $new))
    Write-Host ("  [ ok ] " + $label) -ForegroundColor Green
    $script:Applied++
}
function New-Code([string]$label, [string]$rel, [string]$content) {
    $path = Full $rel
    $content = (NL $content).TrimEnd() + "`n"
    if (Test-Path $path) {
        $cur = [System.IO.File]::ReadAllText($path).Replace("`r`n", "`n")
        if ($cur -eq $content) { Write-Host ("  [skip] " + $label + " (identical)") -ForegroundColor DarkGray; $script:Skipped++; return }
        if (-not $script:OrigBytes.ContainsKey($rel)) { $script:OrigBytes[$rel] = [System.IO.File]::ReadAllBytes($path) }
    } else { $script:NewFiles += $rel }
    [System.IO.File]::WriteAllText($path, $content, $Utf8)
    Write-Host ("  [ ok ] " + $label) -ForegroundColor Green
    $script:Applied++
}
function Rollback {
    foreach ($rel in @($script:OrigBytes.Keys)) { [System.IO.File]::WriteAllBytes((Full $rel), $script:OrigBytes[$rel]) }
    foreach ($rel in $script:NewFiles) { if (Test-Path (Full $rel)) { Remove-Item -LiteralPath (Full $rel) -Force } }
}

Write-Host "`n=== change3: tribes, recruits, alliances, wars ===" -ForegroundColor Cyan

# ====================================================================== Factions.cs
$codeFactions = @'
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
'@

# ====================================================================== TribeWarrior.cs
$codeWarrior = @'
using Godot;

// change3 - a knight of one tribe.
//   Hostile to you  -> chases and fights you.      Neutral / Friendly -> stands at camp, press E to talk.
//   Allied          -> also defends you against bandits and hostile tribes near you.
//   Tribes at war   -> their warriors fight each other.   Bandits are everybody's enemy.
public partial class TribeWarrior : KnightActor, IHittable
{
    // >>> EDIT THESE (difficulty) <<<
    const int MaxHp = 75;
    const int Damage = 11;
    const float AggroRadius = 13f;
    const float LeashRadius = 32f;      // gives up this far from the camp
    const float GuardHero = 10f;        // allied: helps against enemies this close to you
    const float ChaseSpeed = 3.6f;      // you run at 5, so you can escape
    const float AttackRange = 1.9f;
    const float AttackSeconds = 1.0f;
    const float AttackPause = 1.3f;
    const float RespawnSeconds = 60f;

    public int Tribe;
    public Vector3 Camp;
    public bool Temporary;              // war party: no respawn, leaves after a while
    public Vector3? March;              // war party: where it is heading
    public bool Alive => _hp > 0;
    public bool HostileToPlayer => _angryT > 0f || Factions.HostileToPlayer(Tribe);

    Label3D _label;
    Interaction.Entry _entry;
    Node3D _target;
    int _hp = MaxHp;
    float _pause = 0.8f, _stagger, _dead, _scan, _angryT, _life = 85f;
    string _shown = "";

    public override void _Ready()
    {
        AddToGroup("hittable");
        AddToGroup("tribe_warrior");
        BuildBody(Factions.Tints[Tribe]);
        _label = new Label3D { Position = new Vector3(0, BodyHeight + 0.3f, 0), FontSize = 36, PixelSize = 0.005f, OutlineSize = 8, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled };
        AddChild(_label);
        RefreshLabel();
        if (!Temporary)
        {
            _entry = new Interaction.Entry
            {
                Position = () => GlobalPosition,
                Prompt = () => Alive && !HostileToPlayer ? "Talk to the " + Factions.Names[Tribe] : null,
                OnUse = () => TribeMenu.Instance?.OpenTalk(Tribe),
                Range = 2.6f
            };
            Interaction.Register(_entry);
        }
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_entry);
    }

    void RefreshLabel()
    {
        string t = Alive ? Factions.Names[Tribe] + (HostileToPlayer ? " !  " : "  ") + _hp : "";
        if (t != _shown) { _shown = t; _label.Text = t; }
        var s = Factions.StatusOf(Tribe);
        _label.Modulate = HostileToPlayer ? new Color(1f, 0.4f, 0.35f)
                        : s == Factions.Status.Allied ? new Color(1f, 0.85f, 0.3f)
                        : s == Factions.Status.Friendly ? new Color(0.5f, 1f, 0.55f)
                        : new Color(0.9f, 0.9f, 0.9f);
    }

    public void TakeHit(int damage, Vector3 dir)
    {
        if (!Alive) return;
        bool byPlayer = HitSource.Player;
        if (byPlayer)
        {
            if (!HostileToPlayer) Factions.Add(Tribe, -8);   // you struck someone who was not your enemy
            _angryT = 40f;
        }
        _hp = Mathf.Max(0, _hp - damage);
        CancelSwing();
        _pause = Mathf.Max(_pause, 0.6f);
        if (_hp == 0)
        {
            _dead = Temporary ? 3f : RespawnSeconds;
            Play("death_sword");
            if (byPlayer) Factions.PlayerKilledWarrior(Tribe);
        }
        else { _stagger = 0.35f; Play("hit", 1.6f); }
        RefreshLabel();

        var pop = new Label3D { Text = "-" + damage, FontSize = 64, PixelSize = 0.006f, OutlineSize = 12, Modulate = new Color(1f, 0.85f, 0.3f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true };
        AddChild(pop);
        pop.Position = new Vector3(0.4f, 1.8f, 0);
        var tw = pop.CreateTween();
        tw.TweenProperty(pop, "position", new Vector3(0.4f, 2.8f, 0), 0.7);
        tw.TweenCallback(Callable.From(pop.QueueFree));
    }

    protected override void Strike()
    {
        if (_target == null || !IsInstanceValid(_target)) return;
        var to = _target.GlobalPosition - GlobalPosition;
        if (to.Length() > AttackRange + 0.7f) return;
        HitSource.Tribe = true;
        try
        {
            if (_target == Hero) PlayerHealth.Instance?.TakeDamage(Damage, GlobalPosition);
            else if (_target is IHittable h) h.TakeHit(Damage, to.Normalized());
        }
        finally { HitSource.Tribe = false; }
    }

    static bool TargetAlive(Node3D n)
    {
        switch (n)
        {
            case BanditEnemy b: return b.Alive;
            case TribeWarrior w: return w.Alive;
            case PartyMember p: return p.Alive;
            default: return PlayerHealth.Instance != null && PlayerHealth.Instance.CanBeAttacked;
        }
    }

    void Consider(Node3D n, float radius, bool defend, ref Node3D best, ref float bestD)
    {
        float d = GlobalPosition.DistanceTo(n.GlobalPosition);
        bool near = d < radius || (defend && n.GlobalPosition.DistanceTo(Hero.GlobalPosition) < GuardHero);
        if (near && d < bestD) { bestD = d; best = n; }
    }

    Node3D PickTarget()
    {
        if (!Temporary && GlobalPosition.DistanceTo(Camp) > LeashRadius) return null;
        bool defend = Factions.StatusOf(Tribe) == Factions.Status.Allied && Hero.GlobalPosition.DistanceTo(Camp) < 60f;
        Node3D best = null;
        float bestD = float.MaxValue;

        foreach (var n in GetTree().GetNodesInGroup("bandit"))
            if (n is BanditEnemy b && b.Alive) Consider(b, AggroRadius, defend, ref best, ref bestD);

        foreach (var n in GetTree().GetNodesInGroup("tribe_warrior"))
        {
            if (n is not TribeWarrior o || o == this || !o.Alive || o.Tribe == Tribe) continue;
            if (Factions.AtWar(Tribe, o.Tribe) || (defend && o.HostileToPlayer)) Consider(o, AggroRadius, defend, ref best, ref bestD);
        }

        if (HostileToPlayer)
        {
            foreach (var n in GetTree().GetNodesInGroup("party"))
                if (n is PartyMember p && p.Alive) Consider(p, AggroRadius, false, ref best, ref bestD);
            var php = PlayerHealth.Instance;
            if (php != null && php.CanBeAttacked) Consider(Hero, AggroRadius, false, ref best, ref bestD);
        }
        return best;
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!FindHero() || !PrepareGear(d, true)) return;

        if (Temporary && Alive)
        {
            _life -= d;
            if (_life <= 0f) { QueueFree(); return; }
        }
        if (!Alive)
        {
            _dead -= d;
            if (_dead <= 0f)
            {
                if (Temporary) { QueueFree(); return; }
                if (Hero.GlobalPosition.DistanceTo(Camp) > AggroRadius + 6f)
                {
                    _hp = MaxHp; _angryT = 0f; _target = null;
                    GlobalPosition = Camp; Play("idle"); RefreshLabel();
                }
            }
            return;
        }
        if (_angryT > 0f) _angryT -= d;
        if (_stagger > 0f) { _stagger -= d; return; }
        _pause -= d;
        if (Swinging) return;

        _scan -= d;
        if (_scan <= 0f || (_target != null && (!IsInstanceValid(_target) || !TargetAlive(_target))))
        {
            _scan = 0.4f;
            _target = PickTarget();
            RefreshLabel();
        }

        if (_target != null)
        {
            var to = _target.GlobalPosition - GlobalPosition;
            if (to.Length() > AttackRange) { Step(_target.GlobalPosition, ChaseSpeed, AttackRange - 0.3f, d, true); return; }
            Play("idle");
            Face(to, d);
            if (_pause <= 0f)
            {
                _pause = AttackSeconds + AttackPause + (float)GD.RandRange(0.0, 0.5);
                StartSwing(AttackSeconds, 0.6f, (int)(GD.Randi() % 3));
            }
            return;
        }

        if (March.HasValue && GlobalPosition.DistanceTo(March.Value) > 3f) { Step(March.Value, 3.2f, 2f, d, true); return; }
        if (Temporary) { Play("idle"); return; }
        Step(Camp, 2f, 0.6f, d, true);
    }
}
'@

# ====================================================================== PartyMember.cs
$codeParty = @'
using Godot;

// change3 - a recruit. Follows you, fights bandits and hostile tribe warriors, falls and gets back up.
// Walk up to a recruit and press E for orders (follow / wait / come here / dismiss).
public partial class PartyMember : KnightActor, IHittable
{
    // >>> EDIT THESE <<<
    const int MaxHp = 90;
    const int Damage = 13;
    const float GuardRadius = 9f;       // attacks enemies this close to you or to him
    const float TeleportDistance = 50f;
    const float AttackPause = 0.9f;
    const float ReviveSeconds = 25f;

    public int Tribe;
    public int Slot;
    public bool Follow = true;
    public bool Alive => _hp > 0;
    public int Hp => _hp;

    Label3D _label;
    Interaction.Entry _entry;
    Node3D _target;
    int _hp = MaxHp, _combo;
    float _pause, _scan, _dead, _stagger;
    bool _placed;
    string _shown = "";

    public override void _Ready()
    {
        AddToGroup("party");
        BuildBody(Factions.Tints[Tribe]);
        _label = new Label3D { Position = new Vector3(0, BodyHeight + 0.3f, 0), FontSize = 36, PixelSize = 0.005f, OutlineSize = 8, Modulate = new Color(0.6f, 0.85f, 1f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled };
        AddChild(_label);
        RefreshLabel();
        _entry = new Interaction.Entry
        {
            Position = () => GlobalPosition,
            Prompt = () => Alive ? "Orders: " + Factions.Names[Tribe] + " recruit" : null,
            OnUse = () => TribeMenu.Instance?.OpenOrders(this),
            Range = 2.6f
        };
        Interaction.Register(_entry);
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_entry);
    }

    void RefreshLabel()
    {
        string t = Alive ? "RECRUIT  " + _hp : "";
        if (t != _shown) { _shown = t; _label.Text = t; }
    }

    public void TakeHit(int damage, Vector3 dir)
    {
        if (!Alive) return;
        _hp = Mathf.Max(0, _hp - damage);
        CancelSwing();
        if (_hp == 0)
        {
            _dead = ReviveSeconds;
            Play("death_sword");
            Interaction.Instance?.ShowToast("A recruit has fallen - he will get up again");
        }
        else { _stagger = 0.3f; Play("hit", 1.6f); }
        RefreshLabel();
    }

    public void ComeHere() { if (FindHero()) Teleport(); }

    public void Dismiss()
    {
        Factions.Recruits.Remove(Tribe);
        Factions.Save();
        QueueFree();
    }

    void Teleport()
    {
        float a = Slot * 2.1f;
        var at = Hero.GlobalPosition + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 2.5f;
        Ground(at, out var g);
        GlobalPosition = g;
    }

    static bool IsLive(Node3D n)
    {
        switch (n)
        {
            case BanditEnemy b: return b.Alive;
            case TribeWarrior w: return w.Alive;
            default: return false;
        }
    }

    void Consider(Node3D n, ref Node3D best, ref float bestD)
    {
        float mine = GlobalPosition.DistanceTo(n.GlobalPosition);
        bool near = mine < GuardRadius || (Follow && n.GlobalPosition.DistanceTo(Hero.GlobalPosition) < GuardRadius);
        if (near && mine < bestD) { bestD = mine; best = n; }
    }

    Node3D PickTarget()
    {
        Node3D best = null;
        float bestD = float.MaxValue;
        foreach (var n in GetTree().GetNodesInGroup("bandit"))
            if (n is BanditEnemy b && b.Alive) Consider(b, ref best, ref bestD);
        foreach (var n in GetTree().GetNodesInGroup("tribe_warrior"))
            if (n is TribeWarrior w && w.Alive && w.HostileToPlayer) Consider(w, ref best, ref bestD);
        return best;
    }

    protected override void Strike()
    {
        if (_target == null || !IsInstanceValid(_target) || !IsLive(_target)) return;
        var to = _target.GlobalPosition - GlobalPosition;
        if (to.Length() > 2.6f) return;
        HitSource.Player = false;
        HitSource.Tribe = false;
        if (_target is IHittable h) h.TakeHit(Damage, to.Normalized());
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!FindHero()) return;

        if (!_placed)
        {
            if (!Hero.IsOnFloor()) return;
            Teleport();
            _placed = true;
            return;
        }
        if (!PrepareGear(d, true)) return;

        if (!Alive)
        {
            _dead -= d;
            if (_dead <= 0f) { _hp = MaxHp; _target = null; Teleport(); Play("idle"); RefreshLabel(); }
            return;
        }
        if (_stagger > 0f) { _stagger -= d; return; }
        _pause -= d;
        if (Follow && GlobalPosition.DistanceTo(Hero.GlobalPosition) > TeleportDistance) { Teleport(); return; }
        if (Swinging) return;

        _scan -= d;
        if (_scan <= 0f || (_target != null && (!IsInstanceValid(_target) || !IsLive(_target))))
        {
            _scan = 0.4f;
            _target = PickTarget();
        }

        if (_target != null)
        {
            var to = _target.GlobalPosition - GlobalPosition;
            if (to.Length() > 2.0f) Step(_target.GlobalPosition, 5f, 1.8f, d, true);
            else
            {
                Play("idle");
                Face(to, d);
                if (_pause <= 0f) { _pause = AttackPause + 0.6f; _combo = (_combo + 1) % 3; StartSwing(0.6f, 0.58f, _combo); }
            }
            return;
        }

        if (!Follow) { Play("idle"); return; }
        float dist = GlobalPosition.DistanceTo(Hero.GlobalPosition);
        float speed = dist > 12f ? 16f : dist > 5f ? 6f : 2f;
        Step(Hero.GlobalPosition, speed, 3.0f + Slot * 0.6f, d, false);
    }
}
'@

# ====================================================================== TribeMenu.cs
$codeMenu = @'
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
'@

# ====================================================================== TribeSystem.cs
$codeSystem = @'
using Godot;
using System.Collections.Generic;

// change3 - builds the three tribe camps, the standings HUD, saved recruits, and sends war parties.
public partial class TribeSystem : Node3D
{
    public static TribeSystem Instance;

    // >>> EDIT THESE <<<
    static readonly Vector3[] CampOffset =       // metres from where you start (x, 0, z); north is -z
    {
        new Vector3(48f, 0f, -40f), new Vector3(-52f, 0f, -46f), new Vector3(58f, 0f, 56f)
    };
    const int WarriorsPerCamp = 3;
    const float WarEverySeconds = 120f;          // a war party leaves roughly this often
    const int WarPartySize = 3;

    CharacterBody3D _hero;
    WorldLoader _world;
    Label _hud;
    readonly Vector3[] _camps = new Vector3[Factions.Count];
    bool _built, _recruitsDone;
    int _waits;
    double _poll, _hudT, _warT = 90.0;

    public override void _Ready()
    {
        Instance = this;
        Factions.Load();
        AddChild(new TribeMenu { Name = "TribeMenu" });

        var layer = new CanvasLayer { Layer = 29 };
        AddChild(layer);
        _hud = new Label { Position = new Vector2(16, 150), MouseFilter = Control.MouseFilterEnum.Ignore };
        _hud.AddThemeFontSizeOverride("font_size", 16);
        _hud.AddThemeColorOverride("font_color", new Color(0.85f, 0.95f, 1f));
        _hud.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hud.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_hud);
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public void SpawnRecruit(int tribe)
    {
        var m = new PartyMember { Tribe = tribe, Slot = GetTree().GetNodesInGroup("party").Count };
        AddChild(m);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_hero == null || !IsInstanceValid(_hero))
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (_hero == null) return;

        if (!_built) { TryBuild(delta); return; }

        if (!_recruitsDone)
        {
            _recruitsDone = true;
            foreach (int t in Factions.Recruits.ToArray()) SpawnRecruit(t);
        }

        _warT -= delta;
        if (_warT <= 0.0)
        {
            _warT = WarEverySeconds + GD.RandRange(0.0, 60.0);
            LaunchWar();
        }
    }

    void TryBuild(double delta)
    {
        _poll -= delta;
        if (_poll > 0.0 || !_hero.IsOnFloor()) return;
        _poll = 0.5;
        if (_world == null) _world = GetTree().Root.FindChild("World", true, false) as WorldLoader;
        if (_world != null && !_world.CollisionReady && ++_waits < 60) return;   // wait for the ground (max ~30 s)

        var anchor = _hero.GlobalPosition;
        for (int i = 0; i < Factions.Count; i++)
        {
            var at = anchor + CampOffset[i];
            var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 80f, at + Vector3.Down * 160f);
            q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
            _camps[i] = hit.Count > 0 ? hit["position"].AsVector3() : new Vector3(at.X, anchor.Y, at.Z);
            BuildCamp(i, _camps[i]);
            GD.Print("[Tribes] " + Factions.Names[i] + " camp at " + _camps[i]);
        }
        _built = true;
    }

    void BuildCamp(int i, Vector3 c)
    {
        var banner = Factions.Banner[i];
        AddChild(new MeshInstance3D { Position = c + Vector3.Up * 2.5f, Mesh = new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.09f, Height = 5f, Material = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.25f, 0.15f) } } });
        AddChild(new MeshInstance3D { Position = c + new Vector3(0.8f, 4.3f, 0f), Mesh = new BoxMesh { Size = new Vector3(1.5f, 1.0f, 0.06f), Material = new StandardMaterial3D { AlbedoColor = banner, EmissionEnabled = true, Emission = banner * 0.35f } } });
        AddChild(new MeshInstance3D { Position = c + new Vector3(1.5f, 0.2f, 1.5f), Mesh = new SphereMesh { Radius = 0.25f, Height = 0.4f, Material = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.4f, 0.05f), EmissionEnabled = true, Emission = new Color(1f, 0.35f, 0f) } } });
        AddChild(new Label3D { Text = Factions.Names[i].ToUpper() + " CAMP", Position = c + Vector3.Up * 5.8f, FontSize = 64, PixelSize = 0.01f, OutlineSize = 12, Modulate = banner, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled });

        for (int k = 0; k < WarriorsPerCamp; k++)
        {
            float a = k * Mathf.Tau / WarriorsPerCamp;
            var spot = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 3f;
            AddChild(new TribeWarrior { Name = Factions.Names[i].Replace(" ", "") + k, Tribe = i, Camp = spot, Position = spot });
        }
    }

    // a battle: warriors of one tribe march on the camp of a tribe they are at war with
    void LaunchWar()
    {
        var pairs = new List<Vector2I>();
        for (int a = 0; a < Factions.Count; a++)
            for (int b = 0; b < Factions.Count; b++)
                if (Factions.AtWar(a, b)) pairs.Add(new Vector2I(a, b));
        if (pairs.Count == 0) return;

        var p = pairs[(int)(GD.Randi() % (uint)pairs.Count)];
        int from = p.X, to = p.Y;
        for (int i = 0; i < WarPartySize; i++)
        {
            float ang = i * 2.1f;
            var at = _camps[from] + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * 4f;
            AddChild(new TribeWarrior { Tribe = from, Camp = _camps[from], Position = at, Temporary = true, March = _camps[to] });
        }

        bool allyUnderAttack = Factions.StatusOf(to) == Factions.Status.Allied;
        Interaction.Instance?.ShowToast(allyUnderAttack
            ? "Your allies, the " + Factions.Names[to] + ", are under attack by the " + Factions.Names[from] + "!"
            : "The " + Factions.Names[from] + " march on the " + Factions.Names[to] + "!", 4f);
    }

    public override void _Process(double delta)
    {
        _hudT -= delta;
        if (_hudT > 0.0) return;
        _hudT = 0.25;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < Factions.Count; i++)
        {
            sb.Append(Factions.Names[i]).Append(": ").Append(Factions.StatusText(i)).Append(" (").Append(Factions.Reputation(i)).Append(")");
            if (_built && _hero != null && IsInstanceValid(_hero)) sb.Append("   ").Append(Mathf.RoundToInt(_hero.GlobalPosition.DistanceTo(_camps[i]))).Append(" m");
            sb.Append('\n');
        }
        sb.Append("Party ").Append(Factions.Recruits.Count).Append('/').Append(Factions.MaxParty);
        _hud.Text = sb.ToString();
    }
}
'@

# ====================================================================== patches
$oldFeature = @'
        AddChild(new TrainingDummy { Name = "TrainingDummy" });   // change1
'@
$newFeature = @'
        AddChild(new TrainingDummy { Name = "TrainingDummy" });   // change1
        AddChild(new TribeSystem { Name = "TribeSystem" });   // change3 tribes
'@

$oldCoins = @'
    public void AddCoins(int n) { _coins += n; Toast("+" + n + " coins"); Save(); }
'@
$newCoins = @'
    public void AddCoins(int n) { _coins += n; Toast("+" + n + " coins"); Save(); }

    // change3-spend: used by the tribes (recruit, gifts, alliance)
    public int Coins => _coins;
    public bool TrySpend(int price) { if (!Pay(price)) return false; Save(); return true; }
'@

$oldHit = @'
            target.TakeHit(Damage[_combo] + Progress.SwordBonus, to.Normalized());
'@
$newHit = @'
            HitSource.Player = true;   // change3: tribes need to know it was YOU
            try { target.TakeHit(Damage[_combo] + Progress.SwordBonus, to.Normalized()); }
            finally { HitSource.Player = false; }
'@

$oldKill = @'
Progress.Instance?.OnBanditKilled(GlobalPosition);
'@
$newKill = @'
if (!HitSource.Tribe) { Progress.Instance?.OnBanditKilled(GlobalPosition); Factions.BanditSlain(); }
'@

try {
    Write-Host "`nModule 1-5: new files" -ForegroundColor Cyan
    New-Code "Factions.cs"     "scripts\World\Factions.cs"     $codeFactions
    New-Code "TribeWarrior.cs" "scripts\World\TribeWarrior.cs" $codeWarrior
    New-Code "PartyMember.cs"  "scripts\World\PartyMember.cs"  $codeParty
    New-Code "TribeMenu.cs"    "scripts\World\TribeMenu.cs"    $codeMenu
    New-Code "TribeSystem.cs"  "scripts\World\TribeSystem.cs"  $codeSystem

    Write-Host "`nModule 6: patches" -ForegroundColor Cyan
    Patch "start TribeSystem"        "scripts\World\KnightFeature.cs" $oldFeature $newFeature "new TribeSystem"
    Patch "Progress: spend coins"    "scripts\World\Progress.cs"      $oldCoins   $newCoins   "change3-spend"
    Patch "MeleeCombat: hit source"  "scripts\World\MeleeCombat.cs"   $oldHit     $newHit     "HitSource.Player = true"
    Patch "BanditEnemy: kill credit" "scripts\World\BanditEnemy.cs"   $oldKill    $newKill    "HitSource.Tribe"
}
catch {
    Write-Host ("`nFAILED: " + $_.Exception.Message) -ForegroundColor Red
    Rollback
    Write-Host "Everything was put back. Nothing is half-applied." -ForegroundColor Yellow
    throw
}

if ($script:Applied -gt 0 -and -not $SkipBuild) {
    Write-Host "`n=== Build check ===" -ForegroundColor Cyan
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { Rollback; throw "dotnet not found in PATH. Use -SkipBuild to skip." }
    Push-Location $Root
    $prev = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try { $out = & dotnet build 2>&1; $code = $LASTEXITCODE } finally { $ErrorActionPreference = $prev; Pop-Location }
    $out | Select-String -Pattern "error|Warning\(s\)|Error\(s\)" | Select-Object -First 25 | Out-Host
    if ($code -ne 0) {
        Rollback
        Write-Host "`nBuild FAILED - everything was put back. Copy the error lines above and send them to me." -ForegroundColor Red
        throw "Build failed after change3 (rolled back)."
    }
    Write-Host "Build OK." -ForegroundColor Green
}

Write-Host ("`nchange3 finished: " + $script:Applied + " applied, " + $script:Skipped + " skipped.") -ForegroundColor Green
Write-Host @"

HOW TO PLAY IT
  Three tribe camps appear around the village (distance shown top-left under the quest text):
    Stag Clan (green) NE - friendly start | Iron Legion (blue) NW - neutral | Raven Tribe (purple) SE - cold to you
  Iron Legion and Raven Tribe are at WAR. Every ~2 minutes a war party marches (a battle you can join).
  E near a warrior (not hostile)  : talk -> [1] recruit (40 coins, needs Friendly)  [2] gift 20 coins = +10 standing
                                           [3] alliance (100 coins, standing 40)    [4] declare war
  E near your recruit             : follow / wait / come here / dismiss  (max 3, saved)
  Hit a friendly warrior          : standing drops. Kill one: big drop, and their enemies like you more.
  Allied tribe                    : its warriors fight bandits and enemy tribes near you.
  Kill bandits (quest!)           : every tribe likes you a little more. Coins buy recruits.
"@ -ForegroundColor DarkGray

if ($Play) {
    $exe = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
    if (-not (Test-Path $exe)) { throw "Godot exe not found: $exe" }
    Write-Host "`n=== Running game (close the window to return) ===" -ForegroundColor Cyan
    Start-Process -FilePath $exe -ArgumentList @("--path", "`"$Root`"") -Wait -NoNewWindow
    Write-Host "Game closed." -ForegroundColor Green
}