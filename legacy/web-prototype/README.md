# EvoSim web prototype (December 2025)

> This is the December 2025 browser prototype, kept for reference. The rewrite lives at the repository root.

An ecosystem and evolution simulator that runs in the browser. Bots live on an island ringed by water. Plants keep regrowing on dry land, and a diet gene decides whether a bot grazes or hunts other bots. Every bot burns energy to stay alive; once it has saved enough it gives birth to a mutated copy of itself, so over time the population drifts toward whatever keeps bots fed.

Genes: strength, speed, defence, aggression, fear of water and diet (0 = herbivore, 1 = carnivore).

Strength, speed and defence are not free: every gene point raises the energy a bot burns each second, and a birth moves energy from the mother to the child rather than creating it.

Carnivores hunt herbivores and only turn on a weakened rival when starving. Prey keep foraging but steer around nearby hunters. Moving fast costs energy, and bots with a low fear of water swim well while fearful ones panic and head for the shore.

## Running

The code is split into ES modules, which browsers only load over HTTP, so serve the folder instead of opening `index.html` from disk:

```bash
python -m http.server 8000
```

Then open <http://localhost:8000>. Three.js comes from a CDN through an import map, so there is nothing to install or build.

## Controls

| Input | Action |
| --- | --- |
| Drag / right drag / scroll | Rotate, pan and zoom the camera |
| Left click | Inspect a bot |
| *Olay Günlüğü* | Births, kills and deaths as they happen |

## Charts

- Population by body type (warrior, runner, tank)
- Share of herbivores and carnivores
- Average speed gene of prey and predators
- Average strength gene of prey and predators
- Average fear of water, aggression and swimming ability of prey and predators

## Layout

```
index.html        page markup
css/style.css     panels and overlays
js/config.js      world, food and energy parameters
js/state.js       state shared between modules
js/scene.js       renderer, camera and lights
js/terrain.js     island height function and world meshes
js/log.js         event log panel
js/plant.js       regrowing plants
js/entity.js      bot genes, physics and behaviour
js/charts.js      live charts
js/inspector.js   click-to-inspect panel
js/main.js        start-up and the frame loop
```

## Versions

Every version is tagged, so any of them can be browsed or checked out on its own. Details are in [CHANGELOG.md](CHANGELOG.md).

| Version | Highlights |
| --- | --- |
| [v0.1.0](https://github.com/FARADTechnologies/EvoSim/tree/v0.1.0) | Island arena, rounds, drowning, instanced bots |
| [v0.7.0](https://github.com/FARADTechnologies/EvoSim/tree/v0.7.0) | Continuous ecosystem: plants, diet gene, energy-driven births |
| [v0.8.0](https://github.com/FARADTechnologies/EvoSim/tree/v0.8.0) | Chart fix |
| [v0.9.0](https://github.com/FARADTechnologies/EvoSim/tree/v0.9.0) | Metabolic cost per gene point, energy-conserving births |
| [v0.9.1](https://github.com/FARADTechnologies/EvoSim/tree/v0.9.1) | Rebalanced energy economy |
| [v0.10.0](https://github.com/FARADTechnologies/EvoSim/tree/v0.10.0) | Predators hunt prey only, swimming, cost of transport |

An experiment with litters of two lives on the `experiment/v7-rec` branch.
