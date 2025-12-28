import * as THREE from 'three';
import { scene } from './scene.js';

// --- INSTANCING FOR PERFORMANCE (supports 1000+ bots) ---
const MAX_INSTANCES = 1200;
const botGeo = new THREE.BoxGeometry(0.6, 0.9, 0.4);
const botMat = new THREE.MeshStandardMaterial({ color: 0xcccccc, roughness: 0.6 });
const botInst = new THREE.InstancedMesh(botGeo, botMat, MAX_INSTANCES);
botInst.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
// instance color buffer
const colorArray = new Float32Array(MAX_INSTANCES * 3);
botInst.instanceColor = new THREE.InstancedBufferAttribute(colorArray, 3);
botInst.instanceColor.needsUpdate = true;
botInst.frustumCulled = false;
scene.add(botInst);

export const InstanceManager = {
    mesh: botInst,
    freeIds: [],
    used: 0,
    alloc(color) {
        let id = this.freeIds.pop();
        if (id === undefined) id = this.used++;
        if (id >= MAX_INSTANCES) id = MAX_INSTANCES - 1;
        this.setColor(id, color);
        return id;
    },
    free(id) {
        if (id == null) return;
        // move offscreen and mark free
        const mat = new THREE.Matrix4().makeTranslation(0, -1000, 0);
        this.mesh.setMatrixAt(id, mat);
        this.mesh.instanceMatrix.needsUpdate = true;
        this.freeIds.push(id);
    },
    setMatrix(id, pos, quat, scale) {
        const m = new THREE.Matrix4();
        m.compose(pos, quat, scale);
        this.mesh.setMatrixAt(id, m);
    },
    setColor(id, hex) {
        const c = new THREE.Color(hex);
        this.mesh.instanceColor.setXYZ(id, c.r, c.g, c.b);
        this.mesh.instanceColor.needsUpdate = true;
    },
    applyUpdates() {
        this.mesh.instanceMatrix.needsUpdate = true;
        if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
    },
    resetAll() {
        // free all instances
        this.freeIds = [];
        this.used = 0;
        for (let i = 0; i < MAX_INSTANCES; i++) {
            const mat = new THREE.Matrix4().makeTranslation(0, -1000, 0);
            this.mesh.setMatrixAt(i, mat);
            this.mesh.instanceColor.setXYZ(i, 0.0, 0.0, 0.0);
        }
        this.applyUpdates();
    }
};
