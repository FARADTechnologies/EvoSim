# EvoSim

An evolution and ecosystem simulator set in Lamar Valley, Yellowstone National Park. Wolves and elk carry heritable traits, move over terrain built from 1 m lidar, graze, drink, hunt and reproduce, and the population's genes shift from one generation to the next.

> **Status:** the simulator is being rebuilt from scratch in Unity 6.3 LTS. The December 2025 browser prototype is kept in [`legacy/web-prototype`](legacy/web-prototype) and its versions are tagged `v0.1.0` – `v0.10.0`.

## Why Lamar Valley

Wolves were reintroduced to Yellowstone in 1995 at Crystal Creek, at the edge of this valley. The wolf–elk system that followed is one of the most closely studied predator–prey relationships anywhere, so the simulation has real population dynamics to be compared against. The valley also packs river, grassland, forest edge and mountain slopes into a few kilometres, and it is covered by public-domain 1 m lidar and 0.6 m aerial imagery.

## How it is built

- **Simulation core** (`core/`): plain C# with no engine dependency. Seeded, fixed-step and deterministic, so runs can be repeated, tested in CI and executed headless for batch experiments.
- **Presentation** (`unity/`): Unity 6.3 LTS with the Universal Render Pipeline. Terrain, water and vegetation come from real data; animals are realistic rigged models driven by the core's state.
- **Brains** sit behind an `IBrain` interface. The first one is needs-based (hunger, thirst, mating drive, safety) with gene-controlled parameters; evolved neural networks or a connectome-based brain can replace it later without touching the rest.

See [docs/architecture.md](docs/architecture.md), the [decision log](docs/decisions.md) and the [development guide](docs/development.md) for how to open, run and test the project.

## Layout

```
core/                     simulation core, tests and headless runner
unity/                    Unity project
tools/                    data download and conversion scripts
docs/                     architecture, decisions, study area, asset credits
legacy/web-prototype/     December 2025 prototype (Three.js)
```

## Roadmap

| Milestone | Scope |
| --- | --- |
| [M1 Foundation](https://github.com/FARADTechnologies/EvoSim/milestone/1) | Repository layout, study area, Unity project, simulation core and CI |
| [M2 World](https://github.com/FARADTechnologies/EvoSim/milestone/2) | Terrain from lidar, water, ground materials, vegetation, lighting |
| [M3 Life](https://github.com/FARADTechnologies/EvoSim/milestone/3) | Realistic animals, needs-based brains, genetics, crowd rendering |
| [M4 Insight](https://github.com/FARADTechnologies/EvoSim/milestone/4) | HUD, live charts, inspection, headless experiments and data export |

## Data and credits

Elevation, imagery and hydrography come from U.S. government sources and are in the public domain. Every third-party model, texture and sky used in the project is listed with its author and licence in [docs/ASSETS.md](docs/ASSETS.md).
