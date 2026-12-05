# Optimisation (06): heavy, photo-like 24 MP JPEGs generated locally (nothing downloaded).
# usage: python3 -I make_heavy_photos.py <outdir>  -> portrait-a.jpg, portrait-b.jpg, paysage.jpg (~13.5 MB each)
# Generates photo-like heavy JPEGs locally (no download): smooth gradients, soft shapes,
# mid-frequency texture and sensor grain -> compresses like a real 24 MP camera file.
import sys, numpy as np
from PIL import Image, ImageFilter
out = sys.argv[1]
rng = np.random.default_rng(42)
def make(w, h, seed, name, palette):
    r = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    base = np.zeros((h, w, 3), np.float32)
    for c in range(3):
        a, b = palette[c]
        base[..., c] = a + (b - a) * (y / h) + 20 * np.sin(x / w * 3.1 + c)
    small = Image.fromarray((r.random((h // 40, w // 40, 3)) * 255).astype(np.uint8)).resize((w, h), Image.BICUBIC)
    shapes = np.asarray(small.filter(ImageFilter.GaussianBlur(25)), np.float32) - 128
    tex = Image.fromarray((r.random((h // 4, w // 4)) * 255).astype(np.uint8)).resize((w, h), Image.BILINEAR)
    tex = np.asarray(tex.filter(ImageFilter.GaussianBlur(1.5)), np.float32)[..., None] - 128
    grain = r.normal(0, 7, (h, w, 1)).astype(np.float32)
    img = np.clip(base + shapes * 0.9 + tex * 0.35 + grain, 0, 255).astype(np.uint8)
    Image.fromarray(img).save(f"{out}/{name}", quality=95, subsampling=0)
make(4000, 6000, 1, "portrait-a.jpg", [(200, 60), (150, 80), (110, 70)])
make(4000, 6000, 2, "portrait-b.jpg", [(90, 220), (110, 190), (140, 160)])
make(6000, 4000, 3, "paysage.jpg", [(230, 40), (170, 60), (120, 90)])
