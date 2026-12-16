# Third-party assets (Season 1 Kingdom look, Phase 1)

Every third-party asset here is **CC0 1.0 (public domain)**. Nothing was bought, and nothing needs attribution, but the sources are listed below anyway.
The source files were downloaded at 1k resolution and colour-graded or resized by `Tools/Blender/kingdom/grade_textures.py`.
The graded results ship in `Assets/_Project/Resources/Kingdom/Textures/`.

| Shipped file | Source | Author / site | License |
|---|---|---|---|
| T_K_Sky.jpg | `kloofendal_48d_partly_cloudy_puresky` HDRI (tonemapped JPG, cropped to the upper hemisphere) | Poly Haven (polyhaven.com/a/kloofendal_48d_partly_cloudy_puresky) | CC0 |
| T_K_Sand.jpg | `coast_sand_01` diffuse | Poly Haven | CC0 |
| T_K_Grass.jpg | `rocky_terrain_02` diffuse, regraded green | Poly Haven | CC0 |
| T_K_Rock.jpg | `rocky_terrain_02` / `rock_face_03` diffuse | Poly Haven | CC0 |
| T_K_Planks.jpg | `brown_planks_03` diffuse | Poly Haven | CC0 |
| T_K_Wood.jpg | `weathered_planks` diffuse | Poly Haven | CC0 |
| T_K_Stone.jpg | `castle_wall_varriation` diffuse | Poly Haven | CC0 |
| T_K_Brick.jpg | `red_brick_03` diffuse | Poly Haven | CC0 |
| T_K_Roof.jpg | `clay_roof_tiles_02` diffuse | Poly Haven | CC0 |
| T_K_Bark.jpg | `bark_brown_02` diffuse | Poly Haven | CC0 |

## Original (made for CRASHVERSE, no third party)

- `Resources/Kingdom/Meshes/*.bytes` (the cannon barrel and carriage, rocks, palms, the palace on Crown Rock, horizon isles). These were modelled procedurally in Blender 4.2 by `Tools/Blender/kingdom/build_assets.py` and exported in the CVM1 format by `cvm_export.py`.
- `T_K_Banner.png` (the Ironvale crimson banner with its gold crown) and `T_K_TNT.png` (the hidden-core crate). Both were generated in code by `grade_textures.py`.
- The shaders `VFX/Shaders/CrashverseSkyPano.shader` and `CrashverseWater.shader`.

No paid assets are used. No logos or trademarks are used.

## Repainted building atlases

The cells of `Models/Realistic/Buildings/{Bld_Bakery,Bld_Townhouse,Kit_RealStall,RealCastle}/Textures/T_*_A.png` were repainted by `Tools/Blender/kingdom/repaint_atlases.py`.
The new fills are graded Poly Haven CC0 diffuse textures:

- `red_brick_03`
- `castle_wall_varriation`
- `castle_wall_slates`
- `medieval_blocks_02`
- `brown_planks_03`
- `weathered_planks`
- `clay_roof_tiles_02`
- `rock_face_03`

The UV layouts did not change.

## PBR detail maps (Season 1 look, step 3)
`T_K_<Surface>_N.jpg` (normal, OpenGL) and `T_K_<Surface>_ORM.jpg` (Poly Haven "arm": AO / roughness / metal) in `Resources/Kingdom/Textures/`, 1k, unmodified, CC0 from Poly Haven: Sand `coast_sand_01`, Grass + Rock `rocky_terrain_02`, Planks `brown_planks_03`, Wood `weathered_planks`, Stone `castle_wall_varriation`, Brick `red_brick_03`, Roof `clay_roof_tiles_02`, Bark `bark_brown_02`. Android import max 512.
- `T_K_Metal.jpg` (greyscale remap), `T_K_Metal_N.jpg`, `T_K_Metal_ORM.jpg`: Poly Haven `rusty_metal_02` (CC0), for the worn iron barrel and brass bands.
- `T_K_CastIron.jpg` / `T_K_Bronze.jpg` (recoloured from the diffuse: near-black cast iron with rust only in the pits; dull aged bronze with dark patina) and their `_N` / `_ORM` maps: Poly Haven `rusty_metal_02` (CC0), for the cannon barrel, bands and carriage fittings.

## L1 Tide Watchtower asset pass (free assets, Nov 2026)
PBR sets `T_TW_<Surface>{,_N,_ORM}.jpg` in `Resources/Kingdom/Textures/`, 1k. The diffuse maps were colour-graded toward `design/level_concepts_v1/L01_v2_goal.png` by `Tools/Blender/kingdom/grade_tide_textures.py`. The normal (OpenGL) and ARM maps are unmodified. All are CC0 from Poly Haven (https://polyhaven.com/license):
- Stone: `rock_boulder_dry`
- Deck: `brown_planks_09`
- Timber: `dark_wooden_planks`
- Roof: `clay_roof_tiles_02`
- Rock: `rock_face_03`
- Grass: `aerial_grass_rock`

The following meshes in `Resources/Kingdom/Meshes/` are original work. Each was built in Blender 4.2 LTS by the script named. Blender is a GPL tool, but its output belongs to us. None of these meshes uses third-party geometry.
- `Tide_Cannon.bytes`: built by `Tools/Blender/tide/build_cannon.py`.
- `Tide_Deck.bytes`: built by `Tools/Blender/tide/build_deck.py` (lantern, barrels, crate, balls and rope).
- `Tide_Kit.bytes`: built by `Tools/Blender/tide/build_kit.py` (bevelled stones and faceted rocks).
- `Tide_Cliffs.bytes`: built by `Tools/Blender/tide/build_cliffs.py`.
- `Tide_Castle.bytes`: built by `Tools/Blender/tide/build_castle.py`.
- `Tide_Roof.bytes`: built by `Tools/Blender/tide/build_roof.py` (pagoda main roof halves and two-tier turret roof).
- `Textures/T_TW_Water_N.jpg`: original procedural wave normal map from `Tools/Blender/tide/make_water_normal.py` (no third-party source).

These meshes are textured at runtime with the CC0 sets listed above.

## L1 AI-generated models (image-to-3D)

These meshes and textures were generated from crops of our own goal image (design/level_concepts_v1/L01_v2_goal.png). Generation ran on free Hugging Face Spaces with no paid APIs. Textures are colour-graded toward the goal crop by `Tools/Blender/tide/ai/tex_grade.py`. Cleanup was done by `Tools/Blender/tide/ai/prep_ai.py` (Blender 4.2: join, decimate, normalise, CVM1 export). The source GLBs are in `Tools/Blender/tide/ai/src/`.

| File | Tool | Model licence |
|---|---|---|
| Resources/Kingdom/Meshes/Tide_AI_MainTower.bytes, Textures/T_AI_MainTower.png | TRELLIS (microsoft/TRELLIS-image-large, via the trellis-community/TRELLIS Space) | MIT |
| Tide_AI_LeftTower.bytes, T_AI_LeftTower.png | TRELLIS | MIT |
| Tide_AI_RightTower.bytes, T_AI_RightTower.png | TRELLIS | MIT |
| Tide_AI_Cannon.bytes, T_AI_Cannon.png | TRELLIS | MIT |
| Tide_AI_Lantern.bytes, T_AI_Lantern.png | TRELLIS | MIT |
| Tide_AI_Barrel.bytes, T_AI_Barrel.png | TRELLIS | MIT |

Other tools we evaluated but did not ship output from:
- Hunyuan3D-2 / 2.1: Tencent Hunyuan 3D Community Licence. It excludes the EU, UK and South Korea; India is allowed.
- Stable Fast 3D: Stability AI Community Licence. It is free below USD 1M annual revenue.
- TRELLIS.2: MIT.
