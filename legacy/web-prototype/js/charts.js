import { CONFIG } from './config.js';
import { state } from './state.js';

let graphHistory = [];
let dietHistory = [];
let speedHistory = [];
let strengthHistory = [];
let hydroHistory = [];
let aggressionHistory = [];
let swimmingHistory = [];

// --- GRAFİKLER ---
const gPopCanvas = document.getElementById('graph-pop');
const gPopCtx = gPopCanvas.getContext('2d');
const gDietCanvas = document.getElementById('graph-diet');
const gDietCtx = gDietCanvas.getContext('2d');
const gSpeedCanvas = document.getElementById('graph-speed');
const gSpeedCtx = gSpeedCanvas.getContext('2d');
const gStrCanvas = document.getElementById('graph-str');
const gStrCtx = gStrCanvas.getContext('2d');
const gHydroCanvas = document.getElementById('graph-hydro');
const gHydroCtx = gHydroCanvas.getContext('2d');
const gAggCanvas = document.getElementById('graph-agg');
const gAggCtx = gAggCanvas.getContext('2d');
const gSwimCanvas = document.getElementById('graph-swim');
const gSwimCtx = gSwimCanvas.getContext('2d');

export function resetHistory() {
    graphHistory = [];
    dietHistory = [];
    strengthHistory = [];
    speedHistory = [];
    hydroHistory = [];
    aggressionHistory = [];
    swimmingHistory = [];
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

    // ORT. HIZ HESABI
    let herbSpeedSum = 0, herbCount = 0, carnSpeedSum = 0, carnCount = 0;
    alive.forEach(e => {
        if (e.dna.diet < 0.5) { herbSpeedSum += (e.dna.spd || 0); herbCount++; }
        else { carnSpeedSum += (e.dna.spd || 0); carnCount++; }
    });
    const avgHerb = herbCount ? (herbSpeedSum / herbCount) : 0;
    const avgCarn = carnCount ? (carnSpeedSum / carnCount) : 0;
    const preyEl = document.getElementById('avg-prey-speed'); if (preyEl) preyEl.innerText = avgHerb.toFixed(1);
    const predEl = document.getElementById('avg-pred-speed'); if (predEl) predEl.innerText = avgCarn.toFixed(1);
    speedHistory.push({ prey: avgHerb, pred: avgCarn });
    if (speedHistory.length > 200) speedHistory.shift();

    // POPULASYON ÇİZİMİ
    gPopCtx.clearRect(0, 0, gPopCanvas.width, gPopCanvas.height);
    const drawPopLine = (key, color) => {
        gPopCtx.beginPath(); gPopCtx.strokeStyle = color; gPopCtx.lineWidth = 2;
        for(let i=0; i<graphHistory.length; i++) {
            let x = (i / 200) * gPopCanvas.width;
            let val = graphHistory[i][key];
            let y = gPopCanvas.height - (val / (CONFIG.botCount * 1.5)) * gPopCanvas.height;
            if(i===0) gPopCtx.moveTo(x,y); else gPopCtx.lineTo(x,y);
        }
        gPopCtx.stroke();
    };
    drawPopLine('warrior', '#f44336');
    drawPopLine('runner', '#4caf50');
    drawPopLine('tank', '#2196f3');

    // BESLENME ÇİZİMİ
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

    // HIZ ÇİZİMİ
    gSpeedCtx.clearRect(0, 0, gSpeedCanvas.width, gSpeedCanvas.height);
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

    // ORT. GÜÇ HESABI VE ÇİZİMİ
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

    gStrCtx.clearRect(0, 0, gStrCanvas.width, gStrCanvas.height);
    const STR_MAX = 120; // Max güç grafiği için tavan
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

    // ORT. SU KORKUSU HESABI VE ÇİZİMİ
    let herbHydroSum = 0, herbHydroCount = 0, carnHydroSum = 0, carnHydroCount = 0;
    alive.forEach(e => {
        if (e.dna.diet < 0.5) { herbHydroSum += (e.dna.hydro || 0); herbHydroCount++; }
        else { carnHydroSum += (e.dna.hydro || 0); carnHydroCount++; }
    });
    const avgHerbHydro = herbHydroCount ? (herbHydroSum / herbHydroCount) : 0;
    const avgCarnHydro = carnHydroCount ? (carnHydroSum / carnHydroCount) : 0;

    hydroHistory.push({ prey: avgHerbHydro, pred: avgCarnHydro });
    if (hydroHistory.length > 200) hydroHistory.shift();

    gHydroCtx.clearRect(0, 0, gHydroCanvas.width, gHydroCanvas.height);
    const HYDRO_MAX = 1.0;
    const drawHydroLine = (key, color) => {
        gHydroCtx.beginPath(); gHydroCtx.strokeStyle = color; gHydroCtx.lineWidth = 2;
        for (let i = 0; i < hydroHistory.length; i++) {
            let x = (i / 200) * gHydroCanvas.width;
            let val = hydroHistory[i][key] || 0;
            let y = gHydroCanvas.height - (val / HYDRO_MAX) * gHydroCanvas.height;
            if (i === 0) gHydroCtx.moveTo(x, y); else gHydroCtx.lineTo(x, y);
        }
        gHydroCtx.stroke();
    };
    drawHydroLine('prey', '#76ff03');
    drawHydroLine('pred', '#f44336');

    // ORT. AGRESİFLİK HESABI VE ÇİZİMİ
    let herbAggSum = 0, herbAggCount = 0, carnAggSum = 0, carnAggCount = 0;
    alive.forEach(e => {
        if (e.dna.diet < 0.5) { herbAggSum += (e.dna.agg || 0); herbAggCount++; }
        else { carnAggSum += (e.dna.agg || 0); carnAggCount++; }
    });
    const avgHerbAgg = herbAggCount ? (herbAggSum / herbAggCount) : 0;
    const avgCarnAgg = carnAggCount ? (carnAggSum / carnAggCount) : 0;

    aggressionHistory.push({ prey: avgHerbAgg, pred: avgCarnAgg });
    if (aggressionHistory.length > 200) aggressionHistory.shift();

    gAggCtx.clearRect(0, 0, gAggCanvas.width, gAggCanvas.height);
    const AGG_MAX = 1.0;
    const drawAggLine = (key, color) => {
        gAggCtx.beginPath(); gAggCtx.strokeStyle = color; gAggCtx.lineWidth = 2;
        for (let i = 0; i < aggressionHistory.length; i++) {
            let x = (i / 200) * gAggCanvas.width;
            let val = aggressionHistory[i][key] || 0;
            let y = gAggCanvas.height - (val / AGG_MAX) * gAggCanvas.height;
            if (i === 0) gAggCtx.moveTo(x, y); else gAggCtx.lineTo(x, y);
        }
        gAggCtx.stroke();
    };
    drawAggLine('prey', '#76ff03');
    drawAggLine('pred', '#f44336');

    // ORT. YÜZME GÜCÜ HESABI VE ÇİZİMİ
    let herbSwimSum = 0, herbSwimCount = 0, carnSwimSum = 0, carnSwimCount = 0;
    alive.forEach(e => {
        const swimmingPower = 1 - e.dna.hydro; // Hydro düşük = iyi yüzücü
        if (e.dna.diet < 0.5) { herbSwimSum += swimmingPower; herbSwimCount++; }
        else { carnSwimSum += swimmingPower; carnSwimCount++; }
    });
    const avgHerbSwim = herbSwimCount ? (herbSwimSum / herbSwimCount) : 0;
    const avgCarnSwim = carnSwimCount ? (carnSwimSum / carnSwimCount) : 0;

    swimmingHistory.push({ prey: avgHerbSwim, pred: avgCarnSwim });
    if (swimmingHistory.length > 200) swimmingHistory.shift();

    gSwimCtx.clearRect(0, 0, gSwimCanvas.width, gSwimCanvas.height);
    const SWIM_MAX = 1.0;
    const drawSwimLine = (key, color) => {
        gSwimCtx.beginPath(); gSwimCtx.strokeStyle = color; gSwimCtx.lineWidth = 2;
        for (let i = 0; i < swimmingHistory.length; i++) {
            let x = (i / 200) * gSwimCanvas.width;
            let val = swimmingHistory[i][key] || 0;
            let y = gSwimCanvas.height - (val / SWIM_MAX) * gSwimCanvas.height;
            if (i === 0) gSwimCtx.moveTo(x, y); else gSwimCtx.lineTo(x, y);
        }
        gSwimCtx.stroke();
    };
    drawSwimLine('prey', '#76ff03');
    drawSwimLine('pred', '#f44336');
}
