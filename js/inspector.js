import * as THREE from 'three';
import { state } from './state.js';
import { scene, camera } from './scene.js';

// --- RAYCASTER ---
const raycaster = new THREE.Raycaster();
const mouse = new THREE.Vector2();

export function initInspector() {
    window.addEventListener('mousedown', (event) => {
        if(event.target.closest('#next-round-btn')) return;

        if(!state.isSpectating && !state.playerRef.isDead && event.button === 0) {
            state.playerRef.attack();
        }

        mouse.x = (event.clientX / window.innerWidth) * 2 - 1;
        mouse.y = -(event.clientY / window.innerHeight) * 2 + 1;

        raycaster.setFromCamera(mouse, camera);
        const intersects = raycaster.intersectObjects(scene.children, true);

        let clickedBot = null;
        for(let hit of intersects) {
            if(hit.object.userData && hit.object.userData.entity) {
                clickedBot = hit.object.userData.entity;
                break;
            }
        }

        if(clickedBot && clickedBot.type === 'bot') {
            state.selectedBot = clickedBot;
            updateInspectorUI();
            document.getElementById('inspector').style.display = 'block';
        } else {
            state.selectedBot = null;
            document.getElementById('inspector').style.display = 'none';
        }
    });
}

export function updateInspectorUI() {
    const selectedBot = state.selectedBot;
    if(!selectedBot || selectedBot.isDead) {
        document.getElementById('inspector').style.display = 'none';
        return;
    }
    const d = selectedBot.dna;
    document.getElementById('ins-type').innerText = selectedBot.species.toUpperCase();
    document.getElementById('ins-type').style.color = '#' + selectedBot.body.material.color.getHexString();

    document.getElementById('ins-str').innerText = d.str.toFixed(0);
    document.getElementById('bar-str').style.width = Math.min(100, d.str) + '%';

    document.getElementById('ins-spd').innerText = d.spd.toFixed(0);
    document.getElementById('bar-spd').style.width = Math.min(100, d.spd) + '%';

    document.getElementById('ins-def').innerText = d.def.toFixed(0);
    document.getElementById('bar-def').style.width = Math.min(100, d.def) + '%';

    document.getElementById('ins-hydro').innerText = (d.hydro * 100).toFixed(0);
    document.getElementById('bar-hydro').style.width = (d.hydro * 100) + '%';

    document.getElementById('ins-agg').innerText = (d.agg * 100).toFixed(0);
    document.getElementById('bar-agg').style.width = (d.agg * 100) + '%';

    document.getElementById('ins-hp').innerText = selectedBot.health.toFixed(0) + ' / ' + selectedBot.maxHealth.toFixed(0);
    const hpPct = Math.max(0, Math.min(1, selectedBot.health / selectedBot.maxHealth));
    document.getElementById('bar-hp').style.width = (hpPct * 100) + '%';

    document.getElementById('ins-energy').innerText = Math.max(0, selectedBot.energy).toFixed(0) + ' / ' + selectedBot.maxEnergy.toFixed(0);
    const ePct = Math.max(0, Math.min(1, selectedBot.energy / selectedBot.maxEnergy));
    document.getElementById('bar-energy').style.width = (ePct * 100) + '%';

    document.getElementById('ins-scent').innerText = (d.scent * 100).toFixed(0);
    document.getElementById('bar-scent').style.width = Math.min(100, d.scent * 100) + '%';
}
