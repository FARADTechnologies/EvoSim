# Development guide

## Requirements

| Tool | Version | Used for |
| --- | --- | --- |
| Unity | 6000.3.25f1 (Unity 6.3 LTS) | The simulator itself (`unity/`) |
| .NET SDK | 10.0 | Core tests and the headless runner (`core/`) |
| Python | 3.11+ with `rasterio`, `numpy`, `pillow`, `scipy`, `OpenEXR` | Rebuilding terrain, ground and vegetation data (`tools/`) |
| Blender | 4.2+ (5.1 used) | Tree LODs and billboards, animal models (`tools/vegetation/`, `tools/animals/`, run in the background) |
| Git LFS | 3.x | Models, textures and rasters |
| Unity CLI | 1.0 beta | Driving the editor from a terminal (optional) |

After cloning, run `git lfs pull` so binary assets are real files rather than pointers.

## Opening the project

Open `unity/` with Unity 6000.3.25f1 through Unity Hub, or from a terminal:

```bash
unity open unity --args "-automated"
```

`-automated` makes the editor take the default answer on modal dialogs (for example the URP material upgrade prompt) instead of waiting for a click, which matters when the editor is driven from scripts.

Keep Unity Hub running and signed in while the editor starts: the Personal licence refreshes its access token through the Hub, and without it the editor exits with *No valid Unity Editor license found*.

The main scene is `Assets/EvoSim/Scenes/LamarValley.unity`. Its `Simulation` object carries `SimulationHost`, which owns the `EvoSim.Core` world and advances it in fixed ticks; its inspector exposes the seed, starting populations and time scale.

## Project layout inside Unity

```
Assets/EvoSim/
  Scenes/            LamarValley.unity
  Scripts/Runtime/   EvoSim.Unity assembly: SimulationHost, CLI commands, views
  Scripts/Editor/    EvoSim.Unity.Editor assembly: import and authoring tools
  Terrain/           heightmaps and terrain data per study area
  Art/               third-party models, textures and skies (credited in docs/ASSETS.md)
  Materials/, Prefabs/
```

The simulation core is not copied into `Assets/`. `Packages/manifest.json` references it as a local package (`"com.evosim.core": "file:../../core/EvoSim.Core"`), so Unity compiles the same sources that the .NET tests run.

## Driving the editor from a terminal

With the editor open, the [Unity CLI](https://unity.com/blog/meet-the-unity-cli) talks to it through the `com.unity.pipeline` package:

```bash
unity status                                  # is an editor connected?
unity command editor_play                     # enter play mode
unity command evosim_status                   # tick, simulated time, populations, fps
unity command evosim_set_timescale --scale 60 # one simulated minute per real second
unity command capture_game_view --save_path Temp/captures/game.png
unity command editor_stop
```

`evosim_status` and `evosim_set_timescale` are defined in `Scripts/Runtime/EvoSimCommands.cs`. Prefer adding a small command like these over `unity command eval` for anything used repeatedly: `eval` compiles C# on the main thread and its first call after a domain reload can exceed the server's five-second limit.

Editor work that can take longer than the pipeline server's five-second main-thread limit (terrain builds, sky import) runs through `DeferredTask`: the command returns at once with a task name, and `unity command evosim_task_status --name <task>` reports `queued`, `running`, `completed` (with the result) or `failed` (with the exception). Return plain numbers and arrays from commands, not `Vector3`, which the server's JSON serializer cannot handle.

| Command | Does |
| --- | --- |
| `evosim_apply_project_defaults` | Direct3D 11 first on Windows, run in background, GPU Resident Drawer on |
| `evosim_build_terrain --folder …` | Terrain from `height.r16` + `terrain.json` (deferred, task `terrain`) |
| `evosim_build_ground --folder …` | Terrain layers from `Art/Ground` and NAIP splat maps (deferred, task `ground`) |
| `evosim_setup_environment --hdri … --sun_azimuth … --sun_elevation …` | Sky, sun, ambient, fog, SSAO and post-processing; bakes the sky's ambient light into the scene's lighting data (deferred, task `environment`) |
| `evosim_build_water --folder …` | Terrain from the carved heightmap, water surface mesh and material, distance-to-water map for the `SimulationHost` (deferred, task `water`) |
| `evosim_build_animals` | Animal prefabs from `Art/Animals/animals.json` (stand-ins for species without a model), views, camera controller and on-screen panel (deferred, task `animals`) |
| `evosim_build_vegetation --folder …` | Tree materials and LOD prefabs from `Art/Vegetation`, planted from `trees.json` by the scene's `TreeField`; grass and sagebrush detail layers from `details.json`; the forage map for the `SimulationHost` (deferred, task `vegetation`) |
| `evosim_capture --x … --z … --distance … --pitch … --yaw … --fov … --width … --height … --path …` | Render the scene from any viewpoint around a terrain point without moving the main camera |
| `evosim_capture_animal --species … --sex … --distance … --pitch … --yaw … --path …` | In play mode, render the first living animal of a species and sex |
| `evosim_status`, `evosim_set_timescale --scale …` | Inspect and steer the running simulation; the status includes CPU main/render-thread and GPU frame times |

The project uses Direct3D 11 by default: Direct3D 12 hit an unrecoverable device error on the development laptop's RTX 3050. Launch with `--args "-force-d3d11 -automated"` if a machine still picks Direct3D 12.

`tools/animals/prepare_animals.py` rebuilds the animal models. It reads each `.glb` from `data/raw/models/sketchfab`, and downloads a missing one if `SKETCHFAB_TOKEN` holds a Sketchfab API token. It then runs Blender and writes `Art/Animals`, after which `evosim_build_animals` makes the prefabs.

`tools/unity/uc.sh` wraps these calls for Git Bash: `source tools/unity/uc.sh`, then `uc <command> [args]` retries while the editor is busy compiling or reloading and prints only the result, `utask <name>` waits for a deferred task, and `urefresh` imports files written outside the editor (new scripts, rebuilt rasters) and waits for the recompile.

Keep the editor ticking while it is in the background with `unity command set_autotick --enable true --persist true`. Player Settings has *Run In Background* enabled so play mode keeps simulating when the window loses focus.

## Core library

```bash
dotnet test core/EvoSim.slnx -c Release
dotnet run -c Release --project core/EvoSim.Headless -- --seed 42 --hours 2 --terrain unity/Assets/EvoSim/Terrain/LamarValley
```

`--tick 0.2` runs long experiments about four times faster, `--speedup` sets the life-history speedup, `--report` the minutes between report lines, and `--trace-deaths 1` prints every death with its place and state, which is how the behaviour bugs below the population numbers show up. Build output goes to `core/artifacts/`. Keep the core within .NET Standard 2.1 and C# 9, because Unity compiles it too. Runs are deterministic within one runtime; see [architecture.md](architecture.md#simulation-core) for why Unity and .NET runs are statistically equivalent rather than bit-identical.

## Terrain data

See [study-area.md](study-area.md#rebuilding-the-terrain).

## Workflow

- Work happens on a branch per issue (`feat/…`, `fix/…`, `chore/…`, `docs/…`) and lands through a pull request that references the issue it closes.
- Commit messages explain why a change was needed, in plain prose.
- Every third-party asset is added to [ASSETS.md](ASSETS.md) in the same pull request that imports it.
