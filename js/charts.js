import { CONFIG } from './config.js';
import { state } from './state.js';

let graphHistory = [];
let dietHistory = [];
let speedHistory = []; // stores { prey: avgSpeed, pred: avgSpeed }
// DÜZELTME 1: Değişken tanımlandı
let strengthHistory = [];

// --- GRAFİK 1 (Popülasyon) ---
const gPopCanvas = document.getElementById('graph-pop');
const gPopCtx = gPopCanvas.getContext('2d');

// --- GRAFİK 2 (Beslenme) ---
const gDietCanvas = document.getElementById('graph-diet');
const gDietCtx = gDietCanvas.getContext('2d');

// --- GRAFİK 3 (Ortalama Hızlar - Av vs Avcı) ---
const gSpeedCanvas = document.getElementById('graph-speed');
const gSpeedCtx = gSpeedCanvas.getContext('2d');

export function resetHistory() {
    graphHistory = [];
    dietHistory = [];
    // DÜZELTME 2: Reset fonksiyonuna eklendi
    strengthHistory = [];
}

function calculateDominantGen() {
    if (state.entities.length === 0) return 1;
    const counts = {};
    state.entities.filter(e => !e.isDead).forEach(e => {
        counts[e.generation] = (counts[e.generation] || 0) + 1;
    });
    let maxGen = 1, maxCount = 0;
    for (let gen in counts) {
        if (counts[gen] > maxCount) { maxCount = counts[gen]; maxGen = gen; }
    }
    return maxGen;
}

export function updateGraph() {
    let counts = { warrior: 0, runner: 0, tank: 0 };
    let dietCounts = { herbivore: 0, carnivore: 0 };
    const alive = state.entities.filter(e => !e.isDead);

    alive.forEach(e => {
        counts[e.species]++;
        if (e.dna.diet < 0.5) dietCounts.herbivore++;
        else dietCounts.carnivore++;
    });

    const aliveCountEl = document.getElementById('alive-count');
    if (aliveCountEl) aliveCountEl.innerText = alive.length;

    const plantCountEl = document.getElementById('plant-count');
    if (plantCountEl) plantCountEl.innerText = state.plants.length;

    const domGenEl = document.getElementById('dom-gen-num');
    if (domGenEl) domGenEl.innerText = calculateDominantGen();

    graphHistory.push(counts);
    if(graphHistory.length > 200) graphHistory.shift();

    const total = alive.length || 1;
    dietHistory.push({
        h: (dietCounts.herbivore / total),
        c: (dietCounts.carnivore / total)
    });
    if(dietHistory.length > 200) dietHistory.shift();

    // compute average speeds for prey (herbivores) and predators (carnivores)
    // NOTE: use dna.spd (gene) as the speed metric to match user expectation
    let herbSpeedSum = 0, herbCount = 0, carnSpeedSum = 0, carnCount = 0;
    alive.forEach(e => {
        if (e.dna.diet < 0.5) { herbSpeedSum += (e.dna.spd || 0); herbCount++; }
        else { carnSpeedSum += (e.dna.spd || 0); carnCount++; }
    });
    const avgHerb = herbCount ? (herbSpeedSum / herbCount) : 0;
    const avgCarn = carnCount ? (carnSpeedSum / carnCount) : 0;
    // expose numeric values in UI for debugging/visibility
    const preyEl = document.getElementById('avg-prey-speed'); if (preyEl) preyEl.innerText = avgHerb.toFixed(1);
    const predEl = document.getElementById('avg-pred-speed'); if (predEl) predEl.innerText = avgCarn.toFixed(1);
    speedHistory.push({ prey: avgHerb, pred: avgCarn });
    if (speedHistory.length > 200) speedHistory.shift();

    // POPULASYON
    gPopCtx.clearRect(0, 0, gPopCanvas.width, gPopCanvas.height);
    const drawPopLine = (key, color) => {
        gPopCtx.beginPath(); gPopCtx.strokeStyle = color; gPopCtx.lineWidth = 2;
        for(let i=0; i<graphHistory.length; i++) {
            let x = (i / 200) * gPopCanvas.width;
            let val = graphHistory[i][key];
            let y = gPopCanvas.height - (val / CONFIG.botCount) * gPopCanvas.height;
            if(i===0) gPopCtx.moveTo(x,y); else gPopCtx.lineTo(x,y);
        }
        gPopCtx.stroke();
    };
    drawPopLine('warrior', '#f44336');
    drawPopLine('runner', '#4caf50');
    drawPopLine('tank', '#2196f3');

    // BESLENME
    gDietCtx.clearRect(0, 0, gDietCanvas.width, gDietCanvas.height);
    const drawDietLine = (key, color) => {
        gDietCtx.beginPath(); gDietCtx.strokeStyle = color; gDietCtx.lineWidth = 2;
        for(let i=0; i<dietHistory.length; i++) {
            let x = (i / 200) * gDietCanvas.width;
            let val = dietHistory[i][key];
            let y = gDietCanvas.height - (val * gDietCanvas.height);
            if(i===0) gDietCtx.moveTo(x,y); else gDietCtx.lineTo(x,y);
        }
        gDietCtx.stroke();
    };
    drawDietLine('h', '#76ff03');
    drawDietLine('c', '#f44336');

    // HIZ GRAFİĞİ (Av vs Avcı) - use dynamic scale based on observed speeds
    gSpeedCtx.clearRect(0, 0, gSpeedCanvas.width, gSpeedCanvas.height);
    // determine a sensible max for scaling to keep lines visible even if speeds are low
    const observedMax = Math.max(...speedHistory.map(s => Math.max(s.prey || 0, s.pred || 0)), 1);
    const SCALE_MAX = Math.max(50, observedMax * 1.6);
    const drawSpeedLine = (key, color) => {
        gSpeedCtx.beginPath(); gSpeedCtx.strokeStyle = color; gSpeedCtx.lineWidth = 2;
        for (let i = 0; i < speedHistory.length; i++) {
            let x = (i / 200) * gSpeedCanvas.width;
            let val = speedHistory[i][key] || 0;
            let y = gSpeedCanvas.height - (val / SCALE_MAX) * gSpeedCanvas.height;
            if (i === 0) gSpeedCtx.moveTo(x, y); else gSpeedCtx.lineTo(x, y);
        }
        gSpeedCtx.stroke();
    };
    drawSpeedLine('prey', '#76ff03');
    drawSpeedLine('pred', '#f44336');

    // GÜÇ (STR) - hesapla ortalamalar ve çiz
    let herbStrSum = 0, herbStrCount = 0, carnStrSum = 0, carnStrCount = 0;
    alive.forEach(e => {
        if (e.dna.diet < 0.5) { herbStrSum += (e.dna.str || 0); herbStrCount++; }
        else { carnStrSum += (e.dna.str || 0); carnStrCount++; }
    });
    const avgHerbStr = herbStrCount ? (herbStrSum / herbStrCount) : 0;
    const avgCarnStr = carnStrCount ? (carnStrSum / carnStrCount) : 0;
    const preyStrEl = document.getElementById('avg-prey-str'); if (preyStrEl) preyStrEl.innerText = avgHerbStr.toFixed(1);
    const predStrEl = document.getElementById('avg-pred-str'); if (predStrEl) predStrEl.innerText = avgCarnStr.toFixed(1);

    strengthHistory.push({ prey: avgHerbStr, pred: avgCarnStr });
    if (strengthHistory.length > 200) strengthHistory.shift();

    const gStrCanvas = document.getElementById('graph-str');
    const gStrCtx = gStrCanvas.getContext('2d');
    gStrCtx.clearRect(0, 0, gStrCanvas.width, gStrCanvas.height);
    const STR_MAX = 100;
    const drawStrLine = (key, color) => {
        gStrCtx.beginPath(); gStrCtx.strokeStyle = color; gStrCtx.lineWidth = 2;
        for (let i = 0; i < strengthHistory.length; i++) {
            let x = (i / 200) * gStrCanvas.width;
            let val = strengthHistory[i][key] || 0;
            let y = gStrCanvas.height - (val / STR_MAX) * gStrCanvas.height;
            if (i === 0) gStrCtx.moveTo(x, y); else gStrCtx.lineTo(x, y);
        }
        gStrCtx.stroke();
    };
    drawStrLine('prey', '#76ff03');
    drawStrLine('pred', '#f44336');
}
