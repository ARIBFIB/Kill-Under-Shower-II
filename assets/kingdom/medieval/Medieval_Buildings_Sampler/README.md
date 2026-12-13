# Medieval Fantasy Buildings Sampler

3 game-ready medieval fantasy buildings by Literock Studios. One building from each faction pack, free.

Ready for Unity, Unreal, Godot, Blender and any engine that reads FBX or glTF.

- **Real-world scale**, in metres. Origin on the ground at the centre of the
  footprint; each building faces −Y in Blender (the front faces the camera in
  the previews).
- **Three LODs each**, as separate objects named `_LOD0`, `_LOD1` (50%) and
  `_LOD2` (20%). Unity builds a LODGroup from those names on import.
- **PBR textures, 2048²:** base colour, normal (OpenGL) and an ORM map.
- **Static meshes**, no rig: drop them in and place them.

## What's inside

| Building | Size (W × D × H) | Triangles LOD0 / 1 / 2 |
| --- | --- | --- |
| Wolfhold Barracks II | 17.0 × 16.9 × 11.2 m | 9658 / 4829 / 1931 |
| Granite Legion Watchtower III | 7.8 × 6.8 × 9.1 m | 10206 / 5103 / 2041 |
| Avonmere House II | 9.0 × 7.2 × 6.3 m | 9943 / 4971 / 1988 |

## Files

| Folder | What it is |
| --- | --- |
| `Models/` | One `.glb` (textures embedded) and one `.fbx` (textures in `Textures/`) per building. |
| `Textures/` | `_BaseColor.jpg` (sRGB), `_Normal.png` (OpenGL), `_ORM.jpg` (R occlusion, G roughness, B metallic; linear). |
| `Previews/` | A still of every building. |

## Engine notes

**Unity (URP / Built-in):** import the FBX folder with `Textures/` beside it.
Base colour → Base Map, normal → Normal Map. The ORM map's G channel is
roughness; for the Standard/URP Lit shader, use smoothness 0.2–0.3 or build a
MetallicSmoothness map from it. LODs group automatically.

**Unreal:** import the FBX as a Static Mesh with "Import LODs" on. Use the ORM
map with sRGB off (R → AO, G → Roughness, B → Metallic). The normal is OpenGL:
tick **Flip Green Channel** on the normal texture.

**Godot 4:** drop in the `.glb`. Materials come across as they are. Hide or
use the `_LOD1`/`_LOD2` nodes, or rely on Godot's automatic mesh LOD.

**Blender:** File → Import → glTF 2.0.

## How these were made

Concepts drawn with AI image tools; models and textures generated with
Meshy (paid commercial plan). Literock Studios cleaned, scaled, and built the
LODs and texture sets with custom tools, and checked every building in
Blender.

## Licence

You may use these in commercial and non-commercial games, films, renders and
other projects, modified or not. You may not resell or redistribute the
models themselves, alone or in an asset pack.

## Support

Questions or problems: henry@literock.io · more at https://literock-studios.itch.io
