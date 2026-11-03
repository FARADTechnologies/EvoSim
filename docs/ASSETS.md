# Third-party assets and data

Everything in this repository that was not made for EvoSim is listed here with its source and licence. Add a row before committing a new asset.

## Data

| Dataset | Provider | Licence | Used for |
| --- | --- | --- | --- |
| 3DEP 1 m DEM, `WY_YellowstoneNP_2020_D20` (tiles x55–56, y497–498) | U.S. Geological Survey | Public domain | Terrain heightmap and slope of the study area |
| National Hydrography Dataset, high resolution (flowlines, areas, waterbodies) | U.S. Geological Survey | Public domain | Water mask, channel depth, walking distance to water |
| NAIP 0.6 m imagery, July 2022 (scenes 4411015 nw/ne, 4411007 sw/se, 4411014 ne, 4411006 se), via Microsoft Planetary Computer | USDA Farm Service Agency | Public domain | Ground-cover classes, terrain splat maps, tree positions and the forage map |

## Models, textures and skies

| Asset | Author | Source | Licence | Used for | Changes made |
| --- | --- | --- | --- | --- | --- |
| Kloofendal 48d Partly Cloudy (Pure Sky), 4K HDR | Greg Zaal (original), Jarod Guest (sky edits) | [Poly Haven](https://polyhaven.com/a/kloofendal_48d_partly_cloudy_puresky) | CC0 | Sky, ambient light and reflections | Imported as a cylindrical cubemap, BC6H |
| Withered Grass (2K) | Charlotte Baglioni (All) | [Poly Haven](https://polyhaven.com/a/withered_grass) | CC0 | Terrain layer: dry meadow | Packed into a Unity mask map (AO, height, smoothness); albedo tinted [0.46, 0.6, 0.46] |
| Grass Ground (2K) | Charlotte Baglioni (All) | [Poly Haven](https://polyhaven.com/a/grass_ground) | CC0 | Terrain layer: green meadow | Packed into a Unity mask map (AO, height, smoothness); albedo tinted [0.78, 0.94, 1.0] |
| Forest Leaves 04 (2K) | Rob Tuytel (All) | [Poly Haven](https://polyhaven.com/a/forest_leaves_04) | CC0 | Terrain layer: forest floor | Packed into a Unity mask map (AO, height, smoothness); albedo tinted [0.45, 0.47, 0.38] |
| Rock Face 03 (2K) | Dario Barresi (Photography), Rico Cilliers (Processing) | [Poly Haven](https://polyhaven.com/a/rock_face_03) | CC0 | Terrain layer: rock | Packed into a Unity mask map (AO, height, smoothness); albedo tinted [0.85, 0.85, 0.85] |
| Fir Tree 01 (1K), variants a, b, c | Rico Cilliers (modelling), Rob Tuytel (photography) | [Poly Haven](https://polyhaven.com/a/fir_tree_01) | CC0 | Douglas fir stands | LOD0/LOD1 reduced from Poly Haven's LOD2 (needle cards thinned, branches decimated), crossed-quad billboard rendered in Blender; foliage normals re-pointed outward; textures packed for URP Lit, needle albedo darkened as in the source material |
| Pine Tree 01 (1K), variants a, b, c | Rico Cilliers (modelling), Rob Tuytel (photography) | [Poly Haven](https://polyhaven.com/a/pine_tree_01) | CC0 | Lodgepole pine stand-in above 2,300 m | LOD0/LOD1 reduced from Poly Haven's LOD2 (needle tufts thinned, branches decimated), crossed-quad billboard rendered in Blender; foliage normals re-pointed outward; needle albedo tinted (0.7, 0.95, 0.55), smoothness scaled to 0.2 |
| Grass Medium 01 (1K), clumps tall a, tall b, mid b | Rico Cilliers (modelling), Rob Tuytel (photography) | [Poly Haven](https://polyhaven.com/a/grass_medium_01) | CC0 | Grass detail layers (green and dry meadow) | Poly Haven's LOD2 clumps exported alone with upward normals; green and dry textures packed for URP Lit, dry albedo tinted 0.75 |
| Wild Rooibos Bush (1K), bushes d, e | James Ray Cock (modelling), Jenelle van Heerden (photography) | [Poly Haven](https://polyhaven.com/a/wild_rooibos_bush) | CC0 | Stand-in for big sagebrush on dry meadow | Lightest LOD, merged to one material; texture recoloured to sagebrush silver-green (sRGB 132, 138, 112) |
| Floor Pebbles 01 (2K) | Rob Tuytel (All) | [Poly Haven](https://polyhaven.com/a/floor_pebbles_01) | CC0 | Terrain layer: gravel | Packed into a Unity mask map (AO, height, smoothness); albedo tinted [0.95, 0.95, 0.95] |
| Realistic Animated Elk 3D Model | WildMesh 3D | [Sketchfab](https://sketchfab.com/3d-models/realistic-animated-elk-3d-model-787834f9caa2474d9f1814b807c072d7) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Bull elk | Seven of the 53 clips kept and renamed; antlers bound to the head bone; parts joined into one skinned mesh; scaled to 2.4 m long |
| Realistic Animated Doe 3D Model | WildMesh 3D | [Sketchfab](https://sketchfab.com/3d-models/realistic-animated-doe-3d-model-b6172618aa304473a4cf7b9246c0a218) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Stand-in for a cow elk | Seven of the 55 clips kept and renamed; parts joined into one skinned mesh; negative skeleton scale cancelled by reflecting the model; scaled to 2.1 m long |
| Animated Wolf Scene | Roo | [Sketchfab](https://sketchfab.com/3d-models/animated-wolf-scene-5d55506494e5460eaadf04370e07cd5c) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Wolves of both sexes | Four clips kept and renamed; ruff fur cards removed; parts joined into one skinned mesh; coat albedo brightened 1.7 times; scaled to 1.4 m (male) and 1.3 m (female) long |
