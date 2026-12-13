using Godot;
using System.Collections.Generic;

// change24 - development tool: measures every model, writes asset_catalog.txt, then quits
public partial class AssetCatalog : Node
{
    class Info
    {
        public int Meshes, Surfaces, Skinned, Anims, MaxTex;
        public long Tris, TexPixels;
        public Aabb Box;
        public bool HasBox;
        public readonly HashSet<Texture2D> Textures = new();
    }

    static readonly string[] Folders = { "res://assets/kingdom", "res://assets/shared", "res://assets/player", "res://assets/mine" };
    string _out;
    Label _label;

    void Write(string line)
    {
        GD.Print(line);
        System.IO.File.AppendAllText(_out, line + "\n");
    }

    public override async void _Ready()
    {
        _out = ProjectSettings.GlobalizePath("res://asset_catalog.txt");
        System.IO.File.WriteAllText(_out, "");
        var layer = new CanvasLayer { Layer = 100 };
        _label = new Label { Position = new Vector2(20, 20) };
        layer.AddChild(_label);
        AddChild(layer);

        var files = new List<string>();
        var other = new SortedDictionary<string, int>();
        foreach (var folder in Folders)
        {
            string dir = ProjectSettings.GlobalizePath(folder);
            if (!System.IO.Directory.Exists(dir)) continue;
            foreach (var f in System.IO.Directory.GetFiles(dir, "*", System.IO.SearchOption.AllDirectories))
            {
                if (f.Contains("__MACOSX")) continue;
                string ext = System.IO.Path.GetExtension(f).ToLower();
                if (ext == ".glb" || ext == ".gltf" || ext == ".fbx") files.Add(f.Replace('\\', '/'));
                else if (ext == ".obj" || ext == ".blend" || ext == ".dae" || ext == ".unitypackage" || ext == ".zip")
                    other[ext] = other.GetValueOrDefault(ext) + 1;
            }
        }
        files.Sort();
        Write($"models: {files.Count}");
        foreach (var kv in other) Write($"not measured: {kv.Value} x {kv.Key}");
        Write("name | triangles | meshes | surfaces | size x,y,z (m) | bottom y | textures (largest px, about MB) | skinned | animations | file MB | load ms");

        string root = ProjectSettings.GlobalizePath("res://assets/").Replace('\\', '/');
        for (int i = 0; i < files.Count; i++)
        {
            string path = files[i];
            string name = path.StartsWith(root) ? path.Substring(root.Length) : path;
            _label.Text = $"Measuring {i + 1} / {files.Count}\n{name}\n(window band na karein)";
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            System.IO.File.WriteAllText(_out + ".current", name);   // tells which file crashed, if any
            try { Measure(path, name); }
            catch (System.Exception ex) { Write($"{name} | ERROR {ex.Message}"); }
        }
        try { System.IO.File.Delete(_out + ".current"); } catch { }
        Write("CATALOG DONE");
        GetTree().Quit();
    }

    void Measure(string path, string name)
    {
        ulong start = Time.GetTicksMsec();
        bool fbx = path.ToLower().EndsWith(".fbx");
        GltfDocument doc = fbx ? new FbxDocument() : new GltfDocument();
        GltfState state = fbx ? new FbxState() : new GltfState();
        var err = doc.AppendFromFile(path, state);
        if (err != Error.Ok) { Write($"{name} | load failed {err}"); return; }
        var scene = doc.GenerateScene(state);
        if (scene == null) { Write($"{name} | empty scene"); return; }
        ulong ms = Time.GetTicksMsec() - start;

        var info = new Info();
        Walk(scene, Transform3D.Identity, info);
        double texMb = info.TexPixels * 4.0 * 1.33 / 1048576.0;
        double fileMb = new System.IO.FileInfo(path).Length / 1048576.0;
        var s = info.Box.Size;
        Write($"{name} | {info.Tris} | {info.Meshes} | {info.Surfaces} | {s.X:0.00},{s.Y:0.00},{s.Z:0.00} | {info.Box.Position.Y:0.00}"
            + $" | {info.Textures.Count} ({info.MaxTex}px, {texMb:0}MB) | {info.Skinned} | {info.Anims} | {fileMb:0.0} | {ms}");
        scene.Free();
    }

    static void Walk(Node n, Transform3D parent, Info info)
    {
        var t = n is Node3D n3 ? parent * n3.Transform : parent;
        Mesh mesh = null;
        if (n is MeshInstance3D mi) { mesh = mi.Mesh; if (mi.Skin != null) info.Skinned++; }
        else if (n is ImporterMeshInstance3D im && im.Mesh != null) mesh = im.Mesh.GetMesh();
        if (n is AnimationPlayer ap) info.Anims += ap.GetAnimationList().Length;
        if (mesh != null)
        {
            var box = t * mesh.GetAabb();
            info.Box = info.HasBox ? info.Box.Merge(box) : box;
            info.HasBox = true;
            info.Meshes++;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                info.Surfaces++;
                var arrays = mesh.SurfaceGetArrays(s);
                var index = arrays[(int)Mesh.ArrayType.Index];
                int count = index.VariantType == Variant.Type.Nil ? 0 : index.AsInt32Array().Length;
                if (count == 0) count = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
                info.Tris += count / 3;
                if (mesh.SurfaceGetMaterial(s) is BaseMaterial3D m)
                    foreach (var tex in new[] { m.AlbedoTexture, m.NormalTexture, m.RoughnessTexture, m.MetallicTexture, m.EmissionTexture })
                        if (tex != null && info.Textures.Add(tex))
                        {
                            info.TexPixels += (long)tex.GetWidth() * tex.GetHeight();
                            info.MaxTex = Mathf.Max(info.MaxTex, Mathf.Max(tex.GetWidth(), tex.GetHeight()));
                        }
            }
        }
        foreach (var c in n.GetChildren()) Walk(c, t, info);
    }
}