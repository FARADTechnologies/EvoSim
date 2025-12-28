import { CONFIG } from './config.js';
import { state } from './state.js';
import { getElevation } from './terrain.js';
import { InstanceManager } from './instancing.js';
import { spatialGrid } from './spatial-grid.js';
import { mulberry32, hashSeed } from './rng.js';
import { Entity } from './entity.js';

// --- OYUN YÖNETİMİ ---
export function startRound(genPool) {
    // free instanced representations and clear spatial grid
    state.entities.forEach(e => { if (e.instanceId !== undefined) InstanceManager.free(e.instanceId); });
    state.entities = [];
    spatialGrid.cells.clear();
    state.selectedBot = null;
    document.getElementById('inspector').style.display = 'none';
    document.getElementById('next-round-btn').style.display = 'none';

    // Seed override: if seed enabled, build identical genPool from seed
    try {
        const seedEl = document.getElementById('seed-enable');
        const seedValEl = document.getElementById('seed-value');
        if (seedEl && seedEl.checked) {
            const sv = (seedValEl && seedValEl.value) ? seedValEl.value.toString() : '0';
            const seedNum = hashSeed(sv);
            const rng = mulberry32(seedNum);
            const base = {
                str: 20 + rng() * 60,
                spd: 20 + rng() * 60,
                def: 20 + rng() * 60,
                agg: rng(),
                hydro: rng(),
                scent: Math.max(0, Math.min(1, rng() * 0.12))
            };
            const pool = [];
            for (let i=0;i<CONFIG.botCount;i++) { pool.push(Object.assign({}, base, { __isChild: true })); }
            genPool = pool;
        }
    } catch (e) { /* ignore if UI not ready */ }

    if (!state.isSpectating) {
        state.playerRef = new Entity('player', 0, 0);
        state.entities.push(state.playerRef);
    }

    for(let i=0; i<CONFIG.botCount; i++) {
        // spawn biased toward island center/top and shifted to the right to avoid water
        const innerRadius = CONFIG.fenceRadius * CONFIG.spawnInnerRadiusFactor;
        let x = 0, z = 0;
        let attempts = 0;
        while (attempts < 12) {
            attempts++;
            const angle = Math.random() * Math.PI * 2;
            const r = Math.random() * innerRadius;
            x = Math.cos(angle) * r + CONFIG.spawnOffsetX;
            z = Math.sin(angle) * r;
            const y = getElevation(x, z);
            if (y > CONFIG.waterLevel + CONFIG.spawnMinElevationAboveWater) break;
        }
        // fallback: center-right
        if (attempts >= 12) { x = CONFIG.spawnOffsetX; z = 0; }

        let dna = null;
        if (genPool && genPool.length > 0) {
            // if genPool contains exact children (precomputed), use them directly
            if (genPool[0].__isChild) {
                const p = genPool[i % genPool.length];
                dna = {
                    str: p.str,
                    spd: p.spd,
                    def: p.def,
                    agg: Math.max(0, Math.min(1, p.agg)),
                    hydro: Math.max(0, Math.min(1, p.hydro)),
                    scent: Math.max(0, Math.min(1, p.scent || 0))
                };
            } else {
                const parent = genPool[Math.floor(Math.random() * genPool.length)];
                const mutate = (val) => Math.max(5, Math.min(100, val * (0.9 + Math.random() * 0.2)));
                dna = {
                    str: mutate(parent.str),
                    spd: mutate(parent.spd),
                    def: mutate(parent.def),
                    agg: Math.max(0, Math.min(1, parent.agg * (0.9 + Math.random() * 0.2))),
                    // Su korkusu geni de mutasyona uğrar
                    hydro: Math.max(0, Math.min(1, parent.hydro * (0.9 + Math.random() * 0.2)))
                };
            }
        }

        state.entities.push(new Entity('bot', x, z, dna));
    }

    document.getElementById('gen-num').innerText = state.generation;
    state.graphHistory = [];
}

export function checkRoundEnd() {
    const aliveBots = state.entities.filter(e => e.type === 'bot' && !e.isDead);
    document.getElementById('alive-count').innerText = aliveBots.length;

    // Ortalama Su Korkusu İstatistiği
    if (aliveBots.length > 0) {
        const totalHydro = aliveBots.reduce((sum, b) => sum + b.dna.hydro, 0);
        const avg = (totalHydro / aliveBots.length) * 100;
        document.getElementById('avg-hydro').innerText = avg.toFixed(1);
    } else {
        document.getElementById('avg-hydro').innerText = '0';
    }

    if (aliveBots.length <= 1) {
        const btn = document.getElementById('next-round-btn');
        btn.style.display = 'inline-block';
    }
}

// Reproduction: every N seconds, nearby opposite-sex bots may mate and produce one child
function reproduceNearby() {
    const bots = state.entities.filter(e => e.type === 'bot' && !e.isDead);
    if (bots.length < 2) return;
    // safety cap
    const currentBotCount = bots.length;
    if (currentBotCount >= CONFIG.reproductionMaxPopulation) return;

    const matched = new Set();
    const pairs = [];
    for (let i = 0; i < bots.length; i++) {
        const a = bots[i];
        if (matched.has(a) || a.isDead) continue;
        let best = null; let bestDist = Infinity;
        // query spatial grid for nearby candidates
        const neighbors = spatialGrid.getNeighbors(a, CONFIG.mateRange);
        for (let b of neighbors) {
            if (matched.has(b) || b.isDead) continue;
            if (a.sex === b.sex) continue;
            const d = a.mesh.position.distanceTo(b.mesh.position);
            if (d <= CONFIG.mateRange && d < bestDist) { best = b; bestDist = d; }
        }
        if (best) {
            matched.add(a); matched.add(best);
            pairs.push([a, best]);
        }
    }

    for (let [dad, mom] of pairs) {
        // prevent overpopulation
        if (state.entities.filter(e=>e.type==='bot' && !e.isDead).length >= CONFIG.reproductionMaxPopulation) break;

        const inherit = (a,b,clampMin,clampMax,isFrac) => {
            let va = a; let vb = b;
            let val = Math.random() < 0.5 ? va : vb;
            if (Math.random() < 0.2) val = (va + vb) / 2;
            if (isFrac) val = Math.max(0, Math.min(1, val * (0.9 + Math.random() * 0.2)));
            else val = Math.max(clampMin, Math.min(clampMax, val * (0.9 + Math.random() * 0.2)));
            return val;
        };

        const child = {
            str: inherit(dad.dna.str, mom.dna.str, 5, 100, false),
            spd: inherit(dad.dna.spd, mom.dna.spd, 5, 100, false),
            def: inherit(dad.dna.def, mom.dna.def, 5, 100, false),
            agg: inherit(dad.dna.agg, mom.dna.agg, 0, 1, true),
            hydro: inherit(dad.dna.hydro, mom.dna.hydro, 0, 1, true),
            scent: inherit(dad.dna.scent || 0.05, mom.dna.scent || 0.05, 0, 1, true)
        };

        // spawn near parents midpoint
        const px = (dad.mesh.position.x + mom.mesh.position.x) / 2 + (Math.random()-0.5)*2;
        const pz = (dad.mesh.position.z + mom.mesh.position.z) / 2 + (Math.random()-0.5)*2;
        state.entities.push(new Entity('bot', px, pz, child));
    }
}

function nextRound() {
    const survivors = state.entities.filter(e => e.type === 'bot' && !e.isDead);
    const children = [];

    if (survivors.length === 0) {
        // no survivors -> random new generation
        state.generation++;
        startRound([]);
        return;
    }

    // group by species
    const bySpecies = {};
    for (let s of survivors) {
        if (!bySpecies[s.species]) bySpecies[s.species] = [];
        bySpecies[s.species].push(s);
    }

    // fitness helper (health + energy)
    const fitness = (e) => {
        const h = (e.health / e.maxHealth) || 0;
        const en = (e.energy / (e.maxEnergy||1)) || 0;
        return h * 0.6 + en * 0.4;
    };

    // produce children until we have enough
    while (children.length < CONFIG.botCount) {
        // pick a species proportional to surviving counts
        const speciesKeys = Object.keys(bySpecies);
        const sp = speciesKeys[Math.floor(Math.random() * speciesKeys.length)];
        const group = bySpecies[sp];

        // separate males/females
        const males = group.filter(x => x.sex === 'male');
        const females = group.filter(x => x.sex === 'female');

        if (males.length > 0 && females.length > 0) {
            // select parents by fitness-weighted probability
            const chooseWeighted = (arr) => {
                const tot = arr.reduce((s,a)=>s+fitness(a),0);
                let r = Math.random()*tot;
                for (let a of arr) { r -= fitness(a); if (r <= 0) return a; }
                return arr[arr.length-1];
            };
            const dad = chooseWeighted(males);
            const mom = chooseWeighted(females);

            const child = {};
            const inherit = (a,b,clampMin,clampMax,isFrac) => {
                // choose gene from parents or average
                let val = Math.random() < 0.5 ? a : b;
                if (Math.random() < 0.2) val = (a + b) / 2;
                // mutation
                if (isFrac) {
                    val = Math.max(0, Math.min(1, val * (0.9 + Math.random() * 0.2)));
                } else {
                    val = Math.max(clampMin, Math.min(clampMax, val * (0.9 + Math.random() * 0.2)));
                }
                return val;
            };

            child.str = inherit(dad.dna.str, mom.dna.str, 5, 100, false);
            child.spd = inherit(dad.dna.spd, mom.dna.spd, 5, 100, false);
            child.def = inherit(dad.dna.def, mom.dna.def, 5, 100, false);
            child.agg = inherit(dad.dna.agg, mom.dna.agg, 0, 1, true);
            child.hydro = inherit(dad.dna.hydro, mom.dna.hydro, 0, 1, true);
            child.scent = inherit(dad.dna.scent || 0.05, mom.dna.scent || 0.05, 0, 1, true);
            child.__isChild = true;
            children.push(child);
        } else {
            // not enough sexes in this species, fallback: clone a random survivor's dna (with mutation)
            const p = group[Math.floor(Math.random()*group.length)];
            const mutateVal = (v, isFrac) => isFrac ? Math.max(0, Math.min(1, v*(0.9+Math.random()*0.2))) : Math.max(5, Math.min(100, v*(0.9+Math.random()*0.2)));
            const child = {
                str: mutateVal(p.dna.str, false),
                spd: mutateVal(p.dna.spd, false),
                def: mutateVal(p.dna.def, false),
                agg: mutateVal(p.dna.agg, true),
                hydro: mutateVal(p.dna.hydro, true),
                scent: mutateVal(p.dna.scent || 0.05, true),
                __isChild: true
            };
            children.push(child);
        }
    }

    state.generation++;
    startRound(children);
}

export function initRounds() {
    // start periodic reproduction (every 10 seconds)
    setInterval(reproduceNearby, 10000);
    document.getElementById('next-round-btn').addEventListener('click', nextRound);
}
