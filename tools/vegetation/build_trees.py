"""Turn Poly Haven (CC0) trees into Unity-ready LOD models, textures and billboards.

Steps for each tree in TREES:
  1. Download the .blend and its textures from Poly Haven into data/raw/models (cached).
  2. Run blender_tree_lods.py in background Blender: it builds LOD0/LOD1 from the lightest
     Poly Haven LOD, renders the billboard views and exports one FBX per variant.
  3. Pack textures for URP Lit (albedo with alpha, OpenGL normals, metallic/smoothness
     mask with occlusion in G) and assemble each variant's billboard atlas from the renders.
  4. Write everything to unity/Assets/EvoSim/Art/Vegetation/<Name>/ plus vegetation.json,
     which the Unity vegetation builder reads.

Usage:  python tools/vegetation/build_trees.py [--blender PATH] [--skip-blender]
Requires: numpy, pillow, scipy, OpenEXR; Blender 4.2 or newer
"""
import argparse
import http.client
import json
import subprocess
import urllib.request
from pathlib import Path

import numpy as np
import OpenEXR
from PIL import Image
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[2]
RAW = ROOT / "data" / "raw"
OUT = ROOT / "unity" / "Assets" / "EvoSim" / "Art" / "Vegetation"
HEADERS = {"User-Agent": "EvoSim/0.1 (github.com/FARADTechnologies/EvoSim)"}
DEFAULT_BLENDER = Path("C:/Program Files/Blender Foundation/Blender 5.1/blender.exe")
BILLBOARD_FACING = 0.35  # how far billboard normals face the viewer at the crown centre
FOLIAGE_UP = 0.5         # upward lean of foliage normals, as in blender_tree_lods.py

# Reduction per LOD: fraction of needle cards kept (and how much the kept ones grow),
# decimation ratio of bark, trunk and dead branches (0 drops them), and the share of
# branch triangles kept when the smallest branchlets are pruned first.
TREES = [
    {
        "asset": "fir_tree_01", "name": "FirTree01", "variants": ["a", "b", "c"],
        "source_lod": "LOD2",
        "lod0": {"twig": 0.75, "twig_scale": 1.12, "bark": 0.35, "trunk": 0.25, "dead": 0.5},
        "lod1": {"twig": 0.22, "twig_scale": 2.0, "bark": 0.5, "bark_prune": 0.3, "trunk": 0.06, "dead": 0.0},
        "billboard": {"source_lod": "LOD1", "atlas": [1024, 1024], "samples": 64, "ao_distance": 1.5},
        # Share of screen height at which each LOD hands over to the next (Unity LOD group).
        "lodScreenHeights": [0.45, 0.15, 0.002],
        # Darkening of the billboard albedo by the rendered occlusion, then overall, to
        # match the self-shadowing the mesh LODs get from real-time shadows (measured on
        # captures: billboards came out 15 % brighter than LOD1 before the overall factor).
        "billboardOcclusion": 0.3,
        "billboardBrightness": 0.8,
        "twigShading": (0.8, 0.2),  # needle albedo: darkening, green mix (see pack_twig)
        # Scale on the needles' photographed smoothness: thin needles facing every way
        # reflected the sky and read pale blue-white at full smoothness.
        "twigSmoothness": 0.5,
    },
    {
        # Lodgepole pine stand-in for the higher slopes. Its needles are modelled as strands
        # (about 31 triangles per tuft, 270-420k per tree even at Poly Haven's LOD2), so far
        # fewer, larger tufts are kept. Decimating the tufts instead slid the strands' UVs
        # off the needles in the texture and turned them cream-white.
        "asset": "pine_tree_01", "name": "PineTree01", "variants": ["a", "b", "c"],
        "source_lod": "LOD2",
        "lod0": {"twig": 0.1, "twig_scale": 1.9, "bark": 0.35, "trunk": 0.25, "dead": 0.5},
        "lod1": {"twig": 0.025, "twig_scale": 3.2, "bark": 0.5, "bark_prune": 0.3, "trunk": 0.06, "dead": 0.0},
        "billboard": {"source_lod": "LOD2", "atlas": [1024, 1024], "samples": 64, "ao_distance": 1.5},
        "lodScreenHeights": [0.45, 0.15, 0.002],
        "billboardOcclusion": 0.3,
        "billboardBrightness": 0.8,
        "twigShading": (1.0, 0.0),
        # The source's needles are a pale olive (sRGB 96, 88, 65 on average) that read cream
        # in the valley's sun; lodgepole needles are yellow-green to dark green.
        "twigTint": (0.7, 0.95, 0.55),
        "twigSmoothness": 0.2,
        "barkTiling": [1.2, 0.1],  # the pine's bark material scales its UVs by this
    },
]


def get(url):
    return urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=300).read()


def download(url, path, attempts=8):
    """Stream a file to disk, resuming with an HTTP range request when the connection
    drops; the larger Poly Haven trees are several hundred megabytes."""
    part = path.with_name(path.name + ".part")
    path.parent.mkdir(parents=True, exist_ok=True)
    for attempt in range(attempts):
        done = part.stat().st_size if part.exists() else 0
        headers = dict(HEADERS, Range=f"bytes={done}-") if done else HEADERS
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=120) as response:
                if done and response.status != 206:  # server ignored the range: start over
                    done = 0
                with part.open("ab" if done else "wb") as out:
                    while chunk := response.read(1 << 20):
                        out.write(chunk)
            part.replace(path)
            return
        except (OSError, http.client.HTTPException) as error:
            print(f"  download interrupted ({error}); retrying", flush=True)
    raise SystemExit(f"could not download {url}")


def fetch(asset):
    """The 1k .blend with its textures, laid out the way the .blend references them."""
    dest = RAW / "models"
    blend = dest / f"{asset}_1k.blend"
    files = json.loads(get(f"https://api.polyhaven.com/files/{asset}"))["blend"]["1k"]["blend"]
    if not blend.exists():
        print("downloading", files["url"], flush=True)
        download(files["url"], blend)
    for rel, entry in files.get("include", {}).items():
        path = dest / rel
        if not path.exists():
            download(entry["url"], path)
    info = json.loads(get(f"https://api.polyhaven.com/info/{asset}"))
    return blend, info


def run_blender(blender, blend, tree, work):
    job = {
        "prefix": tree["asset"], "variants": tree["variants"], "out_dir": work.as_posix(), "seed": 20260927,
        "source_lod": tree["source_lod"], "lod0": tree["lod0"], "lod1": tree["lod1"], "billboard": tree["billboard"],
    }
    job_path = work / "job.json"
    job_path.write_text(json.dumps(job, indent=2), encoding="utf-8")
    script = Path(__file__).with_name("blender_tree_lods.py")
    proc = subprocess.run([str(blender), "-b", str(blend), "--python-exit-code", "1", "--python", str(script), "--", str(job_path)],
                          capture_output=True, text=True, encoding="utf-8", errors="replace")
    for line in proc.stdout.splitlines():
        if line.startswith("TREE") or "Error" in line:
            print(" ", line)
    if proc.returncode != 0:
        print(proc.stdout[-3000:], proc.stderr[-3000:])
        raise SystemExit("Blender failed")


# --- textures ------------------------------------------------------------------------

def load(path, mode):
    image = Image.open(path)
    if image.mode.startswith("I;16") and mode == "L":  # roughness maps are 16-bit grey
        return np.asarray(image, dtype=np.float32) / 65535
    return np.asarray(image.convert(mode), dtype=np.float32) / 255


def to_linear(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def to_srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)


def save(array, path, mode):
    Image.fromarray((np.clip(array, 0, 1) * 255 + 0.5).astype(np.uint8), mode).save(path, optimize=True)


def mask_map(rough, ao=None):
    """URP Lit metallic map: R metallic, A smoothness; G doubles as the occlusion map."""
    ao = np.ones_like(rough) if ao is None else ao
    return np.stack([np.zeros_like(rough), ao, np.zeros_like(rough), 1 - rough], axis=-1)


def pack_surface(tex, key, dest):
    """Opaque surface (bark, trunk): albedo, normal and mask next to each other."""
    Image.open(tex / f"{key}_diff_1k.png").convert("RGB").save(dest / f"{key}_albedo.jpg", quality=92)
    Image.open(tex / f"{key}_nor_gl_1k.png").convert("RGB").save(dest / f"{key}_normal.jpg", quality=95)
    save(mask_map(load(tex / f"{key}_rough_1k.png", "L")), dest / f"{key}_mask.png", "RGBA")


def pack_twig(tex, prefix, dest, darken, green_mix, tint=(1.0, 1.0, 1.0)):
    """Needle albedo as the .blend shades it. The fir's material darkens the texture to
    80 % and multiplies a dark green into the parts the twig mask marks (baked here as
    its average, green_mix 0.2); the pine's uses the texture as it is. `tint` then
    multiplies the linear colour."""
    diff = to_linear(load(tex / f"{prefix}_twig_diff_1k.png", "RGB"))
    alpha = load(tex / f"{prefix}_twig_alpha_1k.png", "L")
    mask = load(tex / f"{prefix}_twig_mask_1k.png", "L")[..., None]
    green = np.array([0.086, 0.138, 0.026], np.float32)
    colour = diff * darken * (1 - green_mix * mask * (1 - green)) * np.array(tint, np.float32)
    save(np.dstack([to_srgb(colour), alpha]), dest / "twig_albedo.png", "RGBA")
    Image.open(tex / f"{prefix}_twig_nor_gl_1k.png").convert("RGB").save(dest / "twig_normal.png", optimize=True)
    save(mask_map(load(tex / f"{prefix}_twig_rough_1k.png", "L")), dest / "twig_mask.png", "RGBA")


def read_exr(path):
    """Passes of a Blender multilayer EXR. OpenEXR groups RGB(A) channels into one array,
    older writers keep them as separate channels."""
    with OpenEXR.File(str(path)) as f:
        channels = {k.split(".", 1)[1]: np.asarray(v.pixels, np.float32) for k, v in f.parts[0].channels.items()}

    def rgb(name, suffixes):
        if name in channels:
            return channels[name]
        return np.stack([channels[f"{name}.{s}"] for s in suffixes], -1)

    return {
        "alpha": rgb("Combined", "RGBA")[..., 3],
        "albedo": rgb("Diffuse Color", "RGB")[..., :3],
        "ao": rgb("Ambient Occlusion", "RGB")[..., 0],
    }


def dilate(values, known):
    """Copy the nearest known texel into the rest, so mipmaps do not bleed in black."""
    if not known.any():
        return values
    _, (iy, ix) = ndimage.distance_transform_edt(~known, return_indices=True)
    return values[iy, ix]


def crown_normals(alpha):
    """Tangent-space normals of a rounded crown for one billboard view.

    Rendered normals are no use here: Cycles turns every card it sees from behind towards
    the camera, so they come out scrambled. Instead each row gets the normal of a crown as
    wide as the needles in that row: sideways at the edges, facing the viewer in the
    middle, and tilted up like the mesh LODs' foliage normals. Only a small part faces the
    viewer, because the quads are seen from both sides and URP does not flip back-face
    normals; mostly in-plane normals light the same from either side.
    """
    h, w = alpha.shape
    solid = alpha > 0.3
    centre = (w - 1) / 2
    cols = np.arange(w, dtype=np.float32) - centre
    half = np.where(solid, np.abs(cols)[None, :], 0).max(axis=1)
    half = ndimage.uniform_filter1d(np.maximum(half, 0.02 * w), size=max(3, h // 40))
    x = np.clip(cols[None, :] / half[:, None], -1, 1)
    facing = BILLBOARD_FACING * np.sqrt(1 - x ** 2)
    n = np.stack([x, np.full_like(x, FOLIAGE_UP), facing + 0.1], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True)


def pack_billboard(report, occlusion, brightness, dest, name, tint=(1.0, 1.0, 1.0)):
    bb = report["billboard"]
    aw, ah = bb["atlas"]
    albedo = np.zeros((ah, aw, 4), np.float32)
    normal = np.zeros((ah, aw, 3), np.float32)
    for view, path in bb["renders"].items():
        r = read_exr(path)
        a = np.clip(r["alpha"], 0, 1)
        colour = r["albedo"] / np.maximum(a[..., None], 1e-4)
        colour *= brightness * (1 - occlusion + occlusion * np.clip(r["ao"] / np.maximum(a, 1e-4), 0, 1))[..., None]
        colour *= np.array(tint, np.float32)
        colour = dilate(colour, a > 0.02)
        u0, u1, v0, v1 = bb["cells"][view]
        x0, y0 = round(u0 * aw), round((1 - v1) * ah)
        h, w = a.shape
        albedo[y0:y0 + h, x0:x0 + w] = np.dstack([to_srgb(colour), a])
        normal[y0:y0 + h, x0:x0 + w] = crown_normals(a) * 0.5 + 0.5
    save(albedo, dest / f"{name}_billboard_albedo.png", "RGBA")
    save(normal, dest / f"{name}_billboard_normal.png", "RGB")


def copy_fbx(src, dest):
    """Copy an FBX, replacing the repository's absolute path in its metadata.

    Blender records where the .blend and the FBX were written. Swapping the machine-specific
    prefix for "./././..." of the same byte length keeps every length field in the binary
    file valid and leaves a path relative to the repository.
    """
    data = src.read_bytes()
    for root in {str(ROOT), ROOT.as_posix()}:
        sep = "\\" if "\\" in root else "/"
        for drive in {root[0].lower(), root[0].upper()}:
            prefix = (drive + root[1:] + sep).encode()
            neutral = b"./" * (len(prefix) // 2) + b"/" * (len(prefix) % 2)
            data = data.replace(prefix, neutral)
    dest.write_bytes(data)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--blender", type=Path, default=DEFAULT_BLENDER)
    ap.add_argument("--skip-blender", action="store_true", help="reuse the last Blender output")
    args = ap.parse_args()

    manifest = []
    for tree in TREES:
        blend, info = fetch(tree["asset"])
        work = RAW / "vegetation" / tree["asset"]
        work.mkdir(parents=True, exist_ok=True)
        if not args.skip_blender:
            run_blender(args.blender, blend, tree, work)

        dest = OUT / tree["name"]
        dest.mkdir(parents=True, exist_ok=True)
        tex = blend.parent / "textures"
        prefix = tree["asset"]
        pack_surface(tex, f"{prefix}_bark", dest)
        pack_twig(tex, prefix, dest, *tree["twigShading"], tree.get("twigTint", (1.0, 1.0, 1.0)))
        variants = []
        for v in tree["variants"]:
            name = f"{prefix}_{v}"
            pack_surface(tex, f"{prefix}_trunk_{v}", dest)
            report = json.loads((work / f"{name}.json").read_text(encoding="utf-8"))
            pack_billboard(report, tree["billboardOcclusion"], tree["billboardBrightness"], dest, name,
                           tree.get("twigTint", (1.0, 1.0, 1.0)))
            copy_fbx(work / f"{name}.fbx", dest / f"{name}.fbx")
            variants.append({"name": name, "height": round(report["billboard"]["height"], 2),
                             "radius": round(report["billboard"]["radius"], 2), "triangles": report["triangles"]})
            print(f"{name}: triangles per LOD {report['triangles']}")

        authors = ", ".join(f"{n} ({role})" for n, role in info.get("authors", {}).items())
        manifest.append({
            "name": tree["name"], "asset": prefix, "title": info["name"], "authors": authors,
            "url": f"https://polyhaven.com/a/{prefix}", "licence": "CC0",
            "lodScreenHeights": tree["lodScreenHeights"], "variants": variants,
            # Blender material name -> texture set; alpha-clipped sets render both faces.
            "materials": [
                {"name": f"{prefix}_bark", "textures": f"{prefix}_bark", "cutout": False, "tiling": tree.get("barkTiling", [1.0, 1.0])},
                {"name": f"{prefix}_dead_branches", "textures": f"{prefix}_bark", "cutout": False},
                {"name": f"{prefix}_twig", "textures": "twig", "cutout": True, "smoothness": tree["twigSmoothness"]},
                *[{"name": f"{prefix}_trunk_{v}", "textures": f"{prefix}_trunk_{v}", "cutout": False} for v in tree["variants"]],
                *[{"name": f"{prefix}_{v}_billboard", "textures": f"{prefix}_{v}_billboard", "cutout": True} for v in tree["variants"]],
            ],
        })

    (OUT / "vegetation.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
