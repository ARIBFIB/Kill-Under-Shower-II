using Godot;
using System;
using System.Collections.Generic;

// change10 - stone block plinth that follows the terrain, brick trim on top, loose rocks at the bottom
public static class HouseFoundation
{
    // >>> EDIT THESE <<<
    const float TopOverlap = 0.18f;   // how far the stones cover the bottom of the house
    const float Outward = 0.10f;      // how far the plinth sticks out
    const float RowHeight = 0.24f;
    const float Depth = 0.30f;        // stone thickness
    const float Bury = 0.35f;         // how deep the stones go into the ground
    const float MaxDrop = 3.0f;       // deepest allowed plinth
    const float RockSpacing = 0.75f;

    public static Node3D Build(Node parent, Node3D house, Aabb foot, float baseY, float fallbackY,
                               Func<float, float, float> terrain)
    {
        var root = new Node3D { Name = "Foundation_" + house.Name };
        parent.AddChild(root);
        root.GlobalTransform = Transform3D.Identity;

        var rng = new RandomNumberGenerator
        {
            Seed = (ulong)(Mathf.Abs(Mathf.RoundToInt(house.GlobalPosition.X * 31 + house.GlobalPosition.Z * 977)) + 7)
        };
        var batches = new Dictionary<string, (Mesh mesh, Material mat, List<Transform3D> list)>();

        void Add(string id, Mesh mesh, string tex, float tile, Transform3D t)
        {
            string key = id + tex;
            if (!batches.TryGetValue(key, out var b))
            {
                b = (mesh, StoneKit.Material(tex, tile), new List<Transform3D>());
                batches[key] = b;
            }
            b.list.Add(t);
        }

        var cube = new BoxMesh { Size = Vector3.One };
        var rocks = new[] { StoneKit.Rock(3), StoneKit.Rock(11), StoneKit.Rock(27) };
        string Pick(string[] a) => a[rng.RandiRange(0, a.Length - 1)];
        // one or two textures per house so it does not look like patchwork
        string stoneA = Pick(StoneKit.Foundation), stoneB = Pick(StoneKit.Foundation);
        string trim = Pick(StoneKit.Trim);

        var lo = foot.Position - new Vector3(Outward, 0, Outward);
        var hi = foot.End + new Vector3(Outward, 0, Outward);
        var corners = new[]
        {
            house.GlobalTransform * new Vector3(lo.X, foot.Position.Y, lo.Z),
            house.GlobalTransform * new Vector3(hi.X, foot.Position.Y, lo.Z),
            house.GlobalTransform * new Vector3(hi.X, foot.Position.Y, hi.Z),
            house.GlobalTransform * new Vector3(lo.X, foot.Position.Y, hi.Z)
        };
        var center = (corners[0] + corners[2]) * 0.5f;
        float top = baseY + TopOverlap;

        var body = new StaticBody3D { Name = "FoundationCol" };
        root.AddChild(body);

        for (int e = 0; e < 4; e++)
        {
            Vector3 a = corners[e], b = corners[(e + 1) % 4];
            a.Y = 0; b.Y = 0;
            float len = a.DistanceTo(b);
            if (len < 0.3f) continue;
            var dir = (b - a) / len;
            var side = dir.Cross(Vector3.Up);
            var outDir = side.Dot((a + b) * 0.5f - new Vector3(center.X, 0, center.Z)) >= 0 ? side : -side;

            int count = Mathf.Max(2, Mathf.CeilToInt(len / 0.5f) + 1);
            var ground = new float[count];
            for (int i = 0; i < count; i++)
            {
                var p = a + dir * (len * i / (count - 1));
                float y = terrain(p.X, p.Z);
                ground[i] = float.IsNaN(y) ? fallbackY : y;
            }
            float GroundAt(float s)
            {
                float f = Mathf.Clamp(s / len, 0, 1) * (count - 1);
                int i = Mathf.Min((int)f, count - 2);
                return Mathf.Lerp(ground[i], ground[i + 1], f - i);
            }

            Transform3D Place(float s, float y, float off, Vector3 size) =>
                new Transform3D(new Basis(dir * size.X, Vector3.Up * size.Y, side * size.Z),
                                a + dir * s + outDir * off + Vector3.Up * y);

            // solid backing wall + collision, so there is no see-through hole
            for (int i = 0; i < count - 1; i++)
            {
                float seg = len / (count - 1), s = seg * (i + 0.5f);
                float bottom = Mathf.Max(top - MaxDrop, Mathf.Min(ground[i], ground[i + 1]) - Bury);
                float h = top - bottom;
                if (h <= 0.05f) continue;
                Add("core", cube, StoneKit.Walls[0], 1.0f, Place(s, bottom + h * 0.5f, -Depth * 0.5f, new Vector3(seg + 0.02f, h, 0.14f)));
                var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(seg + 0.02f, h, Depth) } };
                body.AddChild(shape);
                shape.GlobalTransform = new Transform3D(new Basis(dir, Vector3.Up, dir.Cross(Vector3.Up)),
                                                        a + dir * s - outDir * (Depth * 0.35f) + Vector3.Up * (bottom + h * 0.5f));
            }

            // staggered stone blocks, row by row from the top down
            for (int row = 0; row < Mathf.CeilToInt(MaxDrop / RowHeight); row++)
            {
                float rowTop = top - row * RowHeight;
                float s = row % 2 == 0 ? 0f : -0.25f;
                while (s < len)
                {
                    float w = rng.RandfRange(0.38f, 0.72f);
                    float s0 = Mathf.Max(0, s), s1 = Mathf.Min(len, s + w);
                    s += w;
                    if (s1 - s0 < 0.08f) continue;
                    float mid = (s0 + s1) * 0.5f;
                    float lowest = Mathf.Min(GroundAt(s0), GroundAt(s1));
                    if (rowTop < lowest - 0.05f) continue;                 // fully underground
                    if (rowTop - RowHeight < lowest - Bury - RowHeight) continue;
                    var size = new Vector3(s1 - s0 - 0.025f, RowHeight - 0.02f, Depth * rng.RandfRange(0.85f, 1.15f));
                    Add("block", cube, rng.Randf() < 0.7f ? stoneA : stoneB, 1.4f,
                        Place(mid, rowTop - RowHeight * 0.5f, rng.RandfRange(-0.05f, -0.01f), size));
                }
            }

            // brick trim along the top edge
            int bricks = Mathf.Max(1, Mathf.RoundToInt(len / 0.42f));
            float bw = len / bricks;
            for (int i = 0; i < bricks; i++)
                Add("trim", cube, trim, 2.0f, Place(bw * (i + 0.5f), top + 0.05f, -0.02f, new Vector3(bw - 0.025f, 0.11f, Depth + 0.08f)));

            // loose rocks and a few fallen bricks where the plinth meets the ground
            for (float s = rng.RandfRange(0.1f, 0.5f); s < len; s += RockSpacing * rng.RandfRange(0.6f, 1.5f))
            {
                var p = a + dir * s + outDir * rng.RandfRange(0.08f, 0.45f);
                float y = terrain(p.X, p.Z);
                if (float.IsNaN(y)) y = fallbackY;
                var spin = new Basis(Vector3.Up, rng.RandfRange(0, Mathf.Tau));
                if (rng.Randf() < 0.75f)
                {
                    float size = rng.RandfRange(0.18f, 0.48f);
                    Add("rock" + rng.RandiRange(0, 2), rocks[rng.RandiRange(0, 2)], Pick(StoneKit.Rocks), 1.6f,
                        new Transform3D(spin.Scaled(Vector3.One * size), new Vector3(p.X, y + size * 0.12f, p.Z)));
                }
                else
                    Add("loose", StoneKit.Brick(), Pick(StoneKit.Bricks), 2.0f,
                        new Transform3D(spin, new Vector3(p.X, y + 0.06f, p.Z)));
            }
        }

        foreach (var kv in batches)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = kv.Value.mesh };
            mm.InstanceCount = kv.Value.list.Count;
            for (int i = 0; i < kv.Value.list.Count; i++) mm.SetInstanceTransform(i, kv.Value.list[i]);
            root.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = kv.Value.mat });
        }
        return root;
    }
}