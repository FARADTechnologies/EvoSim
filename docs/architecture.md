# Architecture

EvoSim separates what happens in the world from how it is drawn. The simulation core owns every rule and every number; Unity reads a snapshot of the core each frame and turns it into terrain, animals and charts.

```mermaid
flowchart LR
  subgraph Core["EvoSim.Core (C#, .NET Standard 2.1)"]
    W[World state<br/>struct-of-arrays]
    Sys[Systems<br/>metabolism, perception, feeding,<br/>movement, reproduction, genetics]
    Br[IBrain]
    W --- Sys --- Br
  end
  subgraph Unity["Unity 6.3 LTS (URP)"]
    T[Terrain, water, vegetation]
    A[Animal views<br/>near: skinned + Animator<br/>far: GPU-baked instancing]
    UI[HUD and charts]
  end
  Maps[(Height, slope, water,<br/>biomass maps)] --> W
  W -- snapshot --> A
  W -- statistics --> UI
  UI -- speed, pause, parameters --> W
  H[Headless runner] -. same core .-> CSV[(CSV / Parquet)]
```

## Simulation core

- **Fixed step.** The core advances in fixed ticks (20 per second of simulated time). Rendering runs at its own rate and interpolates between ticks, so frame rate never changes behaviour and the simulation can run at 1×, 5× or 20×.
- **Determinism.** All randomness comes from a seeded generator owned by the world. The same seed and parameters give the same run, which the test suite checks with a state hash.
- **Determinism scope.** Runs are bit-identical within one runtime, not across runtimes. Checked on 2026-09-27: the random stream, `Math.Pow` and `Math.Cos` agree bit for bit between .NET 10 and Unity's Mono, but Mono keeps some `float` intermediates at higher precision, so a few values differ in the last bit right after spawning and the runs drift apart from there. Headless .NET experiments and in-editor runs are therefore statistically equivalent, not replayable into each other. IL2CPP player builds have not been compared yet.
- **Data layout.** Animals are stored as parallel arrays of plain structs (position, velocity, energy, needs, genome). Systems iterate those arrays; hot loops can later move to Unity Burst jobs through an adapter without changing the rules.
- **Spatial queries.** A uniform grid answers "who is within my sense radius" without scanning every animal.
- **Environment maps.** Height, slope, water and plant biomass are rasters sampled by the core. They are generated from the study-area data by the tools in `tools/`.

- **Forage.** Grass and forbs live on a 10 m grid (`ForageField`) built from aerial imagery. Grazers eat from their cell in `GrazingSystem`; `ForageSystem` regrows the whole field once per simulated minute.

## Life

Each tick runs these systems in order: brains, movement, grazing, drinking, predation, metabolism, reproduction, ageing, carcasses, forage regrowth.

- **Needs** come from real reserves: hunger from stored energy, thirst from a water reserve that drains by mass and exertion, fatigue from running and long activity, fear from the predators in sight and what they are doing.
- **Predation.** Wolves pick the most vulnerable elk in sight. Takedown chance per second grows with the number of wolves on the same animal, their mass relative to the prey, and the prey's vulnerability. A killed elk leaves a carcass of 65 % of its mass, which wolves eat into a stomach that digests over about twelve hours; scavengers and spoilage take a third of what is left each day.
- **Genome.** Six traits scale species values: size, speed, sense, boldness, fertility, sociability. Offspring take each gene from either parent, then mutate by a log-normal factor. Each trait has a cost, so selection has trade-offs to work on.
- **Reproduction.** A ready female conceives with a ready male within a few metres. The mother pays for her litter and nurses it until weaning; the young follow her and grow as they can afford to. See [D9](decisions.md#d9--life-history-runs-faster-than-behaviour-2026-11-03) for the time scale.

## Brains

Each animal's decisions go through `IBrain`. `GrazerBrain` and `PredatorBrain`, both built on `NeedsBrain`, score what would meet the animal's needs once a simulated second, keep the current action unless another clearly beats it, and steer every tick in between. Gene values set their parameters, so evolution tunes behaviour. Other brains can be dropped in behind the same interface: an evolved neural network, or a brain derived from the FlyWire *Drosophila* connectome.

## Presentation

- **Terrain** is a Unity terrain built from the 3DEP 1 m DEM, textured from aerial imagery and slope.
- **Vegetation**: every tree stands where NAIP imagery shows a conifer crown. Trees are LOD-grouped prefabs (two mesh LODs and a crossed-quad billboard) planted as ordinary GameObjects by `TreeField` from `trees.json`, so URP's GPU Resident Drawer culls and instances them on the GPU; see [D8](decisions.md#d8--trees-as-gameobjects-on-the-gpu-resident-drawer-2026-09-27).
- **Animals** are skinned meshes with one Animator state per clip; `AnimalAnimator` picks the clip from the animal's activity and speed in the core and sets its rate so the feet match the ground. Models come from `tools/animals/`. Distant animals are to switch to GPU-baked vertex animation drawn with instancing (not built yet).
- **UI** uses UI Toolkit for panels and XCharts for live charts.

## Performance targets

On the development laptop (RTX 3050 Laptop 4 GB, 8 GB RAM): 60 FPS with 500 simulated animals, about 100 of them at full animation quality.
