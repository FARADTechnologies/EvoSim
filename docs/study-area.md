# Study area: Lamar Valley, Yellowstone

![Shaded relief of the 5 × 5 km study area built from 1 m lidar](img/lamar-terrain.png)

*North is up. The flat floor running from the upper left to the lower right is the Lamar River valley; the braided lines on it are old river channels picked up by the lidar. Forested and grassy slopes rise on both sides, with the flank of the Absaroka range in the upper right.*

## Why here

- **A real predator–prey system.** Gray wolves were released in 1995 from acclimation pens at Crystal Creek, at the western end of the valley. The wolf–elk relationship that followed, including its knock-on effects on vegetation, is one of the most studied in ecology. The simulation's population curves can be compared with published counts.
- **Everything an animal needs within a few kilometres.** River and creeks for water, open grassland for grazing, forest edge for cover, slopes that cost energy to climb.
- **Excellent open data.** The whole park was flown with lidar in 2020 and released as a 1 m bare-earth DEM. All U.S. federal data used here is in the public domain.

## Extent

| | |
| --- | --- |
| Coordinate system | NAD83 / UTM zone 12N (EPSG:26912) |
| Bounds (m) | x 558 994 – 563 994, y 4 968 006 – 4 973 006 |
| Size | 5 × 5 km |
| Elevation | 1 982 – 2 802 m |
| Gentle ground (< 10°) | 47 % |
| Steep ground (> 30°) | 7 % |

## Data sources

| Layer | Dataset | Resolution | Licence |
| --- | --- | --- | --- |
| Elevation | USGS 3DEP 1 m DEM, `WY_YellowstoneNP_2020_D20` | 1 m | Public domain |
| Imagery | USDA NAIP, July 2022 | 0.6 m | Public domain |
| Rivers and water bodies (planned) | USGS National Hydrography Dataset | 1:24 000 | Public domain |
| Land cover (planned) | USGS NLCD | 30 m | Public domain |

## Species

The first simulation phase uses the two species that define the valley's best-known dynamic:

| Role | Species | Notes |
| --- | --- | --- |
| Predator | Gray wolf (*Canis lupus*) | Hunts in packs; elk are its main prey here |
| Prey | Elk (*Cervus canadensis*) | Grazes the valley floor in winter and spring |

Bison, coyote, pronghorn and grizzly bear also use the valley and are candidates for later phases.

## Rebuilding the terrain

```bash
python -m pip install rasterio numpy pillow
python tools/terrain/build_terrain.py --resolution 2049
```

The script asks The National Map which lidar tiles cover the bounds above, reads only that window from the cloud-hosted GeoTIFFs, caches the 1 m mosaic in `data/raw/` (ignored by Git) and writes:

- `unity/Assets/EvoSim/Terrain/LamarValley/height.r16`: 2049 × 2049 heightmap, 16-bit little-endian, 2.44 m per sample
- `terrain.json`: bounds, scale and the height range needed to turn the 16-bit values back into metres
- `slope.png`: slope in degrees (value / 255 × 90) for walkability
- `docs/img/lamar-terrain.png`: the preview above

Then, with the Unity project open, turn the heightmap into a Unity terrain from the menu **EvoSim ▸ Build Lamar Valley Terrain**, or from a terminal:

```bash
unity command evosim_build_terrain --folder Assets/EvoSim/Terrain/LamarValley
```

This writes `LamarValley.asset` (TerrainData, 5000 × 820 × 5000 m, stored through Git LFS), places or updates the terrain in the open scene at the origin and connects it to the `SimulationHost`, whose world then walks on the real relief. Heights in Unity are relative to the lowest point of the area (1 982 m); `terrain.json` keeps the absolute offset.

## Ground cover

![NAIP imagery (left) and the ground classes derived from it (right)](img/lamar-naip.jpg)

![Ground classes](img/lamar-landcover.png)

`tools/imagery/build_landcover.py` classifies every metre of the July 2022 NAIP imagery by vegetation index (NDVI), brightness, local texture and slope: dry meadow 44 %, green meadow 27 %, forest floor 12 %, gravel 9 % (river bars and the road), tree canopy 6 %, rock 1 %, open water 0.4 %. It writes `splat_0.png` / `splat_1.png` (five terrain-layer weights) and `landcover.png` / `landcover.json` for the simulation. `tools/textures/fetch_ground_textures.py` downloads the matching CC0 textures, and `unity command evosim_build_ground --folder Assets/EvoSim/Terrain/LamarValley` paints the terrain.

![Lamar Valley in Unity with ground materials](img/lamar-unity-ground.png)

## Trees

![Crowns detected in NAIP imagery (densest 600 m patch)](img/lamar-tree-crowns.jpg)

Douglas fir stands cover the slopes on both sides of the valley. `tools/vegetation/place_trees.py` finds them in the same NAIP imagery: conifer crowns and their shadows are the darkest vegetated patches, so after a 1.5 m blur every local brightness minimum darker than open meadow (mean RGB below 75) with NDVI above 0.15, at least 5 m from a darker one, becomes a tree. That gives 21,245 trees. Species follows elevation, as on the northern range: below 2,300 m every tree is a Douglas fir; above it the share of lodgepole pine rises linearly to 80 % at 2,550 m (the remaining fifth stands in for subalpine fir), which makes 2,643 of the trees pines. Model variant, height (0.75-1.3 times the model), width and rotation are drawn from a seeded generator, so every run plants the same forest. The result is `Terrain/LamarValley/trees.json`, with positions in metres from the terrain's south-west corner; the simulation can read the same file.

The models are Poly Haven's CC0 *Fir Tree 01* (19, 14 and 14.5 m) and *Pine Tree 01* (20, 15 and 17.5 m), three variants each. `tools/vegetation/build_trees.py` downloads it and runs `blender_tree_lods.py` in background Blender, which builds

| LOD | Shown until (share of screen height) | Triangles (a / b / c) | Made from |
| --- | --- | --- | --- |
| LOD0 | 45 % | fir 40k / 26k / 13k, pine 58k / 39k / 47k | Poly Haven's lightest LOD, 75 % of the fir's needle cards (kept cards 12 % larger) or 10 % of the pine's needle tufts (1.9 times larger), branches and trunk decimated |
| LOD1 | 15 % | fir 11k / 6.5k / 3.2k, pine 18k / 8.5k / 13k | 22 % of the fir's cards (twice as large) or 2.5 % of the pine's tufts, smallest branchlets pruned, no dead branches |
| LOD2 | 0.2 % | 4 | Two crossed quads with albedo rendered in Cycles |

Needle-card normals point away from the trunk and slightly up, the usual treatment for game foliage: cards are seen from both sides and URP does not flip back-face normals, so the modelled normals left half the needles lit as if facing away from the sun. The billboards use the same rounded-crown normals, computed per row from the crown's width, and their albedo is darkened to match the self-shadowing of the mesh LODs. The pine's needles are modelled strand by strand, about 31 triangles a tuft, so only a tenth of the tufts are kept; decimating the tufts instead slid their UVs off the needles in the texture and turned the crowns cream-white. Its pale olive needle texture is tinted towards lodgepole green, and needle smoothness is scaled down for both species, since thin needles facing every way reflected the sky. `unity command evosim_build_vegetation --folder Assets/EvoSim/Terrain/LamarValley` creates the materials and prefabs and plants the trees.

![Fir stands in Unity](img/lamar-unity-trees.jpg)

## Grass and shrubs

![Bunchgrass and sagebrush on dry meadow](img/lamar-unity-steppe.jpg)

Near the camera the ground carries grass clumps and sagebrush as Unity terrain detail layers (`tools/vegetation/build_details.py`). The grass is Poly Haven's CC0 *Grass Medium 01*, three of its lighter clumps (120-330 triangles) in the green texture on green meadow and the dry texture on dry meadow and thinly under open forest, scaled to the 0.3-0.6 m of Lamar's bunchgrasses. Big sagebrush stands in for itself through Poly Haven's CC0 *Wild Rooibos Bush*, a small twiggy shrub whose brown texture is recoloured to sagebrush's silver-green, on dry meadow below 25° of slope. The coverage of each layer comes from the 1 m ground classes, averaged to the terrain's 4.9 m detail cells.

Unity's coverage mode turns out to scale the instance count with the square of the density setting; the densities give about one grass clump per square metre within 80 m of the camera, which keeps the laptop at 60-100 FPS with grass in view. Grass normals point up and its smoothness is zero, so distant clumps seen at a grazing angle do not reflect the sky.

The meadow ground textures were also moved towards the imagery's hue (they were more orange than Lamar's grassland), and the ground layers' smoothness is scaled to a quarter, since the valley floor, seen at a grazing angle, reflected the bright sky and looked like pale sand.

## Water

![Water mask: drinkable water in blue, intermittent creeks pale](img/lamar-water.png)

`tools/water/build_water.py` takes the USGS National Hydrography Dataset flowlines, river areas and waterbodies for the study area and builds a 1 m water mask, 29 ha in all: perennial streams at their wetted width (Lamar River 18 m, Soda Butte Creek 10 m, small creeks 2.5 m), open ponds, and NAIP water pixels within 40 m of a mapped feature, since the braided Lamar has moved since its lines were drawn. Intermittent creeks and swamp/marsh polygons are left out as dry or wet meadow by summer.

From the mask it writes a channel depth that `tools/terrain/build_terrain.py` carves into the lidar surface (up to 1 m in the Lamar, 0.3 m in creeks), a water surface mesh for water at least 6 m wide, and for the simulation a 5 m map of walking distance to the nearest water. That map is a shortest-path search that leaves out slopes above 38 degrees and charges for climbing, so following it downhill leads along a real route. `unity command evosim_build_water --folder Assets/EvoSim/Terrain/LamarValley` rebuilds the terrain and places the water.

## Forage

![Forage capacity, pale (little) to dark green (most)](img/lamar-forage.png)

Elk graze a forage map rather than an unlimited lawn. `tools/vegetation/build_forage.py` turns the July 2022 NAIP vegetation index into grams of grass and forb dry matter per square metre for every 10 m cell: NDVI from -0.05 to 0.45 maps linearly to 30-450 g/m², then each ground class scales it (full on meadow, half on open forest floor, 30 % under crowns, sparse on rock and gravel, none in water). NAIP is not radiometrically calibrated, so the NDVI end points come from this scene: dry meadow has a median NDVI of 0.07 and ends up near 130 g/m², green meadow 0.30 and near 320 g/m², within the 16-589 g/m² annual production measured across northern range grasslands ([Frank et al. 2016](https://doi.org/10.1002/ecs2.1603)). The study area holds about 4,300 t, a mean of 171 g/m².

In the simulation (`ForageField` in the core) grazing elk remove forage from the cell they stand in, at 2.5 % of body mass in dry matter a day spread over ten hours of feeding, and store about 6 kJ per gram eaten (8 MJ/kg metabolizable energy at 75 % efficiency). Grazed cells keep 2 % as stubble and grow back logistically at 5 % a day towards their capacity. These rates are first estimates for the growing season; seasons and snow will change them.
