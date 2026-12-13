using Godot;
using System.Collections.Generic;

// change2 (audio) - SFX, music (day / night / battle), rain, footsteps, camera shake.
// F3 = music volume, F4 = SFX volume (saved). Replace a sound: put your file in assets/audio with the same name.
public partial class Sfx : Node
{
    static Sfx _i;

    // >>> EDIT THESE <<<
    const float MusicDb = -14f;
    const float StepDb = -12f;
    static readonly float[] Levels = { 1f, 0.6f, 0.3f, 0f };
    const string SavePath = "user://kus2_audio.cfg";

    readonly Dictionary<string, AudioStream> _clips = new();
    readonly Dictionary<string, AudioStreamPlayer> _music = new();
    readonly List<AudioStreamPlayer> _pool = new();
    AudioStreamPlayer _rain;
    CharacterBody3D _hero;
    Node _tpp;
    Camera3D _shakeCam;
    int _musicLv, _sfxLv;
    float _scan, _battle, _stepT, _air, _shake;

    public override void _Ready()
    {
        _i = this;
        ProcessMode = ProcessModeEnum.Always;
        Bus("Music"); Bus("SFX");
        foreach (var n in new[] { "swing", "hit", "block", "hurt", "death", "enemy_die", "bow", "gun", "coin", "buy", "potion", "quest", "ui", "step", "jump", "land", "rain" })
            Load("sfx", n);
        for (int k = 0; k < 10; k++) _pool.Add(Player("SFX"));
        foreach (var n in new[] { "day", "night", "battle" })
        {
            var s = Load("music", n);
            if (s == null) continue;
            var p = Player("Music");
            p.Stream = s; p.VolumeDb = -60f;
            _music[n] = p;
        }
        LoadExtra(); LoadNature(); _rain = Player("SFX");
        if (_clips.TryGetValue("rain", out var r)) _rain.Stream = r;
        var c = new ConfigFile();
        if (c.Load(SavePath) == Error.Ok) { _musicLv = (int)c.GetValue("a", "music", 0); _sfxLv = (int)c.GetValue("a", "sfx", 0); }
        Apply();
    }

    static void Bus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        AudioServer.AddBus();
        AudioServer.SetBusName(AudioServer.BusCount - 1, name);
    }

    AudioStreamPlayer Player(string bus)
    {
        var p = new AudioStreamPlayer { Bus = bus };
        AddChild(p);
        return p;
    }

    AudioStream Load(string dir, string name)
    {
        foreach (var ext in new[] { "ogg", "wav", "mp3" })
        {
            string path = $"res://assets/audio/{dir}/{name}.{ext}";
            if (!ResourceLoader.Exists(path)) continue;
            var s = GD.Load<AudioStream>(path);
            if (dir == "music" || name == "rain")
            {
                if (s is AudioStreamOggVorbis o) o.Loop = true;
                if (s is AudioStreamMP3 m) m.Loop = true;
            }
            _clips[name] = s;
            return s;
        }
        GD.Print($"[Sfx] missing: {dir}/{name}");
        return null;
    }

    public static void Play(string name, Vector3? at = null, float db = 0f)
    {
        if (_i == null) return; string key = _i._variants.TryGetValue(name, out var count) ? name + GD.RandRange(1, count) : name; if (!_i._clips.TryGetValue(key, out var s)) return;
        float pitch = name is "quest" or "death" or "ui" ? 1f : (float)GD.RandRange(0.93, 1.07);
        if (at.HasValue)
        {
            var p3 = new AudioStreamPlayer3D { Stream = s, Bus = "SFX", VolumeDb = db, PitchScale = pitch, UnitSize = 8f, MaxDistance = 60f };
            _i.AddChild(p3);
            p3.GlobalPosition = at.Value;
            p3.Finished += p3.QueueFree;
            p3.Play();
            return;
        }
        foreach (var p in _i._pool)
        {
            if (p.Playing) continue;
            p.Stream = s; p.VolumeDb = db; p.PitchScale = pitch; p.Play();
            return;
        }
    }

    public static void Shake(float amount) { if (_i != null) _i._shake = Mathf.Max(_i._shake, amount); }

    void Apply()
    {
        SetBus("Music", Levels[Mathf.PosMod(_musicLv, Levels.Length)]);
        SetBus("SFX", Levels[Mathf.PosMod(_sfxLv, Levels.Length)]);
    }

    static void SetBus(string name, float level)
    {
        int i = AudioServer.GetBusIndex(name);
        AudioServer.SetBusMute(i, level <= 0f);
        AudioServer.SetBusVolumeDb(i, Mathf.LinearToDb(Mathf.Max(level, 0.001f)));
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey k || !k.Pressed || k.Echo) return;
        if (k.PhysicalKeycode == Key.F3) _musicLv = (_musicLv + 1) % Levels.Length;
        else if (k.PhysicalKeycode == Key.F4) _sfxLv = (_sfxLv + 1) % Levels.Length;
        else return;
        Apply();
        var c = new ConfigFile();
        c.SetValue("a", "music", _musicLv); c.SetValue("a", "sfx", _sfxLv);
        c.Save(SavePath);
        Interaction.Instance?.ShowToast($"Music {(int)(Levels[_musicLv] * 100)}%   SFX {(int)(Levels[_sfxLv] * 100)}%", 1.5f);
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        Music(d);
        Steps(d); Extra(d); Nature(d);

        bool rainy = DayNight.Instance != null && DayNight.Instance.Rainy;
        if (_rain.Stream != null)
        {
            if (rainy && !_rain.Playing) { _rain.VolumeDb = -10f; _rain.Play(); }
            else if (!rainy && _rain.Playing) _rain.Stop();
        }

        if (_shakeCam != null && IsInstanceValid(_shakeCam)) { _shakeCam.HOffset = 0f; _shakeCam.VOffset = 0f; }
        if (_shake > 0.001f)
        {
            _shakeCam = GetViewport().GetCamera3D();
            if (_shakeCam != null)
            {
                _shakeCam.HOffset = (float)GD.RandRange(-_shake, _shake);
                _shakeCam.VOffset = (float)GD.RandRange(-_shake, _shake);
            }
            _shake = Mathf.MoveToward(_shake, 0f, d * 0.35f);
        }
    }

    void Music(float d)
    {
        _scan -= d;
        _battle -= d;
        if (_scan <= 0f)
        {
            _scan = 0.5f;
            foreach (var n in GetTree().GetNodesInGroup("bandit"))
                if (n is BanditEnemy b && b.Angry) { _battle = 5f; break; }
        }
        string want = _battle > 0f ? "battle" : DayNight.Instance != null && DayNight.Instance.Night > 0.6f ? "night" : "day";
        if (!_music.ContainsKey(want)) want = "day";
        foreach (var kv in _music)
        {
            var p = kv.Value;
            float goal = kv.Key == want ? MusicDb : -60f;
            if (kv.Key == want && !p.Playing) p.Play();
            p.VolumeDb = Mathf.MoveToward(p.VolumeDb, goal, d * 30f);
            if (kv.Key != want && p.Playing && p.VolumeDb <= -59f) p.Stop();
        }
    }

    void Steps(float d)
    {
        if (_hero == null || !IsInstanceValid(_hero))
        {
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
            _tpp = GetTree().Root.GetNodeOrNull("ThirdPersonPlayer");
        }
        // riding, fallen or in the world editor = no footsteps
        if (_hero == null || !_hero.CanProcess() || _tpp == null || !_tpp.IsPhysicsProcessing()) { _air = 0f; return; }
        if (!_hero.IsOnFloor())
        {
            if (_air == 0f && _hero.Velocity.Y > 3f) Play("jump", null, -8f);
            _air += d;
            return;
        }
        if (_air > 0.35f) Play("land", null, -8f);
        _air = 0f;
        float speed = new Vector2(_hero.Velocity.X, _hero.Velocity.Z).Length();
        _stepT -= d;
        if (speed < 0.5f || _stepT > 0f) return;
        _stepT = speed > 6f ? 0.28f : speed > 3f ? 0.36f : 0.52f;
        Play("step", null, StepDb);
    }
}