"""Download Poly Haven (CC0) ground textures and pack them for Unity terrain layers.

For each texture this writes, under unity/Assets/EvoSim/Art/Ground/<id>/:
  albedo.jpg   colour
  normal.jpg   OpenGL-convention normal map (what Unity expects)
  mask.png     Unity terrain mask map: R metallic (0), G ambient occlusion,
               B height, A smoothness (1 - roughness)
and records them in unity/Assets/EvoSim/Art/Ground/ground_textures.json, which the
Unity terrain builder reads.

Usage:  python tools/textures/fetch_ground_textures.py [--res 2k]
"""
import argparse
import io
import json
import urllib.request
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "unity" / "Assets" / "EvoSim" / "Art" / "Ground"
HEADERS = {"User-Agent": "EvoSim/0.1 (github.com/FARADTechnologies/EvoSim)"}

# Terrain layer order must match tools/imagery/build_landcover.py (splat channels).
# (layer, Poly Haven id, tile size in metres, albedo tint). The tint brings each texture
# towards the brightness and hue the NAIP imagery shows from above: the meadow textures
# are more orange than Lamar's grassland (green/red 0.85 against 1.05 on dry meadow), so
# their hue is moved towards the imagery's, and dry meadow is darkened because it read as
# pale sand under the valley's sun and haze; the pine-needle litter reads orange from a
# distance without darkening.
LAYERS = [
    ("dry meadow", "withered_grass", 4.0, [0.46, 0.60, 0.46]),
    ("green meadow", "grass_ground", 4.0, [0.78, 0.94, 1.0]),
    ("forest floor", "forest_leaves_04", 3.0, [0.45, 0.47, 0.38]),
    ("rock", "rock_face_03", 8.0, [0.85, 0.85, 0.85]),
    ("gravel", "floor_pebbles_01", 3.0, [0.95, 0.95, 0.95]),
]


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=120).read()


def image(files, key, res, fmt):
    entry = files[key][res][fmt]
    return Image.open(io.BytesIO(get(entry["url"])))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--res", default="2k", choices=["1k", "2k", "4k"])
    args = ap.parse_args()
    records = []
    for layer, asset, tile, tint in LAYERS:
        info = json.loads(get(f"https://api.polyhaven.com/info/{asset}"))
        files = json.loads(get(f"https://api.polyhaven.com/files/{asset}"))
        dest = OUT / asset
        dest.mkdir(parents=True, exist_ok=True)

        image(files, "Diffuse", args.res, "jpg").convert("RGB").save(dest / "albedo.jpg", quality=92)
        image(files, "nor_gl", args.res, "jpg").convert("RGB").save(dest / "normal.jpg", quality=95)

        rough = np.asarray(image(files, "Rough", args.res, "jpg").convert("L"), dtype=np.float32) / 255
        size = rough.shape
        ao = np.asarray(image(files, "AO", args.res, "jpg").convert("L").resize(size[::-1]), dtype=np.float32) / 255 \
            if "AO" in files else np.ones(size, np.float32)
        disp = np.asarray(image(files, "Displacement", args.res, "png").convert("L").resize(size[::-1]), dtype=np.float32) / 255 \
            if "Displacement" in files else np.full(size, 0.5, np.float32)
        mask = np.stack([np.zeros(size, np.float32), ao, disp, 1 - rough], axis=-1)
        Image.fromarray((mask * 255 + 0.5).astype(np.uint8), "RGBA").save(dest / "mask.png", optimize=True)

        authors = ", ".join(f"{name} ({role})" for name, role in info.get("authors", {}).items())
        records.append({"layer": layer, "asset": asset, "name": info["name"], "authors": authors,
                        "url": f"https://polyhaven.com/a/{asset}", "licence": "CC0", "tileMeters": tile, "tint": tint,
                        "resolution": args.res})
        print(f"{layer:14s} {asset:20s} {authors}")

    (OUT / "ground_textures.json").write_text(json.dumps(records, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
