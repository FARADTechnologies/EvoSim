import * as THREE from 'three';
import { CONFIG } from './config.js';
import { scene } from './scene.js';
import { getElevation } from './terrain.js';

// --- BİTKİ (YEMEK) SINIFI ---
export class Plant {
    constructor() {
        this.mesh = new THREE.Mesh(
            new THREE.SphereGeometry(0.5, 8, 8),
            new THREE.MeshStandardMaterial({ color: 0x76ff03, emissive: 0x33691e, roughness: 0.8 })
        );
        // Random güvenli spawn
        let safe = false;
        while(!safe) {
            const ang = Math.random() * Math.PI * 2;
            const r = Math.random() * (CONFIG.fenceRadius - 5);
            const x = Math.cos(ang) * r;
            const z = Math.sin(ang) * r;
            const y = getElevation(x, z);
            if (y > CONFIG.waterLevel + 1.0) {
                this.mesh.position.set(x, y + 0.5, z);
                safe = true;
            }
        }
        scene.add(this.mesh);
    }
}
