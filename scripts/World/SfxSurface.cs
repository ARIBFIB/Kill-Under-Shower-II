using Godot;
using System.Collections.Generic;

// change9 (audio) - footsteps change with the ground under the hero, farm animals make noise when you walk past.
// Replace a sound: put your file in assets/audio/sfx as fs_<surface><n>.wav or an_<animal><n>.wav (n = 1, 2, 3 ...)
public partial class Sfx
{
    // >>> EDIT THESE <<<
    const float AnimalRange = 38f;       // animals further than this stay quiet
    const float AnimalDb = -2f;
    const float PlazaRadius = 4.5f;      // same numbers as GroundPainter
    const float YardRadius = 6.5f;
    static readonly Vector2 Plaza = new Vector2(-7f, 0f);

    static readonly string[] Surfaces = { "grass", "dirt", "gravel", "stone", "wood", "sand", "snow", "water", "metal", "leaves" };
    static readonly string[] AnimalClips = { "cow", "sheep", "pig", "goat", "chicken", "horse", "duck", "dog", "cat", "donkey", "turkey", "goose" };

    readonly List<(Node3D Node, string Key)> _animals = new();
    float _animScan, _animT = 6f;

    bool HasClip(string n)
    {
        foreach (var e in new[] { "ogg", "wav", "mp3" })
            if (ResourceLoader.Exists($"res://assets/audio/sfx/{n}.{e}")) return true;
        return false;
    }

    void LoadSet(string name)
    {
        int n = 0;
        while (HasClip(name + (n + 1)) && Load("sfx", name + (n + 1)) != null) n++;
        if (n > 0) _variants[name] = n;
    }

    void LoadSurface()
    {
        foreach (var s in Surfaces) LoadSet("fs_" + s);
        foreach (var a in AnimalClips) LoadSet("an_" + a);
    }

    // ------------------------------------------------------------ footsteps
    static string ByName(string n)
    {
        if (n.Contains("bridge") || n.Contains("boardwalk") || n.Contains("plank") || n.Contains("wood") || n.Contains("deck") || n.Contains("floor")) return "wood";
        if (n.Contains("road") || n.Contains("stone") || n.Contains("rock") || n.Contains("cobble") || n.Contains("castle") || n.Contains("wall")) return "stone";
        if (n.Contains("water")) return "water";
        return null;
    }

    static string[] Chain(string s) => s switch
    {
        "grass" => new[] { "grass", "leaves", "dirt" },
        "dirt" => new[] { "dirt", "gravel", "grass" },
        "gravel" => new[] { "gravel", "dirt", "stone" },
        "stone" => new[] { "stone", "gravel", "wood" },
        "wood" => new[] { "wood", "stone" },
        "sand" => new[] { "sand", "dirt", "gravel" },
        "snow" => new[] { "snow", "grass" },
        "water" => new[] { "water", "dirt" },
        _ => new[] { s, "grass" }
    };

    string SurfaceUnder()
    {
        var pos = _hero.GlobalPosition;
        var q = PhysicsRayQueryParameters3D.Create(pos + Vector3.Up * 0.5f, pos + Vector3.Down * 2f);
        q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = _hero.GetWorld3D().DirectSpaceState.IntersectRay(q);
        if (hit.Count > 0 && hit["collider"].AsGodotObject() is Node col)
        {
            int up = 0;
            for (Node n = col; n != null && up < 4; n = n.GetParent(), up++)
            {
                string s = ByName(n.Name.ToString().ToLower());
                if (s != null) return s;
            }
        }
        var p2 = new Vector2(pos.X, pos.Z);
        if (WorldPlan.Wet(p2, 0.9f, out _)) return "water";
        if (p2.DistanceTo(Plaza) < PlazaRadius) return "stone";
        foreach (var h in GetTree().GetNodesInGroup("kus_house"))
            if (h is Node3D h3 && p2.DistanceTo(new Vector2(h3.GlobalPosition.X, h3.GlobalPosition.Z)) < YardRadius) return "gravel";
        var biome = WorldPlan.BiomeAt(p2);
        return biome == WorldPlan.Biome.Badlands ? "sand" : biome == WorldPlan.Biome.Highlands ? "dirt" : "grass";
    }

    void PlayStep(float speed)
    {
        string key = null;
        foreach (var c in Chain(SurfaceUnder()))
            if (_variants.ContainsKey("fs_" + c)) { key = "fs_" + c; break; }
        float db = StepDb + (speed > 6f ? 2f : speed < 2.5f ? -3f : 0f);
        Play(key ?? "step", null, db);
    }

    // ------------------------------------------------------------ animals
    static string AnimalKey(string n)
    {
        if (n.Contains("cart") || n.Contains("coop") || n.Contains("cowboy") || n.Contains("skull") || n.Contains("horns")) return null;
        if (n.Contains("cow")) return "cow";
        if (n.Contains("sheep")) return "sheep";
        if (n.Contains("pig")) return "pig";
        if (n.Contains("goat")) return "goat";
        if (n.Contains("rooster") || n.Contains("chicken")) return "chicken";
        if (n.Contains("horse")) return "horse";
        if (n.Contains("duck")) return "duck";
        if (n.Contains("donkey")) return "donkey";
        return null;
    }

    void ScanAnimals()
    {
        _animals.Clear();
        foreach (var rootName in new[] { "Village", "WorldEdits" })
        {
            var root = GetTree().Root.FindChild(rootName, true, false);
            if (root == null) continue;
            foreach (var c in root.GetChildren())
            {
                if (c is not Node3D n3) continue;
                string key = AnimalKey(c.Name.ToString().ToLower());
                if (key != null && _variants.ContainsKey("an_" + key)) _animals.Add((n3, key));
            }
        }
    }

    void Animals(float d)
    {
        if (_hero == null || !IsInstanceValid(_hero)) return;
        _animScan -= d;
        if (_animScan <= 0f) { _animScan = 10f; ScanAnimals(); }
        _animT -= d;
        if (_animT > 0f) return;
        _animT = (float)GD.RandRange(2.5, 7.0);
        var sky = DayNight.Instance;
        bool night = sky != null && sky.Night > 0.6f;
        if (sky != null && sky.Rainy) _animT += 6f;

        var near = new List<(Node3D Node, string Key)>();
        foreach (var a in _animals)
        {
            if (!IsInstanceValid(a.Node) || !a.Node.Visible) continue;
            if (night && a.Key == "chicken") continue;
            if (a.Node.GlobalPosition.DistanceTo(_hero.GlobalPosition) < AnimalRange) near.Add(a);
        }
        if (near.Count == 0) return;
        var pick = near[GD.RandRange(0, near.Count - 1)];
        Play("an_" + pick.Key, pick.Node.GlobalPosition + Vector3.Up * 1f, AnimalDb + (night ? -6f : 0f));
    }
}