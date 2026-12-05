# Dev tool (not used at runtime): builds the "fluid" Chouk Studio logo SVGs.
# Usage: python make_logo_fluid.py <GreatVibes .woff/.ttf> <output folder (wwwroot/img)>
# Needs: pip install fonttools (brotli only if you pass a .woff2).
"""Fluid logo: a hand-drawn open brush ring (tapered ends, slight wobble) holding a
script "Cs" monogram, and a "Chouk Studio" script wordmark with a soft swash underline.
Glyphs come from Great Vibes (SIL OFL 1.1) and are converted to paths, so the SVGs need
no font at runtime. Writes logo-{monogram,compact,horizontal}-{encre,creme}.svg and favicon.svg."""
import math, os, sys
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.transformPen import TransformPen

font_path, out = sys.argv[1], sys.argv[2]
gv = TTFont(font_path)
GS = gv.getGlyphSet(); CMAP = gv.getBestCmap()
ENCRE, CREME, SAPIN = "#1C1A18", "#FBF9F1", "#2F3D33"

def gname(ch): return CMAP[ord(ch)]

def text_outline(text, kern=0.0):
    """Path commands of `text` in font units, y up, baseline 0; returns (pen commands fn, bounds)."""
    def draw(pen_factory, transform):
        x = 0.0
        for ch in text:
            g = GS[gname(ch)]
            if ch != " ":
                g.draw(TransformPen(pen_factory, (transform[0], 0, 0, transform[3], transform[4] + x * transform[0], transform[5])))
            x += g.width + kern
    bp = BoundsPen(GS); draw(bp, (1, 0, 0, 1, 0, 0))
    return draw, bp.bounds

def place(text, height, x, y_top, kern=0.0, ref=None):
    """Scale `text` so that the reference box height == height, top-left at (x, y_top), y down."""
    draw, (x0, y0, x1, y1) = text_outline(text, kern)
    rx0, ry0, rx1, ry1 = ref if ref else (x0, y0, x1, y1)
    k = height / (ry1 - ry0)
    pen = SVGPathPen(GS)
    draw(pen, (k, 0, 0, -k, x - x0 * k, y_top + ry1 * k))
    return pen.getCommands(), (x1 - x0) * k, (y1 - y0) * k, k, (x0, y0, x1, y1)

# ---------------------------------------------------------------- brush strokes
def smooth_closed(points):
    """Closed Catmull-Rom spline through points -> cubic Bezier path."""
    n = len(points); d = [f"M{points[0][0]:.2f} {points[0][1]:.2f}"]
    for i in range(n):
        p0, p1, p2, p3 = points[i - 1], points[i], points[(i + 1) % n], points[(i + 2) % n]
        c1 = (p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6)
        c2 = (p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6)
        d.append(f"C{c1[0]:.2f} {c1[1]:.2f} {c2[0]:.2f} {c2[1]:.2f} {p2[0]:.2f} {p2[1]:.2f}")
    return "".join(d) + "Z"

def brush(center_fn, width_fn, samples=90):
    """Variable-width stroke along a parametric centre line t in [0,1]."""
    outer, inner = [], []
    for i in range(samples + 1):
        t = i / samples
        (x, y), (x2, y2) = center_fn(t), center_fn(min(1, t + 1e-3) if t < 1 else t)
        if t >= 1: (x2, y2), (x, y) = center_fn(t), center_fn(t - 1e-3)
        dx, dy = x2 - x, y2 - y; L = math.hypot(dx, dy) or 1
        nx, ny = -dy / L, dx / L
        w = width_fn(t) / 2
        cx, cy = center_fn(t)
        outer.append((cx + nx * w, cy + ny * w)); inner.append((cx - nx * w, cy - ny * w))
    return smooth_closed(outer + inner[::-1])

def taper(t, wmax, wmin=0.35, bias=0.55):
    """Calligraphic width: thin at both ends, swelling past the middle."""
    s = math.sin(math.pi * t) ** 0.8
    swell = 1 + 0.25 * math.sin(math.pi * (t - bias + 0.5))
    return wmin + (wmax - wmin) * s * swell

# Ring: open near the top right, drawn clockwise from ~-60deg round to ~-10deg (y down).
def ring_center(t):
    a0, a1 = math.radians(-58), math.radians(-58 + 318)
    a = a0 + (a1 - a0) * t
    r = 44 + 1.6 * math.sin(2 * a + 0.6) + 0.8 * math.sin(3 * a)   # hand-drawn wobble
    return 50 + r * math.cos(a), 50 + r * math.sin(a)

RING = brush(ring_center, lambda t: taper(t, 3.6, 0.25), 140)

# Monogram letters: script C, then a smaller S tucked into its opening.
c_d, c_w, c_h, _, _ = place("C", 50, 0, 0)
s_d, s_w, s_h, _, _ = place("S", 38, 0, 0)
def mono_letters(color, ox, oy):
    # centre the C+S group in the ring
    sx = c_w * 0.48; sy = 20
    gw = max(c_w, sx + s_w); gh = max(c_h, sy + s_h)
    tx = ox + 50 - gw / 2 + 1.5; ty = oy + 50 - gh / 2
    st = f' stroke="{color}" stroke-width="1.1" stroke-linejoin="round"'
    return (f'<g transform="translate({tx:.2f} {ty:.2f})" fill="{color}"{st}><path d="{c_d}"/>'
            f'<g transform="translate({sx:.2f} {sy:.2f})"><path d="{s_d}"/></g></g>')

def monogram(color, ox=0.0, oy=0.0):
    return (f'<g transform="translate({ox:.2f} {oy:.2f})"><path d="{RING}" fill="{color}"/></g>'
            + mono_letters(color, ox, oy))

# ---------------------------------------------------------------- wordmark
# Height reference = the "C" (cap) so sizes are stable whatever the descenders.
_, cap_bounds = text_outline("C")
def wordmark(cap_h, x, y_top):
    d, w, h, k, (x0, y0, x1, y1) = place("Chouk Studio", cap_h, x, y_top, ref=cap_bounds)
    # baseline in output coords: y_top + cap_top*k where cap_top = cap_bounds[3]
    base = y_top + cap_bounds[3] * k
    # swash: a soft wave under "Studio", thin -> thick -> thin
    sx0, sx1 = x + w * 0.40, x + w * 1.02
    def sw(t):
        xx = sx0 + (sx1 - sx0) * t
        return xx, base + cap_h * (0.20 + 0.10 * math.sin(math.pi * t * 1.15 - 0.5))
    swash = brush(sw, lambda t: taper(t, cap_h * 0.075, cap_h * 0.01, 0.4), 60)
    bottom = max(y_top + (cap_bounds[3] - y0) * k, base + cap_h * 0.36)
    return d, swash, w * 1.03, bottom

def write(name, svg):
    with open(os.path.join(out, name), "w", encoding="utf-8") as f: f.write(svg)

def svg(vb_w, vb_h, px_h, body, label=True):
    px_w = vb_w * px_h / vb_h
    aria = ' role="img" aria-label="Chouk Studio"' if label else ' aria-hidden="true"'
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {vb_w:.1f} {vb_h:.1f}" '
            f'width="{px_w:.0f}" height="{px_h:.0f}"{aria}>{body}</svg>'), round(px_w)

sizes = {}
for cname, col in (("encre", ENCRE), ("creme", CREME)):
    # Monogram: 100x100 box
    s, _ = svg(100, 100, 32, monogram(col)); write(f"logo-monogram-{cname}.svg", s)

    # Horizontal: monogram + wordmark (cap 40 units in a 100-unit tall box)
    wd, swash, ww, bottom = wordmark(58, 114, 14)
    vb_h = max(100, bottom + 2)
    body = monogram(col, 0, (vb_h - 100) / 2) + f'<g fill="{col}"><path d="{wd}" stroke="{col}" stroke-width="0.9" stroke-linejoin="round"/><path d="{swash}"/></g>'
    s, pw = svg(116 + ww + 4, vb_h, 42, body); write(f"logo-horizontal-{cname}.svg", s); sizes["horizontal"] = (pw, 42)

    # Compact: wordmark only, a bit larger
    wd, swash, ww, bottom = wordmark(60, 4, 14)
    vb_h = bottom + 4
    s, pw = svg(ww + 8, vb_h, 40, f'<g fill="{col}"><path d="{wd}" stroke="{col}" stroke-width="1" stroke-linejoin="round"/><path d="{swash}"/></g>')
    write(f"logo-compact-{cname}.svg", s); sizes["compact"] = (pw, 40)

# Favicon: creme monogram on sapin square
write("favicon.svg", f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><rect width="100" height="100" fill="{SAPIN}"/>'
      f'<g transform="translate(10 10) scale(0.8)">{monogram(CREME)}</g></svg>')
print("sizes (px):", sizes)
