'use strict';
// Full screen's sizes and information as plain functions (docs/plans/executed/08-PLAN-fullscreen-zoom-info.md 3.1 - 3.3, 3.6),
// without the page, so the tests run them. A view is { ow, oh, zx, zy, x, y }: the picture's own size in CSS px (its
// pixels / the screen's scale), its zoom across and down (1: its own size, 100%; both the same but when stretched),
// and where its top-left corner is on the screen, in CSS px. `sw` x `sh`: the screen in CSS px.

const ZoomMin = 0.01, ZoomMax = 500;   // 1% and 50000% of the picture's own size (3.1)
const RegionMin = 8;                   // CSS px: a smaller drag is a click, not a region [chosen, not measured]
const MoveStep = 0.1;                  // an arrow moves the picture a tenth of the screen [chosen, not measured]

// The box a picture of `w` x `h` takes on a screen of `sw` x `sh` in a size mode: Enlarge only grows a smaller one
// (a larger one at its own size, its centre on the screen), Shrink only makes a larger one smaller, Fit does both,
// Stretch takes the screen's width and height. In CSS px; `dpi` the screen's scale (a picture's own size in its pixels).
function fitBox(w, h, sw, sh, m, dpi = 1) {
  if (m === 'stretch' || !w || !h) return { w: sw, h: sh };
  const own = { w: w / dpi, h: h / dpi };
  const scale = Math.min(sw / own.w, sh / own.h);
  const s = m === 'fit' ? scale : m === 'enlarge' ? Math.max(1, scale) : Math.min(1, scale);
  return { w: own.w * s, h: own.h * s };
}

const clampZoom = z => Math.min(ZoomMax, Math.max(ZoomMin, z));
const fitZoom = (v, sw, sh) => Math.min(sw / v.ow, sh / v.oh);

// The picture placed: centred across or down where it fits, else kept inside its edges (no black beside a part).
function placed(v, sw, sh) {
  const w = v.ow * v.zx, h = v.oh * v.zy;
  const x = w <= sw ? (sw - w) / 2 : Math.min(0, Math.max(sw - w, v.x));
  const y = h <= sh ? (sh - h) / 2 : Math.min(0, Math.max(sh - h, v.y));
  return { ...v, x, y };
}

// The view a picture opens in: its size mode, centred.
function modeView(ow, oh, sw, sh, mode) {
  const box = fitBox(ow, oh, sw, sh, mode);
  return placed({ ow, oh, zx: box.w / ow, zy: box.h / oh, x: 0, y: 0 }, sw, sh);
}

const fits = (v, sw, sh) => v.ow * v.zx <= sw + 0.5 && v.oh * v.zy <= sh + 0.5;
const near = (a, b) => Math.abs(a - b) <= Math.max(1e-6, Math.abs(b) * 1e-4);
const sameView = (a, b) => near(a.zx, b.zx) && near(a.zy, b.zy) && Math.abs(a.x - b.x) < 0.5 && Math.abs(a.y - b.y) < 0.5;
const isFitted = (v, sw, sh) => near(v.zx, fitZoom(v, sw, sh)) && near(v.zy, v.zx);

// The zoom (`zx`, `zy`) with the point of the screen at `cx`, `cy` kept where it is.
function zoomAround(v, zx, zy, cx, cy, sw, sh) {
  const u = (cx - v.x) / v.zx, t = (cy - v.y) / v.zy;
  return placed({ ...v, zx, zy, x: cx - u * zx, y: cy - t * zy }, sw, sh);
}

// The zoom of a level (3.1): 0 the picture's own size, 1 fitted, 2 to 9 fitted times the factor once more each.
function levelZoom(level, fit, factor) {
  return clampZoom(level === 0 ? 1 : fit * factor ** (level - 1));
}

// A level: the same zoom across and down (a stretched picture loses its stretch), around the middle of the screen.
function toLevel(v, level, factor, sw, sh) {
  const z = levelZoom(level, fitZoom(v, sw, sh), factor);
  return zoomAround(v, z, z, sw / 2, sh / 2, sw, sh);
}

// Zoomed by `k` (> 1 in, < 1 out) around `cx`, `cy`, within 1% and 50000%; a stretch is kept.
function zoomBy(v, k, cx, cy, sw, sh) {
  const lo = ZoomMin / Math.min(v.zx, v.zy), hi = ZoomMax / Math.max(v.zx, v.zy);
  const kk = Math.min(hi, Math.max(lo, k));
  return zoomAround(v, v.zx * kk, v.zy * kk, cx, cy, sw, sh);
}

// A region drawn on the screen ({ x, y, w, h }, CSS px) zoomed to fill it, its proportions kept: the longer side fits,
// more of the picture shows on the other. Null for a drag too small to be a region.
function regionView(v, r, sw, sh) {
  if (r.w < RegionMin && r.h < RegionMin) return null;
  const k = Math.min(sw / Math.max(1, r.w), sh / Math.max(1, r.h));
  const z = zoomBy(v, k, 0, 0, sw, sh);
  const kk = z.zx / v.zx;
  const u = (r.x + r.w / 2 - v.x) / v.zx, t = (r.y + r.h / 2 - v.y) / v.zy;
  return placed({ ...v, zx: v.zx * kk, zy: v.zy * kk, x: sw / 2 - u * v.zx * kk, y: sh / 2 - t * v.zy * kk }, sw, sh);
}

const moveBy = (v, dx, dy, sw, sh) => placed({ ...v, x: v.x + dx, y: v.y + dy }, sw, sh);

// The keys that move a picture that does not fit (3.3); null for a key that does not.
function moved(v, key, sw, sh) {
  const w = v.ow * v.zx, h = v.oh * v.zy;
  const tallOver = h > sh + 0.5;
  switch (key) {
    case 'ArrowLeft': return moveBy(v, sw * MoveStep, 0, sw, sh);
    case 'ArrowRight': return moveBy(v, -sw * MoveStep, 0, sw, sh);
    case 'ArrowUp': return moveBy(v, 0, sh * MoveStep, sw, sh);
    case 'ArrowDown': return moveBy(v, 0, -sh * MoveStep, sw, sh);
    case 'PageUp': return tallOver ? moveBy(v, 0, sh, sw, sh) : moveBy(v, sw, 0, sw, sh);
    case 'PageDown': return tallOver ? moveBy(v, 0, -sh, sw, sh) : moveBy(v, -sw, 0, sw, sh);
    case 'Home': return placed({ ...v, x: 0, y: 0 }, sw, sh);
    case 'End': return placed({ ...v, x: sw - w, y: sh - h }, sw, sh);
  }
  return null;
}

// A view kept for a picture (3.1, per picture while Imostra runs): its zoom, and the point of the picture in the middle
// of the screen as fractions of it, so it comes back the same on a screen of another size.
function keepView(v, sw, sh) {
  return { zx: v.zx, zy: v.zy, u: (sw / 2 - v.x) / (v.ow * v.zx), t: (sh / 2 - v.y) / (v.oh * v.zy) };
}

function keptView(k, ow, oh, sw, sh) {
  return placed({ ow, oh, zx: k.zx, zy: k.zy, x: sw / 2 - k.u * ow * k.zx, y: sh / 2 - k.t * oh * k.zy }, sw, sh);
}

// The zoom as a percentage of the picture's own size: "150%", "2.5%"; stretched both, "120% x 95%".
function percentText(v) {
  const p = z => { const n = z * 100; return `${n >= 10 ? Math.round(n) : Math.round(n * 10) / 10}%`; };
  return near(v.zx, v.zy) ? p(v.zx) : `${p(v.zx)} x ${p(v.zy)}`;
}

// The part of the picture on the screen, as fractions of it (the overview frame, 3.3).
function shownPart(v, sw, sh) {
  const w = v.ow * v.zx, h = v.oh * v.zy;
  const left = Math.max(0, -v.x) / w, top = Math.max(0, -v.y) / h;
  return { left, top, width: Math.min(1, sw / w), height: Math.min(1, sh / h) };
}

// ---------- The information (3.6) ----------

// The fields in the order shown by default, with their names.
const InfoFields = [['name', 'Name'], ['path', 'Path'], ['number', 'Number'], ['taken', 'Taken'], ['size', 'Size'],
  ['camera', 'Camera'], ['exposure', 'Exposure'], ['gps', 'GPS'], ['place', 'Place'], ['rating', 'Rating'], ['zoom', 'Zoom']];
const InfoNames = Object.fromEntries(InfoFields);

// The fields as set ([{ id, show, name }]), every field once: one not in the setting after the others, not shown.
function infoOrder(setting) {
  const list = (Array.isArray(setting) ? setting : []).filter(f => f && InfoNames[f.id]);
  const seen = new Set();
  const out = [];
  for (const f of list) if (!seen.has(f.id)) { seen.add(f.id); out.push({ id: f.id, show: !!f.show, name: !!f.name }); }
  for (const [id] of InfoFields) if (!seen.has(id)) out.push({ id, show: false, name: true });
  return out;
}

// The lines to show: [{ id, text }] in the order set, for the values of `values` (id -> text, '' or missing: none).
// A field without a value is left out, or "unknown" when `empty` is on and the field shows its name; without its name
// it is always left out.
function infoLines(fields, values, empty) {
  const out = [];
  for (const f of infoOrder(fields)) {
    if (!f.show) continue;
    const value = values[f.id];
    const has = value != null && value !== '';
    if (!has && !(empty && f.name)) continue;
    out.push({ id: f.id, text: `${f.name ? `${InfoNames[f.id]}: ` : ''}${has ? value : 'unknown'}` });
  }
  return out;
}

// Windows' rating (1 to 99) as stars; the star by its code, the file stays ASCII.
const Star = String.fromCharCode(0x2605);
const ratingText = r => !r ? '' : Star.repeat(r >= 88 ? 5 : r >= 63 ? 4 : r >= 38 ? 3 : r >= 13 ? 2 : 1);

// "52.02587 N, 4.35292 E" from Windows' decimal degrees and their N/S, E/W; '' without.
function gpsText(lat, lon, latRef, lonRef) {
  if (lat == null || lon == null) return '';
  const part = (v, ref, plus, minus) => `${Math.abs(v).toFixed(5)} ${ref || (v < 0 ? minus : plus)}`;
  return `${part(lat, latRef, 'N', 'S')}, ${part(lon, lonRef, 'E', 'W')}`;
}

// The values of the fields from what is known of an item: its props (Windows' property values, [shown, raw]), its
// place in the list, the place name, the view.
function infoValues(item, number, count, props, place, view) {
  const p = props ?? {};
  const shown = n => p[n]?.[0] ?? '';
  const raw = n => p[n]?.[1];
  const join = (parts, sep) => parts.filter(s => s).join(sep);
  const w = raw('System.Image.HorizontalSize'), h = raw('System.Image.VerticalSize');
  const maker = shown('System.Photo.CameraManufacturer'), model = shown('System.Photo.CameraModel');
  const camera = model && maker && model.toLowerCase().startsWith(maker.toLowerCase().split(' ')[0]) ? model : join([maker, model], ' ');
  return {
    name: item.name ?? item.id.slice(item.id.lastIndexOf('\\') + 1),
    path: item.id,
    number: count ? `${number} / ${count}` : '',
    taken: shown('System.Photo.DateTaken'),
    size: join([w && h ? `${w} x ${h}` : '', shown('System.Size')], ', '),
    camera: join([camera, shown('System.Photo.LensModel')], ', '),
    exposure: join([shown('System.Photo.ExposureTime'), shown('System.Photo.FNumber'), shown('System.Photo.ISOSpeed'),
      shown('System.Photo.FocalLength')], ', '),
    gps: gpsText(raw('System.GPS.LatitudeDecimal'), raw('System.GPS.LongitudeDecimal'), shown('System.GPS.LatitudeRef'), shown('System.GPS.LongitudeRef')),
    place: place ?? '',
    rating: ratingText(raw('System.Rating')),
    zoom: view ? percentText(view) : '',
  };
}

// ---------- The map (docs/plans/executed/09-PLAN-map.md 3.5) ----------

// The next picture by its place on the screen from point `from` (index in `points`, [{ x, y }]) for an arrow key: among
// the points that lie in that direction, within 45 degrees either side of it, the nearest; -1 when there is none.
function mapNeighbour(points, from, key) {
  const dir = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[key];
  const p = points[from];
  if (!dir || !p) return -1;
  let best = -1, bestDist = Infinity;
  points.forEach((q, i) => {
    if (i === from) return;
    const dx = q.x - p.x, dy = q.y - p.y;
    const along = dx * dir[0] + dy * dir[1], across = Math.abs(dx * dir[1] - dy * dir[0]);
    if (along <= 0 || across > along) return;   // not that way, or more than 45 degrees off it
    const dist = dx * dx + dy * dy;
    if (dist < bestDist) { bestDist = dist; best = i; }
  });
  return best;
}

// The cities to show (cities.json: [name, lat, lon, minZoom]): those whose zoom has come, inside the bounds
// ({ south, west, north, east }), the most important first (the list is sorted by minZoom), at most `max`.
function mapCities(cities, zoom, b, max = 300) {
  const out = [];
  for (const c of cities) {
    if (c[3] > zoom + 0.5) break;
    if (c[1] < b.south || c[1] > b.north || c[2] < b.west || c[2] > b.east) continue;
    out.push(c);
    if (out.length >= max) break;
  }
  return out;
}

// ---------- A stack's pictures (docs/plans/executed/25-PLAN-fullscreen-stack.md 3.3) ----------

// Where an id is in a list of steps (each { id, stack? }): its step `i` and its place `s` in that step's stack (0 the
// face); null when not there.
function locate(list, id) {
  const same = (a, b) => String(a ?? '').toLowerCase() === String(b ?? '').toLowerCase();
  for (let i = 0; i < list.length; i++) {
    if (same(list[i].id, id)) return { i, s: 0 };
    const k = (list[i].stack ?? []).findIndex(x => same(x.id, id));
    if (k >= 0) return { i, s: k + 1 };
  }
  return null;
}

// Shift+Right (d 1), Shift+Left (d -1) in a stack of `behind` pictures behind its face, from place `s`: the place moved
// to, or null at its ends (no wrap, never out of the stack) and on a step that is no stack.
function stackStep(behind, s, d) {
  const to = s + d;
  return behind > 0 && to >= 0 && to <= behind ? to : null;
}
