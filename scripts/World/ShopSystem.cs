using Godot;
using System.Collections.Generic;

// change15 - village shop, coins, AxeGun (shoot + melee)
public partial class ShopSystem : Node
{
    // >>> EDIT THESE <<<
    static readonly bool GameplayOn = false;   // true = HUD text, coins, shop menu, weapon
    static readonly Vector3 ShopPos = new(-11f, 0f, 34f);
    const float ShopYawDeg = 90f;
    const float SingleShopWidth = 7f;       // used when the shop pack is one big model
    const float ItemMedianSize = 1.0f;      // used when the shop pack has many pieces
    const float WeaponLength = 0.75f;
    static readonly Vector3 HandRotationDeg = new(0f, 0f, 0f);   // turn the weapon in the hand
    static readonly Vector3 HandOffset = new(0f, 0.08f, 0f);     // move it (metres)
    const int StartCoins = 100, CoinValue = 20;
    const int AxeGunPrice = 150, AmmoPrice = 30, AmmoPack = 6;

    int _coins = StartCoins, _ammo;
    bool _owned, _equipped, _menu, _ready;
    public bool GunOut => _equipped;   // change1
    float _cooldown, _msgTime;
    Node3D _root, _shop, _weapon, _swing;
    CharacterBody3D _hero;
    Label _info, _prompt, _panel;
    readonly List<Node3D> _coinNodes = new();
    string _logPath;

    void Log(string m)
    {
        GD.Print(m);
        try { System.IO.File.AppendAllText(_logPath, m + "\n"); } catch { }
    }

    public override async void _Ready()
    {
        _logPath = ProjectSettings.GlobalizePath("res://shop.log");
        try { System.IO.File.WriteAllText(_logPath, ""); } catch { }
        BuildHud();
        _root = new Node3D { Name = "ShopArea" };
        GetParent().AddChild(_root);

        // wait until the hero exists and the ground at the shop is solid
        while (IsInsideTree())
        {
            await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
            _hero = GetTree().Root.FindChild("HeroBody", true, false) as CharacterBody3D;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (_hero != null && !float.IsNaN(GroundY(ShopPos.X, ShopPos.Z))) break;
        }
        if (!IsInsideTree()) return;
        try { BuildShop(); } catch (System.Exception ex) { Log("[Shop] ERROR shop: " + ex); }
        if (GameplayOn) try { BuildCoins(); } catch (System.Exception ex) { Log("[Shop] ERROR coins: " + ex); }
        _ready = true;
        if (GameplayOn) Say("Dukaan gaon ke shumal mein khul gayi hai", 5f);
    }

    // ------------------------------------------------------------ helpers
    float GroundY(float x, float z)
    {
        var q = PhysicsRayQueryParameters3D.Create(new Vector3(x, 300, z), new Vector3(x, -300, z));
        if (_hero != null) q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = GetViewport().World3D.DirectSpaceState.IntersectRay(q);
        return hit.Count > 0 ? hit["position"].AsVector3().Y : float.NaN;
    }

    static List<string> Models(string resDir)
    {
        var found = new Dictionary<string, string>();
        string abs = ProjectSettings.GlobalizePath(resDir);
        if (System.IO.Directory.Exists(abs))
            foreach (var ext in new[] { ".glb", ".gltf", ".fbx" })       // preference order
                foreach (var f in System.IO.Directory.GetFiles(abs, "*", System.IO.SearchOption.AllDirectories))
                {
                    if (!f.ToLower().EndsWith(ext) || f.Contains("__MACOSX")) continue;
                    var key = System.IO.Path.GetFileNameWithoutExtension(f).ToLower();
                    if (!found.ContainsKey(key)) found[key] = f.Replace('\\', '/');
                }
        var list = new List<string>(found.Values);
        list.Sort();
        return list;
    }

    Node3D LoadModel(string path)
    {
        GltfDocument doc;
        GltfState state;
        if (path.ToLower().EndsWith(".fbx")) { doc = new FbxDocument(); state = new FbxState(); }
        else { doc = new GltfDocument(); state = new GltfState(); }
        var err = doc.AppendFromFile(path, state);
        if (err != Error.Ok) { Log($"[Shop] load failed {path}: {err}"); return null; }
        return doc.GenerateScene(state) as Node3D;
    }

    static Aabb Bounds(Node3D root)
    {
        var box = new Aabb();
        bool first = true;
        foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            if (mi.Mesh == null) continue;
            var t = Transform3D.Identity;
            Node p = mi;
            while (p != null && p != root) { if (p is Node3D p3) t = p3.Transform * t; p = p.GetParent(); }
            var a = t * mi.Mesh.GetAabb();
            box = first ? a : box.Merge(a);
            first = false;
        }
        return box;
    }

    // wraps a model so that its bottom centre is at 0,0,0
    static Node3D Wrap(Node3D model, Aabb box, float scale)
    {
        var w = new Node3D();
        var inner = new Node3D { Scale = Vector3.One * scale };
        var c = box.GetCenter();
        inner.Position = -new Vector3(c.X, box.Position.Y, c.Z) * scale;
        inner.AddChild(model);
        w.AddChild(inner);
        return w;
    }

    // if a pack ships one texture that is not linked inside the model, apply it
    void FixTextures(Node3D model, string resDir)
    {
        var meshes = model.FindChildren("*", "MeshInstance3D", true, false);
        foreach (var n in meshes)
        {
            var mi = (MeshInstance3D)n;
            for (int s = 0; mi.Mesh != null && s < mi.Mesh.GetSurfaceCount(); s++)
                if (mi.GetActiveMaterial(s) is BaseMaterial3D m && m.AlbedoTexture != null) return;
        }
        var images = new List<string>();
        foreach (var f in System.IO.Directory.GetFiles(ProjectSettings.GlobalizePath(resDir), "*", System.IO.SearchOption.AllDirectories))
        {
            var l = f.ToLower();
            if ((l.EndsWith(".png") || l.EndsWith(".jpg")) && !l.Contains("normal") && !l.Contains("rough")
                && !l.Contains("metal") && !l.Contains("__macosx") && !l.Contains("preview")) images.Add(f);
        }
        if (images.Count != 1) { Log($"[Shop] model untextured, {images.Count} candidate images in {resDir}"); return; }
        var mat = new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(Image.LoadFromFile(images[0])),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            Roughness = 0.9f
        };
        foreach (var n in meshes) ((MeshInstance3D)n).MaterialOverride = mat;
        Log("[Shop] applied texture " + images[0]);
    }

    // ------------------------------------------------------------ shop
    void BuildShop()
    {
        float y = GroundY(ShopPos.X, ShopPos.Z);
        _shop = new Node3D { Name = "Shop" };
        _root.AddChild(_shop);
        _shop.GlobalPosition = new Vector3(ShopPos.X, y, ShopPos.Z);
        _shop.RotationDegrees = new Vector3(0, ShopYawDeg, 0);
        // level the ground under the room: floor at the highest terrain point, stone foundation fills below
        float hi = y, lo = y;
        for (int a = -3; a <= 3; a++)
            for (int b = -3; b <= 3; b++)
            {
                var wp = _shop.GlobalTransform * new Vector3(a * 1.1f, 0, b * 1.1f);
                float g = GroundY(wp.X, wp.Z);
                if (float.IsNaN(g)) continue;
                hi = Mathf.Max(hi, g);
                lo = Mathf.Min(lo, g);
            }
        _shop.GlobalPosition = new Vector3(ShopPos.X, hi, ShopPos.Z);
        float depth = (hi - lo) + 0.8f;
        AddBlock(_shop, new Vector3(6.6f, depth, 6.6f), new Vector3(0, FloorTop - depth * 0.5f, 0), new Color(0.55f, 0.52f, 0.48f));

        // ramp from the door down to the terrain
        var rampWorld = _shop.GlobalTransform * new Vector3(0, 0, 5.4f);
        float rampGround = GroundY(rampWorld.X, rampWorld.Z);
        float step = float.IsNaN(rampGround) ? 0f : (hi + FloorTop - rampGround);
        if (step > 0.05f)
        {
            float run = 2.1f;
            float len = Mathf.Sqrt(run * run + step * step);
            var ramp = new StaticBody3D
            {
                Position = new Vector3(0, FloorTop - step * 0.5f - 0.05f, 3.3f + run * 0.5f),
                RotationDegrees = new Vector3(Mathf.RadToDeg(Mathf.Atan2(step, run)), 0, 0)
            };
            var rs = new Vector3(2.4f, 0.1f, len);
            ramp.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = rs, Material = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.52f, 0.48f), Roughness = 0.9f } }
            });
            ramp.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = rs } });
            _shop.AddChild(ramp);
        }

        var paths = new Dictionary<string, string>();
        foreach (var p in Models("res://assets/shop"))
            paths[System.IO.Path.GetFileNameWithoutExtension(p).ToLower()] = p;
        Log($"[Shop] pack models found: {paths.Count}");

        // ---- floor: 3 x 3 tiles
        bool floorOk = true;
        for (int i = -1; i <= 1 && floorOk; i++)
            for (int j = -1; j <= 1; j++)
            {
                var t = Piece(paths, "floor_tile", WallWidth, 0);
                if (t.node == null) { floorOk = false; break; }
                _shop.AddChild(t.node);
                t.node.Position = new Vector3(i * WallWidth, FloorTop - t.size.Y, j * WallWidth);
            }

        // ---- walls (door gap in the middle of the front wall, local +Z side)
        float H = 0f;
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3(-2f, 0, -RoomHalf), 0f));
        H = Mathf.Max(H, AddWall(paths, "wall_window", new Vector3( 0f, 0, -RoomHalf), 0f));
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3( 2f, 0, -RoomHalf), 0f));
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3(-RoomHalf, 0, -2f), 90f));
        H = Mathf.Max(H, AddWall(paths, "wall_window", new Vector3(-RoomHalf, 0,  0f), 90f));
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3(-RoomHalf, 0,  2f), 90f));
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3(RoomHalf, 0, -2f), -90f));
        H = Mathf.Max(H, AddWall(paths, "wall_window", new Vector3(RoomHalf, 0,  0f), -90f));
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3(RoomHalf, 0,  2f), -90f));
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3(-2f, 0, RoomHalf), 180f));
        H = Mathf.Max(H, AddWall(paths, "wall_panel",  new Vector3( 2f, 0, RoomHalf), 180f));
        if (H < 0.5f) H = 3f;

        var wood = new Color(0.45f, 0.30f, 0.18f);

        // ---- back wall shelves with games on top
        string[][] shelfItems = {
            new[] { "game_stack", "game_case_open", "cartridge" },
            new[] { "cart_box", "game_case", "disc" }
        };
        float[] shelfX = { -1.9f, 1.9f };
        for (int s = 0; s < 2; s++)
        {
            var sz = Add(paths, "game_shelf_low", 1.8f, 0, new Vector3(shelfX[s], 0, -2.55f), 0f);
            float[] off = { -0.5f, 0f, 0.5f };
            for (int k = 0; k < 3; k++)
                Add(paths, shelfItems[s][k], 0.28f, 2, new Vector3(shelfX[s] + off[k], sz.Y, -2.55f), 0f);
        }

        // ---- left side: display table with CRT TV + console + controller
        AddBlock(_shop, new Vector3(0.7f, 0.75f, 2.0f), new Vector3(-2.5f, 0.375f, 0.2f), wood);
        Add(paths, "crt_tv",         0.8f, 0, new Vector3(-2.5f, 0.75f, -0.35f), 90f);
        Add(paths, "console_classic", 0.5f, 0, new Vector3(-2.5f, 0.75f,  0.55f), 90f);
        Add(paths, "controller",     0.2f, 0, new Vector3(-2.3f, 0.75f,  1.0f), 90f);

        // ---- right side: counter with terminal, price gun, basket, handheld
        AddBlock(_shop, new Vector3(0.7f, 1.0f, 2.2f), new Vector3(2.15f, 0.5f, 1.4f), wood);
        Add(paths, "card_terminal",    0.25f, 0, new Vector3(2.15f, 1.0f, 0.7f), -90f);
        Add(paths, "price_gun",        0.22f, 0, new Vector3(2.15f, 1.0f, 1.2f), -90f);
        Add(paths, "shopping_basket",  0.45f, 0, new Vector3(2.15f, 1.0f, 1.9f), -90f);
        Add(paths, "handheld",         0.2f,  0, new Vector3(2.15f, 1.0f, 2.3f), -90f);

        // ---- boxes, plant, mat, sign, posters
        Add(paths, "shipping_box", 0.6f, 2, new Vector3(2.4f, 0, -1.2f), 0f);
        Add(paths, "shipping_box", 0.5f, 2, new Vector3(1.75f, 0, -1.3f), 20f);
        Add(paths, "plant",        1.1f, 1, new Vector3(-2.4f, 0, 2.3f), 0f);
        Add(paths, "door_mat",     1.2f, 0, new Vector3(0, FloorTop, 2.9f), 0f);
        Add(paths, "open_sign",    0.7f, 0, new Vector3(-1.5f, 1.4f, RoomHalf + 0.15f), 180f);
        Add(paths, "poster_a",     1.0f, 1, new Vector3(-RoomHalf + 0.1f, 1.3f, -1.5f), 90f);
        Add(paths, "poster_a",     1.0f, 1, new Vector3(RoomHalf - 0.1f, 1.3f, 1.4f), -90f);

        // ---- sign + light
        // (DUKAAN sign removed)
        _shop.AddChild(new OmniLight3D { Position = new Vector3(0, H - 0.4f, 0), LightColor = new Color(1f, 0.85f, 0.65f), OmniRange = 9f, LightEnergy = 1.6f });

        // ---- market stall outside the door
        var stall = ResourceLoader.Load<PackedScene>("res://assets/shared/market_stall.glb");
        if (stall != null)
        {
            var st = stall.Instantiate<Node3D>();
            _shop.AddChild(st);
            var world = _shop.GlobalTransform * new Vector3(5.2f, 0, 3.5f);
            float gy = GroundY(world.X, world.Z);
            st.GlobalPosition = new Vector3(world.X, float.IsNaN(gy) ? _shop.GlobalPosition.Y : gy, world.Z);
            st.RotationDegrees = new Vector3(0, ShopYawDeg + 180f, 0);
        }
        Log($"[Shop] room built at {_shop.GlobalPosition}, wall height {H:0.00}, floor {(floorOk ? "ok" : "MISSING")}");
    }

    // ------------------------------------------------------------ shop room helpers
    const float RoomHalf = 3f;          // room is 6 x 6 m
    const float WallWidth = 2f;         // one wall panel / floor tile = 2 m
    const float WallFlipDeg = 0f;       // set to 180 if wall faces look inside-out
    const float FloorTop = 0.03f;

    // loads one pack piece: longest horizontal side along X, scaled to dim, bottom-centre at origin
    // mode 0 = dim is width, 1 = dim is height, 2 = dim is longest side
    (Node3D node, Vector3 size) Piece(Dictionary<string, string> paths, string name, float dim, int mode)
    {
        if (!paths.TryGetValue(name, out var path)) { Log("[Shop] missing piece " + name); return (null, Vector3.Zero); }
        var m = LoadModel(path);
        if (m == null) return (null, Vector3.Zero);
        var b = Bounds(m);
        if (b.Size == Vector3.Zero) { m.Free(); return (null, Vector3.Zero); }
        bool turn = b.Size.Z > b.Size.X * 1.01f;
        float along = turn ? b.Size.Z : b.Size.X;
        float basis = mode == 1 ? b.Size.Y : (mode == 2 ? b.GetLongestAxisSize() : along);
        float s = dim / Mathf.Max(0.001f, basis);
        var rot = new Node3D { RotationDegrees = new Vector3(0, turn ? 90f : 0f, 0) };
        var inner = new Node3D { Scale = Vector3.One * s };
        var c = b.GetCenter();
        inner.Position = -new Vector3(c.X, b.Position.Y, c.Z) * s;
        inner.AddChild(m);
        rot.AddChild(inner);
        var w = new Node3D();
        w.AddChild(rot);
        var size = new Vector3(along, b.Size.Y, turn ? b.Size.X : b.Size.Z) * s;
        Log($"[Shop] piece {name} size {size}");
        return (w, size);
    }

    Vector3 Add(Dictionary<string, string> paths, string name, float dim, int mode, Vector3 pos, float yaw)
    {
        var p = Piece(paths, name, dim, mode);
        if (p.node == null) return Vector3.Zero;
        _shop.AddChild(p.node);
        p.node.Position = pos;
        p.node.RotationDegrees = new Vector3(0, yaw, 0);
        return p.size;
    }

    float AddWall(Dictionary<string, string> paths, string name, Vector3 pos, float yaw)
    {
        var sz = Add(paths, name, WallWidth, 0, pos + new Vector3(0, -0.2f, 0), yaw + WallFlipDeg);
        if (sz == Vector3.Zero) return 0f;
        var body = new StaticBody3D { Position = pos, RotationDegrees = new Vector3(0, yaw, 0) };
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(WallWidth, sz.Y, 0.3f) },
            Position = new Vector3(0, sz.Y * 0.5f - 0.2f, 0)
        });
        _shop.AddChild(body);
        return sz.Y;
    }

    void AddBlock(Node3D parent, Vector3 size, Vector3 pos, Color color)
    {
        var body = new StaticBody3D { Position = pos };
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.8f } }
        });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        parent.AddChild(body);
    }

    // ------------------------------------------------------------ coins
    void BuildCoins()
    {
        var spots = new Vector2[] { new(3, 20), new(-8, -2), new(9, -16), new(-4, 38), new(22, 24), new(38, 14), new(-3, -34), new(7, 3) };
        var gold = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.78f, 0.15f), Metallic = 0.8f, Roughness = 0.3f,
            EmissionEnabled = true, Emission = new Color(0.5f, 0.35f, 0.02f)
        };
        var mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 0.06f, RadialSegments = 20, Material = gold };
        foreach (var s in spots)
        {
            float y = GroundY(s.X, s.Y);
            if (float.IsNaN(y)) continue;
            var coin = new Node3D();
            coin.AddChild(new MeshInstance3D { Mesh = mesh, RotationDegrees = new Vector3(90, 0, 0) });
            _root.AddChild(coin);
            coin.GlobalPosition = new Vector3(s.X, y + 0.6f, s.Y);
            _coinNodes.Add(coin);
        }
    }

    // ------------------------------------------------------------ weapon
    void GiveWeapon()
    {
        var files = Models("res://assets/weapons/axegun");
        var model = files.Count > 0 ? LoadModel(files[0]) : null;
        if (model == null) { Say("AxeGun load nahi hui, shop.log dekhein", 4f); return; }
        FixTextures(model, "res://assets/weapons/axegun");
        var box = Bounds(model);
        float scale = WeaponLength / Mathf.Max(0.001f, box.GetLongestAxisSize());

        Node3D holder = null;
        var skels = _hero.FindChildren("*", "Skeleton3D", true, false);
        if (skels.Count > 0)
        {
            var sk = (Skeleton3D)skels[0];
            string bone = null;
            for (int i = 0; i < sk.GetBoneCount(); i++)
            {
                string raw = sk.GetBoneName(i), l = raw.ToLower();
                bool right = l.Contains("right") || l.EndsWith("_r") || l.EndsWith(".r") || l.StartsWith("r_") || l.Contains("hand_r") || l.Contains("r_hand");
                if (l.Contains("hand") && right && (bone == null || raw.Length < bone.Length)) bone = raw;
            }
            if (bone != null)
            {
                var att = new BoneAttachment3D { Name = "WeaponHand" };
                sk.AddChild(att);
                att.BoneName = bone;
                holder = new Node3D();
                att.AddChild(holder);
                var bs = att.GlobalTransform.Basis.Scale;       // cancel the skeleton scale
                holder.Scale = new Vector3(1f / bs.X, 1f / bs.Y, 1f / bs.Z);
                Log("[Shop] weapon on bone " + bone);
            }
        }
        if (holder == null)
        {
            var visual = _hero.GetNodeOrNull<Node3D>("Visual") ?? _hero;
            holder = new Node3D { Position = new Vector3(-0.38f, 1.0f, 0.22f) };
            visual.AddChild(holder);
            Log("[Shop] hand bone not found, weapon placed beside the body");
        }

        _swing = new Node3D { Position = HandOffset };
        holder.AddChild(_swing);
        var turn = new Node3D { RotationDegrees = HandRotationDeg };
        _swing.AddChild(turn);
        var centre = new Node3D { Scale = Vector3.One * scale, Position = -box.GetCenter() * scale };
        centre.AddChild(model);
        turn.AddChild(centre);
        _weapon = holder;
        _owned = _equipped = true;
        Log($"[Shop] AxeGun {System.IO.Path.GetFileName(files[0])} size {box.Size} scale {scale:0.000}");
    }

    void Swing(float degrees, float seconds)
    {
        var t = CreateTween();
        t.TweenProperty(_swing, "rotation_degrees", new Vector3(degrees, 0, 0), seconds * 0.35f);
        t.TweenProperty(_swing, "rotation_degrees", Vector3.Zero, seconds * 0.65f);
    }

    RayHit Cast(Vector3 from, Vector3 to)
    {
        var q = PhysicsRayQueryParameters3D.Create(from, to);
        q.Exclude = new Godot.Collections.Array<Rid> { _hero.GetRid() };
        var hit = GetViewport().World3D.DirectSpaceState.IntersectRay(q);
        return hit.Count > 0 ? new RayHit(true, hit["position"].AsVector3()) : new RayHit(false, to);
    }
    readonly record struct RayHit(bool Ok, Vector3 Pos);

    void Flash(Vector3 pos, float size, Color color, float life)
    {
        var mat = new StandardMaterial3D { AlbedoColor = color, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        var fx = new MeshInstance3D { Mesh = new SphereMesh { Radius = size, Height = size * 2, Material = mat } };
        _root.AddChild(fx);
        fx.GlobalPosition = pos;
        fx.AddChild(new OmniLight3D { LightColor = color, OmniRange = 3f, LightEnergy = 2f });
        GetTree().CreateTimer(life).Timeout += fx.QueueFree;
    }

    void Shoot()
    {
        if (_ammo <= 0) { Melee(); return; }          // out of ammo? use the axe
        var cam = GetViewport().GetCamera3D();
        if (cam == null) return;
        _ammo--;
        _cooldown = 0.55f; Sfx.Play("gun");
        var mid = GetViewport().GetVisibleRect().Size * 0.5f;
        var from = cam.ProjectRayOrigin(mid);
        var hit = Cast(from, from + cam.ProjectRayNormal(mid) * 80f);
        Flash(_swing.GlobalPosition, 0.09f, new Color(1f, 0.7f, 0.2f), 0.07f);
        if (hit.Ok) Flash(hit.Pos, 0.07f, new Color(1f, 0.95f, 0.7f), 0.25f);
        Swing(-35f, 0.3f);
    }

    void Melee()
    {
        _cooldown = 0.7f;
        Swing(100f, 0.5f);
    }

    // ------------------------------------------------------------ HUD + input
    void BuildHud()
    {
        var layer = new CanvasLayer { Layer = 5 };
        AddChild(layer);
        Label Make(Vector2 pos, int size)
        {
            var l = new Label { Position = pos };
            l.AddThemeColorOverride("font_color", Colors.White);
            l.AddThemeColorOverride("font_outline_color", Colors.Black);
            l.AddThemeConstantOverride("outline_size", 6);
            l.AddThemeFontSizeOverride("font_size", size);
            l.Visible = GameplayOn;
            layer.AddChild(l);
            return l;
        }
        _info = Make(new Vector2(12, 40), 20);
        _prompt = Make(new Vector2(440, 600), 24);
        _panel = Make(new Vector2(420, 220), 26);
    }

    void Say(string text, float seconds) { _prompt.Text = text; _msgTime = seconds; }

    bool NearShop() => _shop != null && _hero != null &&
        new Vector2(_hero.GlobalPosition.X - _shop.GlobalPosition.X, _hero.GlobalPosition.Z - _shop.GlobalPosition.Z).Length() < 6.5f;

    void Buy(int item)
    {
        if (item == 1)
        {
            if (_owned) Say("AxeGun pehle se aap ke paas hai", 2f);
            else if (_coins < AxeGunPrice) Say("Coins kam hain. Gaon mein sone ke coins dhoondein", 3f);
            else { GiveWeapon(); if (_owned) { _coins -= AxeGunPrice; Say("AxeGun mil gayi", 2f); } }
        }
        else
        {
            if (_coins < AmmoPrice) Say("Coins kam hain", 2f);
            else { _coins -= AmmoPrice; _ammo += AmmoPack; Say($"+{AmmoPack} goliyan", 2f); }
        }
    }

    public override void _Input(InputEvent e)
    {
        if (!_ready || !GameplayOn) return;
        if (Input.MouseMode != Input.MouseModeEnum.Captured) return;   // change1
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            if (k.PhysicalKeycode == Key.E && (_menu || NearShop())) _menu = !_menu;
            else if (_menu && k.PhysicalKeycode == Key.Key1) Buy(1);
            else if (_menu && k.PhysicalKeycode == Key.Key2) Buy(2);
            else if (k.PhysicalKeycode == Key.Q && _owned) { _equipped = !_equipped; _weapon.Visible = _equipped; }
            else if (k.PhysicalKeycode == Key.V && _equipped && _cooldown <= 0) Melee();
        }
        else if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left
                 && Input.MouseMode == Input.MouseModeEnum.Captured && _equipped && !_menu && _cooldown <= 0)
            Shoot();
    }

    public override void _Process(double delta)
    {
        if (!_ready) return;
        float d = (float)delta;
        _cooldown -= d;
        _msgTime -= d;
        if (!NearShop()) _menu = false;

        for (int i = _coinNodes.Count - 1; i >= 0; i--)
        {
            var c = _coinNodes[i];
            c.RotateY(d * 2.5f);
            if (_hero.GlobalPosition.DistanceTo(c.GlobalPosition) < 1.4f)
            {
                _coins += CoinValue;
                c.QueueFree();
                _coinNodes.RemoveAt(i);
                Say($"+{CoinValue} coins", 1.5f);
            }
        }

        _info.Text = $"Coins: {_coins}" + (_owned ? $"   Goliyan: {_ammo}   [Click] fire  [V] kulhari  [Q] rakhein" : "");
        _panel.Text = _menu
            ? $"=== DUKAAN ===\n[1] AxeGun  -  {AxeGunPrice} coins{(_owned ? " (le li)" : "")}\n[2] {AmmoPack} goliyan  -  {AmmoPrice} coins\n[E] band karein"
            : "";
        if (_msgTime <= 0) _prompt.Text = NearShop() && !_menu ? "[E] Dukaan kholein" : "";
    }
}