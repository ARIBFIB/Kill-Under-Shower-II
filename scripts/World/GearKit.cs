using Godot;
using System.Collections.Generic;

// change2 (knight step 1) - helper: loads the Knight Medieval Pack models and fits them
// on a display table or into the hero's hand.
public static class GearKit
{
    public const string Pack = "res://assets/knight_gear/";

    public class Part
    {
        public Node3D Node;     // the loaded model (not in the tree yet)
        public Aabb Box;        // bounds in the model's own space
        public int L, M, S;     // axis index of longest / middle / shortest side (0=X,1=Y,2=Z)
    }

    public static void Log(string m)
    {
        GD.Print("[Gear] " + m);
        try
        {
            var p = ProjectSettings.GlobalizePath("res://Output/Logs/gear.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            System.IO.File.AppendAllText(p, m + "\n");
        }
        catch { }
    }

    static IEnumerable<MeshInstance3D> Meshes(Node n)
    {
        if (n is MeshInstance3D mi) yield return mi;
        foreach (var c in n.GetChildren())
            foreach (var x in Meshes(c)) yield return x;
    }

    static Transform3D Chain(Node n, Node root)
    {
        var t = Transform3D.Identity;
        while (n != null && n != root)
        {
            if (n is Node3D n3) t = n3.Transform * t;
            n = n.GetParent();
        }
        return t;
    }

    public static Part Load(string rel, string texRel)
    {
        string path = Pack + rel;
        if (!ResourceLoader.Exists(path)) { Log("missing " + path); return null; }
        var res = GD.Load(path);
        Node3D node;
        if (res is PackedScene ps) node = ps.Instantiate() as Node3D;
        else if (res is Mesh m) node = new MeshInstance3D { Mesh = m, Name = "GearMesh" };
        else { Log("cannot load " + path); return null; }
        if (node == null) return null;

        var mat = new StandardMaterial3D { Roughness = 0.7f };
        string tp = Pack + texRel;
        if (ResourceLoader.Exists(tp)) mat.AlbedoTexture = GD.Load<Texture2D>(tp);
        foreach (var mi in Meshes(node)) mi.MaterialOverride = mat;

        bool has = false;
        Aabb box = new Aabb();
        foreach (var mi in Meshes(node))
        {
            var a = Chain(mi, node) * mi.GetAabb();
            box = has ? box.Merge(a) : a;
            has = true;
        }
        if (!has) { Log("no mesh in " + path); node.Free(); return null; }

        var s = box.Size;
        int[] idx = { 0, 1, 2 };
        System.Array.Sort(idx, (a, b) => s[b].CompareTo(s[a]));
        return new Part { Node = node, Box = box, L = idx[0], M = idx[1], S = idx[2] };
    }

    // Basis that maps the model's longest axis to longDir and its shortest axis to normalDir
    public static Basis AxesBasis(Part p, Vector3 longDir, Vector3 normalDir)
    {
        Vector3 l = longDir.Normalized();
        Vector3 n = (normalDir - l * normalDir.Dot(l)).Normalized();
        var cols = new Vector3[3];
        cols[p.L] = l;
        cols[p.S] = n;
        cols[p.M] = n.Cross(l);
        var b = new Basis(cols[0], cols[1], cols[2]);
        if (b.Determinant() < 0f)
        {
            cols[p.M] = -cols[p.M];
            b = new Basis(cols[0], cols[1], cols[2]);
        }
        return b;
    }

    // true = the handle (crossguard is the widest part) is at the low end of the longest axis
    public static bool DetectHandleAtMin(Part p)
    {
        const int N = 12;
        var lo = new float[N];
        var hi = new float[N];
        for (int i = 0; i < N; i++) { lo[i] = float.MaxValue; hi[i] = float.MinValue; }
        float start = p.Box.Position[p.L];
        float len = Mathf.Max(0.0001f, p.Box.Size[p.L]);
        int count = 0;
        foreach (var mi in Meshes(p.Node))
        {
            if (mi.Mesh == null) continue;
            var t = Chain(mi, p.Node);
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var arr = mi.Mesh.SurfaceGetArrays(s);
                var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                foreach (var v0 in verts)
                {
                    var v = t * v0;
                    int b = Mathf.Clamp((int)((v[p.L] - start) / len * N), 0, N - 1);
                    float w = v[p.M];
                    if (w < lo[b]) lo[b] = w;
                    if (w > hi[b]) hi[b] = w;
                    count++;
                }
            }
        }
        if (count < 30) return true;
        int widest = 0;
        float best = -1f;
        for (int i = 0; i < N; i++)
        {
            if (hi[i] < lo[i]) continue;
            float w = hi[i] - lo[i];
            if (w > best) { best = w; widest = i; }
        }
        return widest < N / 2;
    }

    // Model centred at the origin, scaled so its longest side = length, rotated by AxesBasis
    public static Node3D Display(Part part, float length, Vector3 longDir, Vector3 normalDir)
    {
        var root = new Node3D { Name = "Display" };
        float sc = length / Mathf.Max(0.0001f, part.Box.Size[part.L]);
        part.Node.Scale = Vector3.One * sc;
        part.Node.Position = -part.Box.GetCenter() * sc;
        root.AddChild(part.Node);
        root.Basis = AxesBasis(part, longDir, normalDir);
        return root;
    }

    // Puts the model in the hand of the character.
    //   farDirChar  : direction (character space: +Z forward, +Y up, -X right) the far end (blade tip / shield top) points to
    //   normalChar  : direction of the thin side (flat of the blade / outer face of the shield)
    //   grip        : 0..1, where the hand holds the model, measured from the handle end
    //   handleAtMin : which end of the longest axis is the handle
    // The hold orientation is measured from the CURRENT pose (so call it while the hero stands still).
    public static Node3D Hold(Skeleton3D sk, Node3D visual, string handBone, string midBone, Part part,
                              Vector3 farDirChar, Vector3 normalChar, float length, float grip, bool handleAtMin,
                              Vector3 offsetChar, float rollDeg, string name)
    {
        int hi = sk.FindBone(handBone);
        if (hi < 0) { Log("bone not found: " + handBone); return null; }
        int mi = midBone != null ? sk.FindBone(midBone) : -1;

        var att = new BoneAttachment3D { Name = name + "Attach" };
        sk.AddChild(att);
        att.BoneName = handBone;

        var skT = sk.GlobalTransform;
        var handG = skT * sk.GetBoneGlobalPose(hi);
        Vector3 palm = handG.Origin;
        if (mi >= 0) palm = (handG.Origin + (skT * sk.GetBoneGlobalPose(mi)).Origin) * 0.5f;

        var sc = handG.Basis.Scale;
        var fix = new Node3D { Name = "ScaleFix", Scale = new Vector3(1f / sc.X, 1f / sc.Y, 1f / sc.Z) };
        att.AddChild(fix);

        var handRot = handG.Basis.Orthonormalized();
        var charRot = visual.GlobalTransform.Basis.Orthonormalized();
        var inv = handRot.Inverse();

        Vector3 n = normalChar.Normalized();
        Vector3 d = farDirChar.Normalized();
        d = (d - n * d.Dot(n)).Normalized();
        if (Mathf.Abs(rollDeg) > 0.01f) d = d.Rotated(n, Mathf.DegToRad(rollDeg));
        if (!handleAtMin) d = -d;

        var root = new Node3D { Name = name };
        fix.AddChild(root);
        root.Basis = inv * charRot * AxesBasis(part, d, n);
        root.Position = inv * (palm - handG.Origin + charRot * offsetChar);

        float k = length / Mathf.Max(0.0001f, part.Box.Size[part.L]);
        float lo = part.Box.Position[part.L];
        float len = part.Box.Size[part.L];
        float gripL = handleAtMin ? lo + grip * len : lo + (1f - grip) * len;
        Vector3 gp = part.Box.GetCenter();
        gp[part.L] = gripL;
        part.Node.Scale = Vector3.One * k;
        part.Node.Position = -gp * k;
        root.AddChild(part.Node);

        Log("held " + name + " on " + handBone + " (skeleton scale " + sc + ")");
        return root;
    }
}