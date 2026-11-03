# Changelog

Changes to the rewrite are recorded here. The history of the December 2025 prototype is in [legacy/web-prototype/CHANGELOG.md](legacy/web-prototype/CHANGELOG.md).

## [Unreleased]

### Changed
- Meadow ground textures take a hue closer to the aerial imagery, and the ground's smoothness is scaled down so the valley floor no longer reflects the sky as pale sand.
- The browser prototype moved to `legacy/web-prototype` to make room for the Unity rewrite.

### Added
- Project README, architecture overview, decision log and asset credit list.
- Lamar Valley study area and a terrain builder that turns USGS 1 m lidar into a Unity heightmap.
- Engine-independent simulation core: deterministic PCG32 randomness, struct-of-arrays animal store, spatial grid, height field, Kleiber-based metabolism, pluggable brains, headless runner and a CI workflow that tests it on every change.
- Unity 6.3 LTS project with URP, Terrain Tools and the Unity CLI pipeline package; the core is referenced as a local package and runs in the LamarValley scene through `SimulationHost`, with `evosim_status` and `evosim_set_timescale` CLI commands.
- Lamar Valley terrain in Unity, built from the lidar heightmap by `evosim_build_terrain`; the simulation walks on it.
- Sky, sun, ambient light, distance haze, SSAO and post-processing from a CC0 Poly Haven HDRI; the sun is aimed at the brightest point of the rendered sky.
- Ground cover from July 2022 NAIP imagery (dry and green meadow, forest floor, rock, gravel) painted with five CC0 Poly Haven texture sets.
- 21,245 conifers placed on the crowns visible in NAIP imagery, Douglas fir below 2,300 m and increasingly lodgepole pine above, using Poly Haven's CC0 fir and pine in three variants each with two mesh LODs and a billboard built in Blender; drawn through the GPU Resident Drawer.
- Bunchgrass and sagebrush as terrain detail layers placed from the ground classes, from CC0 Poly Haven plants.
- A forage map from NAIP vegetation index (10 m cells, about 4,300 t of grass and forbs) that elk graze and that grows back; grazing turns eaten forage into energy reserves.
- Rivers, creeks and ponds from the USGS National Hydrography Dataset: channels carved into the terrain, a water surface in the scene, and a walking-distance map animals follow to drink.
- Needs-based behaviour for elk and wolves: grazing with herds, drinking, resting, fleeing, hunting, feeding on carcasses.
- Genomes with six heritable traits, mating, gestation, birth with crossover and mutation, nursing and growth; life history runs 30 times faster than behaviour.
- Animal views, a fly-and-follow camera and an on-screen panel with time controls, populations, deaths by cause and the followed animal's needs and genes.
- Animated elk and wolf models from Sketchfab (CC BY) replace the stand-in blocks, each playing the clip that matches what the animal is doing.
- `evosim_capture` renders any viewpoint for checks and documentation, `evosim_capture_animal` a chosen animal in play mode; `evosim_status` reports CPU and GPU frame times.
- `tools/unity/uc.sh` wraps the Unity CLI for Git Bash.

### Changed
- The headless runner loads the forage map next to the terrain, prints standing forage, and formats numbers the same way on every machine.
- The camera starts by following an animal instead of 640 m above the valley. The wheel now zooms instead of changing speed, and flying speed follows the height above the ground.

### Fixed
- Animals walked straight into cliffs on their way to water and died of thirst beside them; they now take the route they can climb, and young animals leave their mother to drink.
- The valley turned about a third darker after entering play mode or reopening the scene, because Unity fell back to a default ambient probe; the sky's ambient light is now baked with the scene.
- Terrain layer assets were named differently from their files, which made Unity warn on every import.
