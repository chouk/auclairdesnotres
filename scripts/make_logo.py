# Dev tool (not used at runtime): rebuilds wwwroot/img logo SVGs from the OFL font outlines.
# Usage: python make_logo.py <folder with the extracted @fontsource packages> <output folder>
"""Builds the Chouk Studio logo SVGs from vector glyph outlines (OFL fonts).
C = 100% height, S ~70% height nested in the C opening, baseline raised ~15%,
S slightly emboldened (+8%) with a same-colour stroke."""
import sys, os
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.transformPen import TransformPen

dl = sys.argv[1]; out = sys.argv[2]
cg = TTFont(os.path.join(dl, "fontsource-cormorant-garamond-5.3.0/package/files/cormorant-garamond-latin-500-normal.woff"))
sc = TTFont(os.path.join(dl, "fontsource-cormorant-sc-5.3.0/package/files/cormorant-sc-latin-500-normal.woff"))

def glyph_path(font, ch, transform):
    gs = font.getGlyphSet(); cmap = font.getBestCmap()
    name = cmap[ord(ch)]
    pen = SVGPathPen(gs)
    gs[name].draw(TransformPen(pen, transform))
    return pen.getCommands(), gs[name].width

def bounds(font, ch):
    gs = font.getGlyphSet(); name = font.getBestCmap()[ord(ch)]
    bp = BoundsPen(gs); gs[name].draw(bp); return bp.bounds, gs[name].width

# --- monogram, in a 100-unit tall coordinate system --------------------------
(cx0, cy0, cx1, cy1), _ = bounds(cg, "C")
ch = cy1 - cy0
k = 100.0 / ch
# C: flip y, put top at y=0
c_t = (k, 0, 0, -k, -cx0 * k, cy1 * k)
c_path, _ = glyph_path(cg, "C", c_t)
c_w = (cx1 - cx0) * k

(sx0, sy0, sx1, sy1), _ = bounds(cg, "S")
sh = sy1 - sy0
ks = 70.0 / sh
s_w = (sx1 - sx0) * ks
# S bottom raised 15% of C height: S bottom at y = 100 - 15 = 85 -> top at 15
s_top = 85.0 - 70.0
# horizontally: S sits in the C opening, its right edge slightly beyond the C terminals
s_left = c_w * float(os.environ.get("SL","0.37"))
s_t = (ks, 0, 0, -ks, s_left - sx0 * ks, s_top + sy1 * ks)
s_path, _ = glyph_path(cg, "S", s_t)
mono_w = max(c_w, s_left + s_w) + 1
stroke = 0.9  # ~ +8% optical weight for the S

def mono_letters(color):
    return (f'<path d="{c_path}" fill="{color}"/>'
            f'<path d="{s_path}" fill="{color}" stroke="{color}" stroke-width="{stroke}" stroke-linejoin="round"/>')

# "Lens": O (double ring) around the C, with the S inside the C. Everything fits a 100x100 box.
LENS_SC = 0.62
letters_w = mono_w
lens_tx = 50 - (letters_w - 1) / 2 * LENS_SC; lens_ty = 50 - 50 * LENS_SC
mono_w = 100.0

def mono_group(color):
    return (f'<circle cx="50" cy="50" r="48.2" fill="none" stroke="{color}" stroke-width="3.6"/>'
            f'<circle cx="50" cy="50" r="41.8" fill="none" stroke="{color}" stroke-width="1.5"/>'
            f'<g transform="translate({lens_tx:.2f} {lens_ty:.2f}) scale({LENS_SC})">{mono_letters(color)}</g>')

# --- name "CHOUK STUDIO" in Cormorant SC small caps ---------------------------
def text_paths(font, text, cap_px, tracking_em, x0, baseline):
    gs = font.getGlyphSet(); cmap = font.getBestCmap(); upm = font["head"].unitsPerEm
    # small-cap height of the SC font = height of lowercase 'x'
    (bx0, by0, bx1, by1), _ = bounds(font, "x")
    scale = cap_px / (by1 - by0)
    x = x0; parts = []
    for i, chr_ in enumerate(text):
        if chr_ == " ":
            x += gs[cmap[ord(" ")]].width * scale + tracking_em * upm * scale; continue
        name = cmap[ord(chr_)]
        pen = SVGPathPen(gs)
        gs[name].draw(TransformPen(pen, (scale, 0, 0, -scale, x, baseline)))
        parts.append(pen.getCommands())
        x += gs[name].width * scale
        if i < len(text) - 1: x += tracking_em * upm * scale
    return " ".join(parts), x - x0

def write(name, svg):
    with open(os.path.join(out, name), "w", encoding="utf-8") as f: f.write(svg)

title = '<title>Chouk Studio</title>'
# Monogram only (currentColor so CSS decides: encre on light, creme on dark)
write("logo-monogram.svg",
      f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-2 -2 {mono_w+4:.1f} 104" role="img" aria-labelledby="t">'
      f'<title id="t">Chouk Studio</title><g fill="currentColor">{mono_group("currentColor")}</g></svg>')

# Horizontal: monogram 40px high, 16px gap, 1px rule 28px, 16px gap, name cap 12.5px
H = 40.0; m = H / 100.0
name_d, name_w = text_paths(sc, "chouk studio", 12.5 / m, 0.18, 0, 0)
# build in monogram units (100 high)
rule_x = mono_w + 16 / m
text_x = rule_x + 1 / m + 16 / m
name_d, name_w = text_paths(sc, "chouk studio", 12.5 / m, 0.18, text_x, 50 + (12.5 / m) / 2)
total_w = text_x + name_w + 2
horiz = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-2 -2 {total_w+4:.1f} 104" width="{(total_w+4)*m:.0f}" height="{104*m:.0f}" role="img" aria-label="Chouk Studio">'
         f'<g fill="currentColor">{mono_group("currentColor")}'
         f'<rect x="{rule_x:.1f}" y="{50-14/m:.1f}" width="{1/m:.2f}" height="{28/m:.1f}" class="logo-rule"/>'
         f'<path d="{name_d}"/></g></svg>')
write("logo-horizontal.svg", horiz)

# Compact: monogram 32px, 10px gap, cap 11px, no rule
H2 = 32.0; m2 = H2 / 100.0
text_x2 = mono_w + 10 / m2
name_d2, name_w2 = text_paths(sc, "chouk studio", 11 / m2, 0.18, text_x2, 50 + (11 / m2) / 2)
total2 = text_x2 + name_w2 + 2
write("logo-compact.svg",
      f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-2 -2 {total2+4:.1f} 104" width="{(total2+4)*m2:.0f}" height="{104*m2:.0f}" role="img" aria-label="Chouk Studio">'
      f'<g fill="currentColor">{mono_group("currentColor")}<path d="{name_d2}"/></g></svg>')

# Favicon: creme monogram on square sapin, 18% inner margin
size = 100.0  # lens monogram is square (mono_w = 100)
inner = size * (1 - 2 * 0.12)
f = inner / max(mono_w, 100)
ox = (size - mono_w * f) / 2; oy = (size - 100 * f) / 2
write("favicon.svg",
      f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><rect width="100" height="100" fill="#2F3D33"/>'
      f'<g transform="translate({ox:.2f} {oy:.2f}) scale({f:.4f})">{mono_group("#FBF9F1")}</g></svg>')

# Paths only, reused inline in HTML (header) to inherit currentColor without an extra request
with open(os.path.join(out, "_logo-parts.txt"), "w") as fh:
    fh.write(f"MONO_W={mono_w:.1f}\nC={c_path}\nS={s_path}\nNAME_H={name_d}\nNAME_H_W={total_w:.1f}\nRULE_X={rule_x:.1f}\nNAME_C={name_d2}\nNAME_C_W={total2:.1f}\n")
print("ok", mono_w, total_w, total2)
