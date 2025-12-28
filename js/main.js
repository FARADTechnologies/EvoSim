import * as THREE from 'three';
import { state } from './state.js';
import { scene, camera, renderer, controls, onResize } from './scene.js';
import { buildWorld } from './terrain.js';
import { InstanceManager } from './instancing.js';
import { startRound, checkRoundEnd, initRounds } from './rounds.js';
import { updateGraph } from './charts.js';
import { initInspector, updateInspectorUI } from './inspector.js';
import { initPlayerInput, updatePlayer } from './player.js';

buildWorld();
InstanceManager.resetAll();

initRounds();
setInterval(updateGraph, 500);
initInspector();

startRound();
initPlayerInput();

const clock = new THREE.Clock();

function animate() {
    requestAnimationFrame(animate);
    const delta = Math.min(clock.getDelta(), 0.1);
    const time = clock.getElapsedTime();

    for (let i = state.entities.length - 1; i >= 0; i--) {
        const e = state.entities[i];
        if (e.isDead && e.dyingTimer === -1) {
            state.entities.splice(i, 1);
            checkRoundEnd();
            continue;
        }
        e.update(delta, time);
    }

    updatePlayer();

    if(state.selectedBot) updateInspectorUI();

    controls.update();
    // apply instanced updates (matrices/colors)
    InstanceManager.applyUpdates();
    renderer.render(scene, camera);
}

setTimeout(() => { document.getElementById('loading').style.opacity = 0; setTimeout(() => document.getElementById('loading').remove(), 1000); }, 1000);

window.addEventListener('resize', onResize);

animate();
