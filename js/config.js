// --- AYARLAR (BALANCED) ---
export const CONFIG = {
    worldSize: 200,
    fenceRadius: 90,
    waterLevel: -1.5,
    botCount: 50,
    maxPlants: 250,
    plantSpawnRate: 8.0, // V9.1: Bitki çıkış hızı artırıldı
    gravity: -30,
    reproThreshold: 115, // V9.1: Üreme zorluğu 140 -> 110'a düşürüldü
    startEnergy: 90,     // V9.1: Başlangıç enerjisi 80 -> 90'a çıkarıldı
    plantEnergy: 50,     // V9.1: Bitki besleyiciliği 60 -> 70'e çıkarıldı
    meatEnergy: 100,
    baseMetabolism: 0.3, // V9.1: Bazal metabolizma 0.8 -> 0.3'e düşürüldü (Hayatta kalmak kolaylaştı)
    maxAge: 450
};
