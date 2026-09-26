import * as THREE from 'three';
import { state } from './state.js';
import { scene, camera } from './scene.js';

// --- INPUT ---
const raycaster = new THREE.Raycaster();
const mouse = new THREE.Vector2();

export function initInspector() {
    window.addEventListener('mousedown', (e) => {
        mouse.x = (e.clientX/window.innerWidth)*2-1; mouse.y = -(e.clientY/window.innerHeight)*2+1;
        raycaster.setFromCamera(mouse, camera);
        const hits = raycaster.intersectObjects(scene.children, true);
        let t = null;
        for(let h of hits) { if(h.object.userData && h.object.userData.entity) { t = h.object.userData.entity; break; } }
        if(t) { state.selectedBot = t; updateInspectorUI(); document.getElementById('inspector').style.display = 'block'; }
        else { state.selectedBot = null; document.getElementById('inspector').style.display = 'none'; }
    });
}

export function updateInspectorUI() {
    const selectedBot = state.selectedBot;
    if(!selectedBot || selectedBot.isDead) { document.getElementById('inspector').style.display = 'none'; return; }
    const d = selectedBot.dna;
    document.getElementById('ins-type').innerText = selectedBot.species.toUpperCase();
    document.getElementById('ins-type').style.color = '#' + selectedBot.body.material.color.getHexString();
    document.getElementById('ins-gen').innerText = selectedBot.generation;

    // Metabolizma Göstergesi
    const mRate = selectedBot.metabolicRate;
    const mEl = document.getElementById('ins-metab');
    if(mEl) {
        mEl.innerText = mRate.toFixed(2) + ' / sn';
        if(mRate > 2.0) mEl.style.color = '#f44336';
        else if(mRate > 1.2) mEl.style.color = '#ffeb3b';
        else mEl.style.color = '#00e676';
    }

    const setBar = (id, current, max) => {
        const el = document.getElementById(id);
        if(el) el.innerText = Math.floor(current);
        const bar = document.getElementById('bar-'+id.split('-')[1]);
        if(bar) bar.style.width = Math.min(100, (current/max)*100) + '%';
    }

    setBar('ins-hp', selectedBot.health, selectedBot.maxHealth);
    setBar('ins-nrg', selectedBot.energy, selectedBot.maxEnergy);

    setBar('ins-str', d.str, 100);
    setBar('ins-spd', d.spd, 200);
    setBar('ins-def', d.def, 100);

    // Su Korkusu, Agresiflik ve Yüzme Gücü UI Update
    setBar('ins-hydro', d.hydro * 100, 100);
    setBar('ins-agg', d.agg * 100, 100);
    const swimmingPower = (1 - d.hydro) * 100; // Hydro düşük = iyi yüzücü
    setBar('ins-swim', swimmingPower, 100);

    const dietVal = d.diet * 100;
    const dietEl = document.getElementById('ins-diet');
    if(dietEl) dietEl.innerText = dietVal.toFixed(0) + '%';
    const dietBar = document.getElementById('bar-diet');
    if(dietBar) dietBar.style.left = dietVal + '%';
}
