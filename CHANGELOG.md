# Changelog

Changes to the rewrite are recorded here. The history of the December 2025 prototype is in [legacy/web-prototype/CHANGELOG.md](legacy/web-prototype/CHANGELOG.md).

## [Unreleased]

### Changed
- The browser prototype moved to `legacy/web-prototype` to make room for the Unity rewrite.

### Added
- Project README, architecture overview, decision log and asset credit list.
- Lamar Valley study area and a terrain builder that turns USGS 1 m lidar into a Unity heightmap.
- Engine-independent simulation core: deterministic PCG32 randomness, struct-of-arrays animal store, spatial grid, height field, Kleiber-based metabolism, pluggable brains, headless runner and a CI workflow that tests it on every change.
- Unity 6.3 LTS project with URP, Terrain Tools and the Unity CLI pipeline package; the core is referenced as a local package and runs in the LamarValley scene through `SimulationHost`, with `evosim_status` and `evosim_set_timescale` CLI commands.
- Lamar Valley terrain in Unity, built from the lidar heightmap by `evosim_build_terrain`; the simulation walks on it.
- Sky, sun, ambient light, distance haze, SSAO and post-processing from a CC0 Poly Haven HDRI; the sun is aimed at the brightest point of the rendered sky.
- Ground cover from July 2022 NAIP imagery (dry and green meadow, forest floor, rock, gravel) painted with five CC0 Poly Haven texture sets.
