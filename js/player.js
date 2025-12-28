import * as THREE from 'three';
import { state } from './state.js';
import { camera, controls } from './scene.js';

// --- OYUNCU KONTROLÜ ---
const keys = {};

export function initPlayerInput() {
    window.addEventListener('keydown', (e) => {
        keys[e.code] = true;
        if(e.code === 'KeyK') enterSpectatorMode();
    });
    window.addEventListener('keyup', (e) => keys[e.code] = false);
}

export function enterSpectatorMode() {
    state.isSpectating = true;
    if(state.playerRef) state.playerRef.isDead = true;
    controls.target.set(0, 0, 0);
}

export function updatePlayer() {
    const playerRef = state.playerRef;
    if (state.isSpectating || !playerRef || playerRef.isDead) return;

    const moveVec = new THREE.Vector3(0, 0, 0);
    if (keys['KeyW']) moveVec.z -= 1;
    if (keys['KeyS']) moveVec.z += 1;
    if (keys['KeyA']) moveVec.x -= 1;
    if (keys['KeyD']) moveVec.x += 1;

    if (moveVec.lengthSq() > 0) {
        moveVec.normalize();
        const camForward = new THREE.Vector3(); camera.getWorldDirection(camForward); camForward.y = 0; camForward.normalize();
        const camRight = new THREE.Vector3(); camRight.crossVectors(camForward, new THREE.Vector3(0,1,0));
        const dir = new THREE.Vector3().addScaledVector(camForward, -moveVec.z).addScaledVector(camRight, moveVec.x);
        playerRef.velocity.addScaledVector(dir, 1.5);
        playerRef.mesh.lookAt(playerRef.mesh.position.clone().add(dir));
    }

    camera.position.lerp(playerRef.mesh.position.clone().add(new THREE.Vector3(0, 30, 40)), 0.1);
    controls.target.copy(playerRef.mesh.position);
}
