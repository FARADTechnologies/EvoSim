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
