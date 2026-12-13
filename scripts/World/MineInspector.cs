using Godot;
using System.Collections.Generic;
using System.Text;

// change13 - loads every FBX in assets/mine once and writes piece names, sizes and positions
public partial class MineInspector : Node
{
    const string MineDir = "res://assets/mine";

    public override async void _Ready()
    {
        if (!OS.HasFeature("editor")) return;
        await ToSignal(GetTree().CreateTimer(3.0), SceneTreeTimer.SignalName.Timeout);
        var sb = new StringBuilder();
        var files = new List<string>();
        Find(ProjectSettings.GlobalizePath(MineDir), files);
        sb.AppendLine($"FBX files: {files.Count}");
        foreach (var f in files)
        {
            sb.AppendLine($"\n== {System.IO.Path.GetFileName(f)}");
            try { Describe(f, sb); }
            catch (System.Exception ex) { sb.AppendLine("ERROR: " + ex.Message); }
        }
        System.IO.File.WriteAllText(ProjectSettings.GlobalizePath("res://mine_catalog.txt"), sb.ToString());
        GD.Print("[Mine] mine_catalog.txt ready");
    }

    static void Find(string dir, List<string> found)
    {
        if (!System.IO.Directory.Exists(dir)) return;
        foreach (var f in System.IO.Directory.GetFiles(dir, "*", System.IO.SearchOption.AllDirectories))
            if (f.ToLower().EndsWith(".fbx")) found.Add(f.Replace('\\', '/'));
        found.Sort();
    }

    static void Describe(string path, StringBuilder sb)
    {
        var doc = new FbxDocument();
        var state = new FbxState();
        var err = doc.AppendFromFile(path, state);
        if (err != Error.Ok) { sb.AppendLine("load failed: " + err); return; }
        var scene = doc.GenerateScene(state);
        if (scene == null) { sb.AppendLine("empty scene"); return; }
        Walk(scene, Transform3D.Identity, sb);
        scene.Free();
    }

    static string V(Vector3 v) => $"({v.X:0.00}, {v.Y:0.00}, {v.Z:0.00})";

    static void Walk(Node n, Transform3D parent, StringBuilder sb)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        Mesh mesh = null;
        if (n is MeshInstance3D mi) mesh = mi.Mesh;
        else if (n is ImporterMeshInstance3D im && im.Mesh != null) mesh = im.Mesh.GetMesh();
        if (mesh != null)
        {
            var box = t * mesh.GetAabb();
            int textured = 0;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                if (mesh.SurfaceGetMaterial(s) is BaseMaterial3D m && m.AlbedoTexture != null) textured++;
            sb.AppendLine($"{n.Name} | size {V(box.Size)} | min {V(box.Position)} | origin {V(t.Origin)} | surfaces {mesh.GetSurfaceCount()} textured {textured}");
        }
        foreach (var c in n.GetChildren()) Walk(c, t, sb);
    }
}