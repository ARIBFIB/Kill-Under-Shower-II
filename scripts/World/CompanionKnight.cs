using Godot;
using System.Collections.Generic;

// Sathi knight: body + Sword (right hand) + Shield (left hand).
// Abhi sirf world mein add hota hai. Orders/follow logic baad mein.
public partial class CompanionKnight : Node3D
{
    const string Pack = "res://assets/knight_gear/";

    // Pehla maujood path use hoga
    static readonly string[] BodyPaths = {
        "res://assets/kingdom/knights/knight-paladin-fixed.tscn",
        "res://assets/player/knight.glb",
        "res://assets/shared/knight.glb",
    };

    // ---- Tweak yahan (agar sword/shield ulta ya tirchha lage) ----
    static readonly Vector3 SwordRotDeg  = new Vector3(0, 0, 0);
    static readonly Vector3 SwordOffset  = new Vector3(0, 0, 0);
    static readonly Vector3 ShieldRotDeg = new Vector3(0, 90, 0);
    static readonly Vector3 ShieldOffset = new Vector3(0, 0, 0);
    const float SwordLength  = 1.0f;   // meter
    const float ShieldSize   = 0.65f;  // meter
    const float BodyScale    = 1.0f;
    static readonly Vector3 SpawnOffset = new Vector3(2f, 0f, 0f);

    public bool AutoPlace;
    int _frames;
    bool _placed;

    public static void Spawn(Node parent)
    {
        // Agar editor se place karke save ho chuka hai to auto-spawn nahi
        if (FileAccess.FileExists("res://world_edits.json") && FileAccess.GetFileAsString("res://world_edits.json").Contains("knight_companion.tscn")) return;
        var k = new CompanionKnight { Name = "KnightCompanion", AutoPlace = true };
        parent.AddChild(k);
    }

    public override void _Ready()
    {
        AddToGroup("companion");
        BuildBody();
    }

    void BuildBody()
    {
        Node3D body = null;
        foreach (var p in BodyPaths)
        {
            if (!ResourceLoader.Exists(p)) continue;
            var ps = GD.Load<PackedScene>(p);
            if (ps == null) continue;
            body = ps.Instantiate() as Node3D;
            if (body != null) { GD.Print("[Companion] body: " + p); break; }
        }
        if (body == null) { GD.PushWarning("[Companion] knight body nahi mila"); return; }
        body.Scale = Vector3.One * BodyScale;
        AddChild(body);

        var skel = FindFirst<Skeleton3D>(body);
        if (skel == null)
        {
            GD.PushWarning("[Companion] Skeleton3D nahi mila, gear body par rakha");
            AddGearFree(body);
        }
        else
        {
            var rb = FindBone(skel, true);
            var lb = FindBone(skel, false);
            GD.Print("[Companion] right bone=" + rb + " left bone=" + lb);
            if (rb != null)
                Attach(skel, rb, MakeGear("Sword.Asset/Sword.obj", "Sword.Asset/Sword.png", SwordLength), SwordRotDeg, SwordOffset);
            if (lb != null)
                Attach(skel, lb, MakeGear("Shield.Asset/Shield.obj", "Shield.Asset/Shield.png", ShieldSize), ShieldRotDeg, ShieldOffset);
        }

        PlayIdle(body);
    }

    void AddGearFree(Node3D body)
    {
        var s = MakeGear("Sword.Asset/Sword.obj", "Sword.Asset/Sword.png", SwordLength);
        if (s != null) { s.Position = new Vector3(0.4f, 1.0f, 0.2f); body.AddChild(s); }
        var sh = MakeGear("Shield.Asset/Shield.obj", "Shield.Asset/Shield.png", ShieldSize);
        if (sh != null) { sh.Position = new Vector3(-0.4f, 1.1f, 0.2f); body.AddChild(sh); }
    }

    void Attach(Skeleton3D skel, string bone, Node3D gear, Vector3 rotDeg, Vector3 off)
    {
        if (gear == null) return;
        var att = new BoneAttachment3D { BoneName = bone };
        skel.AddChild(att);
        gear.RotationDegrees = rotDeg;
        gear.Position = off;
        att.AddChild(gear);
    }

    // Mesh/scene load, texture lagao, size nap kar scale karo
    Node3D MakeGear(string rel, string texRel, float targetSize)
    {
        string path = Pack + rel;
        if (!ResourceLoader.Exists(path)) { GD.PushWarning("[Companion] missing " + path); return null; }
        var res = GD.Load(path);
        Node3D inner;
        if (res is PackedScene ps) inner = ps.Instantiate() as Node3D;
        else if (res is Mesh m) inner = new MeshInstance3D { Mesh = m };
        else return null;
        if (inner == null) return null;

        var holder = new Node3D { Name = "Gear" };
        holder.AddChild(inner);

        StandardMaterial3D mat = new StandardMaterial3D();
        string tp = Pack + texRel;
        if (ResourceLoader.Exists(tp)) mat.AlbedoTexture = GD.Load<Texture2D>(tp);
        mat.Roughness = 0.7f;

        bool has = false; Aabb box = new Aabb();
        foreach (var mi in AllMeshes(inner))
        {
            mi.MaterialOverride = mat;
            var a = mi.GlobalTransform * mi.GetAabb();
            // inner abhi tree mein nahi, is liye local transform chain se
            a = LocalAabb(mi, holder);
            box = has ? box.Merge(a) : a; has = true;
        }
        if (has)
        {
            float longest = Mathf.Max(box.Size.X, Mathf.Max(box.Size.Y, box.Size.Z));
            float sc = longest > 0.0001f ? targetSize / longest : 1f;
            inner.Scale *= sc;
            inner.Position = -(box.Position + box.Size * 0.5f) * sc;
        }
        return holder;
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

    static T FindFirst<T>(Node n) where T : Node
    {
        if (n is T t) return t;
        foreach (var c in n.GetChildren())
        {
            var r = FindFirst<T>(c);
            if (r != null) return r;
        }
        return null;
    }

    static string FindBone(Skeleton3D s, bool right)
    {
        string best = null;
        for (int i = 0; i < s.GetBoneCount(); i++)
        {
            string n = s.GetBoneName(i);
            string l = n.ToLowerInvariant();
            if (!l.Contains("hand")) continue;
            if (l.Contains("finger") || l.Contains("thumb") || l.Contains("index") ||
                l.Contains("middle") || l.Contains("ring") || l.Contains("pinky")) continue;
            bool isR = l.Contains("right") || l.EndsWith(".r") || l.EndsWith("_r") || l.Contains("hand_r") || l.Contains("r_hand");
            bool isL = l.Contains("left")  || l.EndsWith(".l") || l.EndsWith("_l") || l.Contains("hand_l") || l.Contains("l_hand");
            if (right && isR) { if (l.Contains("slot")) return n; best ??= n; }
            if (!right && isL) { if (l.Contains("slot")) return n; best ??= n; }
        }
        return best;
    }

    void PlayIdle(Node body)
    {
        var ap = FindFirst<AnimationPlayer>(body);
        if (ap == null) { GD.Print("[Companion] AnimationPlayer nahi"); return; }
        string pick = null;
        foreach (var a in ap.GetAnimationList())
            if (a.ToString().ToLowerInvariant().Contains("idle")) { pick = a.ToString(); break; }
        if (pick == null) { GD.Print("[Companion] idle nahi mila. anims: " + string.Join(", ", ap.GetAnimationList())); return; }
        ap.GetAnimation(pick).LoopMode = Animation.LoopModeEnum.Linear;
        ap.Play(pick);
        GD.Print("[Companion] anim: " + pick);
    }

    // Player ke qareeb rakho, phir zameen par snap
    public override void _PhysicsProcess(double delta)
    {
        if (!AutoPlace) { SetPhysicsProcess(false); return; }
        _frames++;
        if (!_placed)
        {
            var player = GetTree().Root.FindChild("ThirdPersonPlayer", true, false) as Node3D
                      ?? GetTree().Root.FindChild("Player", true, false) as Node3D
                      ?? GetTree().Root.FindChild("PlayerController", true, false) as Node3D;
            if (player != null || _frames > 120)
            {
                GlobalPosition = (player != null ? player.GlobalPosition : Vector3.Zero) + SpawnOffset;
                _placed = true;
                _frames = 0;
            }
            return;
        }
        if (_frames < 3) return;

        var space = GetWorld3D().DirectSpaceState;
        var from = GlobalPosition + Vector3.Up * 5f;
        var to   = GlobalPosition + Vector3.Down * 60f;
        var hit  = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to));
        if (hit.Count > 0)
            GlobalPosition = (Vector3)hit["position"];
        SetPhysicsProcess(false);
    }
}



