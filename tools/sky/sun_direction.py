"""Find the sun in an equirectangular Radiance HDR sky.

Prints the sun's azimuth (degrees clockwise from the image centre, which Unity's
cubemap skybox maps to +Z) and elevation, so the scene's directional light can be
aligned with the sky it is lit by.

Usage: python tools/sky/sun_direction.py path/to/sky.hdr
"""
import sys

import numpy as np


def read_hdr(path):
    with open(path, "rb") as f:
        data = f.read()
    header_end = data.index(b"\n\n") + 2
    line_end = data.index(b"\n", header_end)
    dims = data[header_end:line_end].split()
    height, width = int(dims[1]), int(dims[3])
    pos = line_end + 1
    img = np.zeros((height, width, 4), dtype=np.uint8)
    for y in range(height):
        if data[pos] != 2 or data[pos + 1] != 2:
            raise ValueError("Only run-length encoded HDR scanlines are supported")
        pos += 4
        for c in range(4):
            x = 0
            while x < width:
                count = data[pos]
                pos += 1
                if count > 128:
                    count -= 128
                    img[y, x:x + count, c] = data[pos]
                    pos += 1
                else:
                    img[y, x:x + count, c] = np.frombuffer(data, np.uint8, count, pos)
                    pos += count
                x += count
    e = img[..., 3].astype(np.int32)
    scale = np.where(e > 0, np.ldexp(1.0, e - 136), 0.0)
    return img[..., :3] * scale[..., None]


def main():
    rgb = read_hdr(sys.argv[1])
    lum = rgb @ np.array([0.2126, 0.7152, 0.0722])
    h, w = lum.shape
    y, x = np.unravel_index(np.argmax(lum), lum.shape)
    # Weighted centre of the brightest pixels gives a steadier estimate than one pixel.
    mask = lum > lum[y, x] * 0.5
    ys, xs = np.nonzero(mask)
    cy, cx = ys.mean(), xs.mean()
    elevation = 90.0 - (cy + 0.5) / h * 180.0
    azimuth = ((cx + 0.5) / w - 0.5) * 360.0
    print(f"size {w}x{h}  peak luminance {lum[y, x]:.0f}  sun pixels {mask.sum()}")
    print(f"azimuth {azimuth:.2f}  elevation {elevation:.2f}")


if __name__ == "__main__":
    main()
