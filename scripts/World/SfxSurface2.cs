using Godot;

// change10 (audio) - jump / land follow the ground; ridden horse hooves follow the ground too.
public partial class Sfx
{
    string SurfaceOf(CharacterBody3D body)
    {
        var pos = body.GlobalPosition;
        var q = PhysicsRayQueryParameters3D.Create(pos + Vector3.Up * 0.5f, pos + Vector3.Down * 2.5f);
        q.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
        var hit = body.GetWorld3D().DirectSpaceState.IntersectRay(q);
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

    string StepKey(string surface)
    {
        foreach (var c in Chain(surface))
            if (_variants.ContainsKey("fs_" + c)) return "fs_" + c;
        return null;
    }

    void PlayJump()
    {
        Play("jump", null, -8f);
        var k = StepKey(SurfaceUnder());
        if (k != null) Play(k, null, -9f);
    }

    void PlayLand()
    {
        var k = StepKey(SurfaceUnder());
        if (k == null) { Play("land", null, -8f); return; }
        Play(k, null, -3f);          // ground texture
        Play("land", null, -13f);    // low thud underneath
    }

    void PlayHoof(CharacterBody3D horse, float speed)
    {
        string surf = SurfaceOf(horse);
        bool hard = surf == "stone" || surf == "wood" || surf == "metal";
        Play("hoof", null, hard ? -6f : -11f);
        if (hard) return;
        var k = StepKey(surf);
        if (k != null) Play(k, null, speed > 9f ? -4f : -7f);
    }
}