"""Download the animal models from Sketchfab and prepare them for Unity.

Steps for each model in MODELS:
  1. Download its .glb through the Sketchfab download API into data/raw/models/sketchfab
     (cached). This needs an account's API token in the SKETCHFAB_TOKEN environment
     variable, from sketchfab.com/settings/password; it is never written anywhere.
  2. Run blender_prepare_animal.py in background Blender: keep the clips the simulation
     plays, join the parts into one skinned mesh, export an FBX and the textures.
  3. Pack textures for URP Lit and write unity/Assets/EvoSim/Art/Animals/<Name>/ plus
     animals.json, which the Unity animal builder reads, and credits.json.

Every model is CC Attribution; docs/ASSETS.md credits them.

Usage:  SKETCHFAB_TOKEN=... python tools/animals/prepare_animals.py [--blender PATH]
Requires: numpy, pillow; Blender 4.2 or newer
"""
import argparse
import json
import os
import subprocess
import sys
import urllib.request
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "vegetation"))
from build_trees import DEFAULT_BLENDER, copy_fbx, mask_map, save  # noqa: E402

RAW = ROOT / "data" / "raw" / "models" / "sketchfab"
WORK = ROOT / "data" / "raw" / "animals"
OUT = ROOT / "unity" / "Assets" / "EvoSim" / "Art" / "Animals"
HEADERS = {"User-Agent": "EvoSim/0.1 (github.com/FARADTechnologies/EvoSim)"}

# Clips: Animator state -> clip in the model. A state left out falls back to Idle.
# lengthMeters is the real body length the model is scaled to; the clip speeds are the ground
# speeds at which the feet match, estimated from the stride in each clip's cycle time.
ELK_CLIPS = {"Idle": "Stand_Breathing_01", "Walk": "Walk", "Run": "Run", "Graze": "Stand_Eating_01",
             "Drink": "Stand_Eating_01", "Rest": "Lying_Breathing_01", "Eat": "Stand_Eating_01"}
MODELS = [
    {"name": "ElkBull", "species": "Elk", "sex": "Male", "uid": "787834f9caa2474d9f1814b807c072d7",
     "clips": ELK_CLIPS, "lengthMeters": 2.4, "referenceMassKg": 293.0, "walkClipSpeed": 1.5, "runClipSpeed": 11.0},
    {"name": "ElkCow", "species": "Elk", "sex": "Female", "uid": "b6172618aa304473a4cf7b9246c0a218",
     "clips": ELK_CLIPS, "lengthMeters": 2.1, "referenceMassKg": 207.0, "walkClipSpeed": 1.4, "runClipSpeed": 10.0},
    {"name": "Wolf", "species": "Wolf", "sex": "Male", "uid": "5d55506494e5460eaadf04370e07cd5c",
     "clips": {"Idle": "Wolf_Idle_", "Walk": "Wolf_Walk_cycle_", "Run": "Wolf_Run_Cycle_", "Rest": "Wolf_seat_"},
     # Its fur texture is so dark that the wolf reads as a black shape; lift the coat towards grey.
     # The ruff is made of soft blended cards, which turn into dark shards with a cutout material.
     "albedoGain": {"Wolf_1": 1.7}, "dropMaterials": ["Wolf_Fur"],
     "lengthMeters": 1.4, "referenceMassKg": 51.0, "walkClipSpeed": 2.2, "runClipSpeed": 9.0},
    {"name": "WolfFemale", "species": "Wolf", "sex": "Female", "sameModelAs": "Wolf", "referenceMassKg": 43.0, "lengthMeters": 1.3},
]


def get_json(url, headers=None):
    return json.load(urllib.request.urlopen(urllib.request.Request(url, headers={**HEADERS, **(headers or {})}), timeout=120))


def fetch(model):
    """The model's .glb, downloaded once, and who made it."""
    RAW.mkdir(parents=True, exist_ok=True)
    glb = RAW / f"{model['uid']}.glb"
    if not glb.exists():
        token = os.environ.get("SKETCHFAB_TOKEN")
        if not token:
            raise SystemExit(f"{glb.name} is not cached; set SKETCHFAB_TOKEN to download it")
        links = get_json(f"https://api.sketchfab.com/v3/models/{model['uid']}/download", {"Authorization": f"Token {token}"})
        # A signed storage link: the token does not go to the storage host.
        glb.write_bytes(urllib.request.urlopen(urllib.request.Request(links["glb"]["url"], headers=HEADERS), timeout=600).read())
    info = get_json(f"https://api.sketchfab.com/v3/models/{model['uid']}")
    return glb, {"title": info["name"], "author": info["user"]["displayName"], "licence": info["license"]["label"], "url": info["viewerUrl"]}


def run_blender(blender, glb, model, work):
    job = {"name": model["name"], "glb": glb.as_posix(), "clips": model["clips"], "dropMaterials": model.get("dropMaterials", []), "raw_dir": work.as_posix(),
           "fbx": (work / f"{model['name']}.fbx").as_posix(), "report": (work / f"{model['name']}.json").as_posix()}
    job_path = work / f"{model['name']}_job.json"
    job_path.write_text(json.dumps(job, indent=2), encoding="utf-8")
    script = Path(__file__).with_name("blender_prepare_animal.py")
    proc = subprocess.run([str(blender), "-b", "--python-exit-code", "1", "--python", str(script), "--", str(job_path)],
                          capture_output=True, text=True, encoding="utf-8", errors="replace")
    for line in proc.stdout.splitlines():
        if line.startswith("ANIMAL"):
            print(" ", line)
    if proc.returncode != 0:
        print(proc.stdout[-2500:], proc.stderr[-2500:])
        raise SystemExit(f"Blender failed on {model['name']}")
    return json.loads(Path(job["report"]).read_text(encoding="utf-8"))


def pack_textures(report, dest, gains):
    records = []
    for m in report["materials"]:
        name = m["name"]
        record = {"name": name, "folder": report["name"], "textures": name, "cutout": m["cutout"], "baseColor": m["baseColor"]}
        if "albedo" in m:
            albedo = np.asarray(Image.open(m["albedo"]).convert("RGBA"), np.float32)
            albedo[..., :3] *= gains.get(name, 1.0)
            Image.fromarray(np.clip(albedo, 0, 255).astype(np.uint8), "RGBA").save(dest / f"{name}_albedo.png", optimize=True)
        if "normal" in m:
            Image.open(m["normal"]).convert("RGB").save(dest / f"{name}_normal.png", optimize=True)
        if "metalRough" in m:
            mr = np.asarray(Image.open(m["metalRough"]).convert("RGB"), np.float32) / 255
            mask = mask_map(mr[..., 1])
            mask[..., 0] = mr[..., 2]  # glTF keeps metal in blue, Unity reads it from red
            save(mask, dest / f"{name}_mask.png", "RGBA")
        records.append(record)
    return records


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--blender", type=Path, default=DEFAULT_BLENDER)
    args = ap.parse_args()

    entries, credits, reports = [], [], {}
    for model in MODELS:
        if "sameModelAs" in model:
            source = next(e for e in entries if e["name"] == model["sameModelAs"])
            entry = dict(source, sex=model["sex"], name=model["name"], referenceMassKg=model["referenceMassKg"],
                         scale=round(model["lengthMeters"] / reports[model["sameModelAs"]]["lengthMeters"], 4))
            entries.append(entry)
            continue
        glb, credit = fetch(model)
        credits.append(dict(credit, usedFor=f"{model['sex']} {model['species']}"))
        work = WORK / model["name"]
        work.mkdir(parents=True, exist_ok=True)
        report = run_blender(args.blender, glb, model, work)
        reports[model["name"]] = report
        dest = OUT / model["name"]
        dest.mkdir(parents=True, exist_ok=True)
        copy_fbx(work / f"{model['name']}.fbx", dest / f"{model['name']}.fbx")
        materials = pack_textures(report, dest, model.get("albedoGain", {}))
        entries.append({
            "name": model["name"], "species": model["species"], "sex": model["sex"], "file": f"{model['name']}/{model['name']}.fbx",
            "referenceMassKg": model["referenceMassKg"], "scale": round(model["lengthMeters"] / report["lengthMeters"], 4),
            "walkClipSpeed": model["walkClipSpeed"], "runClipSpeed": model["runClipSpeed"], "materials": materials,
        })
    (OUT / "animals.json").write_text(json.dumps(entries, indent=2) + "\n", encoding="utf-8", newline="\n")
    (OUT / "credits.json").write_text(json.dumps(credits, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(json.dumps([{k: e[k] for k in ("name", "scale")} for e in entries]))


if __name__ == "__main__":
    main()
