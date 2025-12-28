import { CONFIG } from './config.js';
import { state } from './state.js';

// --- GRAFİK ÇİZİMİ ---
const gCanvas = document.getElementById('graph-canvas');
const gCtx = gCanvas.getContext('2d');

export function updateGraph() {
    let counts = { warrior: 0, runner: 0, tank: 0, balanced: 0 };
    state.entities.forEach(e => {
        if(!e.isDead && e.type === 'bot') counts[e.species]++;
    });

    state.graphHistory.push(counts);
    if(state.graphHistory.length > 200) state.graphHistory.shift();

    gCtx.clearRect(0, 0, gCanvas.width, gCanvas.height);

    const drawLine = (key, color) => {
        gCtx.beginPath();
        gCtx.strokeStyle = color;
        gCtx.lineWidth = 2;
        for(let i=0; i<state.graphHistory.length; i++) {
            let x = (i / 200) * gCanvas.width;
            let val = state.graphHistory[i][key];
            let y = gCanvas.height - (val / CONFIG.botCount) * gCanvas.height;
            if(i===0) gCtx.moveTo(x,y); else gCtx.lineTo(x,y);
        }
        gCtx.stroke();
    };

    drawLine('warrior', '#f44336');
    drawLine('runner', '#4caf50');
    drawLine('tank', '#2196f3');
}
