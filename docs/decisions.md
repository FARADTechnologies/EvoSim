# Decision log

Short records of choices that shape the project, newest last. Each entry says what was decided and why, so later changes can be weighed against the original reasons.

## D1 · Rebuild instead of extending the prototype (2026-09-26)

The December 2025 prototype had the right ideas (continuous diet gene, per-gene metabolic cost, energy-conserving births, cost of transport) but raw infrastructure: hand-drawn charts, sine-wave terrain, O(n²) neighbour scans, frame-rate-dependent behaviour and no seed. It is archived under `legacy/web-prototype` with its version tags, and the ideas carry over into the rewrite.

## D2 · Realistic look (2026-09-26)

The rewrite aims for a realistic rather than stylised look: PBR materials, real terrain, realistic animated animals.

## D3 · Unity 6.3 LTS with URP (2026-09-26)

- A realistic landscape with vegetation and hundreds of animated animals needs a terrain system, vegetation LOD, an animation system and a large asset ecosystem. Unity provides all of these ready-made; a browser engine would require building most of them by hand.
- Unreal Engine 5 was ruled out: Epic recommends 32 GB RAM and the development laptop has 8 GB.
- URP rather than HDRP keeps the 4 GB GPU and 8 GB RAM within budget.
- Unity 6.3 is supported until December 2027.

## D4 · Engine-independent simulation core (2026-09-26)

Rules live in a plain C# library. Runs are reproducible, testable in CI without a Unity licence, and can be executed headless for batch experiments.

## D5 · Needs-based brains behind an interface (2026-09-26)

The first brain scores hunger, thirst, mating drive and safety, with gene-controlled parameters. It is explainable and easy to chart. The `IBrain` interface keeps the door open for evolved neural networks and a connectome-derived brain.

## D6 · Study area: Lamar Valley, Yellowstone (2026-09-26)

Candidates compared: Abant (TR), Nohur/Qəbələ (AZ), Göygöl–Maralgöl (AZ), Yedigöller (TR), Swiss National Park and Yellowstone. Lamar Valley won on both counts that matter: it is the site of the best-known wolf–elk predator–prey system (wolves reintroduced in 1995), and it has public-domain 1 m lidar (2020 park-wide survey) and 0.6 m NAIP imagery. Details in [study-area.md](study-area.md).

## D7 · Asset licence policy (2026-09-26)

Only assets with a licence that allows use in this project are imported: CC0, CC-BY (with credit) or a store licence that covers Unity use. Every asset is recorded in [ASSETS.md](ASSETS.md) before it is committed.

## D8 · Trees as GameObjects on the GPU Resident Drawer (2026-09-27)

The 21,245 firs were first planted as Unity terrain tree instances, the usual route. Unity processes each terrain tree on the CPU every frame, and with LOD-grouped prefabs that cost 30-60 ms per frame on the development laptop. The same prefabs spawned as ordinary GameObjects go through URP's GPU Resident Drawer (Unity 6), which culls, selects LODs and instances on the GPU: CPU frame time fell to about 5 ms and GPU time stayed under 4 ms for the full valley view. The trees are rebuilt from `trees.json` whenever the scene loads (under a second) instead of being saved into the scene file. LOD cross-fades are dithered but not animated, because animated cross-fades take objects off the GPU Resident Drawer.
