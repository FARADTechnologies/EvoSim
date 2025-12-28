# EvoSim

A small evolution simulator that runs in the browser. A hundred bots are dropped on an island, each carrying genes for strength, speed, defence, aggression, fear of water and scent. They fight, drown if they linger in the water, and pair up to reproduce. When at most one bot is left the round ends, and the survivors' genes, recombined and mutated, seed the next generation.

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
| Left click | Inspect a bot's genes |
| W A S D, click | Move and attack as the player bot |
| K | Switch to spectator mode |

Ticking *Seed başlat* restarts the population from identical genes derived from the seed, which makes runs repeatable.

## Layout

```
index.html          page markup
css/style.css       panels and overlays
js/config.js        world, energy and spawn parameters
js/state.js         state shared between modules
js/rng.js           seeded random numbers
js/scene.js         renderer, camera, lights and orbit controls
js/terrain.js       island height function and world meshes
js/instancing.js    one instanced mesh that draws every bot
js/spatial-grid.js  neighbour lookups
js/entity.js        bot genes, physics and behaviour
js/rounds.js        rounds, mating and the next generation
js/charts.js        population chart
js/inspector.js     click-to-inspect panel
js/player.js        player input and spectator mode
js/main.js          start-up and the frame loop
```
