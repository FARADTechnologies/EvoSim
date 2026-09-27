"""Estimate how much forage (grass and forbs) grows in each 10 m cell of the study area.

The simulation's grazers eat from this map and it grows back towards these values
(core/EvoSim.Core/Environment/ForageField.cs). Capacity comes from the July 2022 NAIP
vegetation index (NDVI), close to peak biomass:

  * NDVI is mapped linearly to 30-450 g/m² of dry matter between NDVI -0.05 (bare or
    fully cured) and 0.45 (the greenest meadows). NAIP is not radiometrically calibrated,
    so the end points come from this scene's own distribution: dry meadow has a median
    NDVI of 0.07, green meadow 0.30. That puts dry meadow near 130 g/m² and green meadow
    near 320 g/m², inside the 16-589 g/m² annual production measured across northern
    range grasslands (Frank et al. 2016, Ecosphere, doi:10.1002/ecs2.1603).
  * Ground classes from tools/imagery/build_landcover.py scale it: forage grows fully on
    meadow, at half under open forest, at 30 % under tree crowns, sparsely on rock and
    gravel, and not in water.

Writes unity/Assets/EvoSim/Terrain/LamarValley/forage.bytes (uint16 little-endian, north
row first, 0.1 g/m² per unit) and forage.json, plus a preview in docs/img.

Usage:  python tools/vegetation/build_forage.py
Requires: rasterio, numpy, pillow (and the cached NAIP mosaic from build_landcover.py)
"""
import json
from pathlib import Path

import numpy as np
import rasterio
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
NAIP = ROOT / "data" / "raw" / "lamar_naip_1m.tif"
TERRAIN = ROOT / "unity" / "Assets" / "EvoSim" / "Terrain" / "LamarValley"
DOCS_IMG = ROOT / "docs" / "img"

CELL_METRES = 10
NDVI_BARE, NDVI_FULL = -0.05, 0.45
GRAMS_MIN, GRAMS_MAX = 30.0, 450.0
GRAMS_PER_UNIT = 0.1
# Share of the NDVI-derived forage that grows on each ground class, in the order of
# build_landcover.py: dry meadow, green meadow, forest floor, rock, gravel, water, canopy.
CLASS_FACTOR = np.array([1.0, 1.0, 0.5, 0.1, 0.05, 0.0, 0.3], np.float32)


def main():
    with rasterio.open(NAIP) as ds:
        red, nir = ds.read(1).astype(np.float32), ds.read(4).astype(np.float32)
    ndvi = (nir - red) / np.maximum(nir + red, 1)
    classes = np.asarray(Image.open(TERRAIN / "landcover.png"))

    t = np.clip((ndvi - NDVI_BARE) / (NDVI_FULL - NDVI_BARE), 0, 1)
    grams = (GRAMS_MIN + (GRAMS_MAX - GRAMS_MIN) * t) * CLASS_FACTOR[classes]

    n = grams.shape[0] // CELL_METRES
    cells = grams[:n * CELL_METRES, :n * CELL_METRES].reshape(n, CELL_METRES, n, CELL_METRES).mean(axis=(1, 3))
    units = np.clip(np.round(cells / GRAMS_PER_UNIT), 0, 65535).astype("<u2")
    (TERRAIN / "forage.bytes").write_bytes(units.tobytes())

    size = n * CELL_METRES
    meta = {
        "source": "USDA NAIP July 2022 NDVI and ground classes (tools/vegetation/build_forage.py)",
        "resolution": int(n),
        "sizeMeters": float(size),
        "gramsPerUnit": GRAMS_PER_UNIT,
        "format": "uint16 little-endian, north row first; grams of dry matter per square metre = value * gramsPerUnit",
        "meanGramsPerSquareMetre": round(float(cells.mean()), 1),
        "totalTonnes": round(float(cells.sum() * CELL_METRES ** 2 / 1e6), 1),
    }
    (TERRAIN / "forage.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")

    # Preview: pale (little forage) to deep green (most).
    ramp = np.array([[236, 226, 198], [190, 200, 120], [110, 160, 70], [40, 100, 40]], np.float32)
    x = np.clip(cells / GRAMS_MAX, 0, 1) * (len(ramp) - 1)
    lo = np.floor(x).astype(int).clip(0, len(ramp) - 2)
    colour = ramp[lo] + (ramp[lo + 1] - ramp[lo]) * (x - lo)[..., None]
    DOCS_IMG.mkdir(parents=True, exist_ok=True)
    Image.fromarray(colour.astype(np.uint8)).resize((1000, 1000), Image.NEAREST).save(DOCS_IMG / "lamar-forage.png")
    print(json.dumps(meta, indent=2))


if __name__ == "__main__":
    main()
