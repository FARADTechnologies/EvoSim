import * as THREE from 'three';
import { CONFIG } from './config.js';
import { state } from './state.js';
import { scene } from './scene.js';
import { getElevation } from './terrain.js';
import { addLog } from './log.js';
import { updateInspectorUI } from './inspector.js';

// --- BOT SINIFI ---
export class Entity {
    constructor(x, z, dna = null, generation = 1, parentId = null) {
        this.id = Math.random(); // Unique ID
        this.parentId = parentId; // Parent ID for safe period
        this.type = 'bot';
        this.isDead = false;
        this.dyingTimer = 0;
        this.age = 0;
        this.drownTimer = 0;
        this.generation = generation;

        if (!dna) {
            this.dna = {
                str: 20 + Math.random() * 40,
                spd: 20 + Math.random() * 40,
                def: 20 + Math.random() * 40,
                agg: Math.random(),
                hydro: Math.random() * 0.3,  // V10: Başlangıçta su korkusu düşük (0-0.3)
                diet: Math.random()
            };
        } else {
            this.dna = dna;
        }

        // DEFANS ETKİSİ: Maksimum Can Artışı (Tanklaşma)
        this.maxHealth = 100 + (this.dna.def * 2);
        this.health = this.maxHealth;
        this.damage = 10 + (this.dna.str * 0.5);
        this.speed = 10 + (this.dna.spd * 0.08);

        this.maxEnergy = 100 + (this.dna.def * 0.5);
        this.energy = CONFIG.startEnergy;

        this.metabolicRate = CONFIG.baseMetabolism +
                             (this.dna.str * 0.005) +
                             (this.dna.spd * 0.005) +
                             (this.dna.def * 0.005);

        this.velocity = new THREE.Vector3();
        this.onGround = false;
        this.attackCooldown = 0;
        this.target = null;
        this.inWater = false;

        this.species = 'balanced';
        let maxStat = Math.max(this.dna.str, this.dna.spd, this.dna.def);
        let color = 0xcccccc;

        if (maxStat === this.dna.str && this.dna.str > 40) { this.species = 'warrior'; color = 0xf44336; }
        else if (maxStat === this.dna.spd && this.dna.spd > 40) { this.species = 'runner'; color = 0x4caf50; }
        else if (maxStat === this.dna.def && this.dna.def > 40) { this.species = 'tank'; color = 0x2196f3; }

        this.mesh = new THREE.Group();
        const startY = getElevation(x,z) + 2;
        this.mesh.position.set(x, startY, z);
        this.scale = 1.5;
        this.mesh.scale.set(this.scale, this.scale, this.scale);

        const mat = new THREE.MeshStandardMaterial({ color: color, roughness: 0.5 });
        this.body = new THREE.Mesh(new THREE.BoxGeometry(0.5, 0.7, 0.3), mat);
        this.body.position.y = 0.7;
        this.body.castShadow = true;
        this.mesh.add(this.body);

        this.head = new THREE.Mesh(new THREE.BoxGeometry(0.35, 0.35, 0.35), mat);
        this.head.position.y = 1.3;
        this.body.add(this.head);

        // Göz Rengi (Diyet)
        const eyeColor = this.dna.diet < 0.5 ? 0x76ff03 : 0xf44336;
        const eyeMat = new THREE.MeshBasicMaterial({ color: eyeColor });
        const eyeGeo = new THREE.BoxGeometry(0.1, 0.05, 0.1);
        const eyeL = new THREE.Mesh(eyeGeo, eyeMat); eyeL.position.set(0.1, 0, 0.18);
        const eyeR = new THREE.Mesh(eyeGeo, eyeMat); eyeR.position.set(-0.1, 0, 0.18);
        this.head.add(eyeL, eyeR);

        const createLimb = (mx, my) => {
            const g = new THREE.Group();
            g.position.set(mx, my, 0);
            const m = new THREE.Mesh(new THREE.BoxGeometry(0.15, 0.6, 0.15), mat);
            m.position.y = -0.3; m.castShadow = true; g.add(m);
            return { pivot: g };
        };
        this.armL = createLimb(0.35, 1.0);
        this.armR = createLimb(-0.35, 1.0);
        this.legL = createLimb(0.15, 0.35);
        this.legR = createLimb(-0.15, 0.35);
        this.mesh.add(this.armL.pivot, this.armR.pivot, this.legL.pivot, this.legR.pivot);

        this.sword = new THREE.Mesh(new THREE.BoxGeometry(0.1, 1.0, 0.1), new THREE.MeshStandardMaterial({color: 0xeeeeee}));
        this.sword.position.set(0, -0.4, 0.3);
        this.sword.rotation.x = Math.PI / 2;
        this.armR.pivot.add(this.sword);

        this.body.userData = { entity: this };
        this.head.userData = { entity: this };
        scene.add(this.mesh);
    }

    attack() {
        if (this.attackCooldown > 0) return;
        this.armR.pivot.rotation.x = -Math.PI / 2;
        setTimeout(() => { if(!this.isDead) this.armR.pivot.rotation.x = 0; }, 200);

        const hitDist = 2.5 * this.scale;
        const forward = new THREE.Vector3(0,0,1).applyQuaternion(this.mesh.quaternion);

        for(let e of state.entities) {
            if (e === this || e.isDead) continue;
            if (e.parentId === this.id && e.age < 10) continue;

            // V10 FİKS: Avcı ise sadece otçullara (diet < 0.5) saldır
            // AMA: Eğer hedeflenen rakip avcı (çok zayıf) ise saldır (cannibalism under starvation)
            const isTargetPrey = e.dna.diet < 0.5;
            const isRivalHunter = e.dna.diet >= 0.5 && e === this.target && (e.health / e.maxHealth) < 0.4;

            if (this.dna.diet >= 0.5 && !isTargetPrey && !isRivalHunter) continue;

            const dist = this.mesh.position.distanceTo(e.mesh.position);
            if (dist < hitDist) {
                const dirToTgt = e.mesh.position.clone().sub(this.mesh.position).normalize();
                if (forward.dot(dirToTgt) > 0.5) e.takeDamage(this.damage, this);
            }
        }
        this.attackCooldown = 0.8;
    }

    takeDamage(amount, attacker) {
        if (this.isDead) return;

        // DEFANS ETKİSİ: Hasar Azaltma
        let defenseFactor = (100 / (100 + this.dna.def));
        let reducedDmg = amount * defenseFactor;

        this.health -= reducedDmg;
        if (attacker) {
            const dir = this.mesh.position.clone().sub(attacker.mesh.position).normalize();
            this.velocity.add(dir.multiplyScalar(8));
        }
        if (state.selectedBot === this) updateInspectorUI();
        if (this.health <= 0) this.die(attacker);
    }

    die(killer) {
        if(this.isDead) return;
        this.isDead = true;
        this.dyingTimer = 2.0;

        let cause = "Doğal Sebep";
        if (killer && killer.type === 'bot') {
            cause = "Avlandı";
            if (killer.type === 'bot') {
                const gain = CONFIG.meatEnergy * killer.dna.diet;
                killer.energy = Math.min(killer.energy + gain, killer.maxEnergy);
                addLog(`Bot avlandı (Enerji +${gain.toFixed(0)})`, 'log-kill');
            }
        } else if (this.energy <= 0) {
            cause = "AÇLIK";
        } else if (this.age > CONFIG.maxAge) {
            cause = "Yaşlılık";
        }

        addLog(`Bot (Nesil ${this.generation}) öldü (${cause}).`, 'log-death');

        this.mesh.traverse((child) => {
            if(child.isMesh) child.material = new THREE.MeshBasicMaterial({color: 0x222222});
        });
    }

    reproduce() {
        // V9: TERMODİNAMİK ÜREME
        const birthCost = 50;

        if (this.energy < birthCost + 20) return;

        this.energy -= birthCost;

        const mutate = (val, maxVal) => Math.max(5, Math.min(maxVal, val * (0.9 + Math.random() * 0.2)));
        const mutate01 = (val) => Math.max(0, Math.min(1, val + (Math.random()-0.5)*0.2));

        const newDna = {
            str: mutate(this.dna.str, 100),
            spd: mutate(this.dna.spd, 100),
            def: mutate(this.dna.def, 100),
            agg: mutate01(this.dna.agg),
            hydro: mutate01(this.dna.hydro),
            diet: mutate01(this.dna.diet)
        };

        const offsetX = (Math.random() - 0.5) * 5;
        const offsetZ = (Math.random() - 0.5) * 5;

        const child = new Entity(this.mesh.position.x + offsetX, this.mesh.position.z + offsetZ, newDna, this.generation + 1, this.id);
        child.energy = birthCost;
        state.entities.push(child);
        addLog(`DOĞUM! Nesil ${child.generation}`, 'log-birth');
    }

    eatPlant(plant) {
        const gain = CONFIG.plantEnergy * (1.0 - this.dna.diet);
        if (gain > 5) {
            this.energy = Math.min(this.energy + gain, this.maxEnergy);
            scene.remove(plant.mesh);
            const idx = state.plants.indexOf(plant);
            if(idx > -1) state.plants.splice(idx, 1);
        }
    }

    update(delta, time) {
        if (this.isDead) {
            if (this.dyingTimer > 0) {
                this.dyingTimer -= delta;
                this.mesh.rotation.x = THREE.MathUtils.lerp(this.mesh.rotation.x, -Math.PI/2, delta * 5);
                this.mesh.position.y -= delta * 0.5;
                if (this.dyingTimer <= 0) { scene.remove(this.mesh); this.dyingTimer = -1; }
            }
            return;
        }

        this.age += delta;

        if (this.energy > CONFIG.reproThreshold) {
            this.reproduce();
        }

        if (this.energy > this.maxEnergy * 0.5 && this.health < this.maxHealth) {
            const healRate = 5 * delta;
            this.health = Math.min(this.health + healRate, this.maxHealth);
            this.energy -= delta * 2;
        }

        // V10 HIZ-ENERJİ MEKANİZMASI
        // Cost of Transport: enerji harcaması = base + hız²
        const currentSpeed = Math.sqrt(this.velocity.x ** 2 + this.velocity.z ** 2);
        const speedFactor = Math.min((currentSpeed / this.speed), 1.0); // Max 1.0 (normalized)
        const energyCostFromSpeed = speedFactor * 0.8 * delta; // Daha ılımlı: max 0.8 per delta

        this.energy -= delta * this.metabolicRate;
        this.energy -= energyCostFromSpeed; // Hızdan dolayı extra enerji tüketimi

        // ENERJI KONTROLÜ: Enerji tükendi mi?
        if (this.energy <= 0) {
            this.energy = Math.max(this.energy, -50); // Sınırlama: -50'den aşağı gitme
            this.takeDamage(30 * delta, null); // Açlıktan hasar
        }

        if (this.mesh.position.y < CONFIG.waterLevel + 0.5) {
            this.inWater = true;

            // V10 YÜZME: Hydro düşük olanlar iyi yüzer, yüksek olanlar panikleme
            const swimmingPower = 1 - this.dna.hydro; // 0 = hızlı yüzücü, 1 = paniği patron

            // Su içinde buoyancy etkisi (hafif yukarı kaldırma)
            this.velocity.y += CONFIG.gravity * delta * 0.15;
            this.velocity.y += swimmingPower * 3 * delta; // Iyi yüzücüler yukarı kalmaya çalışırlar

            // Su damping'i azalt (movement boost)
            this.velocity.x *= (0.8 + swimmingPower * 0.15);
            this.velocity.z *= (0.8 + swimmingPower * 0.15);

            // Çok korkuşuz botlar suyun içinde yaşayabilir, panikliyenler çıkmaya koşar
            if (this.dna.hydro > 0.7) {
                // Şiddetli panik - çıkmaya çalış
                this.velocity.y += 4 * delta;
            } else if (this.dna.hydro > 0.4) {
                // Hafif kaygılı - tedirgin hareket
                this.velocity.y += 1.5 * delta;
            }
        } else {
            this.inWater = false;
        }

        if (!this.onGround) this.velocity.y += CONFIG.gravity * delta;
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
        if (distFromCenter > CONFIG.fenceRadius - 1) {
            const angle = Math.atan2(this.mesh.position.z, this.mesh.position.x);
            this.mesh.position.x = Math.cos(angle) * (CONFIG.fenceRadius - 1.1);
            this.mesh.position.z = Math.sin(angle) * (CONFIG.fenceRadius - 1.1);
            this.velocity.x *= -0.5; this.velocity.z *= -0.5;
        }

        this.velocity.x *= 0.9; this.velocity.z *= 0.9;
        if (this.attackCooldown > 0) this.attackCooldown -= delta;

        this.updateAI(delta);

        const speed = Math.sqrt(this.velocity.x**2 + this.velocity.z**2);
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

    updateAI(delta) {
        const lookAhead = this.velocity.clone().normalize().multiplyScalar(4);
        const futureX = this.mesh.position.x + lookAhead.x;
        const futureZ = this.mesh.position.z + lookAhead.z;
        const futureY = getElevation(futureX, futureZ);
        const dangerZone = (this.inWater || futureY < CONFIG.waterLevel + 1.5);

        // V10 YÜZME: Su korkusu düşük olanlar suda rahattır, yüksek olanlar kaçar
        if (dangerZone) {
            const hydroThreshold = 0.5; // 0.5'ten düşük hydro = suda rahat
            if (this.dna.hydro > hydroThreshold && Math.random() < this.dna.hydro) {
                const centerDir = new THREE.Vector3(0,0,0).sub(this.mesh.position).normalize();
                this.velocity.x += centerDir.x * this.speed * delta * 4;
                this.velocity.z += centerDir.z * this.speed * delta * 4;
                const angle = Math.atan2(centerDir.x, centerDir.z);
                const q = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), angle);
                this.mesh.quaternion.slerp(q, 0.2);
                return;
            }
            // Hydro düşük olanlar suda dahi av/bitki arayabilir
        }

        let bestTarget = null;
        let minDist = 60;

        if (this.dna.diet < 0.5) {
            // OTÇUL: Bitki HER ZAMAN AMA AVCIYA UZAK KAL
            // Önce yakında avcı var mı kontrol et
            let nearbyHunter = null;
            let hunterDist = 40;

            for (let e of state.entities) {
                if (e.dna.diet >= 0.5 && !e.isDead) {
                    const d = this.mesh.position.distanceTo(e.mesh.position);
                    if (d < hunterDist) { hunterDist = d; nearbyHunter = e; }
                }
            }

            // V10 AV AMAÇ: Her zaman bitkiyi ara (kaç değil)
            // Sadece bitki yoluna kadar güvenli rota seç
            for (let p of state.plants) {
                const d = this.mesh.position.distanceTo(p.mesh.position);
                if (d < minDist) { minDist = d; bestTarget = { type: 'plant', obj: p, nearbyHunter: nearbyHunter, hunterDist: hunterDist }; }
            }
        } else {
            // ETÇİL: SADECE OTÇUL ARKASINDAN GIT (Diğer avcıları hedef alma)
            if (!this.target || this.target.isDead || Math.random() < 0.05) {
                for (let e of state.entities) {
                    if (e === this || e.isDead) continue;
                    if (e.parentId === this.id && e.age < 10) continue;

                    // V10 DEĞİŞİKLİĞİ: Sadece otçul (dna.diet < 0.5) hedefle
                    if (e.dna.diet >= 0.5) continue;

                    const d = this.mesh.position.distanceTo(e.mesh.position);
                    if (d < minDist) { minDist = d; bestTarget = { type: 'bot', obj: e }; }
                }

                // V10 AVCLAR ARASI HAFİF REKABEt: Açlık zamanında başka avcı hedef alma
                // Koşullar: 1) Enerji çok düşük, 2) Yakında av yok, 3) Şans < 20%
                if (!bestTarget && this.energy < 30 && Math.random() < 0.2) {
                    const minHunterDist = 80;
                    for (let e of state.entities) {
                        if (e === this || e.isDead) continue;
                        if (e.parentId === this.id && e.age < 10) continue;

                        // Avcı mı?
                        if (e.dna.diet < 0.5) continue;

                        const d = this.mesh.position.distanceTo(e.mesh.position);
                        if (d < minHunterDist) { minHunterDist = d; bestTarget = { type: 'bot', obj: e, isCompetitor: true }; }
                    }
                }
            } else {
                // Var olan hedefi kontrol et - eğer avcı ise bırak
                if (this.target.dna.diet >= 0.5) {
                    this.target = null;
                } else {
                    bestTarget = { type: 'bot', obj: this.target };
                }
            }
        }

        if (bestTarget) {
            if (bestTarget.type === 'plant') {
                // Bitki yakınındaysa avcı var mı kontrol et
                const distToPlant = this.mesh.position.distanceTo(bestTarget.obj.mesh.position);
                const nearbyHunter = bestTarget.nearbyHunter;
                const hunterDist = bestTarget.hunterDist;

                // V10 BİTKİ STRATEJISI: Her zaman bitkie git, sadece rota güvenli olsun
                if (nearbyHunter && hunterDist < 25) {
                    // Avcı yakındaysa dairesel hareket (bitkinin etrafında dönerek git)
                    const plantDir = bestTarget.obj.mesh.position.clone().sub(this.mesh.position).normalize();
                    const sideDir = new THREE.Vector3(-plantDir.z, 0, plantDir.x).normalize();
                    const sideChoice = Math.random() < 0.5 ? 1 : -1;
                    const circleDir = sideDir.clone().multiplyScalar(sideChoice).add(plantDir.clone().multiplyScalar(0.3)).normalize();

                    this.velocity.x += circleDir.x * this.speed * delta * 2;
                    this.velocity.z += circleDir.z * this.speed * delta * 2;
                    const angle = Math.atan2(circleDir.x, circleDir.z);
                    this.mesh.quaternion.slerp(new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), angle), 0.1);
                } else {
                    // Avcı yoksa/uzaksa direkt git
                    const dir = bestTarget.obj.mesh.position.clone().sub(this.mesh.position).normalize();
                    this.velocity.x += dir.x * this.speed * delta * 2;
                    this.velocity.z += dir.z * this.speed * delta * 2;
                    const angle = Math.atan2(dir.x, dir.z);
                    this.mesh.quaternion.slerp(new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), angle), 0.1);
                }

                // Bitki yemesi: Her zaman yiyebilir (avcı orada olsa bile)
                if (distToPlant < 2.0) {
                    this.eatPlant(bestTarget.obj);
                }

            } else if (bestTarget.type === 'bot') {
                this.target = bestTarget.obj;
                const dist = this.mesh.position.distanceTo(this.target.mesh.position);
                const dir = this.target.mesh.position.clone().sub(this.mesh.position).normalize();
                const healthPct = this.health / this.maxHealth;

                // V10 AVCLAR ARASI: Rakip ise (isCompetitor), çok zayıf ise saldır
                const isCompetitor = bestTarget.isCompetitor;
                const targetHealthPct = this.target.health / this.target.maxHealth;
                const shouldAttackCompetitor = isCompetitor && targetHealthPct < 0.4; // Sadece çok zayıf avcılara saldır

                let shouldFlee = (healthPct < 0.3) || (this.dna.agg < 0.3 && healthPct < 0.8);

                if (shouldFlee && !shouldAttackCompetitor) {
                    // V10 KAÇIŞ MANEVRASİ: Avcının yanından geçme
                    // Avcının pozisyonuna göre kaçış vektörü hesapla
                    const fleeDir = this.mesh.position.clone().sub(this.target.mesh.position).normalize();

                    // Yanlarına kaçmaya öncelik ver (90 derece sapma)
                    const sideDir = new THREE.Vector3(-fleeDir.z, 0, fleeDir.x).normalize();
                    const sideChoice = Math.random() < 0.5 ? 1 : -1;
                    const finalFleeDir = fleeDir.clone().add(sideDir.clone().multiplyScalar(sideChoice * 0.5)).normalize();

                    this.velocity.x += finalFleeDir.x * this.speed * delta * 2.5;
                    this.velocity.z += finalFleeDir.z * this.speed * delta * 2.5;
                    const angle = Math.atan2(finalFleeDir.x, finalFleeDir.z);
                    this.mesh.quaternion.slerp(new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), angle), 0.1);
                } else {
                    const angle = Math.atan2(dir.x, dir.z);
                    this.mesh.quaternion.slerp(new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), angle), 0.1);
                    if (dist > 3) {
                        this.velocity.x += dir.x * this.speed * delta * 2;
                        this.velocity.z += dir.z * this.speed * delta * 2;
                        if (this.onGround && Math.random() < 0.01) this.velocity.y = 8;
                    } else {
                        this.attack();
                    }
                }
            }
        } else {
            if (Math.random() < 0.02) this.wanderAngle = (Math.random() * Math.PI * 2);
            if (this.wanderAngle) {
                this.velocity.x += Math.sin(this.wanderAngle) * this.speed * delta * 0.5;
                this.velocity.z += Math.cos(this.wanderAngle) * this.speed * delta * 0.5;
                const q = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0,1,0), this.wanderAngle);
                this.mesh.quaternion.slerp(q, 0.05);
            }
        }
    }
}
