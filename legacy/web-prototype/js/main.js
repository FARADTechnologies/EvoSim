import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { CONFIG } from './config.js';
import { state } from './state.js';
import { scene, camera, renderer, onResize } from './scene.js';
import { getElevation, buildWorld } from './terrain.js';
import { addLog, initLogPanel } from './log.js';
import { Plant } from './plant.js';
import { Entity } from './entity.js';
import { updateGraph, resetHistory } from './charts.js';
import { initInspector, updateInspectorUI } from './inspector.js';

let plantTimer = 0;

// --- INIT ---
function initSim() {
    state.entities = [];
    state.plants = [];
    for(let i=0; i<CONFIG.botCount; i++) {
        let x, z, y, safe = false;
        while(!safe) {
            const angle = Math.random()*Math.PI*2;
            const r = Math.random()*(CONFIG.fenceRadius-10);
            x = Math.cos(angle)*r; z = Math.sin(angle)*r;
            y = getElevation(x, z);
            if (y > CONFIG.waterLevel + 5.0) safe = true;
        }
        state.entities.push(new Entity(x, z));
    }
    for(let i=0; i<CONFIG.maxPlants; i++) {
        state.plants.push(new Plant());
    }
    resetHistory();
    addLog("Simülasyon V10 Başlatıldı. 50 Bot (Avcılar Sadece Avlara Saldırır).", "log-birth");
}

initLogPanel();
buildWorld();
setInterval(updateGraph, 500);
initInspector();

initSim();
const controls = new OrbitControls(camera, renderer.domElement);
controls.enableDamping = true;
controls.dampingFactor = 0.05;
const clock = new THREE.Clock();

function animate() {
    requestAnimationFrame(animate);
    const delta = Math.min(clock.getDelta(), 0.1);
    const time = clock.getElapsedTime();

    plantTimer += delta;
    if (plantTimer > (1.0 / CONFIG.plantSpawnRate)) {
        if (state.plants.length < CONFIG.maxPlants) state.plants.push(new Plant());
        plantTimer = 0;
    }

    for (let i = state.entities.length - 1; i >= 0; i--) {
        const e = state.entities[i];
        if (e.isDead && e.dyingTimer === -1) {
            state.entities.splice(i, 1);
            continue;
        }
        e.update(delta, time);
    }
    if(state.selectedBot) updateInspectorUI();
    controls.update();
    renderer.render(scene, camera);
}

setTimeout(() => { document.getElementById('loading').style.opacity = 0; setTimeout(() => document.getElementById('loading').remove(), 1000); }, 1000);
window.addEventListener('resize', onResize);
animate();
