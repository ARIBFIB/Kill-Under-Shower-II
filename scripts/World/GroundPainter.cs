using Godot;
using System.Collections.Generic;

// change12 - paints the terrain with 7 blended ground materials, rocks with stone, posts with bark
public partial class GroundPainter : Node
{
    // >>> EDIT THESE <<<
    const float Tile = 0.35f;            // texture repeats per metre (bigger = smaller detail)
    const float Brightness = 1.15f;
    const float NormalStrength = 0.8f;
    const float NormalFlipY = 1.0f;      // set -1.0 if bumps look inside out
    const float PaintRadius = 120f;      // new textures around the village
    const float FadeWidth = 60f;         // blend back to the original map colours
    const float YardRadius = 6.5f;       // pebble yard around every house
    static readonly Vector2 Plaza = new(-7f, 0f);   // stone sidewalk square near the well
    const float PlazaRadius = 4.5f;

    // order = texture array layer
    static readonly string[] Names =
        { "grass_a", "grass_b", "pebbles_a", "pebbles_b", "sidewalk_a", "stones", "rock", "sidewalk_b", "bark" };

    const string Code = @"
shader_type spatial;
render_mode cull_back;

uniform sampler2DArray albedo_maps : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2DArray normal_maps : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D orig_tex : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform vec4 orig_color : source_color = vec4(1.0);
uniform bool use_vertex_color = false;
uniform vec3 orig_uv_scale = vec3(1.0);
uniform vec2 houses[16];
uniform int house_count = 0;
uniform float tile;
uniform float brightness;
uniform float normal_strength;
uniform float flip_y;
uniform float paint_radius;
uniform float fade_width;
uniform float yard_radius;
uniform vec2 plaza;
uniform float plaza_radius;

varying vec3 wpos;
varying vec3 wnrm;

void vertex() {
    wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    wnrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x),
               mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
float fbm(vec2 p) { return noise(p) * 0.65 + noise(p * 2.7) * 0.35; }

void add_layer(float w, int layer, vec2 uv, inout vec3 col, inout vec3 nm) {
    vec3 c = texture(albedo_maps, vec3(uv, float(layer))).rgb;
    vec3 n = texture(normal_maps, vec3(uv, float(layer))).rgb * 2.0 - 1.0;
    col = mix(col, c, w);
    nm = mix(nm, n, w);
}

void fragment() {
    vec2 p = wpos.xz;
    vec2 uv = p * tile;

    // two grass types in large soft patches
    vec3 col = texture(albedo_maps, vec3(uv, 0.0)).rgb;
    vec3 nm = texture(normal_maps, vec3(uv, 0.0)).rgb * 2.0 - 1.0;
    add_layer(smoothstep(0.42, 0.62, fbm(p * 0.07)), 1, uv * 0.9, col, nm);

    // small natural patches of loose pebbles and ground stones
    add_layer(smoothstep(0.70, 0.80, fbm(p * 0.11 + vec2(37.0, 11.0))), 3, uv, col, nm);
    add_layer(smoothstep(0.74, 0.84, fbm(p * 0.09 + vec2(5.0, 71.0))), 5, uv * 0.8, col, nm);

    // pebble yard around every house, uneven edge
    float edge = (fbm(p * 0.6) - 0.5) * 3.0;
    float yard = 0.0;
    for (int i = 0; i < house_count; i++) {
        float d = distance(p, houses[i]) + edge;
        yard = max(yard, 1.0 - smoothstep(yard_radius - 1.2, yard_radius + 0.6, d));
    }
    add_layer(yard, 2, uv * 1.2, col, nm);

    // village square: inner and outer sidewalk
    float pd = distance(p, plaza) + edge * 0.35;
    add_layer(1.0 - smoothstep(plaza_radius - 0.5, plaza_radius + 0.4, pd), 4, uv, col, nm);
    add_layer(1.0 - smoothstep(plaza_radius * 0.5 - 0.2, plaza_radius * 0.5 + 0.2, pd), 7, uv, col, nm);

    // steep slopes become rock (side projection avoids stretching)
    vec3 n = normalize(wnrm);
    float slope = smoothstep(0.16, 0.34, 1.0 - n.y);
    vec2 side_uv = (abs(n.x) > abs(n.z) ? wpos.zy : wpos.xy) * tile * 0.7;
    add_layer(slope, 6, side_uv, col, nm);

    // large scale shade variation hides tiling
    col *= brightness * mix(0.85, 1.12, noise(p * 0.035));

    vec3 old_col = texture(orig_tex, UV * orig_uv_scale.xy).rgb * orig_color.rgb;
    if (use_vertex_color) old_col *= COLOR.rgb;
    float k = smoothstep(paint_radius, paint_radius + fade_width, length(p));
    ALBEDO = mix(col, old_col, k);
    ROUGHNESS = 0.95;
    SPECULAR = 0.15;

    // world space bump, works on meshes without tangents
    float s = normal_strength * (1.0 - k) * (1.0 - slope);
    vec3 bumped = normalize(n + vec3(nm.x, 0.0, -nm.y * flip_y) * s);
    NORMAL = normalize((VIEW_MATRIX * vec4(bumped, 0.0)).xyz);
}
";

    string _logPath;
    void Log(string msg)
    {
        GD.Print(msg);
        try { System.IO.File.AppendAllText(_logPath, msg + "\n"); } catch { }
    }

    public override async void _Ready()
    {
        _logPath = ProjectSettings.GlobalizePath("res://ground_paint.log");
        try { System.IO.File.WriteAllText(_logPath, ""); } catch { }
        Log("[Paint] started");

        WorldLoader world = null;
        while (IsInsideTree())
        {
            world = GetTree().Root.FindChild("World", true, false) as WorldLoader;
            if (world != null && world.Loaded) break;
            await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
        }
        if (world == null) return;

        try { Paint(world); }
        catch (System.Exception ex) { Log($"[Paint] ERROR: {ex}"); }
    }

    static Image LoadImage(string file, Color fallback)
    {
        Image img = null;
        string abs = ProjectSettings.GlobalizePath($"res://assets/ground_tex/{file}");
        if (System.IO.File.Exists(abs)) img = Image.LoadFromFile(abs);
        if (img == null)
        {
            img = Image.CreateEmpty(1024, 1024, false, Image.Format.Rgb8);
            img.Fill(fallback);
        }
        img.Convert(Image.Format.Rgb8);
        return img;
    }

    static List<Image> LoadSet(string kind, Color fallback)
    {
        var list = new List<Image>();
        foreach (var n in Names) list.Add(LoadImage($"{n}_{kind}.png", fallback));
        int w = list[0].GetWidth(), h = list[0].GetHeight();
        foreach (var i in list)
        {
            if (i.GetWidth() != w || i.GetHeight() != h) i.Resize(w, h);
            i.GenerateMipmaps();
        }
        return list;
    }

    static Texture2DArray MakeArray(List<Image> images)
    {
        var arr = new Texture2DArray();
        var g = new Godot.Collections.Array<Image>();
        foreach (var i in images) g.Add(i);
        var err = arr.CreateFromImages(g);
        if (err != Error.Ok) throw new System.Exception("Texture2DArray failed: " + err);
        return arr;
    }

    static StandardMaterial3D Triplanar(Image color, Image normal, float tile) => new()
    {
        AlbedoTexture = ImageTexture.CreateFromImage(color),
        NormalEnabled = false,
        NormalTexture = ImageTexture.CreateFromImage(normal),
        Roughness = 0.95f,
        Uv1Triplanar = true,
        Uv1WorldTriplanar = true,
        Uv1Scale = Vector3.One * tile,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
    };

    void Paint(WorldLoader world)
    {
        var colors = LoadSet("color", new Color(0.3f, 0.45f, 0.22f));
        var normals = LoadSet("normal", new Color(0.5f, 0.5f, 1f));
        var albedoArray = MakeArray(colors);
        var normalArray = MakeArray(normals);
        var shader = new Shader { Code = Code };

        var houses = new Vector2[16];
        int count = 0;
        foreach (var n in GetTree().GetNodesInGroup("kus_house"))
            if (n is Node3D h && count < 16) houses[count++] = new Vector2(h.GlobalPosition.X, h.GlobalPosition.Z);

        var rockMat = Triplanar(colors[6], normals[6], 0.35f);
        var barkMat = Triplanar(colors[8], normals[8], 0.8f);

        int ground = 0, rocks = 0, posts = 0;
        foreach (var node in world.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)node;
            if (mi.Mesh == null) continue;
            string name = mi.Name.ToString().ToLower();

            if (name.StartsWith("terrain"))
            {
                for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    var orig = mi.GetActiveMaterial(s) as BaseMaterial3D;
                    var m = new ShaderMaterial { Shader = shader };
                    m.SetShaderParameter("albedo_maps", albedoArray);
                    m.SetShaderParameter("normal_maps", normalArray);
                    if (orig != null)
                    {
                        if (orig.AlbedoTexture != null) m.SetShaderParameter("orig_tex", orig.AlbedoTexture);
                        m.SetShaderParameter("orig_color", orig.AlbedoColor);
                        m.SetShaderParameter("use_vertex_color", orig.VertexColorUseAsAlbedo);
                        m.SetShaderParameter("orig_uv_scale", orig.Uv1Scale);
                    }
                    m.SetShaderParameter("houses", houses);
                    m.SetShaderParameter("house_count", count);
                    m.SetShaderParameter("tile", Tile);
                    m.SetShaderParameter("brightness", Brightness);
                    m.SetShaderParameter("normal_strength", NormalStrength);
                    m.SetShaderParameter("flip_y", NormalFlipY);
                    m.SetShaderParameter("paint_radius", PaintRadius);
                    m.SetShaderParameter("fade_width", FadeWidth);
                    m.SetShaderParameter("yard_radius", YardRadius);
                    m.SetShaderParameter("plaza", Plaza);
                    m.SetShaderParameter("plaza_radius", PlazaRadius);
                    mi.SetSurfaceOverrideMaterial(s, m);
                    ground++;
                }
            }
            else if (name.StartsWith("rock") || name.StartsWith("boulder")) { mi.MaterialOverride = rockMat; rocks++; }
            else if (name.StartsWith("posts")) { mi.MaterialOverride = barkMat; posts++; }
        }
        Log($"[Paint] done. terrain surfaces {ground}, rocks {rocks}, posts {posts}, house yards {count}");
    }
}