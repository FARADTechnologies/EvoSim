import { CONFIG } from './config.js';

// Simple spatial grid for neighbor queries
export class SpatialGrid {
    constructor(worldSize, cellSize=8) {
        this.cellSize = cellSize;
        this.cells = new Map();
    }
    keyFromPos(x,z) {
        const ix = Math.floor((x + CONFIG.worldSize/2) / this.cellSize);
        const iz = Math.floor((z + CONFIG.worldSize/2) / this.cellSize);
        return ix + ',' + iz;
    }
    add(entity) {
        const k = this.keyFromPos(entity.mesh.position.x, entity.mesh.position.z);
        entity._gridKey = k;
        if (!this.cells.has(k)) this.cells.set(k, new Set());
        this.cells.get(k).add(entity);
    }
    move(entity, newX, newZ) {
        const newKey = this.keyFromPos(newX, newZ);
        if (newKey === entity._gridKey) return;
        if (this.cells.has(entity._gridKey)) this.cells.get(entity._gridKey).delete(entity);
        if (!this.cells.has(newKey)) this.cells.set(newKey, new Set());
        this.cells.get(newKey).add(entity);
        entity._gridKey = newKey;
    }
    remove(entity) {
        if (this.cells.has(entity._gridKey)) this.cells.get(entity._gridKey).delete(entity);
    }
    getNeighbors(entity, range) {
        const res = [];
        const r = Math.ceil(range / this.cellSize);
        const parts = entity._gridKey.split(',');
        const ix = parseInt(parts[0]);
        const iz = parseInt(parts[1]);
        for (let dx=-r; dx<=r; dx++) for (let dz=-r; dz<=r; dz++) {
            const k = (ix+dx) + ',' + (iz+dz);
            if (!this.cells.has(k)) continue;
            for (let e of this.cells.get(k)) if (e !== entity && !e.isDead) res.push(e);
        }
        return res;
    }
}

export const spatialGrid = new SpatialGrid(CONFIG.worldSize, 8);
