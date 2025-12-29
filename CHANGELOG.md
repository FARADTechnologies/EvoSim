# Changelog

All notable changes to this project are recorded here.

## [0.10.0] - 2025-12-29

### Changed
- Carnivores target herbivores only; a starving carnivore may attack a rival hunter below 40% health.
- Prey keep foraging near hunters but circle around them, and flee at an angle instead of straight back.
- Movement costs energy in proportion to speed.
- Water no longer drowns bots: a low fear of water makes a strong swimmer, while fearful bots panic toward the shore.
- Starting fear of water is drawn from 0–0.3.
- The inspector moved to the bottom-right corner.

### Added
- Charts for the average fear of water, aggression and swimming ability of prey and predators.
- Swimming ability in the inspector.

## [0.9.1] - 2025-12-29

### Changed
- Base metabolism lowered from 0.8 to 0.3 and the per-gene cost to 0.005 per point, since most runs starved within minutes.
- Plants regrow faster, reproduction needs 115 energy and bots start with 90.
- Fear of water and aggression are back in the inspector.

## [0.9.0] - 2025-12-29

### Added
- Metabolic cost: each point of strength, speed and defence raises the energy burned per second. Shown in the inspector.

### Changed
- A birth moves 50 energy from the mother to the child and is skipped when she cannot spare it.
- Starving bots lose health gradually instead of almost at once.
- Starting genes narrowed to 20–60, start population 50, more and richer plants.

## [0.8.0] - 2025-12-29

### Fixed
- The strength chart wrote to an undeclared history array, which threw on every refresh and stopped the charts.

## [0.7.0] - 2025-12-29

### Added
- Continuous ecosystem in place of rounds: regrowing plants, a diet gene, births driven by stored energy, health regeneration and ageing.
- Parents leave their own children alone for the first ten seconds of life.
- Event log, dominant-generation counter and charts for body type, diet share and prey/predator speed.
- Chart of the average strength gene of prey and predators.

## [0.1.0] - 2025-12-29

### Added
- Island arena with drowning water, a fence and 100 bots carrying six genes.
- Rounds that end when one bot is left, with survivors recombined and mutated into the next generation.
- Mating between nearby bots of opposite sex every ten seconds.
- Seeded start for repeatable runs.
- Instanced rendering and a spatial grid so a round can hold a thousand bots.
