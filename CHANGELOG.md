# Changelog

All notable changes to this project are recorded here.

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
