using Godot;
using System.Collections.Generic;

// change4 (audio) - sound variations, night crickets, forest ambience, horse hooves, low-HP heartbeat
public partial class Sfx
{
    readonly Dictionary<string, int> _variants = new();
    AudioStreamPlayer _crickets, _forest, _heart;
    float _hoofT;

    void LoadExtra()
    {
        foreach (var name in new[] { "step", "land", "jump", "forest" })
        {
            int n = 0;
            while (Load("sfx", name + (n + 1)) != null) n++;
            if (n > 0) _variants[name] = n;
        }
        Load("sfx", "hoof");
        _crickets = Loop("crickets", -18f);
        _forest = Loop("forest1", -16f);
        _heart = Loop("heartbeat", -4f);
    }

    AudioStreamPlayer Loop(string name, float db)
    {
        var p = Player("SFX");
        p.VolumeDb = db;
        p.Stream = _clips.TryGetValue(name, out var s) ? s : Load("sfx", name);
        return p;
    }

    static void Toggle(AudioStreamPlayer p, bool on)
    {
        if (p.Stream == null) return;
        if (on && !p.Playing) p.Play();
        else if (!on && p.Playing) p.Stop();
    }

    void Extra(float d)
    {
        float night = DayNight.Instance != null ? DayNight.Instance.Night : 0f;
        bool rain = DayNight.Instance != null && DayNight.Instance.Rainy;
        Toggle(_crickets, night > 0.6f && !rain);
        if (!_forest.Playing && _variants.TryGetValue("forest", out var fn)) _forest.Stream = _clips["forest" + GD.RandRange(1, fn)]; Toggle(_forest, night <= 0.6f && !rain);
        var hp = PlayerHealth.Instance;
        Toggle(_heart, hp != null && hp.HpRatio > 0f && hp.HpRatio < 0.3f);

        var horse = HorseMount.Riding;
        _hoofT -= d;
        if (horse == null || !horse.IsOnFloor()) return;
        float speed = new Vector2(horse.Velocity.X, horse.Velocity.Z).Length();
        if (speed < 0.5f || _hoofT > 0f) return;
        _hoofT = speed > 9f ? 0.24f : 0.46f;
        Play("hoof", null, -6f);
    }
}