"""Rivers, creeks and ponds of the study area, for the simulation and the rendered scene.

Steps:
  1. Download the USGS National Hydrography Dataset (high resolution) flowlines, river
     areas and waterbodies inside the study area from The National Map's NHD service
     (public domain), cached in data/raw.
  2. Build a 1 m water mask: perennial streams buffered to their width, river areas and
     ponds, plus NAIP water pixels near them (the braided Lamar has moved since the NHD
     lines were drawn). Intermittent streams are left out; they are dry by summer.
  3. Write
       * Terrain/LamarValley/water.bytes + water.json: walking distance to the nearest
         drinkable water on a 5 m grid, which the thirst behaviour follows downhill,
       * Terrain/LamarValley/water_surface.obj: the water surface as a mesh at the lidar
         surface height (3DEP DEMs are hydro-flattened), which Unity imports as is,
       * data/raw/lamar_channel_depth_1m.tif: how deep to carve each channel into the
         terrain; tools/terrain/build_terrain.py applies it, and this script reruns it,
       * Art/Water/water_normal.png: a tileable ripple normal map for the water material,
         made from band-limited noise,
       * docs/img/lamar-water.png: a preview.

Usage:  python tools/water/build_water.py
Requires: rasterio, numpy, pillow, scipy (and the cached DEM and NAIP mosaics)
"""
import json
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

import numpy as np
import rasterio
from PIL import Image
from rasterio import features
from rasterio.transform import from_origin
from scipy import ndimage, sparse
from scipy.sparse import csgraph

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "terrain"))
import build_terrain  # noqa: E402

RAW = ROOT / "data" / "raw"
TERRAIN = ROOT / "unity" / "Assets" / "EvoSim" / "Terrain" / "LamarValley"
ART = ROOT / "unity" / "Assets" / "EvoSim" / "Art" / "Water"
DOCS_IMG = ROOT / "docs" / "img"
HEADERS = {"User-Agent": "EvoSim/0.1 (github.com/FARADTechnologies/EvoSim)"}

NHD = "https://hydro.nationalmap.gov/arcgis/rest/services/nhd/MapServer"
LAYERS = {"flowlines": 6, "areas": 9, "waterbodies": 12}
LEFT, TOP, SIZE = build_terrain.LEFT, build_terrain.TOP, int(build_terrain.SIZE_M)
TRANSFORM = from_origin(LEFT, TOP, 1.0, 1.0)

# NHD feature codes: 46006 perennial stream, 46003 intermittent, 55800 artificial path
# (the line through a river area), 33400 connector.
DRINKABLE_FCODES = {46006, 55800, 33400}
# Waterbody types kept as open water: 390 lake/pond, 436 reservoir. Swamp/marsh (466) is
# wet meadow most of the summer, not open water.
OPEN_WATER_FTYPES = {390, 436}
# Wetted width (m) by stream name, estimated from the NAIP imagery; others are small creeks.
WIDTH_M = {"Lamar River": 18.0, "Soda Butte Creek": 10.0}
CREEK_WIDTH_M = 2.5
# Channel depth carved below the lidar surface at the middle of the channel (m).
DEPTH_M = {"Lamar River": 1.0, "Soda Butte Creek": 0.6}
CREEK_DEPTH_M = 0.3
NAIP_SEARCH_M = 40       # NAIP water further than this from any NHD feature is a shadow
SURFACE_OFFSET_M = 0.08  # water surface sits this far below the uncarved lidar surface
DISTANCE_CELL_M = 5
MAX_WALK_SLOPE_DEG = 38.0       # a little under the elk's 40 degree limit
UNREACHABLE_PENALTY_M = 5000.0
DISTANCE_UNIT_M = 0.25
MESH_CELL_M = 2
MESH_MIN_WIDTH_M = 6
MESH_MIN_AREA_M2 = 300


def fetch_layer(name, layer):
    cached = RAW / f"nhd_{name}.geojson"
    if cached.exists():
        return json.loads(cached.read_text(encoding="utf-8"))
    q = {"where": "1=1", "geometry": f"{LEFT},{TOP - SIZE},{LEFT + SIZE},{TOP}", "geometryType": "esriGeometryEnvelope",
         "inSR": "26912", "outSR": "26912", "spatialRel": "esriSpatialRelIntersects", "outFields": "*",
         "returnGeometry": "true", "f": "geojson"}
    url = f"{NHD}/{layer}/query?" + urllib.parse.urlencode(q)
    for attempt in range(5):
        try:
            data = json.load(urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=300))
            break
        except OSError as error:  # the service is slow and drops connections now and then
            print(f"  NHD {name}: {error}; retrying", flush=True)
            time.sleep(10)
    else:
        raise SystemExit(f"could not download NHD {name}")
    RAW.mkdir(parents=True, exist_ok=True)
    cached.write_text(json.dumps(data), encoding="utf-8")
    return data


def prop(feature, key):
    props = {k.lower(): v for k, v in feature["properties"].items()}
    return props.get(key)


def burn(shapes, all_touched=False):
    shapes = [s for s in shapes if s[0]]
    if not shapes:
        return np.zeros((SIZE, SIZE), np.uint8)
    return features.rasterize(shapes, out_shape=(SIZE, SIZE), transform=TRANSFORM, fill=0,
                              all_touched=all_touched, dtype=np.uint8)


def stream_masks(flowlines):
    """Each drinkable stream burned at its width, and the channel depth to carve."""
    water = np.zeros((SIZE, SIZE), bool)
    depth = np.zeros((SIZE, SIZE), np.float32)
    groups = {}
    for f in flowlines["features"]:
        if prop(f, "fcode") not in DRINKABLE_FCODES:
            continue
        name = prop(f, "gnis_name") or ""
        groups.setdefault(name, []).append(f["geometry"])
    for name, geoms in groups.items():
        centre = burn([(g, 1) for g in geoms], all_touched=True).astype(bool)
        dist = ndimage.distance_transform_edt(~centre)
        half = WIDTH_M.get(name, CREEK_WIDTH_M) / 2
        inside = dist <= half
        water |= inside
        # Deepest on the centreline, rising to the banks.
        d = DEPTH_M.get(name, CREEK_DEPTH_M) * np.sqrt(np.clip(1 - dist / max(half, 1.0), 0, 1))
        depth = np.maximum(depth, np.where(inside, d, 0).astype(np.float32))
        print(f"  {name or 'unnamed perennial streams':28s} {len(geoms):3d} lines, {inside.sum() / 1e4:6.2f} ha")
    return water, depth


def build_mask(flowlines, areas, waterbodies):
    water, depth = stream_masks(flowlines)
    river_areas = burn([(f["geometry"], 1) for f in areas["features"]]).astype(bool)
    ponds = burn([(f["geometry"], 1) for f in waterbodies["features"] if prop(f, "ftype") in OPEN_WATER_FTYPES]).astype(bool)

    classes = np.asarray(Image.open(TERRAIN / "landcover.png"))
    naip_water = classes == 5
    near_nhd = ndimage.distance_transform_edt(~(water | river_areas | ponds)) <= NAIP_SEARCH_M
    # Inside a mapped river area only the wetted channel is water, not the gravel bars.
    naip = naip_water & near_nhd
    mask = water | ponds | naip
    mask = ndimage.binary_closing(mask, iterations=2) | water | ponds
    labels, n = ndimage.label(mask)
    keep = np.zeros(n + 1, bool)
    keep[np.unique(labels[water | ponds])] = True       # connected to a mapped feature
    sizes = np.bincount(labels.ravel())
    keep[sizes >= 400] = True                           # or a sizeable pool on its own
    keep[0] = False
    mask = keep[labels]

    # NAIP-only channel and ponds get a depth from their distance to the bank.
    bank = ndimage.distance_transform_edt(mask)
    depth = np.maximum(depth, np.where(mask, np.minimum(0.15 * bank, DEPTH_M["Lamar River"]), 0).astype(np.float32))
    depth[~mask] = 0
    return mask, depth


def write_depth(depth):
    profile = {"driver": "GTiff", "height": SIZE, "width": SIZE, "count": 1, "dtype": "float32", "crs": build_terrain.CRS,
               "transform": TRANSFORM, "compress": "deflate", "tiled": True, "blockxsize": 512, "blockysize": 512}
    with rasterio.open(RAW / "lamar_channel_depth_1m.tif", "w", **profile) as dst:
        dst.write(depth, 1)


def walking_distance(coarse, heights):
    """Metres to walk to the nearest water over the 5 m grid, row 0 = north edge.

    Straight-line distance leads animals into cliffs they cannot cross, where they stay
    until they die of thirst. This is a shortest-path search over ground an elk can
    actually walk: steps steeper than MAX_WALK_SLOPE_DEG do not exist, and climbing costs
    extra, so the field's downhill direction always leads along a real route to water.
    Cells cut off from all water keep their straight-line distance plus a large penalty.
    """
    n = coarse.shape[0]
    index = np.arange(n * n).reshape(n, n)
    max_rise = np.tan(np.radians(MAX_WALK_SLOPE_DEG))
    rows, cols, weights = [], [], []
    for dy, dx in ((0, 1), (1, 0), (1, 1), (1, -1)):
        a = index[max(0, -dy):n - max(0, dy), max(0, -dx):n - max(0, dx)]
        b = index[max(0, dy):n - max(0, -dy), max(0, dx):n - max(0, -dx)]
        run = DISTANCE_CELL_M * float(np.hypot(dx, dy))
        rise = np.abs(heights.ravel()[a.ravel()] - heights.ravel()[b.ravel()]) / run
        ok = rise <= max_rise
        cost = run * (1 + 3 * rise[ok])  # the same uphill penalty as the movement system
        rows += [a.ravel()[ok], b.ravel()[ok]]
        cols += [b.ravel()[ok], a.ravel()[ok]]
        weights += [cost, cost]
    graph = sparse.csr_matrix((np.concatenate(weights), (np.concatenate(rows), np.concatenate(cols))), shape=(n * n, n * n))
    walked = csgraph.dijkstra(graph, directed=False, indices=index[coarse], min_only=True)
    straight = ndimage.distance_transform_edt(~coarse) * DISTANCE_CELL_M
    cut_off = ~np.isfinite(walked)
    walked = np.where(cut_off, straight.ravel() + UNREACHABLE_PENALTY_M, walked)
    print(f"  walking distance: {cut_off.mean() * 100:.1f}% of cells cut off from water")
    return walked.reshape(n, n)


def write_distance(mask):
    """Walking distance (m) from each 5 m cell to the nearest water, row 0 = north edge."""
    n = SIZE // DISTANCE_CELL_M
    coarse = mask.reshape(n, DISTANCE_CELL_M, n, DISTANCE_CELL_M).any(axis=(1, 3))
    with rasterio.open(build_terrain.fetch_dem()) as ds:
        dem = ds.read(1).astype(np.float64)
    heights = dem.reshape(n, DISTANCE_CELL_M, n, DISTANCE_CELL_M).mean(axis=(1, 3))
    distance = walking_distance(coarse, heights)
    units = np.clip(np.round(distance / DISTANCE_UNIT_M), 0, 65535).astype("<u2")
    (TERRAIN / "water.bytes").write_bytes(units.tobytes())
    meta = {
        "source": "USGS NHD high resolution flowlines, areas and waterbodies with NAIP 2022 water pixels (tools/water/build_water.py)",
        "resolution": int(n), "sizeMeters": float(SIZE), "metresPerUnit": DISTANCE_UNIT_M,
        "format": "uint16 little-endian, north row first; walking distance to the nearest drinkable water in metres = value * metresPerUnit",
        "waterHectares": round(float(mask.sum()) / 1e4, 2),
        "meanDistanceMeters": round(float(distance.mean()), 1),
    }
    (TERRAIN / "water.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8", newline="\n")
    return meta


def write_mesh(mask):
    """Water surface quads on a 2 m grid at the uncarved lidar height, in Unity terrain
    coordinates (x east, z north, y up from the terrain's lowest point)."""
    meta = json.loads((TERRAIN / "terrain.json").read_text())
    with rasterio.open(build_terrain.fetch_dem()) as ds:
        dem = ds.read(1).astype(np.float64)
    c = MESH_CELL_M
    n = SIZE // c
    # Only water wide enough for the mesh and heightmap to resolve is drawn. Narrow creeks,
    # still drinkable in the simulation, poked through the 2.4 m terrain as broken dark blobs.
    wide = ndimage.binary_opening(mask, iterations=MESH_MIN_WIDTH_M // 2)
    labels, count = ndimage.label(wide)
    sizes = np.bincount(labels.ravel(), minlength=count + 1)
    keep = sizes >= MESH_MIN_AREA_M2
    keep[0] = False
    wide = keep[labels]
    cells = ndimage.binary_dilation(wide.reshape(n, c, n, c).any(axis=(1, 3)), iterations=1)
    # Surface height per grid corner: the lidar surface smoothed over the water so the
    # mesh does not follow the scatter of returns from moving water.
    smooth = ndimage.uniform_filter(dem, size=5)
    corners = np.zeros((n + 1, n + 1), bool)
    for dy in (0, 1):
        for dx in (0, 1):
            corners[dy:dy + n, dx:dx + n] |= cells
    rows, cols = np.nonzero(corners)
    index = -np.ones((n + 1, n + 1), np.int64)
    index[rows, cols] = np.arange(len(rows))
    sample_r = np.clip(rows * c, 0, SIZE - 1)
    sample_c = np.clip(cols * c, 0, SIZE - 1)
    y = smooth[sample_r, sample_c] - meta["minHeight"] - SURFACE_OFFSET_M
    x = cols * c
    z = SIZE - rows * c
    lines = ["# Water surface of the Lamar Valley study area (tools/water/build_water.py)",
             "# Unity terrain coordinates: x east, z north, y up from the terrain's lowest point", "o water_surface"]
    # Unity's OBJ importer mirrors x to change handedness; write -x so it lands back on +x.
    lines += [f"v {-xx:.2f} {yy:.3f} {zz:.2f}" for xx, yy, zz in zip(x, y, z)]
    lines += [f"vt {xx / 8:.4f} {zz / 8:.4f}" for xx, zz in zip(x, z)]
    lines.append("vn 0 1 0")
    r, cc = np.nonzero(cells)
    a, b = index[r, cc] + 1, index[r, cc + 1] + 1
    d, e = index[r + 1, cc] + 1, index[r + 1, cc + 1] + 1
    for i, j, k, l in zip(a, b, e, d):  # north-west, north-east, south-east, south-west corner
        lines.append(f"f {i}/{i}/1 {l}/{l}/1 {k}/{k}/1 {j}/{j}/1")
    (TERRAIN / "water_surface.obj").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    return len(rows), int(cells.sum())


def write_normal_map(size=1024, seed=20261020):
    """Tileable ripples: random noise filtered in the frequency domain to wavelengths of
    about a tenth to a fiftieth of the tile, used as a height field for the normals."""
    rng = np.random.default_rng(seed)
    noise = np.fft.fft2(rng.standard_normal((size, size)))
    f = np.hypot(*np.meshgrid(np.fft.fftfreq(size), np.fft.fftfreq(size)))
    band = np.exp(-((np.log(np.maximum(f, 1e-6)) - np.log(30 / size)) ** 2) / 0.8)
    height = np.real(np.fft.ifft2(noise * band))
    height /= np.abs(height).max()
    # Wrapped differences keep the normals continuous across the tile edges.
    gx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 3.0
    gy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 3.0
    n = np.dstack([-gx, gy, np.ones_like(gx)])  # OpenGL convention: +y up the texture
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    ART.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.clip((n * 0.5 + 0.5) * 255 + 0.5, 0, 255).astype(np.uint8), "RGB").save(ART / "water_normal.png", optimize=True)


def preview(mask, flowlines):
    shade = np.asarray(Image.open(DOCS_IMG / "lamar-naip.jpg").convert("RGB").resize((1000, 1000)), np.float32) * 0.6
    small = np.asarray(Image.fromarray(mask.astype(np.uint8) * 255).resize((1000, 1000), Image.BOX)) > 40
    shade[small] = (40, 120, 230)
    intermittent = burn([(f["geometry"], 1) for f in flowlines["features"] if prop(f, "fcode") == 46003], all_touched=True)
    inter = np.asarray(Image.fromarray(intermittent * 255).resize((1000, 1000), Image.BOX)) > 10
    shade[inter & ~small] = (150, 200, 255)
    Image.fromarray(shade.astype(np.uint8)).save(DOCS_IMG / "lamar-water.png")


def main():
    data = {name: fetch_layer(name, layer) for name, layer in LAYERS.items()}
    print({name: len(d["features"]) for name, d in data.items()})
    mask, depth = build_mask(data["flowlines"], data["areas"], data["waterbodies"])
    write_depth(depth)
    meta = write_distance(mask)
    preview(mask, data["flowlines"])
    print(json.dumps(meta, indent=2))
    # Carve the channels: the terrain builder applies the depth raster just written.
    build_terrain.build(build_terrain.DEFAULT_RESOLUTION)
    vertices, quads = write_mesh(mask)
    write_normal_map()
    print(f"water surface mesh: {vertices} vertices, {quads} quads")


if __name__ == "__main__":
    main()
