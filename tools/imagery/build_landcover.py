"""Derive the ground cover of the study area from USDA NAIP aerial imagery.

Steps:
  1. Find the most recent summer NAIP acquisition (0.6 m, red/green/blue/near-infrared)
     over the study area through the Microsoft Planetary Computer STAC API, which serves
     the public-domain imagery as cloud-optimised GeoTIFFs without an account.
  2. Read only the study-area window, mosaic it at 1 m and cache it in data/raw.
  3. Classify every metre into ground types from NDVI, brightness and terrain slope.
  4. Write Unity terrain splat weights (4 layers in one RGBA PNG), an 8-bit class map for
     the simulation (plant cover, water), a true-colour preview and a class preview.

Usage:  python tools/imagery/build_landcover.py [--splat 2048]
Requires: rasterio, numpy, pillow, scipy
"""
import argparse
import json
import urllib.parse
import urllib.request
from pathlib import Path

import numpy as np
import rasterio
from PIL import Image
from rasterio.enums import Resampling
from rasterio.merge import merge
from rasterio.warp import transform_bounds
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[2]
RAW = ROOT / "data" / "raw"
TERRAIN = ROOT / "unity" / "Assets" / "EvoSim" / "Terrain" / "LamarValley"
DOCS_IMG = ROOT / "docs" / "img"

CRS = "EPSG:26912"
BOUNDS = (558_994.0, 4_968_006.0, 563_994.0, 4_973_006.0)
STAC = "https://planetarycomputer.microsoft.com/api/stac/v1"

# Ground classes. The first five are also the Unity terrain layers, in this order.
DRY_MEADOW, GREEN_MEADOW, FOREST_FLOOR, ROCK, GRAVEL, WATER, TREE_CANOPY = 0, 1, 2, 3, 4, 5, 6
CLASS_NAMES = ["dry meadow", "green meadow", "forest floor", "rock", "gravel", "water", "tree canopy"]
CLASS_COLOURS = [(206, 190, 128), (128, 160, 80), (70, 92, 50), (140, 136, 130), (205, 200, 185), (60, 110, 170), (30, 70, 35)]
LAYER_OF_CLASS = [0, 1, 2, 3, 4, 4, 2]  # water shows its gravel bed, canopy the forest floor below
# NDVI above which meadow reads as green grass; NAIP July 2022 meadow NDVI has a median of 0.15.
GREEN_NDVI = 0.20


def newest_summer_items():
    west, south, east, north = transform_bounds(CRS, "EPSG:4326", *BOUNDS)
    body = json.dumps({"collections": ["naip"], "bbox": [west, south, east, north], "limit": 50}).encode()
    req = urllib.request.Request(f"{STAC}/search", data=body, headers={"Content-Type": "application/json"})
    items = json.load(urllib.request.urlopen(req, timeout=60))["features"]
    years = sorted({i["properties"]["datetime"][:4] for i in items}, reverse=True)
    newest = [i for i in items if i["properties"]["datetime"].startswith(years[0])]
    return newest


def signed(href):
    token = json.load(urllib.request.urlopen("https://planetarycomputer.microsoft.com/api/sas/v1/token/naip", timeout=60))["token"]
    return f"{href}?{token}"


def fetch_naip():
    cached = RAW / "lamar_naip_1m.tif"
    if cached.exists():
        return cached
    RAW.mkdir(parents=True, exist_ok=True)
    items = newest_summer_items()
    print("NAIP scenes:", *[i["id"] for i in items], sep="\n  ")
    env = {"GDAL_DISABLE_READDIR_ON_OPEN": "EMPTY_DIR", "CPL_VSIL_CURL_ALLOWED_EXTENSIONS": ".tif"}
    with rasterio.Env(**env):
        sources = [rasterio.open("/vsicurl/" + signed(i["assets"]["image"]["href"])) for i in items]
        mosaic, transform = merge(sources, bounds=BOUNDS, res=1.0, resampling=Resampling.average, nodata=0)
        profile = sources[0].profile
        for s in sources:
            s.close()
    profile.update(driver="GTiff", height=mosaic.shape[1], width=mosaic.shape[2], transform=transform,
                   count=mosaic.shape[0], compress="deflate", tiled=True, blockxsize=512, blockysize=512)
    with rasterio.open(cached, "w", **profile) as dst:
        dst.write(mosaic)
    (RAW / "lamar_naip_scenes.json").write_text(json.dumps([i["id"] for i in items], indent=2))
    return cached


def slope_degrees(size):
    meta = json.loads((TERRAIN / "terrain.json").read_text())
    n = meta["resolution"]
    raw = np.frombuffer((TERRAIN / "height.r16").read_bytes(), dtype="<u2").reshape(n, n)
    h = meta["minHeight"] + raw.astype(np.float64) / 65535 * (meta["maxHeight"] - meta["minHeight"])
    h = np.asarray(Image.fromarray(h.astype(np.float32), "F").resize((size, size), Image.BILINEAR), dtype=np.float64)
    cell = meta["sizeMeters"] / size
    gy, gx = np.gradient(h, cell)
    return np.degrees(np.arctan(np.hypot(gx, gy)))


def classify(bands, slope):
    r, g, b, nir = (bands[i].astype(np.float64) for i in range(4))
    ndvi = (nir - r) / np.maximum(nir + r, 1)
    brightness = (r + g + b) / 3
    # Local texture separates tree crowns (rough) from meadow (smooth) at similar NDVI.
    texture = ndimage.generic_filter(brightness, np.std, size=5, mode="nearest") if brightness.size < 2_000_000 else \
        np.sqrt(np.maximum(ndimage.uniform_filter(brightness ** 2, 5) - ndimage.uniform_filter(brightness, 5) ** 2, 0))

    cls = np.full(r.shape, DRY_MEADOW, dtype=np.uint8)
    cls[ndimage.gaussian_filter(ndvi, 3.0) > GREEN_NDVI] = GREEN_MEADOW
    canopy = (ndvi > 0.28) & (brightness < 95) & (texture > 7)
    cls[canopy] = TREE_CANOPY
    # Ground under and between trees: dark, vegetated but smooth.
    forest_floor = ndimage.binary_dilation(canopy, iterations=3) & ~canopy
    cls[forest_floor] = FOREST_FLOOR
    cls[(slope > 35) & (ndvi < 0.2)] = ROCK
    cls[(ndvi < 0.05) & (brightness > 150)] = GRAVEL
    cls[(ndvi < -0.02) & (brightness < 90) & (slope < 5)] = WATER
    return cls, ndvi


def splat_weights(cls, size, layers=5):
    """Per-layer weights for the Unity terrain, packed four layers per RGBA image."""
    layer = np.array(LAYER_OF_CLASS, dtype=np.uint8)[cls]
    weights = np.stack([(layer == k).astype(np.float32) for k in range(layers)], axis=-1)
    # Soften edges so texture transitions blend over a few metres instead of per pixel.
    weights = np.stack([ndimage.gaussian_filter(weights[..., k], 2.0) for k in range(layers)], axis=-1)
    weights /= np.maximum(weights.sum(axis=-1, keepdims=True), 1e-6)
    images = []
    for first in range(0, layers, 4):
        chunk = np.zeros(weights.shape[:2] + (4,), dtype=np.float32)
        part = weights[..., first:first + 4]
        chunk[..., :part.shape[-1]] = part
        # Resize each channel on its own: Pillow premultiplies RGBA by alpha when resizing,
        # which would wipe the first three layers wherever the fourth has zero weight.
        channels = [Image.fromarray(np.clip(chunk[..., k] * 255 + 0.5, 0, 255).astype(np.uint8), "L")
                    .resize((size, size), Image.BILINEAR) for k in range(4)]
        images.append(Image.merge("RGBA", channels))
    return images


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--splat", type=int, default=2048, help="splat map resolution")
    args = ap.parse_args()

    with rasterio.open(fetch_naip()) as ds:
        bands = ds.read()
    size = bands.shape[1]
    slope = slope_degrees(size)
    cls, ndvi = classify(bands, slope)

    TERRAIN.mkdir(parents=True, exist_ok=True)
    for i, img in enumerate(splat_weights(cls, args.splat)):
        img.save(TERRAIN / f"splat_{i}.png")
    Image.fromarray(cls).save(TERRAIN / "landcover.png")

    counts = {CLASS_NAMES[k]: round(float((cls == k).mean()) * 100, 1) for k in range(len(CLASS_NAMES))}
    meta = {
        "source": "USDA NAIP via Microsoft Planetary Computer (public domain)",
        "scenes": json.loads((RAW / "lamar_naip_scenes.json").read_text()),
        "resolutionMeters": 1.0,
        "classes": {str(k): n for k, n in enumerate(CLASS_NAMES)},
        "splatLayers": CLASS_NAMES[:5],
        "splatFormat": "splat_0.png RGBA = layers 0-3, splat_1.png R = layer 4; weights sum to 1",
        "coveragePercent": counts,
    }
    (TERRAIN / "landcover.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")

    DOCS_IMG.mkdir(parents=True, exist_ok=True)
    rgb = np.clip(np.stack([bands[0], bands[1], bands[2]], -1).astype(np.float64) * 1.1, 0, 255).astype(np.uint8)
    Image.fromarray(rgb).resize((1024, 1024), Image.LANCZOS).save(DOCS_IMG / "lamar-naip.jpg", quality=88)
    palette = np.array(CLASS_COLOURS, dtype=np.uint8)
    Image.fromarray(palette[cls]).resize((1024, 1024), Image.NEAREST).save(DOCS_IMG / "lamar-landcover.png")
    print(json.dumps(counts, indent=2))


if __name__ == "__main__":
    main()
