import * as THREE from 'three';
import { CONFIG } from './config.js';
import { scene } from './scene.js';

// --- YARDIMCI FONKSİYONLAR ---
export function getElevation(x, z) {
    const freq = 0.02;
    let y = Math.sin(x * freq) * Math.cos(z * freq) * 10;
    y += Math.sin(x * freq * 2.5) * Math.cos(z * freq * 2.5) * 4;
    const dist = Math.sqrt(x*x + z*z);
    // Adanın kenarlarını suya daldır
    const mask = Math.max(0, 1 - Math.pow(dist / (CONFIG.worldSize * 0.48), 4));
    return (y * 2) * mask - 2;
}

// --- DÜNYA OLUŞTURMA ---
export function buildWorld() {
    // 1. Zemin
    const terGeo = new THREE.PlaneGeometry(CONFIG.worldSize, CONFIG.worldSize, 128, 128);
    terGeo.rotateX(-Math.PI/2);
    const terVerts = terGeo.attributes.position;
    const colors = [];
    const cSand = new THREE.Color(0x333333); // Koyu tema
    const cGrass = new THREE.Color(0x1b5e20);
    const cRock = new THREE.Color(0x424242);

    for(let i=0; i<terVerts.count; i++){
        const x = terVerts.getX(i);
        const z = terVerts.getZ(i);
        const y = getElevation(x, z);
        terVerts.setY(i, y);

        if(y < CONFIG.waterLevel + 1.0) colors.push(cSand.r, cSand.g, cSand.b);
        else if(y < 15) colors.push(cGrass.r, cGrass.g, cGrass.b);
        else colors.push(cRock.r, cRock.g, cRock.b);
    }
    terGeo.setAttribute('color', new THREE.Float32BufferAttribute(colors, 3));
    terGeo.computeVertexNormals();
    const terrain = new THREE.Mesh(terGeo, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.9 }));
    terrain.receiveShadow = true;
    scene.add(terrain);

    // 2. Su
    const watGeo = new THREE.PlaneGeometry(CONFIG.worldSize, CONFIG.worldSize);
    watGeo.rotateX(-Math.PI/2);
    const watMat = new THREE.MeshPhysicalMaterial({
        color: 0x004488, transmission: 0.8, opacity: 0.8, roughness: 0.2, transparent: true
    });
    const water = new THREE.Mesh(watGeo, watMat);
    water.position.y = CONFIG.waterLevel;
    scene.add(water);

    // 3. Sınır Çiti
    const fenceGeo = new THREE.CylinderGeometry(CONFIG.fenceRadius, CONFIG.fenceRadius, 10, 64, 1, true);
    const fenceMat = new THREE.MeshBasicMaterial({
        color: 0xff0000,
        transparent: true,
        opacity: 0.15,
        side: THREE.DoubleSide,
        blending: THREE.AdditiveBlending
    });
    const fence = new THREE.Mesh(fenceGeo, fenceMat);
    fence.position.y = 5;
    scene.add(fence);

    // Çit direkleri
    for(let i=0; i<12; i++) {
        const angle = (i / 12) * Math.PI * 2;
        const px = Math.cos(angle) * CONFIG.fenceRadius;
        const pz = Math.sin(angle) * CONFIG.fenceRadius;
        const post = new THREE.Mesh(new THREE.BoxGeometry(1, 15, 1), new THREE.MeshStandardMaterial({color:0x555555}));
        post.position.set(px, 5, pz);
        scene.add(post);
    }
}
