"""Build the Lamar Valley terrain from USGS 3DEP 1 m lidar.

Steps:
  1. Ask The National Map which 1 m DEM tiles cover the study area.
  2. Read only the needed window from those cloud-optimised GeoTIFFs and mosaic it
     at 1 m (cached in data/raw so later runs work offline).
  3. Carve river and creek channels into it when tools/water/build_water.py has written
     their depth (data/raw/lamar_channel_depth_1m.tif); that script reruns this one.
  4. Resample to a Unity heightmap (2^n + 1 samples per side) and write it as
     16-bit little-endian RAW together with a JSON description of its scale.
  5. Write a slope raster for the simulation and a shaded preview for docs.

Usage:  python tools/terrain/build_terrain.py [--resolution 2049]
Requires: rasterio, numpy, pillow
"""
import argparse
import json
import math
import urllib.parse
import urllib.request
from pathlib import Path

import numpy as np
import rasterio
from PIL import Image
from rasterio.enums import Resampling
from rasterio.merge import merge
from rasterio.warp import transform_bounds

ROOT = Path(__file__).resolve().parents[2]
RAW = ROOT / "data" / "raw"
OUT = ROOT / "unity" / "Assets" / "EvoSim" / "Terrain" / "LamarValley"
DOCS_IMG = ROOT / "docs" / "img"

# Study area: 5 x 5 km square on the Lamar Valley floor, from Lamar Buffalo Ranch
# south-east towards the Soda Butte Creek confluence. NAD83 / UTM zone 12N.
CRS = "EPSG:26912"
LEFT, TOP, SIZE_M = 558_994.0, 4_973_006.0, 5_000.0
BOUNDS = (LEFT, TOP - SIZE_M, LEFT + SIZE_M, TOP)
DEFAULT_RESOLUTION = 2049
CHANNEL_DEPTH = RAW / "lamar_channel_depth_1m.tif"
DATASET = "Digital Elevation Model (DEM) 1 meter"
PROJECT = "WY_YellowstoneNP_2020_D20"


def find_tiles():
    west, south, east, north = transform_bounds(CRS, "EPSG:4326", *BOUNDS)
    query = urllib.parse.urlencode({
        "datasets": DATASET,
        "bbox": f"{west},{south},{east},{north}",
        "prodFormats": "GeoTIFF",
        "max": 50,
    })
    with urllib.request.urlopen(f"https://tnmaccess.nationalmap.gov/api/v1/products?{query}", timeout=60) as r:
        items = json.load(r)["items"]
    urls = sorted(i["downloadURL"] for i in items if PROJECT in i["downloadURL"])
    if not urls:
        raise SystemExit("No 3DEP tiles from the Yellowstone 2020 survey cover the study area")
    return urls


def fetch_dem():
    cached = RAW / "lamar_dem_1m.tif"
    if cached.exists():
        return cached
    RAW.mkdir(parents=True, exist_ok=True)
    urls = find_tiles()
    print("tiles:", *urls, sep="\n  ")
    env = {"GDAL_DISABLE_READDIR_ON_OPEN": "EMPTY_DIR", "CPL_VSIL_CURL_ALLOWED_EXTENSIONS": ".tif"}
    with rasterio.Env(**env):
        sources = [rasterio.open("/vsicurl/" + u) for u in urls]
        mosaic, transform = merge(sources, bounds=BOUNDS, res=1.0, resampling=Resampling.bilinear, nodata=-999999.0)
        profile = sources[0].profile
        for s in sources:
            s.close()
    profile.update(driver="GTiff", height=mosaic.shape[1], width=mosaic.shape[2], transform=transform,
                   count=1, dtype="float32", compress="deflate", tiled=True, blockxsize=512, blockysize=512)
    with rasterio.open(cached, "w", **profile) as dst:
        dst.write(mosaic[0].astype(np.float32), 1)
    return cached


def resample(dem, n):
    img = Image.fromarray(dem.astype(np.float32), mode="F")
    return np.asarray(img.resize((n, n), Image.BICUBIC), dtype=np.float64)


def shaded(h, cell):
    gy, gx = np.gradient(h, cell)
    slope = np.arctan(np.hypot(gx, gy))
    aspect = np.arctan2(-gx, gy)
    az, alt = math.radians(315), math.radians(40)
    shade = np.clip(np.sin(alt) * np.cos(slope) + np.cos(alt) * np.sin(slope) * np.cos(az - aspect), 0, 1)
    t = (h - h.min()) / (h.max() - h.min())
    stops = np.array([[0.0, 88, 118, 68], [0.35, 138, 150, 92], [0.7, 168, 150, 120], [1.0, 240, 238, 232]])
    rgb = np.stack([np.interp(t, stops[:, 0], stops[:, i]) for i in (1, 2, 3)], -1)
    return Image.fromarray(np.clip(rgb * (0.4 + 0.6 * shade[..., None]), 0, 255).astype(np.uint8)), np.degrees(slope)


def build(n):
    if n - 1 & (n - 2):
        raise SystemExit("resolution must be 2^n + 1, e.g. 1025, 2049, 4097")

    with rasterio.open(fetch_dem()) as ds:
        dem = ds.read(1).astype(np.float64)
        nodata = ds.nodata
    if nodata is not None and (dem == nodata).any():
        raise SystemExit(f"{int((dem == nodata).sum())} cells have no data inside the study area")
    carved = CHANNEL_DEPTH.exists()
    if carved:
        with rasterio.open(CHANNEL_DEPTH) as ds:
            dem -= ds.read(1).astype(np.float64)

    h = resample(dem, n)
    lo, hi = float(h.min()), float(h.max())
    cell = SIZE_M / (n - 1)

    OUT.mkdir(parents=True, exist_ok=True)
    norm = np.round((h - lo) / (hi - lo) * 65535).astype("<u2")
    (OUT / "height.r16").write_bytes(norm.tobytes())

    preview, slope = shaded(h, cell)
    slope8 = np.clip(slope / 90 * 255, 0, 255).astype(np.uint8)
    Image.fromarray(slope8).save(OUT / "slope.png")

    meta = {
        "name": "Lamar Valley, Yellowstone National Park",
        "crs": CRS,
        "bounds": {"left": BOUNDS[0], "bottom": BOUNDS[1], "right": BOUNDS[2], "top": BOUNDS[3]},
        "sizeMeters": SIZE_M,
        "resolution": n,
        "cellMeters": cell,
        "minHeight": lo,
        "maxHeight": hi,
        "heightFormat": "uint16 little-endian, row 0 = north edge, normalised between minHeight and maxHeight",
        "slopeFormat": "8-bit PNG, value / 255 * 90 = degrees",
        "source": "USGS 3DEP 1 m DEM, " + PROJECT + " (public domain)",
        "channelsCarved": carved,
    }
    (OUT / "terrain.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")

    DOCS_IMG.mkdir(parents=True, exist_ok=True)
    preview.resize((1024, 1024), Image.LANCZOS).save(DOCS_IMG / "lamar-terrain.png")
    print(json.dumps({k: meta[k] for k in ("resolution", "cellMeters", "minHeight", "maxHeight")}, indent=2))
    print(f"gentle (<10 deg) {float((slope < 10).mean()) * 100:.1f}%  steep (>30 deg) {float((slope > 30).mean()) * 100:.1f}%")
    print("channels carved" if carved else "channels not carved (run tools/water/build_water.py)")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--resolution", type=int, default=DEFAULT_RESOLUTION, help="heightmap samples per side (2^n + 1)")
    build(ap.parse_args().resolution)


if __name__ == "__main__":
    main()
