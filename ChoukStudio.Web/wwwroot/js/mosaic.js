// Opening mosaic of the home page.
// On every visit the frame is cut into a new uneven grid (recursive "guillotine" cuts,
// like a Mondrian), separated by thin white gaps, then filled with photos that never
// repeat. A photo is never distorted: large cells show it cropped around its primary
// focal point, small cells show a close-up detail (an eye, a hand, a vase...) found
// server-side by ImageProcessing.focalPoints ("fp": [x, y, size, score], 0..1).
// The CSP forbids inline styles, so every size and position is set here through the CSSOM.

const root = document.querySelector('[data-mosaic]');
if (root) init(root);

function init(root) {
  const grid = root.querySelector('.home-mosaic__grid');
  let photos;
  try {
    photos = JSON.parse(root.querySelector('[data-mosaic-photos]').textContent);
  } catch {
    return;
  }
  if (!grid || !Array.isArray(photos) || photos.length === 0) return;

  // Full bleed without the scrollbar (100vw includes it on desktop).
  const setBleed = () =>
    root.style.setProperty('--sbw', `${window.innerWidth - document.documentElement.clientWidth}px`);
  setBleed();

  const HEX = /^#[0-9a-f]{6}$/i;
  const reduceMotion = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const rand = (a, b) => a + Math.random() * (b - a);
  const pick = (list) => list[Math.floor(Math.random() * list.length)];
  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
  const shuffle = (list) => {
    const a = list.slice();
    for (let i = a.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [a[i], a[j]] = [a[j], a[i]];
    }
    return a;
  };

  // ------------------------------------------------------------------ frame size
  // Columns per breakpoint, tile budget and the "small cell" threshold (in px) under
  // which a cell is framed closer on its strongest detail (a face, rarely anything else).
  // MIN = smallest cell side in grid units: no cell narrower than 2 units, so never a
  // sliver with half a hand or a row of teeth (decision of 2026-12-11).
  const MIN = 2;
  const config = (width) =>
    width >= 1024 ? { cols: 14, tiles: 18, detail: 210 }
    : width >= 600 ? { cols: 10, tiles: 13, detail: 180 }
    : { cols: 6, tiles: 8, detail: 140 };

  const gapOf = () => parseFloat(getComputedStyle(grid).columnGap) || 0;
  // Fixed once: on phones the viewport height changes while the URL bar slides away.
  const viewportH = window.innerHeight;

  // The mosaic fills the first screen, from under the header to the bottom edge.
  const frameHeight = () => {
    const top = root.getBoundingClientRect().top + window.scrollY;
    const padding = parseFloat(getComputedStyle(root).paddingTop) || 0;
    return Math.max(320, viewportH - top - 2 * padding);
  };

  // Columns are square-ish units; rows are stretched a little so the grid ends exactly
  // at the bottom of the screen.
  const measure = (cols, rows) => {
    const width = grid.clientWidth;
    const gap = gapOf();
    const unit = (width - (cols - 1) * gap) / cols;
    const height = frameHeight();
    const rowUnit = rows ? (height - (rows - 1) * gap) / rows : unit;
    return { width, gap, unit, rowUnit, rows };
  };

  const rowsFor = (cols) => {
    const { gap, unit } = measure(cols, 0);
    return clamp(Math.round((frameHeight() + gap) / (unit + gap)), 2 * MIN, 24);
  };

  // ------------------------------------------------------------------ layout
  const aspect = (r) => Math.max(r.w / r.h, r.h / r.w);

  // One cut of a rectangle (in grid units). Tries a few positions and keeps the one
  // that avoids thin strips, with a taste for asymmetric (golden / thirds) proportions.
  const cut = (r) => {
    let best = null;
    for (let attempt = 0; attempt < 8; attempt++) {
      let vertical = r.w === r.h ? Math.random() < 0.5 : r.w > r.h;
      if (Math.random() < 0.2) vertical = !vertical;
      if (vertical && r.w < 2 * MIN) vertical = false;
      if (!vertical && r.h < 2 * MIN) vertical = true;
      const len = vertical ? r.w : r.h;
      if (len < 2 * MIN) return null;
      // Both halves keep at least MIN units.
      const k = clamp(Math.round(len * pick([0.5, 0.382, 0.618, 0.333, 0.667, 0.25, 0.75])), MIN, len - MIN);
      const pair = vertical
        ? [{ x: r.x, y: r.y, w: k, h: r.h }, { x: r.x + k, y: r.y, w: r.w - k, h: r.h }]
        : [{ x: r.x, y: r.y, w: r.w, h: k }, { x: r.x, y: r.y + k, w: r.w, h: r.h - k }];
      // Penalty: strips longer than 3:1, unless the strip is tiny (it will become squares).
      const penalty = pair.reduce((p, c) => p + Math.max(0, aspect(c) - 2.6), 0) + Math.random() * 0.3;
      if (!best || penalty < best.penalty) best = { pair, penalty };
    }
    return best && best.pair;
  };

  const layout = (cols, rows, budget) => {
    let rects = [{ x: 0, y: 0, w: cols, h: rows }];
    let guard = 0;
    while (rects.length < budget && guard++ < 400) {
      const splittable = rects.filter((r) => r.w >= 2 * MIN || r.h >= 2 * MIN);
      if (splittable.length === 0) break;
      // Mostly split the big ones (weight area^1.7); now and then break a small one
      // into minimum squares, the clusters of close-ups.
      const small = splittable.filter((r) => r.w * r.h <= 4 * MIN * MIN);
      let target;
      if (small.length && Math.random() < 0.18) {
        target = pick(small);
      } else {
        const weights = splittable.map((r) => Math.pow(r.w * r.h, 1.7) * rand(0.6, 1.4));
        let t = Math.random() * weights.reduce((a, b) => a + b, 0);
        target = splittable[splittable.length - 1];
        for (let i = 0; i < splittable.length; i++) {
          t -= weights[i];
          if (t <= 0) { target = splittable[i]; break; }
        }
      }
      const pair = cut(target);
      if (!pair) continue;
      rects = rects.filter((r) => r !== target).concat(pair);
    }
    return rects;
  };

  // ------------------------------------------------------------------ photos -> cells
  const ratio = (p) => p.w / p.h;
  const details = (p) => (Array.isArray(p.fp) ? p.fp.slice(1) : []);

  // Largest cells first; each takes, among a few photos still unused, the best match:
  // the closest aspect ratio for a whole photo, the richest detail for a small square.
  const assign = (cells, pool) => {
    const left = shuffle(pool);
    return cells
      .slice()
      .sort((a, b) => b.px.w * b.px.h - a.px.w * a.px.h)
      .map((cell) => {
        const candidates = left.slice(0, 8);
        const cellRatio = cell.px.w / cell.px.h;
        const score = (p) =>
          cell.detail
            ? (details(p)[0] ? details(p)[0][3] + details(p).length * 0.1 : -1) + Math.random() * 0.3
            : -Math.abs(Math.log(ratio(p) / cellRatio)) + Math.random() * 0.15;
        let chosen = candidates[0];
        for (const p of candidates) if (score(p) > score(chosen)) chosen = p;
        left.splice(left.indexOf(chosen), 1);
        return { ...cell, photo: chosen, point: cell.detail ? details(chosen)[0] || null : null };
      });
  };

  // ------------------------------------------------------------------ crop
  // Positions the <img> inside its cell: "cover" around the primary focal point, or, in a
  // small cell, a moderately closer frame on the strongest detail. Never stretched: one
  // scale for both axes.
  const crop = (tile) => {
    const { img, sources, photo, point } = tile;
    const tw = tile.el.clientWidth;
    const th = tile.el.clientHeight;
    if (!tw || !th) return;
    const cover = Math.max(tw / photo.w, th / photo.h);
    let scale = cover;
    let fx = 0.5;
    let fy = 0.5;
    const primary = Array.isArray(photo.fp) && photo.fp[0];
    if (point) {
      // The cell shows about three salient windows around the detail (a whole face with
      // a little air, not an eye or a tooth), and never more than 1.8 times the cover zoom.
      const windowPx = Math.max(0.06, point[2]) * Math.min(photo.w, photo.h);
      scale = clamp(Math.sqrt(tw * th) / (3 * windowPx), cover, cover * 1.8);
      // Do not zoom past what the largest variant can render sharply.
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      scale = Math.min(scale, Math.max(cover, (photo.mw * 1.15) / dpr / photo.w));
      [fx, fy] = point;
    } else if (primary) {
      [fx, fy] = primary;
    }
    const dw = photo.w * scale;
    const dh = photo.h * scale;
    const x = clamp(tw / 2 - fx * dw, tw - dw, 0);
    const y = clamp(th / 2 - fy * dh, th - dh, 0);
    img.style.width = `${dw}px`;
    img.style.height = `${dh}px`;
    img.style.left = `${x}px`;
    img.style.top = `${y}px`;
    // Every <source> needs its own sizes, or the browser assumes 100vw.
    const sizes = `${Math.ceil(dw)}px`;
    img.sizes = sizes;
    sources.forEach((source) => (source.sizes = sizes));
  };

  // ------------------------------------------------------------------ DOM
  const tileElement = (tile, index) => {
    const { photo } = tile;
    const el = document.createElement('div');
    el.className = 'home-mosaic__tile' + (tile.point ? ' home-mosaic__tile--detail' : '');
    el.setAttribute('role', 'listitem');
    el.style.gridColumn = `${tile.x + 1} / span ${tile.w}`;
    el.style.gridRow = `${tile.y + 1} / span ${tile.h}`;
    if (HEX.test(photo.bg)) el.style.backgroundColor = photo.bg;

    const pic = document.createElement('picture');
    pic.className = 'home-mosaic__pic';
    const sources = [];
    for (const [type, srcset] of [['image/avif', photo.avif], ['image/webp', photo.webp]]) {
      if (!srcset) continue;
      const source = document.createElement('source');
      source.type = type;
      source.dataset.srcset = srcset;
      sources.push(source);
      pic.append(source);
    }
    const img = document.createElement('img');
    img.decoding = 'async';
    // The largest cell is the page's main image; the rest of the frame is above the fold too.
    if (index === 0) img.fetchPriority = 'high';
    img.width = photo.w;
    img.height = photo.h;
    img.alt = photo.alt || '';
    pic.append(img);
    el.append(pic);
    tile.el = el;
    tile.img = img;
    tile.sources = sources;
    return el;
  };

  // Only once the cell is in the grid (measured, sizes known) does the download start,
  // so each cell fetches the variant its crop needs and no larger.
  const load = (tile) => {
    crop(tile);
    tile.sources.forEach((source) => (source.srcset = source.dataset.srcset));
    tile.img.srcset = tile.photo.jpg;
    tile.img.src = tile.photo.src;
  };

  // Cells appear one after another in a random order, each once its photo has arrived.
  const reveal = (tiles) => {
    if (reduceMotion) {
      tiles.forEach((t) => t.el.classList.add('is-in'));
      return;
    }
    shuffle(tiles).forEach((tile, i) => {
      const slot = new Promise((resolve) => setTimeout(resolve, 120 + i * 70));
      const loaded = tile.img.complete
        ? Promise.resolve()
        : new Promise((resolve) => {
            tile.img.addEventListener('load', resolve, { once: true });
            tile.img.addEventListener('error', resolve, { once: true });
            setTimeout(resolve, 2500); // never leave a hole on a slow photo
          });
      Promise.all([slot, loaded]).then(() => tile.el.classList.add('is-in'));
    });
  };

  let current = null;

  const build = () => {
    const { cols, tiles: budget, detail } = config(grid.clientWidth);
    const rows = rowsFor(cols);
    const m = measure(cols, rows);
    grid.style.gridTemplateColumns = `repeat(${cols}, minmax(0, 1fr))`;
    grid.style.gridTemplateRows = `repeat(${rows}, ${m.rowUnit}px)`;

    const cells = layout(cols, rows, Math.min(budget, photos.length)).map((r) => {
      const px = { w: r.w * m.unit + (r.w - 1) * m.gap, h: r.h * m.rowUnit + (r.h - 1) * m.gap };
      return { ...r, px, detail: Math.min(px.w, px.h) < detail };
    });
    const tiles = assign(cells, photos);
    grid.replaceChildren(...tiles.map(tileElement));
    tiles.forEach(load);
    root.classList.add('is-ready');
    reveal(tiles);
    current = { cols, rows, tiles };
  };

  // Same breakpoint: keep the composition, only rescale rows and crops.
  // New breakpoint: a new composition.
  const resize = () => {
    if (!current) return;
    setBleed();
    if (config(grid.clientWidth).cols !== current.cols) {
      build();
      return;
    }
    const m = measure(current.cols, current.rows);
    grid.style.gridTemplateRows = `repeat(${current.rows}, ${m.rowUnit}px)`;
    current.tiles.forEach(crop);
  };

  build();
  let frame = 0;
  let lastWidth = grid.clientWidth;
  new ResizeObserver(() => {
    if (grid.clientWidth === lastWidth) return;
    lastWidth = grid.clientWidth;
    cancelAnimationFrame(frame);
    frame = requestAnimationFrame(resize);
  }).observe(root);
}
