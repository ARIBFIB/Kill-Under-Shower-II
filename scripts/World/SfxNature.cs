using Godot;

// change6 (audio) - wind, river, thunder, owl, frogs, campfire
public partial class Sfx
{
    AudioStreamPlayer _wind, _water;
    float _waterT, _waterDist = 999f, _thunderT = 6f, _owlT = 12f, _frogT = 8f;

    void LoadNature()
    {
        foreach (var name in new[] { "thunder", "owl", "frog" })
        {
            int n = 0;
            while (Load("sfx", name + (n + 1)) != null) n++;
            if (n > 0) _variants[name] = n;
        }
        _wind = Loop("wind", -20f);
        _water = Loop("water", -40f);
    }

    public static void Fire(Node3D parent, Vector3 at)
    {
        var s = _i?.Load("sfx", "fire");
        if (s == null) return;
        var p = new AudioStreamPlayer3D { Stream = s, Bus = "SFX", UnitSize = 4f, MaxDistance = 25f };
        parent.AddChild(p);
        p.GlobalPosition = at;
        p.Finished += () => p.Play();
        p.Play();
    }

    Vector3 Around(float r)
    {
        var dir = Vector2.FromAngle((float)GD.RandRange(0.0, Mathf.Tau));
        return _hero.GlobalPosition + new Vector3(dir.X * r, 3f, dir.Y * r);
    }

    float NearestWater(Vector3 at)
    {
        if (!WorldPlan.WaterReady) return 999f;
        foreach (var r in new[] { 0f, 5f, 10f, 18f, 28f })
            for (int k = 0; k < 8; k++)
            {
                var p = new Vector2(at.X, at.Z) + Vector2.FromAngle(Mathf.Tau * k / 8f) * r;
                if (WorldPlan.Wet(p, 0.9f, out _)) return r;
            }
        return 999f;
    }

    void Nature(float d)
    {
        var sky = DayNight.Instance;
        bool rain = sky != null && sky.Rainy;
        bool night = sky != null && sky.Night > 0.6f;
        Toggle(_wind, rain || (sky != null && sky.Cloudy));

        if (_hero == null || !IsInstanceValid(_hero)) return;
        _waterT -= d;
        if (_waterT <= 0f) { _waterT = 0.7f; _waterDist = NearestWater(_hero.GlobalPosition); }
        Toggle(_water, _waterDist < 999f);
        _water.VolumeDb = Mathf.MoveToward(_water.VolumeDb, -8f - Mathf.Min(_waterDist, 28f) * 0.8f, d * 20f);

        _thunderT -= d;
        if (rain && _thunderT <= 0f) { _thunderT = (float)GD.RandRange(12.0, 30.0); Play("thunder", null, -6f); }
        _owlT -= d;
        if (night && !rain && _owlT <= 0f) { _owlT = (float)GD.RandRange(18.0, 45.0); Play("owl", Around(15f)); }
        _frogT -= d;
        if (night && _waterDist < 20f && _frogT <= 0f) { _frogT = (float)GD.RandRange(4.0, 12.0); Play("frog", Around(8f)); }
    }
}