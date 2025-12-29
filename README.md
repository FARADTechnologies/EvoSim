# EvoSim

An ecosystem and evolution simulator that runs in the browser. Bots live on an island ringed by water. Plants keep regrowing on dry land, and a diet gene decides whether a bot grazes or hunts other bots. Every bot burns energy to stay alive; once it has saved enough it gives birth to a mutated copy of itself, so over time the population drifts toward whatever keeps bots fed.

Genes: strength, speed, defence, aggression, fear of water and diet (0 = herbivore, 1 = carnivore).

Strength, speed and defence are not free: every gene point raises the energy a bot burns each second, and a birth moves energy from the mother to the child rather than creating it.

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
