# Medieval Props Sampler

4 game-ready 3D models by Literock Studios. Four props from the Medieval Yard & Village Props pack, free.

Ready for Unity, Unreal, Godot, Blender and any engine that reads FBX or glTF.

- **Real-world scale**, in metres. Origin on the ground at the centre of the
  footprint; each model faces −Y in Blender (the front faces the camera in
  the previews).
- **Three LODs each**, as separate objects named `_LOD0`, `_LOD1` (50%) and
  `_LOD2` (20%). Unity builds a LODGroup from those names on import.
- **Full PBR textures, 2048²:** base colour, normal (OpenGL) and an ORM map.
- **Static meshes**, no rig: drop them in and place them.

## What's inside

| Model | Size (W × D × H) | Triangles LOD0 / 1 / 2 |
| --- | --- | --- |
| Barrel | 1.1 × 1.1 × 1.2 m | 2974 / 1486 / 594 |
| Crates | 1.4 × 1.3 × 1.5 m | 2748 / 1374 / 549 |
| Hay Bale | 1.3 × 1.6 × 1.3 m | 2547 / 1273 / 509 |
| Grain Sacks | 0.9 × 1.0 × 0.6 m | 3000 / 1500 / 600 |

## Files

| Folder | What it is |
| --- | --- |
| `Models/` | One `.glb` (textures embedded) and one `.fbx` (textures in `Textures/`) per model. |
| `Textures/` | `_BaseColor.jpg` (sRGB), `_Normal.png` (OpenGL), `_ORM.jpg` (R occlusion, G roughness, B metallic; linear). |
| `Previews/` | A still of every model. |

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
LODs and texture sets with custom tools, and checked every model in Blender.

## Licence

You may use these in commercial and non-commercial games, films, renders and
other projects, modified or not. You may not resell or redistribute the
models themselves, alone or in an asset pack.

## Support

Questions or problems: henry@literock.io · more at https://literock-studios.itch.io
