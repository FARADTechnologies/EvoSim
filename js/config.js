// --- AYARLAR ---
export const CONFIG = {
    worldSize: 200,
    fenceRadius: 85, // Çit yarıçapı
    waterLevel: -1.5,
    botCount: 100,
    gravity: -30,
    // energy system
    energyIdleDrain: 3.0, // per second drain when idle (increased)
    energyMoveCost: 1.5, // multiplier for movement speed (increased)
    energyAttackCost: 8, // cost per attack
    energyGainOnKill: 30, // flat energy gain on kill
    // AI / scent
    scentRange: 60,
    fenceAvoidDistance: 10,
    mateRange: 6,
    reproductionMaxPopulation: 1500,
    // spawn bias: push spawns toward center/top and to the right
    spawnOffsetX: 20,
    spawnInnerRadiusFactor: 0.45,
    spawnMinElevationAboveWater: 1.0
};
