# Dev tool (not used at runtime): builds the "F2" Chouk Studio logo SVGs
# ("Lentille dans l'ouverture" + "Chouk STUDIO", from the Chouk Studio — Logo design canvas).
# Usage: python make_logo_f2.py <cormorant-garamond-latin-500-normal.woff2> <jost-latin-400-normal.woff> <output folder (wwwroot/img)>
# Needs: pip install fonttools brotli
"""F2 logo: an open C (stroke, round caps) with a small 6-blade lens in its opening,
then "Chouk" (Cormorant Garamond 500) and "STUDIO" (Jost 400, tracked 0.5 em) on one baseline.
Text is converted to paths, so the SVGs need no font at runtime (both fonts: SIL OFL 1.1).
Writes logo-{monogram,compact,horizontal}-{encre,creme}.svg, favicon.svg and favicon-square.svg
(full-bleed variant used to render the PNG icons)."""
import os, sys
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.transformPen import TransformPen

cg_path, jost_path, out = sys.argv[1], sys.argv[2], sys.argv[3]
CG, JOST = TTFont(cg_path), TTFont(jost_path)
ENCRE, CREME = "#1C1A18", "#FBF9F1"
LENS_ON_LIGHT, LENS_ON_DARK = "#B8673F", "#D9925F"

# --- symbol, in the design's 64-unit box ------------------------------------------------
C_ARC = "M49 17A22 22 0 1 0 49 47"
BLADES = "M32 4L41 24M56 18L39 32M56 46L32 41M32 60L23 40M8 46L25 32M8 18L32 23"

def symbol(ink, lens, c_stroke=3.0, lens_box=(35, 23, 18), lens_strokes=(6, 5)):
    lx, ly, ls = lens_box
    k = ls / 64.0
    return (f'<path d="{C_ARC}" fill="none" stroke="{ink}" stroke-width="{c_stroke}" stroke-linecap="round"/>'
            f'<g transform="translate({lx} {ly}) scale({k:.5f})" fill="none" stroke="{lens}">'
            f'<circle cx="32" cy="32" r="28" stroke-width="{lens_strokes[0]}"/>'
            f'<path d="{BLADES}" stroke-width="{lens_strokes[1]}"/></g>')

# C arc: centre (32.91, 32), r 22 -> leftmost x 10.91; stroke 3 -> 9.41. Top/bottom: round caps at y 17/47,
# arc reaches y 10 / 54 -> 8.5 / 55.5. Lens outer edge: 35 + 18*(63/64) = 52.7.
SYM_X0, SYM_Y0, SYM_X1, SYM_Y1 = 9.41, 8.5, 52.72, 55.5

# --- text to paths ----------------------------------------------------------------------
def text_path(font, text, size_px, x, baseline, tracking_em=0.0):
    """Path of `text` at `size_px`, starting at x on `baseline` (y down). Returns (d, advance, bounds)."""
    gs, cmap = font.getGlyphSet(), font.getBestCmap()
    upm = font["head"].unitsPerEm
    k = size_px / upm
    pen, bp = SVGPathPen(gs), BoundsPen(gs)
    cx = x
    for i, ch in enumerate(text):
        g = gs[cmap[ord(ch)]]
        t = (k, 0, 0, -k, cx, baseline)
        g.draw(TransformPen(pen, t)); g.draw(TransformPen(bp, t))
        cx += g.width * k + (tracking_em * size_px if i < len(text) - 1 else 0)
    return pen.getCommands(), cx - x, bp.bounds

def baseline_in_line_box(font, size_px, line_height_px):
    """CSS baseline offset inside a line box (hhea metrics, as browsers use them)."""
    hh, upm = font["hhea"], font["head"].unitsPerEm
    asc, desc = hh.ascent / upm * size_px, -hh.descent / upm * size_px
    return (line_height_px - (asc + desc)) / 2 + asc

def lockup(chouk_px, studio_px, studio_track, gap_sym, gap_words, sym_px=68.0):
    """Reproduces the design's flex layout: [symbol sym_px box] gap [Chouk  STUDIO] centred vertically."""
    s = sym_px / 64.0
    text_x = sym_px + gap_sym
    line_top = sym_px / 2 - chouk_px / 2                     # Chouk line box (line-height 1) centred on the symbol
    base = line_top + baseline_in_line_box(CG, chouk_px, chouk_px)
    chouk_d, chouk_w, cb = text_path(CG, "Chouk", chouk_px, text_x, base)
    studio_d, studio_w, sb = text_path(JOST, "STUDIO", studio_px, text_x + chouk_w + gap_words, base, studio_track)
    x0 = SYM_X0 * s
    x1 = max(cb[2], sb[2])
    y0 = min(SYM_Y0 * s, cb[1], sb[1])
    y1 = max(SYM_Y1 * s, cb[3], sb[3])
    return s, chouk_d, studio_d, (x0, y0, x1, y1)

def write(name, svg):
    with open(os.path.join(out, name), "w", encoding="utf-8", newline="\n") as fh:
        fh.write(svg)

def lockup_svg(params, ink, lens, target_h):
    s, chouk_d, studio_d, (x0, y0, x1, y1) = lockup(*params)
    pad = 1.0
    vx, vy, vw, vh = x0 - pad, y0 - pad, (x1 - x0) + 2 * pad, (y1 - y0) + 2 * pad
    w = vw * target_h / vh
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{vx:.2f} {vy:.2f} {vw:.2f} {vh:.2f}" '
            f'width="{w:.0f}" height="{target_h}" role="img" aria-label="Chouk Studio">'
            f'<g transform="scale({s:.5f})">{symbol(ink, lens)}</g>'
            f'<g fill="{ink}"><path d="{chouk_d}"/><path d="{studio_d}"/></g></svg>'), w, vw / vh

# Horizontal: exactly the design board (symbol 68, gap 16, Chouk 48, gap 14, STUDIO 14 / 0.5 em).
HORIZ = (48.0, 14.0, 0.5, 16.0, 14.0)
# Compact (small headers): tighter gap after the symbol, STUDIO a touch larger to stay legible.
COMPACT = (48.0, 16.0, 0.4, 8.0, 12.0)

ratios = {}
for name, params, h in (("horizontal", HORIZ, 42), ("compact", COMPACT, 33)):
    for variant, ink, lens in (("encre", ENCRE, LENS_ON_LIGHT), ("creme", CREME, LENS_ON_DARK)):
        svg, w, r = lockup_svg(params, ink, lens, h)
        write(f"logo-{name}-{variant}.svg", svg)
        ratios[name] = (w, h, r)

# Monogram: the symbol alone in a square box centred on its ink.
cx, cy = (SYM_X0 + SYM_X1) / 2, (SYM_Y0 + SYM_Y1) / 2
side = max(SYM_X1 - SYM_X0, SYM_Y1 - SYM_Y0) + 2
for variant, ink, lens in (("encre", ENCRE, LENS_ON_LIGHT), ("creme", CREME, LENS_ON_DARK)):
    write(f"logo-monogram-{variant}.svg",
          f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{cx-side/2:.2f} {cy-side/2:.2f} {side:.2f} {side:.2f}" '
          f'width="32" height="32" role="img" aria-label="Chouk Studio">{symbol(ink, lens)}</svg>')

# Favicon / app icon: the design's dark tile (bolder strokes, slightly larger lens), cream C, warm lens.
def icon(rx):
    f = 70.0 / side
    tx, ty = 50 - cx * f, 50 - cy * f
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">'
            f'<rect width="100" height="100"{f" rx={chr(34)}{rx}{chr(34)}" if rx else ""} fill="{ENCRE}"/>'
            f'<g transform="translate({tx:.2f} {ty:.2f}) scale({f:.4f})">'
            f'{symbol(CREME, LENS_ON_DARK, c_stroke=4.2, lens_box=(34, 22, 20), lens_strokes=(7, 6))}</g></svg>')
write("favicon.svg", icon(19))
write("favicon-square.svg", icon(0))

for k, (w, h, r) in ratios.items():
    print(f"{k}: {w:.0f}x{h} (ratio {r:.3f})")
