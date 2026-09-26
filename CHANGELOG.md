# Changelog

Changes to the rewrite are recorded here. The history of the December 2025 prototype is in [legacy/web-prototype/CHANGELOG.md](legacy/web-prototype/CHANGELOG.md).

## [Unreleased]

### Changed
- The browser prototype moved to `legacy/web-prototype` to make room for the Unity rewrite.

### Added
- Project README, architecture overview, decision log and asset credit list.
- Lamar Valley study area and a terrain builder that turns USGS 1 m lidar into a Unity heightmap.
- Engine-independent simulation core: deterministic PCG32 randomness, struct-of-arrays animal store, spatial grid, height field, Kleiber-based metabolism, pluggable brains, headless runner and a CI workflow that tests it on every change.
