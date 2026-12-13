# change3.ps1 - LOOT + QUESTS
#   Module 1: Coins dropped by bandits (walk over to collect)
#   Module 2: Quest Board in the village (defeat 3 bandits, claim reward)
#   Module 3: Upgrades: sword damage, armor; health potions (key H)
#   Module 4: Progress is saved automatically
#
# Run from the project folder (after change2.ps1):
#   powershell -ExecutionPolicy Bypass -File .\change3.ps1 -Play
param(
    [string]$GodotDir = "C:\Users\Dell 5590\Godot\Godot_v4.3-stable_mono_win64",
    [switch]$Play,
    [switch]$SkipBuild
)
$ErrorActionPreference = "Stop"
$Root = if ($PSScriptRoot) { $PSScriptRoot } else { (Get-Location).Path }
$Utf8 = New-Object System.Text.UTF8Encoding($false)
function NL([string]$s) { return $s.Replace("`r`n", "`n") }
function Full([string]$rel) { return (Join-Path $Root $rel) }

if (-not (Test-Path (Full "project.godot"))) { throw "Put this script in the project root (where project.godot is)." }
foreach ($need in "scripts\World\PlayerGear.cs", "scripts\World\GearKit.cs", "scripts\World\Interaction.cs", "scripts\World\KnightFeature.cs", "scripts\World\MeleeCombat.cs", "scripts\World\TrainingDummy.cs", "scripts\World\BanditEnemy.cs", "scripts\World\PlayerHealth.cs") {
    if (-not (Test-Path (Full $need))) { throw "Missing file: $need (run change1.ps1 and change2.ps1 first)" }
}

# ------------------------------------------------ Progress
$codeProgress = @'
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
            return "Coins " + _coins + "    Potions " + _potions + "  [H]\n" + q;
        }
    }

    public void OnBanditKilled(Vector3 at)
    {
        AddChild(new CoinDrop { Position = at, Value = (int)GD.RandRange(8, 15) });
        if (_quest == 1 && ++_kills >= QuestKills) { _quest = 2; Toast("Quest complete - return to the board"); }
        Save();
    }

    public void AddCoins(int n) { _coins += n; Toast("+" + n + " coins"); Save(); }

    public void TakeOrClaimQuest()
    {
        if (_quest == 0) { _quest = 1; _kills = 0; Toast("Quest taken: defeat " + QuestKills + " bandits"); }
        else if (_quest == 1) Toast("Bandits left: " + (QuestKills - _kills));
        else { _quest = 0; _done++; _coins += QuestReward; Toast("Reward: " + QuestReward + " coins"); }
        Save();
    }

    bool Pay(int price)
    {
        if (_coins < price) { Toast("Not enough coins (need " + price + ")"); return false; }
        _coins -= price;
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

    public override void _Ready()
    {
        var gold = new StandardMaterial3D { AlbedoColor = new Color(1f, 0.8f, 0.2f), Metallic = 0.8f, Roughness = 0.3f, EmissionEnabled = true, Emission = new Color(0.5f, 0.35f, 0f) };
        AddChild(new MeshInstance3D { Position = Vector3.Up * 0.5f, RotationDegrees = new Vector3(90, 0, 0), Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 0.06f, Material = gold } });
    }

    public override void _Process(double delta)
    {
        RotateY((float)delta * 3f);
        var hero = GetTree().Root.FindChild("HeroBody", true, false) as Node3D;
        if (hero == null || PlayerHealth.Instance == null || Progress.Instance == null) return;
        var to = hero.GlobalPosition - GlobalPosition;
        if (new Vector2(to.X, to.Z).Length() > 1.4f || Mathf.Abs(to.Y) > 2.5f) return;
        Progress.Instance.AddCoins(Value);
        QueueFree();
    }
}
'@

# ------------------------------------------------ QuestBoard
$codeQuestBoard = @'
using Godot;

// change3 - the quest board in the village + quest / coin HUD.
public partial class QuestBoard : Node3D
{
    static readonly Vector3 OffsetFromSpawn = new Vector3(-5f, 0f, -3f);

    Node3D _post;
    Label _hud;
    PanelContainer _menu;
    Label _menuText;
    Interaction.Entry _entry;
    Vector3? _anchor;
    bool _built;
    int _misses;
    double _poll;

    public override void _Ready()
    {
        var layer = new CanvasLayer { Layer = 46 };
        AddChild(layer);
        _hud = new Label { Position = new Vector2(16, 92), MouseFilter = Control.MouseFilterEnum.Ignore };
        _hud.AddThemeFontSizeOverride("font_size", 18);
        _hud.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.35f));
        _hud.AddThemeColorOverride("font_outline_color", Colors.Black);
        _hud.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_hud);

        _menu = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _menu.AnchorLeft = _menu.AnchorRight = 0.5f;
        _menu.AnchorTop = _menu.AnchorBottom = 0.5f;
        _menu.GrowHorizontal = Control.GrowDirection.Both;
        _menu.GrowVertical = Control.GrowDirection.Both;
        _menuText = new Label();
        _menuText.AddThemeFontSizeOverride("font_size", 22);
        _menu.AddChild(_menuText);
        layer.AddChild(_menu);
    }

    public override void _ExitTree()
    {
        Interaction.Unregister(_entry);
        if (_menu != null && _menu.Visible) Interaction.Locked = false;
    }

    public override void _Process(double delta)
    {
        if (Progress.Instance == null) return;
        _hud.Text = Progress.Instance.HudText;
        if (_menu.Visible) _menuText.Text = Progress.Instance.MenuText();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_built) return;
        _poll -= delta;
        if (_poll > 0) return;
        _poll = 0.5;
        var hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
        if (hero == null || !hero.IsOnFloor()) return;
        _anchor ??= hero.GlobalPosition + OffsetFromSpawn;
        var at = _anchor.Value;
        var q = PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 2f, at + Vector3.Down * 40f);
        q.Exclude = new Godot.Collections.Array<Rid> { hero.GetRid() };
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count == 0 && ++_misses < 20) return;
        Build(hit.Count > 0 ? hit["position"].AsVector3() : at);
        _built = true;
    }

    void Build(Vector3 pos)
    {
        _post = new Node3D { Position = pos };
        AddChild(_post);
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.24f, 0.13f), Roughness = 0.9f };
        void Box(Vector3 size, Vector3 at) => _post.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = wood });
        Box(new Vector3(0.1f, 1.7f, 0.1f), new Vector3(-0.55f, 0.85f, 0));
        Box(new Vector3(0.1f, 1.7f, 0.1f), new Vector3(0.55f, 0.85f, 0));
        Box(new Vector3(1.3f, 0.8f, 0.06f), new Vector3(0, 1.25f, 0));
        _post.AddChild(new Label3D { Text = "QUEST BOARD", Position = new Vector3(0, 1.95f, 0), FontSize = 48, PixelSize = 0.005f, OutlineSize = 10, Modulate = new Color(1f, 0.82f, 0.4f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled });
        _entry = new Interaction.Entry
        {
            Position = () => _post.GlobalPosition,
            Prompt = () => _menu.Visible ? null : "Quest Board",
            OnUse = () => { _menu.Visible = true; Interaction.Locked = true; },
            Range = 2.4f
        };
        Interaction.Register(_entry);
    }

    public override void _Input(InputEvent e)
    {
        if (!_menu.Visible || Progress.Instance == null) return;
        if (e is not InputEventKey k || !k.Pressed || k.Echo) return;
        if (k.PhysicalKeycode == Key.Key1) Progress.Instance.TakeOrClaimQuest();
        else if (k.PhysicalKeycode == Key.Key2) Progress.Instance.BuyPotion();
        else if (k.PhysicalKeycode == Key.Key3) Progress.Instance.UpgradeSword();
        else if (k.PhysicalKeycode == Key.Key4) Progress.Instance.UpgradeArmor();
        else if (k.PhysicalKeycode == Key.E) { _menu.Visible = false; Interaction.Locked = false; }
        else return;
        GetViewport().SetInputAsHandled();
    }
}
'@

$newFiles = @(
    @{ File = "scripts\World\Progress.cs"; Text = $codeProgress },
    @{ File = "scripts\World\QuestBoard.cs"; Text = $codeQuestBoard }
)

$patches = @(
    @{ File = "scripts\World\KnightFeature.cs"; Mark = 'QuestBoard'
       Old = '        AddChild(new BanditCamp { Name = "BanditCamp" });'
       New = '        AddChild(new BanditCamp { Name = "BanditCamp" });
        AddChild(new Progress { Name = "Progress" });   // change3
        AddChild(new QuestBoard { Name = "QuestBoard" });   // change3' },
    @{ File = "scripts\World\BanditEnemy.cs"; Mark = 'OnBanditKilled'
       Old = 'Play("death_sword"); }'
       New = 'Play("death_sword"); Progress.Instance?.OnBanditKilled(GlobalPosition); }' },
    @{ File = "scripts\World\MeleeCombat.cs"; Mark = 'SwordBonus'
       Old = 'target.TakeHit(Damage[_combo],'
       New = 'target.TakeHit(Damage[_combo] + Progress.SwordBonus,' },
    @{ File = "scripts\World\PlayerHealth.cs"; Mark = 'DamageTaken'
       Old = '_hp -= blocked ? damage * BlockedPart : damage;'
       New = '_hp -= (blocked ? damage * BlockedPart : damage) * Progress.DamageTaken;' },
    @{ File = "scripts\World\PlayerHealth.cs"; Mark = 'public bool Heal'
       Old = '    void Fall()'
       New = '    public bool Heal(float amount)   // change3
    {
        if (_down > 0f || _hp >= MaxHp) return false;
        _hp = Mathf.Min(MaxHp, _hp + amount);
        return true;
    }

    void Fall()' }
)

# 1) prepare everything in memory first: if one anchor is missing, nothing is written
$result = @{}
foreach ($f in $newFiles) { $result[$f.File] = (NL $f.Text) }
foreach ($p in $patches) {
    if (-not $result.ContainsKey($p.File)) { $result[$p.File] = NL ([IO.File]::ReadAllText((Full $p.File))) }
    $text = $result[$p.File]
    if ($text.Contains($p.Mark)) { continue }   # already applied
    $old = NL $p.Old
    if (-not $text.Contains($old)) { throw "Anchor not found in $($p.File): $old  (nothing was changed)" }
    $result[$p.File] = $text.Replace($old, (NL $p.New))
}

# 2) backup, then write
$backup = Full ("_backup\change3_" + (Get-Date -Format "yyyyMMdd_HHmmss"))
New-Item -ItemType Directory -Force -Path $backup | Out-Null
$original = @{}
foreach ($rel in $result.Keys) {
    $path = Full $rel
    if (Test-Path $path) {
        $original[$rel] = [IO.File]::ReadAllBytes($path)
        [IO.File]::WriteAllBytes((Join-Path $backup ((Split-Path $rel -Leaf) + ".bak")), $original[$rel])
    }
    [IO.File]::WriteAllText($path, $result[$rel], $Utf8)
    Write-Host "  written: $rel" -ForegroundColor Green
}
Write-Host "Backup: $backup"

function Restore-All {
    foreach ($rel in $result.Keys) {
        if ($original.ContainsKey($rel)) { [IO.File]::WriteAllBytes((Full $rel), $original[$rel]) }
        else { Remove-Item (Full $rel) -Force -ErrorAction SilentlyContinue }
    }
    Write-Host "All files restored." -ForegroundColor Yellow
}

# 3) build
if (-not $SkipBuild) {
    Write-Host "`n=== dotnet build ===" -ForegroundColor Cyan
    Push-Location $Root
    try {
        $ErrorActionPreference = "Continue"
        $log = & dotnet build 2>&1
        $code = $LASTEXITCODE
        $ErrorActionPreference = "Stop"
    } catch { Restore-All; throw } finally { Pop-Location }
    if ($code -ne 0) {
        $log | Select-String -Pattern "error" | Select-Object -First 20 | Out-Host
        Restore-All
        throw "Build failed. Send me the error lines above."
    }
    Write-Host "Build OK" -ForegroundColor Green
}

Write-Host "`nVillage: Quest Board (E) | H drink potion | walk over coins to collect"

# 4) play
if ($Play) {
    $exe = Join-Path $GodotDir "Godot_v4.3-stable_mono_win64.exe"
    if (-not (Test-Path $exe)) { throw "Godot exe not found: $exe" }
    Start-Process -FilePath $exe -ArgumentList @("--path", "`"$Root`"") -Wait
}