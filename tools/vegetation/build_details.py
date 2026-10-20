"""Grass and shrubs for the Unity terrain's detail layers, placed from the ground classes.

Steps:
  1. Download Poly Haven's CC0 grass (grass_medium_01, green and dry textures) and a small
     shrub (wild_rooibos_bush, tinted towards the silver-green of big sagebrush) into
     data/raw/models, and export a few of their lighter clumps as meshes through
     blender_detail_meshes.py.
  2. Pack their textures for URP Lit (albedo with alpha, OpenGL normals, metallic/
     smoothness mask).
  3. Turn the 1 m ground classes of tools/imagery/build_landcover.py into one coverage map
     per detail layer at the terrain's detail resolution: green grass on green meadow, dry
     grass on dry meadow and thinly under open forest, sagebrush on gentle dry slopes.
  4. Write unity/Assets/EvoSim/Art/Vegetation/details.json, which the Unity vegetation
     builder reads, and the coverage maps to Terrain/LamarValley/details/.

Usage:  python tools/vegetation/build_details.py [--blender PATH] [--skip-blender]
Requires: numpy, pillow, scipy, OpenEXR; Blender 4.2 or newer
"""
import argparse
import json
import subprocess
from pathlib import Path

import numpy as np
import OpenEXR
from PIL import Image
from scipy import ndimage

from build_trees import DEFAULT_BLENDER, OUT, RAW, copy_fbx, fetch, load, mask_map, save

ROOT = Path(__file__).resolve().parents[2]
TERRAIN = ROOT / "unity" / "Assets" / "EvoSim" / "Terrain" / "LamarValley"
DETAIL_RESOLUTION = 1024  # about 4.9 m per coverage cell over the 5 km terrain

# Ground classes of build_landcover.py.
DRY_MEADOW, GREEN_MEADOW, FOREST_FLOOR, ROCK, GRAVEL, WATER, TREE_CANOPY = range(7)

PLANTS = [
    {
        "asset": "grass_medium_01", "name": "Grass01",
        # Poly Haven's LOD2 clumps: 120-350 triangles, 0.2-0.3 m tall.
        "meshes": [("grass_medium_01_tall_a_LOD2", "grass_tall_a"), ("grass_medium_01_tall_b_LOD2", "grass_tall_b"),
                   ("grass_medium_01_mid_b_LOD2", "grass_mid_b")],
        "up": 3.0,
        "textures": {"grass_green": "grass_medium_01_diff_1k.jpg", "grass_dry": "grass_medium_01_dry_diff_1k.png"},
        "alpha": "grass_medium_01_alpha_1k.png", "normal": "grass_medium_01_nor_gl_1k.exr", "rough": "grass_medium_01_rough_1k.exr",
    },
    {
        "asset": "wild_rooibos_bush", "name": "Sagebrush",
        # The two smallest bushes at their lightest LOD: 560-1,130 triangles.
        "meshes": [("wild_rooibos_bush_d_LOD3", "sage_d"), ("wild_rooibos_bush_e_LOD3", "sage_e")],
        "up": 1.0,
        "textures": {"sagebrush": "wild_rooibos_bush_diff_1k.jpg"},
        # Big sagebrush is silver-grey-green; the rooibos texture is brown, so its
        # brightness pattern is kept and recoloured to this sRGB colour.
        "recolour": {"sagebrush": [132, 138, 112]},
        "alpha": "wild_rooibos_bush_alpha_1k.png", "normal": "wild_rooibos_bush_nor_gl_1k.exr", "rough": "wild_rooibos_bush_rough_1k.exr",
    },
]

# Detail layers: mesh, material, where they grow (coverage per ground class, 0-1), scale
# range, and Unity's coverage-mode density. Measured on 2026-09-28 with
# TerrainData.ComputeDetailInstanceTransforms: the instance count grows with the square of
# the density (0.09, 0.3 and 1.0 gave 137, 1,481 and 16,175 tall clumps in a 78 m patch of
# green meadow), so the values below aim at roughly one grass clump per square metre.
# Densities near 3 put 23 clumps on every square metre and cost 1.4 s of GPU time a frame.
# Lamar's bunchgrasses (Idaho fescue, bluebunch wheatgrass) stand 0.3-0.6 m; big
# sagebrush 0.5-1 m.
LAYERS = [
    {"name": "grass_green_tall", "mesh": "Grass01/grass_tall_a", "material": "grass_green", "shadows": False,
     "cover": {GREEN_MEADOW: 0.9, DRY_MEADOW: 0.15}, "height": [1.3, 2.0], "width": [2.5, 4.0], "density": 0.6},
    {"name": "grass_green_mid", "mesh": "Grass01/grass_mid_b", "material": "grass_green", "shadows": False,
     "cover": {GREEN_MEADOW: 0.7}, "height": [1.8, 2.8], "width": [2.5, 4.0], "density": 0.5},
    {"name": "grass_dry_tall", "mesh": "Grass01/grass_tall_b", "material": "grass_dry", "shadows": False,
     "cover": {DRY_MEADOW: 0.8, FOREST_FLOOR: 0.3, GREEN_MEADOW: 0.15}, "height": [1.3, 2.0], "width": [2.5, 4.0], "density": 0.55},
    {"name": "grass_dry_mid", "mesh": "Grass01/grass_mid_b", "material": "grass_dry", "shadows": False,
     "cover": {DRY_MEADOW: 0.6, FOREST_FLOOR: 0.2}, "height": [1.8, 2.8], "width": [2.5, 4.0], "density": 0.45},
    {"name": "sagebrush", "mesh": "Sagebrush/sage_d", "material": "sagebrush", "shadows": True,
     "cover": {DRY_MEADOW: 0.35}, "maxSlope": 25, "height": [1.6, 2.6], "width": [1.6, 2.6], "density": 0.5},
]
# Material tint (multiplies the albedo) and smoothness (multiplies the mask). With their
# normals pointing up, distant grass is seen at grazing angles, where any smoothness
# reflects the sky as a white band at the edge of the detail distance.
MATERIAL_TINT = {"grass_dry": [0.75, 0.75, 0.72]}
MATERIAL_SMOOTHNESS = {"grass_green": 0.0, "grass_dry": 0.0, "sagebrush": 0.1}


def read_exr(path):
    with OpenEXR.File(str(path)) as f:
        return {k: np.asarray(v.pixels, np.float32) for k, v in f.parts[0].channels.items()}


def exr_rgb(path):
    """The RGB of an EXR, whether it groups the channels (RGB or RGBA) or keeps them apart."""
    channels = read_exr(path)
    for grouped in ("RGB", "RGBA"):
        if grouped in channels:
            return channels[grouped][..., :3]
    return np.stack([channels[c] for c in "RGB"], -1)


def exr_grey(path):
    channels = read_exr(path)
    grey = channels.get("Y", channels.get("R", next(iter(channels.values()))))
    return grey if grey.ndim == 2 else grey[..., 0]


def pack_textures(plant, tex, dest):
    alpha = load(tex / plant["alpha"], "L")
    for material, diffuse in plant["textures"].items():
        colour = load(tex / diffuse, "RGB")
        if material in plant.get("recolour", {}):
            target = np.array(plant["recolour"][material], np.float32) / 255
            luma = colour @ np.array([0.2126, 0.7152, 0.0722], np.float32)
            colour = np.clip(luma[..., None] / max(float(np.median(luma[alpha > 0.5])), 1e-3) * target, 0, 1)
        save(np.dstack([colour, alpha]), dest / f"{material}_albedo.png", "RGBA")
        save(np.clip(exr_rgb(tex / plant["normal"]), 0, 1), dest / f"{material}_normal.png", "RGB")
        save(mask_map(np.clip(exr_grey(tex / plant["rough"]), 0, 1)), dest / f"{material}_mask.png", "RGBA")


def run_blender(blender, blend, plant, work):
    job = {"out_dir": work.as_posix(),
           "meshes": [{"source": src, "name": name, "up": plant["up"]} for src, name in plant["meshes"]]}
    job_path = work / "job.json"
    job_path.write_text(json.dumps(job, indent=2), encoding="utf-8")
    script = Path(__file__).with_name("blender_detail_meshes.py")
    proc = subprocess.run([str(blender), "-b", str(blend), "--python-exit-code", "1", "--python", str(script), "--", str(job_path)],
                          capture_output=True, text=True, encoding="utf-8", errors="replace")
    for line in proc.stdout.splitlines():
        if line.startswith("DETAIL"):
            print(" ", line)
    if proc.returncode != 0:
        print(proc.stdout[-3000:], proc.stderr[-3000:])
        raise SystemExit("Blender failed")
    return json.loads((work / "report.json").read_text(encoding="utf-8"))


def slope_degrees(size):
    meta = json.loads((TERRAIN / "terrain.json").read_text())
    n = meta["resolution"]
    raw = np.frombuffer((TERRAIN / "height.r16").read_bytes(), dtype="<u2").reshape(n, n)
    h = meta["minHeight"] + raw.astype(np.float64) / 65535 * (meta["maxHeight"] - meta["minHeight"])
    h = np.asarray(Image.fromarray(h.astype(np.float32), "F").resize((size, size), Image.BILINEAR), dtype=np.float64)
    gy, gx = np.gradient(h, meta["sizeMeters"] / size)
    return np.degrees(np.arctan(np.hypot(gx, gy)))


def coverage_maps():
    classes = np.asarray(Image.open(TERRAIN / "landcover.png"))
    size = classes.shape[0]
    slope = slope_degrees(size)
    out = TERRAIN / "details"
    out.mkdir(exist_ok=True)
    factor = size / DETAIL_RESOLUTION
    for layer in LAYERS:
        cover = np.zeros(classes.shape, np.float32)
        for cls, value in layer["cover"].items():
            cover[classes == cls] = value
        if "maxSlope" in layer:
            cover[slope > layer["maxSlope"]] = 0
        # Area-average down to the detail grid; row 0 stays the north edge, as in the splat maps.
        cell = ndimage.zoom(ndimage.uniform_filter(cover, size=int(round(factor))), 1 / factor, order=1)[:DETAIL_RESOLUTION, :DETAIL_RESOLUTION]
        Image.fromarray(np.clip(cell * 255 + 0.5, 0, 255).astype(np.uint8), "L").save(out / f"{layer['name']}.png", optimize=True)
        print(f"{layer['name']:18s} mean coverage {cell.mean():.2f}")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--blender", type=Path, default=DEFAULT_BLENDER)
    ap.add_argument("--skip-blender", action="store_true", help="reuse the last Blender output")
    args = ap.parse_args()

    materials, credits = [], []
    for plant in PLANTS:
        blend, info = fetch(plant["asset"])
        work = RAW / "vegetation" / plant["asset"]
        work.mkdir(parents=True, exist_ok=True)
        if not args.skip_blender:
            run_blender(args.blender, blend, plant, work)
        dest = OUT / plant["name"]
        dest.mkdir(parents=True, exist_ok=True)
        pack_textures(plant, blend.parent / "textures", dest)
        for _, name in plant["meshes"]:
            copy_fbx(work / f"{name}.fbx", dest / f"{name}.fbx")
        for material in plant["textures"]:
            materials.append({"name": material, "folder": plant["name"], "textures": material, "cutout": True,
                              "tint": MATERIAL_TINT.get(material, [1.0, 1.0, 1.0]),
                              "smoothness": MATERIAL_SMOOTHNESS.get(material, 1.0)})
        authors = ", ".join(f"{n} ({role})" for n, role in info.get("authors", {}).items())
        credits.append({"asset": plant["asset"], "title": info["name"], "authors": authors,
                        "url": f"https://polyhaven.com/a/{plant['asset']}", "licence": "CC0"})

    coverage_maps()
    manifest = {
        "resolution": DETAIL_RESOLUTION,
        "materials": materials,
        "layers": [{"name": l["name"], "mesh": l["mesh"], "material": l["material"], "coverage": f"details/{l['name']}.png",
                    "minHeight": l["height"][0], "maxHeight": l["height"][1], "minWidth": l["width"][0],
                    "maxWidth": l["width"][1], "density": l["density"], "castShadows": l["shadows"]} for l in LAYERS],
        "credits": credits,
    }
    (OUT / "details.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
