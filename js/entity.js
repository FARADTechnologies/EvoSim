import * as THREE from 'three';
import { CONFIG } from './config.js';
import { state } from './state.js';
import { getElevation } from './terrain.js';
import { InstanceManager } from './instancing.js';
import { spatialGrid } from './spatial-grid.js';
import { updateInspectorUI } from './inspector.js';
import { checkRoundEnd } from './rounds.js';
import { enterSpectatorMode } from './player.js';

// --- BOT SINIFI VE MANTIK ---
export class Entity {
    constructor(type, x, z, dna = null) {
        this.type = type;
        this.isDead = false;
        this.dyingTimer = 0;
        this.drownTimer = 0; // Boğulma sayacı
        this.sex = Math.random() < 0.5 ? 'male' : 'female';

        // GENETIK & STATLAR
        if (!dna) {
            // Random Genler (İlk Nesil)
            this.dna = {
                str: 20 + Math.random() * 60, // Güç
                spd: 20 + Math.random() * 60, // Hız
                def: 20 + Math.random() * 60, // Dayanıklılık
                agg: Math.random(),           // Agresiflik
                hydro: Math.random(),         // SU KORKUSU (0: Sevmez, 1: Nefret Eder/Kaçar)
                scent: Math.random() * 0.12  // Koku algısı (zayıf başlar)
            };
        } else {
            this.dna = dna;
        }

        // Statları oyun içi değerlere çevirme
        this.maxHealth = 100 + (this.dna.def * 2);
        this.health = this.maxHealth;
        this.damage = 10 + (this.dna.str * 0.5);

        let baseSpeed = 10;
        this.speed = baseSpeed + (this.dna.spd * 0.08);

        // Energy
        this.maxEnergy = 100 + (this.dna.def * 1.5);
        this.energy = this.maxEnergy;

        // Fizik
        this.velocity = new THREE.Vector3();
        this.onGround = false;
        this.attackCooldown = 0;
        this.target = null;
        this.inWater = false;

        // Tür Belirleme
        this.species = 'balanced';
        let maxStat = Math.max(this.dna.str, this.dna.spd, this.dna.def);
        let color = 0xcccccc;

        if (type === 'player') {
            color = 0xffffff;
        } else {
            if (maxStat === this.dna.str && this.dna.str > 40) { this.species = 'warrior'; color = 0xf44336; }
            else if (maxStat === this.dna.spd && this.dna.spd > 40) { this.species = 'runner'; color = 0x4caf50; }
            else if (maxStat === this.dna.def && this.dna.def > 40) { this.species = 'tank'; color = 0x2196f3; }
        }

        // Mesh Oluşturma
        // Lightweight Object3D for logic (not added to scene). Visuals handled by InstancedMesh.
        this.mesh = new THREE.Object3D();
        const startY = getElevation(x,z) + 2;
        this.mesh.position.set(x, startY, z);
        this.scale = 1.5;
        this.mesh.scale.set(this.scale, this.scale, this.scale);
        this.mesh.quaternion.set(0,0,0,1);

        // allocate instance id and register in grid
        this.instanceId = InstanceManager.alloc(color);
        const q = new THREE.Quaternion();
        const s = new THREE.Vector3(this.scale, this.scale, this.scale);
        InstanceManager.setMatrix(this.instanceId, this.mesh.position, q, s);
        InstanceManager.setColor(this.instanceId, color);
        spatialGrid.add(this);
    }

    attack() {
        if (this.attackCooldown > 0) return;
        // attack consumes energy
        this.energy -= CONFIG.energyAttackCost;
        if (this.energy <= 0) { this.takeDamage(999, null); return; }

        // Instanced botların kol modeli yok; animasyon sadece kol varsa oynar
        if (this.armR) {
            this.armR.pivot.rotation.x = -Math.PI / 2;
            setTimeout(() => { if(!this.isDead) this.armR.pivot.rotation.x = 0; }, 200);
        }

        const hitDist = 2.5 * this.scale;
        const forward = new THREE.Vector3(0,0,1).applyQuaternion(this.mesh.quaternion);

        for(let e of state.entities) {
            if (e === this || e.isDead) continue;
            const dist = this.mesh.position.distanceTo(e.mesh.position);
            if (dist < hitDist) {
                const dirToTgt = e.mesh.position.clone().sub(this.mesh.position).normalize();
                if (forward.dot(dirToTgt) > 0.5) {
                    e.takeDamage(this.damage, this);
                }
            }
        }
        this.attackCooldown = 0.8;
    }

    takeDamage(amount, attacker) {
        if (this.isDead) return;

        let reducedDmg = amount * (100 / (100 + this.dna.def));
        this.health -= reducedDmg;

        if (attacker) {
            const dir = this.mesh.position.clone().sub(attacker.mesh.position).normalize();
            this.velocity.add(dir.multiplyScalar(8));
        }

        if (state.selectedBot === this) updateInspectorUI();

        if (this.health <= 0) {
            this.die(attacker);
        }
    }

    die(killer) {
        if(this.isDead) return;
        this.isDead = true;
        this.dyingTimer = 2.0;

        if (this.type === 'player') {
            enterSpectatorMode();
        }

        this.mesh.traverse((child) => {
            // using instanced mesh colors now
            if (this.instanceId !== undefined) InstanceManager.setColor(this.instanceId, 0x222222);
        });

        // reward energy to killer (if present)
        if (killer && killer.energy !== undefined) {
            killer.energy = Math.min(killer.maxEnergy, killer.energy + (this.maxEnergy * 0.5) + CONFIG.energyGainOnKill);
        }

        checkRoundEnd();
    }

    update(delta, time) {
        if (this.isDead) {
            if (this.dyingTimer > 0) {
                this.dyingTimer -= delta;
                this.mesh.rotation.x = THREE.MathUtils.lerp(this.mesh.rotation.x, -Math.PI/2, delta * 5);
                this.mesh.position.y -= delta * 0.5;
                // update instanced transform
                if (this.instanceId !== undefined) InstanceManager.setMatrix(this.instanceId, this.mesh.position, this.mesh.quaternion, new THREE.Vector3(this.scale, this.scale, this.scale));
                if (this.dyingTimer <= 0) {
                    // free instance and remove from grid
                    if (this.instanceId !== undefined) {
                        InstanceManager.free(this.instanceId);
                        spatialGrid.remove(this);
                    }
                    this.dyingTimer = -1;
                }
            }
            return;
        }

        // SU KONTROLÜ VE HASARI
        // Su seviyesi biraz altında kabul edelim (Ayaklar suya girince değil, bel hizası)
        if (this.mesh.position.y < CONFIG.waterLevel + 0.5) {
            this.inWater = true;
            this.drownTimer += delta;

            // Her 0.5 saniyede bir hasar
            if (this.drownTimer > 0.5) {
                this.takeDamage(10, null); // Doğa hasarı
                this.drownTimer = 0;
                // Kabarcık efekti eklenebilir ama basit tutuyoruz
            }

            // Suda hareket etmek çok yavaşlar
            this.velocity.x *= 0.8;
            this.velocity.z *= 0.8;
        } else {
            this.inWater = false;
            this.drownTimer = 0;
        }

        if (!this.onGround) {
            this.velocity.y += CONFIG.gravity * delta;
        }

        this.mesh.position.addScaledVector(this.velocity, delta);

        const groundY = getElevation(this.mesh.position.x, this.mesh.position.z);
        if (this.mesh.position.y < groundY) {
            this.mesh.position.y = groundY;
            this.velocity.y = 0;
            this.onGround = true;
        } else {
            this.onGround = false;
        }

        const distFromCenter = Math.sqrt(this.mesh.position.x**2 + this.mesh.position.z**2);
        // gentle avoid fence: if very close to fence, steer inward
        if (distFromCenter > CONFIG.fenceRadius - CONFIG.fenceAvoidDistance) {
            const centerDir = new THREE.Vector3(0,0,0).sub(this.mesh.position).normalize();
            const avoidStrength = (distFromCenter - (CONFIG.fenceRadius - CONFIG.fenceAvoidDistance)) / CONFIG.fenceAvoidDistance;
            this.velocity.x += centerDir.x * this.speed * delta * (1.5 * avoidStrength);
            this.velocity.z += centerDir.z * this.speed * delta * (1.5 * avoidStrength);
        }

        if (distFromCenter > CONFIG.fenceRadius - 1) {
            const angle = Math.atan2(this.mesh.position.z, this.mesh.position.x);
            this.mesh.position.x = Math.cos(angle) * (CONFIG.fenceRadius - 1.1);
            this.mesh.position.z = Math.sin(angle) * (CONFIG.fenceRadius - 1.1);
            this.velocity.x *= -0.5;
            this.velocity.z *= -0.5;
        }

        this.velocity.x *= 0.9;
        this.velocity.z *= 0.9;

        if (this.attackCooldown > 0) this.attackCooldown -= delta;

        // update instanced transform and spatial grid entry
        if (this.instanceId !== undefined) {
            InstanceManager.setMatrix(this.instanceId, this.mesh.position, this.mesh.quaternion, new THREE.Vector3(this.scale, this.scale, this.scale));
            spatialGrid.move(this, this.mesh.position.x, this.mesh.position.z);
        }

        if (this.type === 'bot') {
            this.updateAI(delta);
        }

        // Energy drain: movement + idle
        const horizSpeedNow = Math.sqrt(this.velocity.x**2 + this.velocity.z**2);
        this.energy -= horizSpeedNow * CONFIG.energyMoveCost * delta;
        this.energy -= CONFIG.energyIdleDrain * delta * 0.2;
        if (this.energy <= 0 && !this.isDead) {
            this.takeDamage(999, null);
        }

        const speed = Math.sqrt(this.velocity.x**2 + this.velocity.z**2);
        if (this.body && this.legL && this.legR && this.armL && this.armR) {
            if (speed > 0.5) {
                const t = time * 12;
                this.legL.pivot.rotation.x = Math.sin(t) * 0.7;
                this.legR.pivot.rotation.x = Math.sin(t + Math.PI) * 0.7;
                this.armL.pivot.rotation.x = Math.sin(t + Math.PI) * 0.6;
                if(this.attackCooldown <= 0) this.armR.pivot.rotation.x = Math.sin(t) * 0.6;
                this.body.position.y = 0.7 + Math.abs(Math.sin(t*2)) * 0.05;
            } else {
                this.legL.pivot.rotation.x = THREE.MathUtils.lerp(this.legL.pivot.rotation.x, 0, 0.1);
                this.legR.pivot.rotation.x = THREE.MathUtils.lerp(this.legR.pivot.rotation.x, 0, 0.1);
                this.body.position.y = THREE.MathUtils.lerp(this.body.position.y, 0.7, 0.1);
            }
        }
    }

    updateAI(delta) {
        // SUDAN KAÇIŞ MANTIĞI (ÖNCELİKLİ)
        // İlerideki arazi yüksekliğini kontrol et (guard normalize)
        let lookAhead;
        if (this.velocity.lengthSq() > 1e-4) lookAhead = this.velocity.clone().normalize().multiplyScalar(4);
        else {
            // kullanıcının baktığı yönden ileri doğru
            lookAhead = new THREE.Vector3(0,0,1).applyQuaternion(this.mesh.quaternion).multiplyScalar(4);
        }
        const futureX = this.mesh.position.x + lookAhead.x;
        const futureZ = this.mesh.position.z + lookAhead.z;
        const futureY = getElevation(futureX, futureZ);

        // Eğer zaten sudaysa VEYA gideceği yer suysa
        const dangerZone = (this.inWater || futureY < CONFIG.waterLevel + 1.5);
        if (dangerZone && Math.random() < this.dna.hydro) {
            const centerDir = new THREE.Vector3(0,0,0).sub(this.mesh.position).normalize();
            this.velocity.x += centerDir.x * this.speed * delta * 4;
            this.velocity.z += centerDir.z * this.speed * delta * 4;
            const angle = Math.atan2(centerDir.z, centerDir.x);
            const q = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), angle);
            this.mesh.quaternion.slerp(q, 0.2);
            return;
        }

        // Hedef Seçimi (Görüş + Koku + Keşif)
        let visibleTarget = null;
        let minDist = 9999;
        // query spatial grid for nearby entities
        const nearby = spatialGrid.getNeighbors(this, 60);
        for (let e of nearby) {
            if (e === this || e.isDead) continue;
            const dirTo = e.mesh.position.clone().sub(this.mesh.position);
            const dist = dirTo.length();
            if (dist < 60) {
                const forward = new THREE.Vector3(0,0,1).applyQuaternion(this.mesh.quaternion);
                const dirN = dirTo.clone().normalize();
                if (forward.dot(dirN) > 0.5) {
                    if (dist < minDist) { minDist = dist; visibleTarget = e; }
                }
            }
        }

        if (visibleTarget) {
            this.target = visibleTarget;
        } else {
            // scent detection (zayıf) - detect by scent * (1/dist)
            let bestScent = 0;
            let scentTarget = null;
            const near = spatialGrid.getNeighbors(this, CONFIG.scentRange);
            for (let e of near) {
                if (e === this || e.isDead) continue;
                const d = this.mesh.position.distanceTo(e.mesh.position);
                if (d > CONFIG.scentRange) continue;
                const s = (e.dna.scent || 0) / (d + 1);
                if (s > bestScent) { bestScent = s; scentTarget = e; }
            }
            if (scentTarget && Math.random() < 0.6) {
                this.target = scentTarget;
            } else {
                // explore / wander
                if (Math.random() < 0.02) this.wanderAngle = (Math.random() * Math.PI * 2);
                if (this.wanderAngle) {
                    this.velocity.x += Math.sin(this.wanderAngle) * this.speed * delta * 0.8;
                    this.velocity.z += Math.cos(this.wanderAngle) * this.speed * delta * 0.8;
                    const q = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), this.wanderAngle);
                    this.mesh.quaternion.slerp(q, 0.05);
                }
                this.target = null;
            }
        }

        // Eğer hedef varsa takip et veya kaç
        if (this.target) {
            const dist = this.mesh.position.distanceTo(this.target.mesh.position);
            const dir = this.target.mesh.position.clone().sub(this.mesh.position).normalize();
            const healthPct = this.health / this.maxHealth;
            let shouldFlee = false;
            if (healthPct < 0.3) shouldFlee = true;
            if (this.dna.agg < 0.3 && healthPct < 0.8) shouldFlee = true;
            if (shouldFlee) {
                this.velocity.x -= dir.x * this.speed * delta * 2;
                this.velocity.z -= dir.z * this.speed * delta * 2;
                const fleeAngle = Math.atan2(-dir.z, -dir.x);
                const q = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), fleeAngle);
                this.mesh.quaternion.slerp(q, 0.1);
            } else {
                const targetAngle = Math.atan2(dir.z, dir.x);
                const q = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), targetAngle);
                this.mesh.quaternion.slerp(q, 0.1);
                if (dist > 3) {
                    this.velocity.x += dir.x * this.speed * delta * 2;
                    this.velocity.z += dir.z * this.speed * delta * 2;
                    if (this.onGround && Math.random() < 0.01) this.velocity.y = 8;
                } else {
                    this.attack();
                }
            }
        }
    }
}
