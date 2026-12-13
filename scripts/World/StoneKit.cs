using Godot;
using System.Collections.Generic;

// change9 - shared stone/brick materials and shapes (used by the next modules)
public static class StoneKit
{
    const string TexDir = "res://assets/road_tex";

    // >>> EDIT THESE: texture file names without extension <<<
    public static readonly string[] Foundation = { "stone", "stone 2", "stone 3", "stone 4", "stone 5" };
    public static readonly string[] Trim = { "brick-brown (1)", "brick-red-1" };
    public static readonly string[] Steps = { "stone-grey-texture" };
    public static readonly string[] Path = { "brick stone", "stone-lightbrown-texture" };
    public static readonly string[] Bricks = { "brick-red-1", "brick-red-2", "brick-orange-1" };
    public static readonly string[] Rocks = { "stone", "brick-grey-1" };
    public static readonly string[] Walls = { "brick-dark (1)", "brick-grey-2" };

    static Dictionary<string, string> _files;
    static readonly Dictionary<string, StandardMaterial3D> _mats = new();

    static void Scan(string dir)
    {
        foreach (var d in DirAccess.GetDirectoriesAt(dir)) Scan($"{dir}/{d}");
        foreach (var raw in DirAccess.GetFilesAt(dir))
        {
            var n = raw.EndsWith(".import") ? raw[..^7] : raw;
            var low = n.ToLower();
            if (low.EndsWith(".jpg") || low.EndsWith(".jpeg") || low.EndsWith(".png"))
                _files[low[..low.LastIndexOf('.')]] = $"{dir}/{n}";
        }
    }

    public static StandardMaterial3D Material(string name, float tile = 0.8f)
    {
        if (_files == null) { _files = new(); Scan(TexDir); GD.Print($"[StoneKit] textures: {_files.Count}"); }
        string key = $"{name}|{tile}";
        if (_mats.TryGetValue(key, out var cached)) return cached;
        var m = new StandardMaterial3D
        {
            Roughness = 0.95f,
            Uv1Triplanar = true,
            Uv1WorldTriplanar = true,
            Uv1Scale = Vector3.One * tile,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        if (_files.TryGetValue(name.ToLower(), out var path)) m.AlbedoTexture = ResourceLoader.Load<Texture2D>(path);
        else { m.AlbedoColor = new Color(0.5f, 0.47f, 0.43f); GD.PushWarning($"[StoneKit] texture missing: {name}"); }
        _mats[key] = m;
        return m;
    }

    public static Mesh Brick() => new BoxMesh { Size = new Vector3(0.42f, 0.13f, 0.2f) };

    // low-poly rock with flat faces, about 1 m wide
    public static ArrayMesh Rock(int seed)
    {
        var src = new SphereMesh { Radius = 0.5f, Height = 0.75f, RadialSegments = 8, Rings = 4 };
        var arr = src.GetMeshArrays();
        var verts = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var idx = arr[(int)Mesh.ArrayType.Index].AsInt32Array();

        Vector3 Bump(Vector3 v)
        {
            // same position gives same offset, so seams stay closed
            var r = v.Snapped(Vector3.One * 0.001f);
            float h = Mathf.Sin(r.X * 12.9f + r.Y * 78.2f + r.Z * 37.7f + seed) * 43758.5f;
            return v * (0.75f + 0.5f * (h - Mathf.Floor(h)));
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i + 2 < idx.Length; i += 3)
        {
            Vector3 a = Bump(verts[idx[i]]), b = Bump(verts[idx[i + 1]]), c = Bump(verts[idx[i + 2]]);
            var nrm = (c - a).Cross(b - a).Normalized();
            foreach (var p in new[] { a, b, c }) { st.SetNormal(nrm); st.AddVertex(p); }
        }
        return st.Commit();
    }
}