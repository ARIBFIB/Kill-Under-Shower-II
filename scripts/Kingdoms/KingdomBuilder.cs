using Godot;
using System;
using System.Collections.Generic;

// change27 - fills the kingdoms with buildings, props, walls and trees. Only what is near gets built.
public partial class KingdomBuilder : Node3D
{
    // >>> EDIT THESE <<<
    const string Shared = "res://assets/shared/";
    const string Castles = "res://assets/kingdom/castles/";
    const float CastleMax = 40f;
    const string War = "res://assets/kingdom/warzone/";
    const float WarFade = 190f;           // war zone ki cheezein is door se gayab ho jati hain (FPS ke liye)          // bada castle is size (m) tak chhota kiya jata hai
    const string BuildPack = "res://assets/kingdom/medieval/Medieval_Buildings_Sampler/Models/";
    const string PropPack = "res://assets/kingdom/props/Medieval_Props_Sampler/Models/";
    const int BuildingTexture = 1024;     // textures of the building pack are made this small
    const int PropTexture = 512;
    const int WildTrees = 6;              // trees in one 120 m piece of open land
    const float WildCell = 120f;
    const ulong BudgetMs = 6;             // building time allowed in one frame

    class Part { public Mesh Mesh; public Transform3D Local; }
    class Model
    {
        public readonly List<Part>[] Lods = { new(), new(), new() };
        public bool HasLods;
        public Aabb Box;
        public Shape3D Shape;
        public float Reach => Mathf.Max(Box.Size.X, Box.Size.Z) * 0.5f;
    }

    class Town
    {
        public Node3D Node;
        public KingdomData.Kingdom Info;
        public RandomNumberGenerator Rng;
        public readonly List<(Vector2 pos, float r)> Taken = new();
        public readonly Dictionary<string, List<Transform3D>> Small = new();
        public readonly Queue<Action> Jobs = new();
        public readonly List<(Vector2 a, Vector2 b)> Roads = new();
    }

    readonly Dictionary<string, Model> _models = new();
    readonly Dictionary<int, Town> _towns = new();
    readonly Dictionary<Vector2I, (Node3D near, Node3D far)> _wild = new();
    readonly Dictionary<Color, StandardMaterial3D> _paint = new();
    Mesh _cone;
    double _tick;

    FrontierTerrain Land => GetParent().GetNodeOrNull("Frontier") as FrontierTerrain;
    float Ground(Vector2 p) => Land.Height(p.X, p.Y);

    // ------------------------------------------------------------ models
    Model GetModel(string path)
    {
        if (_models.TryGetValue(path, out var cached)) return cached;
        Model model = null;
        try { model = Load(path); }
        catch (Exception ex) { GD.PushWarning($"[Kingdom] {path}: {ex.Message}"); }
        if (model == null) GD.Print("[Kingdom] model missing: " + path);
        _models[path] = model;
        return model;
    }

    Model Load(string path)
    {
        ulong start = Time.GetTicksMsec();
        Node scene = null;
        bool raw = path.StartsWith("res://assets/kingdom");
        if (raw)
        {
            string abs = ProjectSettings.GlobalizePath(path);
            if (!System.IO.File.Exists(abs)) return null;
            var doc = new GltfDocument();
            var state = new GltfState();
            if (doc.AppendFromFile(abs, state) != Error.Ok) return null;
            scene = doc.GenerateScene(state);
        }
        else if (ResourceLoader.Exists(path)) scene = ResourceLoader.Load<PackedScene>(path)?.Instantiate();
        if (scene == null) return null;

        var model = new Model();
        bool first = true;
        Collect(scene, Transform3D.Identity, "", model, ref first);
        scene.Free();
        if (first) return null;
        if (raw && path.StartsWith(Castles)) FitCastle(model); if (raw) Shrink(model, path.StartsWith(PropPack) ? PropTexture : BuildingTexture, path.StartsWith(PropPack));
        GD.Print($"[Kingdom] loaded {path.GetFile()} in {Time.GetTicksMsec() - start} ms");
        return model;
    }

    static void Collect(Node n, Transform3D parent, string names, Model model, ref bool first)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        names += "/" + n.Name.ToString().ToUpper();
        Mesh mesh = null;
        if (n is MeshInstance3D mi) mesh = mi.Mesh;
        else if (n is ImporterMeshInstance3D im && im.Mesh != null) mesh = im.Mesh.GetMesh();
        if (mesh != null)
        {
            int lod = names.Contains("LOD2") ? 2 : names.Contains("LOD1") ? 1 : 0;
            if (lod > 0) model.HasLods = true;
            model.Lods[lod].Add(new Part { Mesh = mesh, Local = t });
            if (lod == 0)
            {
                var box = t * mesh.GetAabb();
                model.Box = first ? box : model.Box.Merge(box);
                first = false;
            }
        }
        foreach (var c in n.GetChildren()) Collect(c, t, names, model, ref first);
    }

    // big pack textures are scaled down once, which saves a lot of video memory
    static void Shrink(Model model, int size, bool dropNormals)
    {
        var done = new Dictionary<Texture2D, Texture2D>();
        var seen = new HashSet<Material>();
        Texture2D Small(Texture2D tex)
        {
            if (tex == null) return null;
            if (done.TryGetValue(tex, out var result)) return result;
            result = tex;
            var img = tex.GetImage();
            if (img != null && Mathf.Max(img.GetWidth(), img.GetHeight()) > size)
            {
                if (img.IsCompressed()) img.Decompress();
                img.Resize(size, size);
                img.GenerateMipmaps();
                result = ImageTexture.CreateFromImage(img);
            }
            done[tex] = result;
            return result;
        }
        foreach (var list in model.Lods)
            foreach (var part in list)
                for (int s = 0; s < part.Mesh.GetSurfaceCount(); s++)
                    if (part.Mesh.SurfaceGetMaterial(s) is BaseMaterial3D m && seen.Add(m))
                    {
                        m.AlbedoTexture = Small(m.AlbedoTexture);
                        if (dropNormals) m.NormalEnabled = false;
                        else m.NormalTexture = Small(m.NormalTexture);
                        m.RoughnessTexture = Small(m.RoughnessTexture);
                        m.MetallicTexture = Small(m.MetallicTexture);
                        m.AOTexture = Small(m.AOTexture);
                        m.EmissionTexture = Small(m.EmissionTexture);
                    }
    }

    // ------------------------------------------------------------ war zone
    // ek cheez kisi random jagah (centre ke aas paas)
    void Drop(Town town, string file, Vector2 ctr, float minD, float maxD, float room)
    {
        for (int a = 0; a < 25; a++)
        {
            var p = ctr + Vector2.FromAngle(town.Rng.RandfRange(0, Mathf.Tau)) * town.Rng.RandfRange(minD, maxD);
            if (!Free(town, p, room, 5f)) continue;
            town.Taken.Add((p, room));
            Building(town, War + file + ".glb", p, town.Rng.RandfRange(0, Mathf.Tau));
            return;
        }
    }

    // ek cheez ek khaas jagah par
    void Place(Town town, string file, Vector2 p, float yaw, float room)
    {
        if (!Free(town, p, room, 5f)) return;
        town.Taken.Add((p, room));
        Building(town, War + file + ".glb", p, yaw);
    }

    // ek hi cheez qatar me, gol kaman ki shakal me (deewar / taar ki line)
    void Arc(Town town, string file, Vector2 ctr, float rad, float a0, int count, float step, float room)
    {
        for (int i = 0; i < count; i++)
        {
            float a = a0 + i * step / rad;
            var p = ctr + Vector2.FromAngle(a) * rad;
            var t = Vector2.FromAngle(a + Mathf.Pi * 0.5f);
            Place(town, file, p, Mathf.Atan2(-t.Y, t.X), room);
        }
    }

    void WarPart(Town town, Vector2 ctr, bool outer, int part)
    {
        var r = town.Rng;
        float k = outer ? 1f : 0.65f;
        int N(int a, int b) => Mathf.Max(1, Mathf.RoundToInt(r.RandiRange(a, b) * k));
        switch (part)
        {
            case 0:   // camp ka dil: tents, camouflage net, tope
                for (int i = N(3, 5); i > 0; i--) Drop(town, "army-tent", ctr, 4f, 20f * k + 6f, 7f);
                for (int i = N(1, 2); i > 0; i--) Drop(town, "camouflage-net", ctr, 4f, 22f * k + 6f, 5.5f);
                for (int i = N(2, 3); i > 0; i--) Drop(town, "field-howitzer", ctr, 6f, 24f * k + 6f, 3.5f);
                break;
            case 1:   // nigrani: towers, tooti imaarat, gadhe
                for (int i = N(2, 3); i > 0; i--) Drop(town, "guard-tower", ctr, 14f, 30f * k + 4f, 3f);
                if (outer) for (int i = N(1, 2); i > 0; i--) Drop(town, "bombed-ruin", ctr, 12f, 32f, 6f);
                for (int i = N(4, 7); i > 0; i--) Drop(town, "shell-crater", ctr, 5f, 34f * k + 4f, 5f);
                break;
            case 2:   // hedgehog + sandbag ka ghera
                for (int i = N(8, 14); i > 0; i--) Drop(town, "anti-tank-hedgehog", ctr, 8f, 36f * k + 4f, 1.6f);
                int bags = N(6, 10);
                for (int i = 0; i < bags; i++)
                {
                    float a = Mathf.Tau * i / bags + r.RandfRange(-0.15f, 0.15f);
                    var p = ctr + Vector2.FromAngle(a) * (14f * k + 4f);
                    Place(town, "sandbag-position", p, Face(ctr, p), 2.4f);
                }
                break;
            case 3:   // blast barrier deewaren
                for (int w = N(2, 3); w > 0; w--)
                    Arc(town, "blast-barrier-wall", ctr, (18f + r.RandfRange(0, 6f)) * k + 4f, r.RandfRange(0, Mathf.Tau), r.RandiRange(5, 12), 4.3f, 2.4f);
                break;
            default:  // bahar ka razor wire
                for (int w = N(2, 3); w > 0; w--)
                    Arc(town, "razor-wire-fence", ctr, (30f + r.RandfRange(0, 6f)) * k + 4f, r.RandfRange(0, Mathf.Tau), r.RandiRange(5, 10), 4.9f, 2.6f);
                break;
        }
    }

    // ------------------------------------------------------------ castles
    static void FitCastle(Model model)
    {
        float size = Mathf.Max(model.Box.Size.X, model.Box.Size.Z);
        if (size <= CastleMax) return;
        float s = CastleMax / size;
        foreach (var list in model.Lods)
            foreach (var part in list)
                part.Local = new Transform3D(Basis.FromScale(Vector3.One * s), Vector3.Zero) * part.Local;
        model.Box = new Aabb(model.Box.Position * s, model.Box.Size * s);
    }

    // har style ka apna castle set (pehla = main castle, baaki chhoti imaarten)
    static string[] CastleFor(KingdomData.Style s, int i)
    {
        switch (s)
        {
            case KingdomData.Style.Fortress:
                switch (i % 3)
                {
                    case 0: return new[] { "moated-castle", "round-corner-tower", "square-wall-tower", "castle-drawbridge" };
                    case 1: return new[] { "castle-keep", "round-corner-tower", "square-wall-tower", "wall-walk-stairs" };
                    default: return new[] { "hilltop-castle", "square-wall-tower", "curtain-wall", "curtain-wall" };
                }
            case KingdomData.Style.Market: return new[] { "fairy-tale-castle", "round-corner-tower" };
            case KingdomData.Style.Farm: return new[] { "motte-and-bailey" };
            case KingdomData.Style.Forest: return new[] { "motte-and-bailey", "square-wall-tower" };
            case KingdomData.Style.River: return new[] { "sea-castle", "round-corner-tower" };
            case KingdomData.Style.Ruins: return new[] { "ruined-castle" };
            case KingdomData.Style.Mining: return new[] { "desert-fortress", "square-wall-tower" };
            default: return new[] { "hilltop-castle", "round-corner-tower" };   // Highland
        }
    }

    // ------------------------------------------------------------ placing
    static float RoadDistance(Town town, Vector2 p)
    {
        float best = 999f;
        foreach (var r in town.Roads) best = Mathf.Min(best, Geometry2D.GetClosestPointToSegment(p, r.a, r.b).DistanceTo(p));
        return best;
    }

    static bool Free(Town town, Vector2 p, float r, float roadGap)
    {
        if (RoadDistance(town, p) < roadGap) return false;
        foreach (var t in town.Taken) if (t.pos.DistanceTo(p) < t.r + r) return false;
        return true;
    }

    // yaw so that the front of a model looks from 'from' to 'to'
    static float Face(Vector2 from, Vector2 to) => Mathf.Atan2(to.X - from.X, to.Y - from.Y);

    void Building(Town town, string path, Vector2 p, float yaw)
    {
        var model = GetModel(path);
        if (model == null) return;
        var holder = new Node3D { Position = new Vector3(p.X, Ground(p), p.Y), Rotation = new Vector3(0, yaw, 0) };
        town.Node.AddChild(holder);
        for (int lod = 0; lod < 3; lod++)
            foreach (var part in model.Lods[lod])
            {
                var mi = new MeshInstance3D { Mesh = part.Mesh, Transform = part.Local, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; if (path.StartsWith(War)) mi.VisibilityRangeEnd = WarFade;
                if (model.HasLods)
                {
                    mi.VisibilityRangeBegin = lod == 0 ? 0f : lod == 1 ? 30f : 65f;
                    mi.VisibilityRangeEnd = lod == 0 ? 30f : lod == 1 ? 65f : 0f;
                }
                holder.AddChild(mi);
            }
        if (model.Shape == null)
        {
            // the lightest version is used for collision
            var faces = new List<Vector3>();
            var parts = model.Lods[2].Count > 0 ? model.Lods[2] : model.Lods[0];
            foreach (var part in parts)
                foreach (var v in part.Mesh.GetFaces()) faces.Add(part.Local * v);
            model.Shape = new ConcavePolygonShape3D { Data = faces.ToArray(), BackfaceCollision = true };
        }
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = model.Shape });
        holder.AddChild(body);
    }

    // tries to find a free spot between two distances from the centre and builds there
    bool PlaceBuilding(Town town, string path, float minR, float maxR, float roadGap = 5.5f)
    {
        var model = GetModel(path);
        if (model == null) return false;
        float reach = model.Reach + 1.0f;
        var c = town.Info.Pos;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            float a = town.Rng.RandfRange(0, Mathf.Tau);
            float d = town.Rng.RandfRange(minR, maxR);
            var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
            if (!Free(town, p, reach, roadGap + reach)) continue;
            town.Taken.Add((p, reach));
            Building(town, path, p, Face(p, c));
            return true;
        }
        return false;
    }

    // small things are collected first and drawn together
    void Item(Town town, string path, Vector2 p, float yaw, float scale = 1f)
    {
        if (!town.Small.TryGetValue(path, out var list)) town.Small[path] = list = new List<Transform3D>();
        var basis = new Basis(Vector3.Up, yaw).Scaled(Vector3.One * scale);
        list.Add(new Transform3D(basis, new Vector3(p.X, Ground(p), p.Y)));
    }

    void Scatter(Town town, string path, int count, float minR, float maxR, float room, float roadGap = 6f, bool trunk = false)
    {
        var c = town.Info.Pos;
        int made = 0;
        for (int attempt = 0; attempt < count * 8 && made < count; attempt++)
        {
            float a = town.Rng.RandfRange(0, Mathf.Tau), d = town.Rng.RandfRange(minR, maxR);
            var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
            if (!Free(town, p, room, roadGap)) continue;
            town.Taken.Add((p, room));
            Item(town, path, p, town.Rng.RandfRange(0, Mathf.Tau), town.Rng.RandfRange(0.9f, 1.1f));
            if (trunk) Trunk(town.Node, new Vector3(p.X, Ground(p), p.Y));
            made++;
        }
    }

    readonly CylinderShape3D _trunkShape = new() { Radius = 0.35f, Height = 3f };
    void Trunk(Node3D parent, Vector3 at)
    {
        var body = new StaticBody3D { Position = at + Vector3.Up * 1.5f };
        body.AddChild(new CollisionShape3D { Shape = _trunkShape });
        parent.AddChild(body);
    }

    void Flush(Node3D parent, string path, List<Transform3D> where, float hideAt)
    {
        var model = GetModel(path);
        if (model == null || where.Count == 0) return;
        // the lightest LOD that still looks fine up close
        var parts = model.Lods[1].Count > 0 ? model.Lods[1] : model.Lods[0];
        var centre = Vector3.Zero;
        foreach (var t in where) centre += t.Origin;
        centre /= where.Count;
        foreach (var part in parts)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = part.Mesh };
            mm.InstanceCount = where.Count;
            for (int i = 0; i < where.Count; i++)
            {
                var t = where[i] * part.Local;
                t.Origin -= centre;
                mm.SetInstanceTransform(i, t);
            }
            var node = new MultiMeshInstance3D { Multimesh = mm, Position = centre, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            if (hideAt > 0) node.VisibilityRangeEnd = hideAt;
            parent.AddChild(node);
        }
    }

    StandardMaterial3D Paint(Color color)
    {
        if (!_paint.TryGetValue(color, out var m)) _paint[color] = m = new StandardMaterial3D { AlbedoColor = color, Roughness = 1f };
        return m;
    }

    // ------------------------------------------------------------ walls, banners, signs
    void Wall(Town town, float radius)
    {
        var c = town.Info.Pos;
        var stone = StoneMaterial();
        int pieces = Mathf.CeilToInt(Mathf.Tau * radius / 6f);
        float length = Mathf.Tau * radius / pieces;
        var box = new BoxMesh { Size = new Vector3(length + 0.15f, 4.2f, 1.2f) };
        var merlon = new BoxMesh { Size = new Vector3(length * 0.4f, 0.8f, 1.2f) };
        var tower = new BoxMesh { Size = new Vector3(3.4f, 7f, 3.4f) };
        var shape = new BoxShape3D { Size = box.Size };
        bool wasGate = false;
        for (int i = 0; i <= pieces; i++)
        {
            float a = Mathf.Tau * (i % pieces) / pieces;
            var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            bool gate = RoadDistance(town, p) < 7.5f;
            float yaw = Face(p, c);
            var at = new Vector3(p.X, Ground(p), p.Y);
            bool corner = gate != wasGate && i > 0;
            wasGate = gate;
            if (i == pieces) break;
            if (corner || i % 12 == 0 && !gate)
            {
                float b = corner && gate ? Mathf.Tau * (i - 1) / pieces : a;
                var q = c + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius;
                town.Node.AddChild(new MeshInstance3D { Mesh = tower, MaterialOverride = stone, Position = new Vector3(q.X, Ground(q) + 3.2f, q.Y), Rotation = new Vector3(0, Face(q, c), 0) });
            }
            if (gate) continue;
            town.Node.AddChild(new MeshInstance3D { Mesh = box, MaterialOverride = stone, Position = at + Vector3.Up * 1.9f, Rotation = new Vector3(0, yaw, 0) });
            town.Node.AddChild(new MeshInstance3D { Mesh = merlon, MaterialOverride = stone, Position = at + Vector3.Up * 4.4f, Rotation = new Vector3(0, yaw, 0) });
            var body = new StaticBody3D { Position = at + Vector3.Up * 1.9f, Rotation = new Vector3(0, yaw, 0) };
            body.AddChild(new CollisionShape3D { Shape = shape });
            town.Node.AddChild(body);
        }
    }

    StandardMaterial3D _stone;
    StandardMaterial3D StoneMaterial()
    {
        if (_stone != null) return _stone;
        _stone = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.60f, 0.56f), Roughness = 1f, Uv1Triplanar = true, Uv1WorldTriplanar = true, Uv1Scale = Vector3.One * 0.45f };
        string abs = ProjectSettings.GlobalizePath("res://assets/ground_tex/sidewalk_b_color.png");
        if (System.IO.File.Exists(abs))
        {
            var img = Image.LoadFromFile(abs);
            img.Resize(512, 512);
            img.GenerateMipmaps();
            _stone.AlbedoTexture = ImageTexture.CreateFromImage(img);
            _stone.AlbedoColor = Colors.White;
        }
        return _stone;
    }

    void Banner(Town town, Vector2 p)
    {
        var at = new Vector3(p.X, Ground(p), p.Y);
        var color = KingdomData.StyleColors[(int)town.Info.Style];
        town.Node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.14f, 5f, 0.14f) }, MaterialOverride = Paint(new Color(0.25f, 0.17f, 0.1f)), Position = at + Vector3.Up * 2.5f });
        town.Node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.1f, 1.9f, 0.05f) }, MaterialOverride = Paint(color), Position = at + new Vector3(0.62f, 3.9f, 0), VisibilityRangeEnd = 160f });
    }

    void Sign(Town town)
    {
        var c = town.Info.Pos;
        town.Node.AddChild(new Label3D
        {
            Text = town.Info.Name + "\n" + KingdomData.StyleNames[(int)town.Info.Style],
            Position = new Vector3(c.X, Ground(c) + 9f, c.Y),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 96, PixelSize = 0.012f, OutlineSize = 24, VisibilityRangeEnd = 220f
        });
    }

    // ------------------------------------------------------------ kingdom layouts
    Town Plan(int index)
    {
        var k = KingdomData.All[index];
        var town = new Town { Info = k, Rng = new RandomNumberGenerator { Seed = (ulong)(KingdomData.Seed + index * 977) } };
        town.Node = new Node3D { Name = "Town_" + k.Name };
        AddChild(town.Node);
        foreach (var road in KingdomData.Roads)
            for (int i = 0; i + 1 < road.Points.Length; i++)
                if (Geometry2D.GetClosestPointToSegment(k.Pos, road.Points[i], road.Points[i + 1]).DistanceTo(k.Pos) < k.Radius + 40f)
                    town.Roads.Add((road.Points[i], road.Points[i + 1]));

        var c = k.Pos;
        float R = k.Radius;
        var style = k.Style;
        Sign(town);
        town.Taken.Add((c, 6f));

        // centre square
        town.Jobs.Enqueue(() =>
        {
            for (int i = 0; i < 40 && town.Taken.Count < 2; i++)
            {
                var p = c + Vector2.FromAngle(town.Rng.RandfRange(0, Mathf.Tau)) * town.Rng.RandfRange(7f, 14f);
                if (!Free(town, p, 2f, 6f)) continue;
                town.Taken.Add((p, 2f));
                Item(town, Shared + (style == KingdomData.Style.Ruins ? "shrine_altar.glb" : "stone_well.glb"), p, Face(p, c));
            }
            for (int i = 0; i < 6; i++)
            {
                var p = c + Vector2.FromAngle(Mathf.Tau * i / 6f + 0.4f) * 11f;
                if (RoadDistance(town, p) > 5.5f) Banner(town, p);
            }
        });

        // castles (Home Village ko chhor kar har kingdom me)
        if (index > 0)
        {
            var castleSet = CastleFor(style, index);
            for (int ci = 0; ci < castleSet.Length; ci++)
            {
                string cp = Castles + castleSet[ci] + ".glb";
                bool grand = ci == 0;
                town.Jobs.Enqueue(() => PlaceBuilding(town, cp, grand ? 30f : 22f, grand ? R * 0.55f : R * 0.85f, 4f));
            }
        }

        // the main building
        string main = KingdomData.Landmark[(int)style];
        if (main != "") town.Jobs.Enqueue(() => PlaceBuilding(town, BuildPack + main + ".glb", 18f, R * 0.5f));
        else if (style == KingdomData.Style.Ruins) town.Jobs.Enqueue(() => PlaceBuilding(town, Shared + "ruined_chapel.glb", 16f, R * 0.4f));
        if (style == KingdomData.Style.Farm) town.Jobs.Enqueue(() => PlaceBuilding(town, Shared + "windmill.glb", R * 0.45f, R * 0.85f));
        if (style == KingdomData.Style.Forest || style == KingdomData.Style.Ruins) town.Jobs.Enqueue(() => PlaceBuilding(town, Shared + "watchtower.glb", R * 0.5f, R * 0.85f));
        if (style == KingdomData.Style.Fortress)
            for (int i = 0; i < 2; i++) town.Jobs.Enqueue(() => PlaceBuilding(town, BuildPack + "Granite_Legion_Watchtower_III.glb", R * 0.55f, R * 0.8f));

        // market stalls
        if (style == KingdomData.Style.Market || style == KingdomData.Style.River)
            for (int i = 0; i < 6; i++) town.Jobs.Enqueue(() => PlaceBuilding(town, Shared + (town.Rng.Randf() < 0.75f ? "market_stall.glb" : "fair_tent.glb"), 10f, 28f, 3.5f));

        // houses, a different mix for every style
        string[] mix = style switch
        {
            KingdomData.Style.Fortress => new[] { BuildPack + "Avonmere_House_II.glb", Shared + "cottage.glb", Shared + "cottage.glb", Shared + "barn.glb" },
            KingdomData.Style.Market => new[] { BuildPack + "Avonmere_House_II.glb", BuildPack + "Avonmere_House_II.glb", Shared + "cottage.glb" },
            KingdomData.Style.Farm => new[] { Shared + "cottage.glb", Shared + "barn.glb", Shared + "chicken_coop.glb" },
            KingdomData.Style.Highland => new[] { Shared + "cottage.glb", Shared + "cottage.glb", Shared + "barn.glb", BuildPack + "Wolfhold_Barracks_II.glb" },
            KingdomData.Style.Ruins => new[] { Shared + "ruined_chapel.glb", Shared + "cottage.glb" },
            KingdomData.Style.Mining => new[] { Shared + "barn.glb", Shared + "cottage.glb", Shared + "chicken_coop.glb" },
            _ => new[] { Shared + "cottage.glb", BuildPack + "Avonmere_House_II.glb", Shared + "chicken_coop.glb" },
        };
        int houses = style == KingdomData.Style.Ruins ? Mathf.Min(k.Houses, 7) : k.Houses;
        float outer = style == KingdomData.Style.Fortress ? R * 0.82f : R * 0.92f;
        for (int i = 0; i < houses; i++)
        {
            string pick = mix[i % mix.Length];
            float from = Mathf.Lerp(16f, outer * 0.6f, i / (float)Mathf.Max(1, houses));
            town.Jobs.Enqueue(() => PlaceBuilding(town, pick, from, outer));
        }

        if (style == KingdomData.Style.Fortress) town.Jobs.Enqueue(() => Wall(town, R * 0.95f));

        // war zone (Home Village ko chhor kar): bahar ek bada camp + andar ek morcha-bandi
        if (index > 0)
        {
            float wa = index * 2.39996f;
            var outerAt = c + Vector2.FromAngle(wa) * (R + 48f);
            var innerAt = c + Vector2.FromAngle(wa + 2.4f) * (R * 0.62f);
            for (int wp = 0; wp < 5; wp++)
            {
                int part = wp;
                town.Jobs.Enqueue(() => WarPart(town, outerAt, true, part));
                town.Jobs.Enqueue(() => WarPart(town, innerAt, false, part));
            }
        }

        // props around the town
        town.Jobs.Enqueue(() =>
        {
            Scatter(town, PropPack + "Barrel.glb", 10, 9f, R * 0.8f, 0.9f, 5.5f);
            Scatter(town, PropPack + "Crates.glb", 8, 9f, R * 0.8f, 1.1f, 5.5f);
            Scatter(town, PropPack + "Grain_Sacks.glb", 7, 9f, R * 0.8f, 0.8f, 5.5f);
            Scatter(town, PropPack + "Hay_Bale.glb", style == KingdomData.Style.Farm ? 18 : 4, 20f, R, 1.1f, 6f);
        });
        town.Jobs.Enqueue(() =>
        {
            for (int i = 0; i < 10; i++)
            {
                var p = c + Vector2.FromAngle(town.Rng.RandfRange(0, Mathf.Tau)) * town.Rng.RandfRange(12f, R * 0.85f);
                float gap = RoadDistance(town, p);
                if (gap > 5.5f && gap < 10f && Free(town, p, 0.6f, 5.5f)) { town.Taken.Add((p, 0.6f)); Item(town, Shared + "lamp_post.glb", p, 0); }
            }
            Scatter(town, Shared + "bench.glb", 4, 10f, R * 0.6f, 1.2f);
            Scatter(town, Shared + "notice_board.glb", 1, 9f, 20f, 1.4f);
        });
        town.Jobs.Enqueue(() =>
        {
            switch (style)
            {
                case KingdomData.Style.Farm:
                    Scatter(town, Shared + "scarecrow.glb", 3, R * 0.5f, R, 2f);
                    Scatter(town, Shared + "wheelbarrow.glb", 4, 15f, R * 0.8f, 1.2f);
                    Scatter(town, Shared + "fence_kit.glb", 24, R * 0.6f, R, 1.8f);
                    break;
                case KingdomData.Style.Highland:
                    Scatter(town, Shared + "training_dummy.glb", 8, 15f, R * 0.7f, 1.4f);
                    Scatter(town, Shared + "standing_stones.glb", 5, R * 0.7f, R, 2.2f);
                    break;
                case KingdomData.Style.Ruins:
                    Scatter(town, Shared + "standing_stones.glb", 14, 12f, R, 2.2f);
                    Scatter(town, Shared + "tree_stump.glb", 10, 15f, R, 1f);
                    break;
                case KingdomData.Style.Mining:
                    Scatter(town, Shared + "crystal_cluster.glb", 16, 15f, R, 1.2f);
                    Scatter(town, Shared + "horse_cart.glb", 3, 14f, R * 0.7f, 2.2f);
                    Scatter(town, Shared + "wheelbarrow.glb", 6, 12f, R * 0.8f, 1.2f);
                    break;
                case KingdomData.Style.River:
                    Scatter(town, Shared + "rowboat.glb", 5, R * 0.4f, R * 0.9f, 2.5f);
                    Scatter(town, Shared + "sled.glb", 3, 15f, R * 0.7f, 1.4f);
                    break;
                case KingdomData.Style.Market:
                    Scatter(town, Shared + "horse_cart.glb", 4, 14f, R * 0.7f, 2.2f);
                    Scatter(town, Shared + "water_trough.glb", 3, 14f, R * 0.7f, 1.4f);
                    break;
                default:
                    Scatter(town, Shared + "hedge.glb", 12, 15f, R * 0.8f, 1.8f);
                    break;
            }
        });
        town.Jobs.Enqueue(() =>
        {
            int count = style == KingdomData.Style.Forest ? 26 : style == KingdomData.Style.Mining || style == KingdomData.Style.Fortress ? 6 : 12;
            Scatter(town, Shared + (style == KingdomData.Style.Highland ? "fir_tree.glb" : "oak_tree.glb"), count / 2, R * 0.55f, R + 25f, 3.2f, 8f, true);
            Scatter(town, Shared + (style == KingdomData.Style.River ? "willow_tree.glb" : "birch_tree.glb"), count - count / 2, R * 0.55f, R + 25f, 3.2f, 8f, true);
        });
        // draw the collected small things, one model per step
        town.Jobs.Enqueue(() =>
        {
            foreach (var kv in town.Small)
            {
                string path = kv.Key;
                var list = kv.Value;
                bool tree = path.Contains("_tree") || path.Contains("standing");
                town.Jobs.Enqueue(() => Flush(town.Node, path, list, tree ? 0f : R + 60f));
            }
        });
        return town;
    }

    // ------------------------------------------------------------ open land
    Mesh Cone()
    {
        if (_cone != null) return _cone;
        var m = new CylinderMesh { TopRadius = 0f, BottomRadius = 2.4f, Height = 7f, RadialSegments = 6, Rings = 1 };
        m.Material = Paint(new Color(0.16f, 0.30f, 0.16f));
        return _cone = m;
    }

    // real trees nearby, very cheap cone shapes further away
    (Node3D near, Node3D far) Wild(Vector2I cell)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(KingdomData.Seed + (cell.X + 100) * 7919 + (cell.Y + 100)) };
        var near = new Node3D();
        var far = new Node3D();
        AddChild(near); AddChild(far);
        string[] kinds = { "fir_tree.glb", "birch_tree.glb", "oak_tree.glb" };
        string kind = Shared + kinds[rng.RandiRange(0, kinds.Length - 1)];
        var trees = new List<Transform3D>();
        var cones = new List<Vector3>();
        for (int i = 0; i < WildTrees; i++)
        {
            var p = new Vector2((cell.X + rng.Randf()) * WildCell, (cell.Y + rng.Randf()) * WildCell);
            if (Mathf.Abs(p.X) < 615f && Mathf.Abs(p.Y) < 615f) continue;
            if (Mathf.Abs(p.X) > KingdomData.WorldHalf || Mathf.Abs(p.Y) > KingdomData.WorldHalf) continue;
            bool blocked = false;
            foreach (var k in KingdomData.All) if (k.Pos.DistanceTo(p) < k.Radius + 30f) { blocked = true; break; }
            if (!blocked)
                foreach (var road in KingdomData.Roads)
                {
                    for (int s = 0; s + 1 < road.Points.Length && !blocked; s++)
                        blocked = Geometry2D.GetClosestPointToSegment(p, road.Points[s], road.Points[s + 1]).DistanceTo(p) < 10f;
                    if (blocked) break;
                }
            if (!blocked && RailBuilder.NearRail(p, 9f)) blocked = true;  // change31
            if (!blocked && WorldPlan.NearWater(p, 6f)) blocked = true;   // change2
            if (blocked) continue;
            var at = new Vector3(p.X, Ground(p) - 0.1f, p.Y);
            trees.Add(new Transform3D(new Basis(Vector3.Up, rng.RandfRange(0, Mathf.Tau)).Scaled(Vector3.One * rng.RandfRange(0.8f, 1.2f)), at));
            cones.Add(at);
            Trunk(near, at);
        }
        Flush(near, kind, trees, 0f);
        if (cones.Count > 0)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Cone() };
            mm.InstanceCount = cones.Count;
            for (int i = 0; i < cones.Count; i++) mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, cones[i] + Vector3.Up * 4.2f));
            far.AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        return (near, far);
    }

    // ------------------------------------------------------------ streaming
    void Update(Vector3 at, float view)
    {
        var p = new Vector2(at.X, at.Z);
        for (int i = 1; i < KingdomData.All.Count; i++)
        {
            var k = KingdomData.All[i];
            float d = p.DistanceTo(k.Pos) - k.Radius;
            bool exists = _towns.ContainsKey(i);
            if (!exists && d < view + 60f) _towns[i] = Plan(i);
            else if (exists && d > view + 190f) { _towns[i].Node.QueueFree(); _towns.Remove(i); }
        }

        var centre = new Vector2I(Mathf.FloorToInt(at.X / WildCell), Mathf.FloorToInt(at.Z / WildCell));
        int r = Mathf.Clamp(Mathf.CeilToInt(view / WildCell) + 1, 2, 3);
        bool made = false;
        for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                var cell = centre + new Vector2I(dx, dz);
                if (cell.X >= -5 && cell.X < 5 && cell.Y >= -5 && cell.Y < 5) continue;
                if (!_wild.ContainsKey(cell))
                {
                    if (made) continue;              // one new piece per update
                    _wild[cell] = Wild(cell);
                    made = true;
                }
                bool close = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) <= 1;
                var pair = _wild[cell];
                pair.near.Visible = close;
                pair.far.Visible = !close;
            }
        var gone = new List<Vector2I>();
        foreach (var key in _wild.Keys)
            if (Mathf.Max(Mathf.Abs(key.X - centre.X), Mathf.Abs(key.Y - centre.Y)) > r + 1) gone.Add(key);
        foreach (var key in gone) { _wild[key].near.QueueFree(); _wild[key].far.QueueFree(); _wild.Remove(key); }
    }

    public override void _Process(double delta)
    {
        var land = Land;
        if (land == null || !land.Ready_) return;
        var cam = GetViewport().GetCamera3D();
        if (cam == null) return;

        _tick += delta;
        if (_tick >= 0.25) { _tick = 0; Update(cam.GlobalPosition, Mathf.Min(cam.Far, 350f)); }

        // build the nearest unfinished town, a little every frame
        Town next = null;
        float best = float.MaxValue;
        var here = new Vector2(cam.GlobalPosition.X, cam.GlobalPosition.Z);
        foreach (var town in _towns.Values)
            if (town.Jobs.Count > 0 && here.DistanceTo(town.Info.Pos) < best) { next = town; best = here.DistanceTo(town.Info.Pos); }
        if (next == null) return;
        ulong start = Time.GetTicksMsec();
        while (next.Jobs.Count > 0 && Time.GetTicksMsec() - start < BudgetMs)
        {
            var job = next.Jobs.Dequeue();
            try { job(); }
            catch (Exception ex) { GD.PushWarning($"[Kingdom] {next.Info.Name}: {ex.Message}"); }
        }
    }
}