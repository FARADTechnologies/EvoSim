"""Place individual trees where NAIP aerial imagery shows conifer crowns.

Conifer crowns and their shadows are the darkest vegetated patches in the imagery, and
each crown is darkest near its middle. After a light blur, every local brightness minimum
that is dark and vegetated enough becomes one tree. Height, width, rotation and which
model variant stands there are drawn from a seeded random generator, so the result is the
same on every run. Species follows elevation: Douglas fir low, lodgepole pine higher up.

Writes unity/Assets/EvoSim/Terrain/LamarValley/trees.json (positions in metres from the
terrain's south-west corner, x east, z north), read by the Unity vegetation builder and
available to the simulation, plus a preview in docs/img.

Usage:  python tools/vegetation/place_trees.py
Requires: rasterio, numpy, pillow, scipy (and data/raw/lamar_naip_1m.tif from
tools/imagery/build_landcover.py)
"""
import json
from pathlib import Path

import numpy as np
import rasterio
from PIL import Image, ImageDraw
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[2]
NAIP = ROOT / "data" / "raw" / "lamar_naip_1m.tif"
TERRAIN = ROOT / "unity" / "Assets" / "EvoSim" / "Terrain" / "LamarValley"
DOCS_IMG = ROOT / "docs" / "img"

SEED = 20260927
BLUR_METRES = 1.5        # smooths needle-scale texture, keeps crowns apart
MIN_SPACING = 5          # window (m) in which a crown must be the darkest point
MAX_BRIGHTNESS = 75      # mean RGB of crown centres; open meadow is 100-130
MIN_NDVI = 0.15          # excludes dark water and rock shadow
# Model variants and how often each is picked within its species. Fir (Douglas fir):
# a is a full 19 m tree, b a 14 m one, c a sparse 14.5 m one. Pine (lodgepole pine
# stand-in): a 20 m, b 15 m, c 17.5 m.
FIR = [("fir_tree_01_a", 0.4), ("fir_tree_01_b", 0.4), ("fir_tree_01_c", 0.2)]
PINE = [("pine_tree_01_a", 0.4), ("pine_tree_01_b", 0.3), ("pine_tree_01_c", 0.3)]
# Douglas fir holds the lower slopes of the northern range; lodgepole pine takes over
# higher up. Below PINE_FROM_M every tree is fir; the pine share then rises linearly to
# PINE_MAX_SHARE at PINE_FULL_M and stays there (the rest stand for subalpine fir).
PINE_FROM_M, PINE_FULL_M, PINE_MAX_SHARE = 2300.0, 2550.0, 0.8
HEIGHT_SCALE = (0.75, 1.3)
WIDTH_JITTER = 0.1


def detect(bands):
    r, g, b, nir = (bands[i].astype(np.float32) for i in range(4))
    brightness = ndimage.gaussian_filter((r + g + b) / 3, BLUR_METRES)
    ndvi = ndimage.gaussian_filter((nir - r) / np.maximum(nir + r, 1), BLUR_METRES)
    darkest = ndimage.minimum_filter(brightness, size=MIN_SPACING)
    crowns = (brightness == darkest) & (brightness < MAX_BRIGHTNESS) & (ndvi > MIN_NDVI)
    rows, cols = np.nonzero(crowns)
    return rows, cols


def elevation_at(x, z):
    meta = json.loads((TERRAIN / "terrain.json").read_text())
    n = meta["resolution"]
    raw = np.frombuffer((TERRAIN / "height.r16").read_bytes(), dtype="<u2").reshape(n, n)
    size = meta["sizeMeters"]
    col = np.clip(np.round(x / size * (n - 1)).astype(int), 0, n - 1)
    row = np.clip(np.round((size - z) / size * (n - 1)).astype(int), 0, n - 1)  # row 0 = north
    return meta["minHeight"] + raw[row, col].astype(np.float64) / 65535 * (meta["maxHeight"] - meta["minHeight"])


def main():
    with rasterio.open(NAIP) as ds:
        bands = ds.read()
    size = bands.shape[1]
    rows, cols = detect(bands)
    rng = np.random.default_rng(SEED)
    n = len(rows)

    # Imagery row 0 is the north edge; the terrain's z runs north from its south edge.
    x = cols + 0.5 + rng.uniform(-0.5, 0.5, size=n)
    z = size - (rows + 0.5) + rng.uniform(-0.5, 0.5, size=n)

    names = [v for v, _ in FIR + PINE]
    elevation = elevation_at(x, z)
    pine_share = np.clip((elevation - PINE_FROM_M) / (PINE_FULL_M - PINE_FROM_M), 0, 1) * PINE_MAX_SHARE
    is_pine = rng.random(n) < pine_share
    fir_w = np.array([w for _, w in FIR]); pine_w = np.array([w for _, w in PINE])
    prototype = np.where(is_pine, len(FIR) + rng.choice(len(PINE), size=n, p=pine_w / pine_w.sum()),
                         rng.choice(len(FIR), size=n, p=fir_w / fir_w.sum()))
    height = rng.uniform(*HEIGHT_SCALE, size=n)
    width = height * rng.uniform(1 - WIDTH_JITTER, 1 + WIDTH_JITTER, size=n)
    rotation = rng.uniform(0, 2 * np.pi, size=n)

    out = {
        "source": "Crown centres detected in USDA NAIP 2022 imagery (tools/vegetation/place_trees.py)",
        "count": int(n),
        "prototypes": names,
        "x": np.round(x, 2).tolist(),
        "z": np.round(z, 2).tolist(),
        "prototype": prototype.tolist(),
        "heightScale": np.round(height, 3).tolist(),
        "widthScale": np.round(width, 3).tolist(),
        "rotation": np.round(rotation, 3).tolist(),
    }
    (TERRAIN / "trees.json").write_text(json.dumps(out, separators=(",", ":")) + "\n", encoding="utf-8", newline="\n")

    # Preview: a 600 m patch of the densest stand, crowns circled on the imagery.
    density = ndimage.uniform_filter(np.bincount(rows * size + cols, minlength=size * size)
                                     .reshape(size, size).astype(np.float32), 300)
    cy, cx = np.unravel_index(np.argmax(density), density.shape)
    y0, x0 = int(np.clip(cy - 300, 0, size - 600)), int(np.clip(cx - 300, 0, size - 600))
    rgb = np.clip(np.stack([bands[0], bands[1], bands[2]], -1).astype(np.float32) * 1.1, 0, 255).astype(np.uint8)
    img = Image.fromarray(rgb[y0:y0 + 600, x0:x0 + 600]).resize((1200, 1200), Image.LANCZOS)
    draw = ImageDraw.Draw(img)
    inside = (rows >= y0) & (rows < y0 + 600) & (cols >= x0) & (cols < x0 + 600)
    for rr, cc in zip(rows[inside] - y0, cols[inside] - x0):
        draw.ellipse([cc * 2 - 4, rr * 2 - 4, cc * 2 + 4, rr * 2 + 4], outline=(255, 60, 200), width=2)
    DOCS_IMG.mkdir(parents=True, exist_ok=True)
    img.save(DOCS_IMG / "lamar-tree-crowns.jpg", quality=88)
    print(f"{n} trees, {int(is_pine.sum())} pines; variant counts {np.bincount(prototype, minlength=len(names)).tolist()}")


if __name__ == "__main__":
    main()
