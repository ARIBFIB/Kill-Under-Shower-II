using Godot;
using System.Collections.Generic;

// change17 - Knight Medieval Pack ka Armor + Spear + Shield world mein.
// Player ke qareeb ek chhota "armory": armor stand, 3 spear ka rack, 1 shield.
// Zameen milne tak ray maarta rehta hai (terrain collision der se load hoti hai).
public partial class KnightArmory : Node3D
{
    const string Pack = "res://assets/knight_gear/";

    // ---- Tweak yahan ----
    static readonly Vector3 SpawnOffset = new Vector3(-4f, 0f, 4f);   // player se kitni door
    const float ArmorHeight = 1.4f;     // meter
    const float ArmorLift   = 0.55f;    // stand ki pole ke upar kitna uthaya
    const float SpearLength = 2.2f;     // meter
    const float SpearLeanDeg = 10f;
    const float ShieldSize  = 0.7f;
    static readonly Vector3 ShieldRotDeg = new Vector3(-15f, -25f, 0f);
    const double GiveUpSeconds = 240.0; // itni der tak snap karta rahega

    double _elapsed, _poll;
    bool _locked;
    Vector3 _anchor;
    Label _msg;
    string _built = "";

    public override void _Ready()
    {
        AddToGroup("armory");
        Build();
        GlobalPosition = new Vector3(0, -1000f, 0);   // zameen milne tak chhupa rahe (neeche)
    }

    void Build()
    {
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.24f, 0.13f), Roughness = 0.9f };
        int spears = 0;
        bool armorOk = false, shieldOk = false;

        // ---- Armor stand ----
        var stand = new Node3D { Name = "ArmorStand", Position = new Vector3(-1.6f, 0f, 0f) };
        AddChild(stand);
        stand.AddChild(Box(new Vector3(0.6f, 0.06f, 0.6f), new Vector3(0, 0.03f, 0), wood));
        stand.AddChild(Box(new Vector3(0.07f, ArmorLift, 0.07f), new Vector3(0, ArmorLift * 0.5f, 0), wood));
        var armor = MakeGear("Armor.Asset/Armor.fbx", "Armor.Asset/Armor.png", ArmorHeight, true);
        if (armor != null) { armor.Position = new Vector3(0, ArmorLift, 0); stand.AddChild(armor); armorOk = true; }

        // ---- Spear rack ----
        var rack = new Node3D { Name = "SpearRack" };
        AddChild(rack);
        rack.AddChild(Box(new Vector3(0.08f, 1.1f, 0.08f), new Vector3(-0.85f, 0.55f, 0), wood));
        rack.AddChild(Box(new Vector3(0.08f, 1.1f, 0.08f), new Vector3( 0.85f, 0.55f, 0), wood));
        rack.AddChild(Box(new Vector3(1.8f, 0.08f, 0.08f), new Vector3(0, 1.0f, 0), wood));
        rack.AddChild(Box(new Vector3(1.8f, 0.08f, 0.08f), new Vector3(0, 0.45f, 0), wood));
        float[] xs = { -0.45f, 0f, 0.45f };
        foreach (float x in xs)
        {
            var spear = MakeGear("Spear.Asset/Spear.fbx", "Spear.Asset/Spear.png", SpearLength, true);
            if (spear == null) continue;
            var pivot = new Node3D { Position = new Vector3(x, 0f, 0.12f), RotationDegrees = new Vector3(-SpearLeanDeg, 0, 0) };
            pivot.AddChild(spear);
            rack.AddChild(pivot);
            spears++;
        }

        // ---- Shield ----
        var shield = MakeGear("Shield.Asset/Shield.obj", "Shield.Asset/Shield.png", ShieldSize, true);
        if (shield != null)
        {
            var sp = new Node3D { Name = "ShieldDisplay", Position = new Vector3(1.7f, 0f, 0f), RotationDegrees = ShieldRotDeg };
            sp.AddChild(shield);
            AddChild(sp);
            shieldOk = true;
        }
        _built = "armor=" + (armorOk ? "ok" : "MISSING") + " spears=" + spears + "/3 shield=" + (shieldOk ? "ok" : "MISSING");
        GD.Print("[Armory] built: " + _built);
    }

    static MeshInstance3D Box(Vector3 size, Vector3 pos, Material mat)
    {
        return new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = mat };
    }

    // Model load, texture lagao, longest side targetSize par scale, neeche (y=0) zameen par.
    // Agar longest side X ya Z ho to seedha (Y) ghuma deta hai.
    Node3D MakeGear(string rel, string texRel, float targetSize, bool grounded)
    {
        string path = Pack + rel;
        if (!ResourceLoader.Exists(path)) { GD.PushWarning("[Armory] missing " + path); return null; }
        var res = GD.Load(path);
        Node3D inner;
        if (res is PackedScene ps) inner = ps.Instantiate() as Node3D;
        else if (res is Mesh m) inner = new MeshInstance3D { Mesh = m };
        else { GD.PushWarning("[Armory] load fail " + path); return null; }
        if (inner == null) return null;

        var holder = new Node3D { Name = "Gear" };
        holder.AddChild(inner);

        var mat = new StandardMaterial3D { Roughness = 0.7f };
        string tp = Pack + texRel;
        if (ResourceLoader.Exists(tp)) mat.AlbedoTexture = GD.Load<Texture2D>(tp);
        foreach (var mi in AllMeshes(inner)) mi.MaterialOverride = mat;

        Aabb box = Measure(inner, holder, out bool has);
        if (!has) { GD.PushWarning("[Armory] no mesh in " + path); return holder; }

        if (box.Size.X >= box.Size.Y && box.Size.X >= box.Size.Z) inner.RotationDegrees = new Vector3(0, 0, 90);
        else if (box.Size.Z >= box.Size.Y && box.Size.Z >= box.Size.X) inner.RotationDegrees = new Vector3(90, 0, 0);
        box = Measure(inner, holder, out has);

        float longest = Mathf.Max(box.Size.X, Mathf.Max(box.Size.Y, box.Size.Z));
        float sc = longest > 0.0001f ? targetSize / longest : 1f;
        inner.Scale = Vector3.One * sc;
        Vector3 c = box.Position + box.Size * 0.5f;
        float y = grounded ? -box.Position.Y * sc : -c.Y * sc;
        inner.Position = new Vector3(-c.X * sc, y, -c.Z * sc);
        return holder;
    }

    static Aabb Measure(Node3D inner, Node3D holder, out bool has)
    {
        has = false;
        Aabb box = new Aabb();
        foreach (var mi in AllMeshes(inner))
        {
            Aabb a = LocalAabb(mi, holder);
            box = has ? box.Merge(a) : a;
            has = true;
        }
        return box;
    }

    static Aabb LocalAabb(MeshInstance3D mi, Node3D upTo)
    {
        Transform3D t = Transform3D.Identity;
        Node n = mi;
        while (n != null && n != upTo)
        {
            if (n is Node3D n3) t = n3.Transform * t;
            n = n.GetParent();
        }
        return t * mi.GetAabb();
    }

    static IEnumerable<MeshInstance3D> AllMeshes(Node n)
    {
        if (n is MeshInstance3D mi) yield return mi;
        foreach (var c in n.GetChildren())
            foreach (var x in AllMeshes(c)) yield return x;
    }

    Node3D FindPlayer()
    {
        return GetTree().Root.FindChild("ThirdPersonPlayer", true, false) as Node3D
            ?? GetTree().Root.FindChild("Player", true, false) as Node3D
            ?? GetTree().Root.FindChild("PlayerController", true, false) as Node3D;
    }

    // Har 0.5 sec: zameen dhoondo (400m upar se neeche). Mil jaye to wahin rakho.
    public override void _PhysicsProcess(double delta)
    {
        _elapsed += delta;
        if (_elapsed > GiveUpSeconds) { SetPhysicsProcess(false); return; }
        _poll += delta;
        if (_poll < 0.5) return;
        _poll = 0;

        var player = FindPlayer();
        if (!_locked)
        {
            if (player != null) _anchor = player.GlobalPosition + SpawnOffset;
            else if (_elapsed > 10.0) _anchor = SpawnOffset;
            else return;
        }

        var space = GetWorld3D().DirectSpaceState;
        var from = new Vector3(_anchor.X, _anchor.Y + 400f, _anchor.Z);
        var to   = new Vector3(_anchor.X, _anchor.Y - 400f, _anchor.Z);
        var hit  = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to));
        if (hit.Count == 0) return;

        GlobalPosition = (Vector3)hit["position"];
        if (!_locked)
        {
            _locked = true;
            string where = "(" + GlobalPosition.X.ToString("0") + ", " + GlobalPosition.Y.ToString("0") + ", " + GlobalPosition.Z.ToString("0") + ")";
            GD.Print("[Armory] placed at " + where + "  " + _built);
            ShowMessage("Knight Armory yahan hai: " + where + "  (player se ~5m left-peeche)");
        }
    }

    void ShowMessage(string text)
    {
        var layer = new CanvasLayer { Layer = 50 };
        _msg = new Label { Text = text, Position = new Vector2(380, 70) };
        _msg.AddThemeColorOverride("font_color", Colors.Yellow);
        _msg.AddThemeColorOverride("font_outline_color", Colors.Black);
        _msg.AddThemeConstantOverride("outline_size", 6);
        layer.AddChild(_msg);
        AddChild(layer);
        var t = GetTree().CreateTimer(25.0);
        t.Timeout += () => { if (IsInstanceValid(layer)) layer.QueueFree(); };
    }
}