'use strict';
// Full screen (docs/plans/01-PLAN-foundation.md 3.12, 3.13; docs/plans/executed/08-PLAN-fullscreen-zoom-info.md): the items of
// a pane's list, one at a time. Each shows at once from its largest thumbnail and is replaced by the full picture when
// that is decoded; the items either side are read ahead. A picture zooms (digits 0 to 9, + and -, the wheel, a region
// drawn with the right button; Esc cancels it) and moves (the left button, the arrows, Page Up / Down, Home / End while it does not
// fit); Ctrl+Left / Right / Home / End always go through the list, the plain keys when it fits. Escape takes it back
// to the size it opened in, then closes; Enter closes. Space pauses a video, Z switches the size mode, P the pixels zoomed in (smooth or squares), Alt+Space shows
// or hides the information. The sizes are worked out in fullscreenzoom.js.

const SizeModes = ['enlarge', 'shrink', 'fit', 'stretch'];
const SizeNames = { enlarge: 'Enlarge', shrink: 'Shrink', fit: 'Fit', stretch: 'Stretch' };

let items = [], index = 0, pane = '', mode = 'fit';
// A step that is a stack (docs/plans/executed/25-PLAN-fullscreen-stack.md): `stack` on it, the pictures behind its face; `sub`
// the place in it shown, 0 the face.
let sub = 0;
const stackOf = i => items[i]?.stack ?? [];
const itemAt = (i, s) => s > 0 ? stackOf(i)[s - 1] : items[i];
const current = () => itemAt(index, sub);
const sameId = (a, b) => String(a ?? '').toLowerCase() === String(b ?? '').toLowerCase();   // locate, stackStep: fullscreenzoom.js
// Every item, the pictures behind the faces too.
const allItems = () => items.flatMap(x => [x, ...(x.stack ?? [])]);
let fs = {};               // full screen's settings, from the host (FullScreenForm.Settings)
let keyMap = {};           // keys.json as the host merged it: "Comma" -> "video.back" (a video's keys, videoline.js videoKeyOp)
let infoOn = false;        // the information shown: Alt+Space, kept by the host while Imostra runs
const stage = document.getElementById('stage');
const ahead = new Map();   // url -> Image, the neighbours read ahead
// What is on the screen: { item, el, width, height (the picture's own pixels; 0 not known yet), view, opened (the view
// it opened in), loaded (the pixels the element has), full (its own size asked of the host) }.
let shown = null;
const details = new Map();   // id -> { props, place }: from the host, for the information

const $ = id => document.getElementById(id);
function post(msg) { window.chrome.webview.postMessage(msg); }
// The room for the picture: the screen less the information panel while it is open (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.1).
const sw = () => innerWidth - panelWidth(), sh = () => innerHeight;

function noteHide() {
  clearTimeout(note.timer);
  note.kept = false;
  $('note').classList.remove('on');
}

// `keep`: until another picture is shown (one that is not there any more, docs/plans/executed/07-PLAN-preload.md 3.8).
function note(text, keep = false) {
  const n = $('note');
  n.textContent = text;
  n.classList.add('on');
  clearTimeout(note.timer);
  note.kept = keep;
  if (!keep) note.timer = setTimeout(() => n.classList.remove('on'), 1400);
}

// ---------- The picture on the screen ----------

// A video: in its box, as before; it does not zoom. Turned a quarter by its control line (videoline.js), fitted on its
// turned size: the element as large as the turned box the other way round, turned about its middle.
function placeVideo(el, w, h) {
  const turned = shown?.line?.turned();
  const box = turned ? fitBox(h, w, sw(), sh(), mode, devicePixelRatio) : fitBox(w, h, sw(), sh(), mode, devicePixelRatio);
  const ew = turned ? box.h : box.w, eh = turned ? box.w : box.h;
  Object.assign(el.style, { width: `${ew}px`, height: `${eh}px`, left: `${(sw() - ew) / 2}px`, top: `${(sh() - eh) / 2}px` });
}

// The picture drawn as its view says: laid out at its own size, scaled by a transform (3.1).
function draw() {
  const s = shown;
  if (!s?.view || played(s.item.kind)) return;
  const v = s.view;
  Object.assign(s.el.style, { left: '0px', top: '0px', width: `${v.ow}px`, height: `${v.oh}px`, transformOrigin: '0 0',
    transform: `translate(${v.x}px, ${v.y}px) scale(${v.zx}, ${v.zy})`,
    imageRendering: fs.pixels === 'squares' && Math.max(v.zx, v.zy) > 1.0001 ? 'pixelated' : 'auto' });
  fullWhenNeeded();
  overview();
  info();
}

// The picture's own size known (or known better): the view it opens in, or the zoom kept as it looks.
function sized(w, h, reset) {
  const s = shown;
  if (!s || !w || !h) return;
  const ow = w / devicePixelRatio, oh = h / devicePixelRatio;
  if (s.view && !reset) {
    const k = s.view.ow / ow;
    s.view = { ...s.view, ow, oh, zx: s.view.zx * k, zy: s.view.zy * k };
    s.opened = modeView(ow, oh, sw(), sh(), mode);
  } else {
    s.opened = modeView(ow, oh, sw(), sh(), mode);
    // Zoomed or moved before: as it was left (3.1), so parts of several pictures can be compared.
    const k = kept.get(s.item.id);
    if (k) keep(s.item.id, k);   // used now: the last to be forgotten
    s.view = k ? keptView(k, ow, oh, sw(), sh()) : s.opened;
  }
  s.width = w;
  s.height = h;
  draw();
  if (reset) overview(true);
  if (reset && kept.has(s.item.id)) percent();   // opened zoomed: say how far
}

// Per picture, while Imostra runs (this page stays loaded): its zoom and the point in the middle of the screen, as it
// was left; the last KeptMax pictures zoomed or shown so, the one longest ago forgotten first. Escape and Z forget it.
const KeptMax = 200;
const kept = new Map();   // id -> keepView; in the order used, the oldest first
function keep(id, k) {
  kept.delete(id);
  kept.set(id, k);
  while (kept.size > KeptMax) kept.delete(kept.keys().next().value);
}

// A new view: drawn, kept for the picture, and what goes with a zoom or a move shown.
function setView(v, zoomed) {
  if (!shown?.view || !v) return;
  shown.view = v;
  if (sameView(v, shown.opened)) kept.delete(shown.item.id);
  else keep(shown.item.id, keepView(v, sw(), sh()));
  draw();
  if (zoomed) percent();
  overview(true);
}

const isPicture = () => !played(shown?.item.kind) && !!shown?.view;
const pictureFits = () => !isPicture() || fits(shown.view, sw(), sh());

// HEIC, TIFF, RAW come at the screen's size: zoomed past it, the picture at its own size is asked (3.5); the one
// shown meanwhile is scaled up.
function fullWhenNeeded() {
  const s = shown;
  if (!s || s.item.browser || s.full || !s.width || !s.loaded) return;
  if (s.view.ow * s.view.zx * devicePixelRatio <= s.loaded * 1.01) return;
  s.full = true;
  const url = s.item.url.replace(/([?&])w=\d+&h=\d+/, `$1w=${s.width}&h=${s.height}`);
  const big = Object.assign(new Image(), { decoding: 'async', src: url });
  big.onload = () => { if (shown === s) { s.el.src = big.src; s.loaded = big.naturalWidth; } };
}

// ---------- The zoom percentage and the overview frame (3.1, 3.3) ----------

function percent() {
  const el = $('zoom');
  if (!fs.zoomShow || !isPicture()) return el.classList.remove('on');
  el.textContent = percentText(shown.view);
  el.classList.add('on');
  clearTimeout(percent.timer);
  percent.timer = setTimeout(() => el.classList.remove('on'), Math.max(0.2, fs.zoomSeconds ?? 1.5) * 1000);
}

const OverviewSide = 200;   // CSS px, its longer side [chosen, not measured]

// Shown while the picture does not fit, after a zoom or move (`touched`), for the time set (0: as long as it does not fit).
function overview(touched) {
  overviewShown(touched);
  info();   // the information beside it, or not
}

function overviewShown(touched) {
  const el = $('overview');
  if (!fs.overview || !isPicture() || pictureFits()) { clearTimeout(overview.timer); return el.classList.remove('on'); }
  const v = shown.view, k = OverviewSide / Math.max(v.ow, v.oh);
  const w = v.ow * k, h = v.oh * k;
  const img = el.querySelector('img');
  if (img.getAttribute('src') !== shown.item.thumb) img.src = shown.item.thumb;
  Object.assign(el.style, { width: `${w}px`, height: `${h}px` });
  const part = shownPart(v, sw(), sh());
  Object.assign(el.querySelector('.mark').style, { left: `${part.left * w}px`, top: `${part.top * h}px`,
    width: `${part.width * w}px`, height: `${part.height * h}px` });
  el.className = `on ${fs.overviewPlace ?? 'bottom-right'}`;
  if (!touched && el.dataset.faded) el.classList.remove('on');
  if (!touched) return;
  delete el.dataset.faded;
  clearTimeout(overview.timer);
  const secs = fs.overviewSeconds ?? 3;
  if (secs > 0) overview.timer = setTimeout(() => { el.dataset.faded = '1'; el.classList.remove('on'); info(); }, secs * 1000);
}

// ---------- The information (3.6) ----------

function info() {
  const el = $('info');
  if (!infoOn || !shown) { el.hidden = true; return; }
  const d = details.get(shown.item.id);
  const lines = infoLines(fs.fields, infoValues(shown.item, index + 1, items.length, d?.props, d?.place, isPicture() ? shown.view : null), !!fs.infoEmpty);
  el.replaceChildren(...lines.map(l => Object.assign(document.createElement('span'), { className: 'field', textContent: l.text })));
  el.hidden = !lines.length;
  const place = fs.infoPlace ?? 'bottom';
  el.className = `${place} ${fs.infoAlign ?? 'start'} ${place === 'left' || place === 'right' ? 'down' : 'across'} ${fs.infoBackground === 'shadow' ? 'shadow' : 'band'}`;
  const band = fs.infoBandColour || '#000000';
  const alpha = Math.round(Math.min(100, Math.max(0, fs.infoBandOpacity ?? 50)) * 2.55).toString(16).padStart(2, '0');
  Object.assign(el.style, { color: fs.infoColour || '#ffffff', fontSize: `${fs.infoSize ?? 14}px`,
    background: fs.infoBackground === 'shadow' ? 'none' : band + alpha });
  // The overview frame at the same edge: it keeps the corner, the information goes beside it.
  const ovPlace = (fs.overviewPlace ?? 'bottom-right').split('-');
  el.style.margin = '0';
  if ($('overview').classList.contains('on')) {
    const room = `${OverviewSide + 24}px`;
    if (ovPlace[0] === place && ovPlace[1] !== 'center') el.style[ovPlace[1] === 'left' ? 'marginLeft' : 'marginRight'] = room;
    else if (ovPlace[1] === place) el.style[ovPlace[0] === 'top' ? 'marginTop' : 'marginBottom'] = room;
  }
}

function askDetails(item) {
  if (!item || played(item.kind) || details.has(item.id)) return;
  details.set(item.id, {});
  post({ op: 'details', id: item.id });
}

// ---------- A stack's mark (docs/plans/executed/25-PLAN-fullscreen-stack.md 3.2) ----------

// Where the picture shown is in its stack: "1 of 3", a burst's "shot 2 of 5"; hidden for a step that is no stack, and
// on the map.
function stackMark() {
  const el = $('stack');
  const n = stackOf(index).length + 1;
  if (mapMode || n < 2) { el.hidden = true; return; }
  el.textContent = `${items[index].burst ? 'shot ' : ''}${sub + 1} of ${n}`;
  el.title = 'Shift+Right, Shift+Left: through the stack';
  el.hidden = false;
}

// ---------- Going through the list ----------

// A video or music (docs/plans/executed/22-PLAN-media-server.md 3.5): played in a <video>, with the control line.
const played = kind => kind === 'video' || kind === 'audio';

function show(i, s = 0) {
  if (!items.length) return;
  index = Math.max(0, Math.min(items.length - 1, i));
  sub = Math.max(0, Math.min(stackOf(index).length, s));
  const item = current();
  stackMark();
  if (note.kept) { note.kept = false; $('note').classList.remove('on'); }
  $('paused').style.display = 'none';
  $('zoom').classList.remove('on');
  shown?.line?.dispose();   // the control line of the video shown before
  if (dvd && dvd.item !== item) dvdClose();
  if (item.dvd) dvdOpen(item);   // a DVD played as a DVD, with its menu (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7)
  else if (played(item.kind)) {
    const v = document.createElement('video');
    v.autoplay = true;
    v.poster = item.thumb;
    v.crossOrigin = 'anonymous';   // the stream server's link; a frame may be drawn (docs/plans/21-PLAN-video-streaming.md 3.4)
    playSource(v, item.url);   // an .mts through Media Source (mtsplayer.js)
    v.addEventListener('loadedmetadata', () => { if (shown?.el === v && v.videoWidth) { shown.width = v.videoWidth; shown.height = v.videoHeight; placeVideo(v, v.videoWidth, v.videoHeight); } });
    v.addEventListener('error', () => note(`${name(item)}: cannot be played here`));
    for (const ev of ['play', 'pause']) v.addEventListener(ev, () => { if (shown?.el === v) $('paused').style.display = v.paused ? 'block' : 'none'; });
    shown = { item, el: v, width: 16, height: 9 };
    placeVideo(v, 16 * 100, 9 * 100);
    stage.replaceChildren(v);
    // Its control line (docs/plans/21-PLAN-video-streaming.md 3.6), in place of the browser's controls.
    shown.line = videoLine(v, stage, { layout: () => placeVideo(v, shown.width || 1600, shown.height || 900), id: item.id, audio: item.kind === 'audio',
      chapters: item.chapters ?? [] });
    // A DVD's title (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.6): at its end the next title plays.
    if (item.chapters && index < items.length - 1) v.addEventListener('ended', () => { if (shown?.el === v) show(index + 1); });
  } else {
    // At once: the thumbnail, fitted to the screen meanwhile; at the picture's own size once that is known.
    const img = new Image();
    img.decoding = 'async';
    img.draggable = false;
    shown = { item, el: img, width: 0, height: 0, view: null, opened: null, loaded: 0, full: false };
    const s = shown;
    const full = ahead.get(item.url) ?? Object.assign(new Image(), { decoding: 'async', src: item.url });
    const thumb = new Image();
    thumb.src = item.thumb;
    thumb.onload = () => {
      if (shown !== s || img.dataset.full) return;
      img.src = thumb.src;
      const own = realSize(item, thumb);
      if (own) return sized(own.w, own.h, true);
      const box = fitBox(thumb.naturalWidth, thumb.naturalHeight, sw(), sh(), 'fit');
      Object.assign(img.style, { transform: 'none', width: `${box.w}px`, height: `${box.h}px`, left: `${(sw() - box.w) / 2}px`, top: `${(sh() - box.h) / 2}px` });
    };
    const swap = () => {
      if (shown !== s) return;
      img.dataset.full = '1';
      img.src = full.src;
      s.loaded = full.naturalWidth;
      // A type the browser shows: its own size is what it decoded. Another: the host's picture is screen-sized, its
      // own size comes with its details.
      const own = item.browser ? { w: full.naturalWidth, h: full.naturalHeight } : realSize(item, full) ?? { w: full.naturalWidth, h: full.naturalHeight };
      sized(own.w, own.h, !s.view || !s.width);
    };
    if (full.complete && full.naturalWidth) swap();
    else {
      full.onload = swap;
      full.onerror = () => {
        if (shown !== s) return;
        if (!img.src) note(`${name(item)}: cannot be shown`);
        post({ op: 'unreadable', id: item.id });   // still there? Not: said so, and the panes check its folder (plan 07 3.8)
      };
    }
    stage.replaceChildren(img);
  }
  readAhead();
  askDetails(item);
  info();
  overview(false);
  if (panelState.open) infoPanel().show([item.id]);   // the information panel: this picture's (plan 11 3.1)
  post({ op: 'seen', id: item.id });   // read ahead in the host: seen now (plan 07 3.2)
}

// ---------- A DVD played as a DVD (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7) ----------

// The host runs the disc's program (src/Media/Dvd/Player.cs) and says what to play: a run of cells as a VOB, the still
// after it, a menu's buttons and their picture. Here: the video, the buttons' picture over it, and what is done: the
// run's end; in a menu the arrow keys (the disc's own neighbours), Tab and Shift+Tab (the buttons in their order),
// Enter and Space (the selected one run), the mouse (the button under it selected, a click runs it); Backspace the
// title set's menu, Shift+Backspace the disc's title menu.
let dvd = null;   // { item, session, seg, v, url, overlay, still }

async function dvdOpen(item) {
  const d = dvd = { item, session: null, seg: null, v: null, url: null, overlay: null, still: 0 };
  shown = { item, el: null, width: 16, height: 9 };
  stage.replaceChildren();
  const m = await ask({ op: 'dvd', do: 'start', path: item.id });
  if (dvd !== d) { if (m.session) post({ op: 'dvd', do: 'close', session: m.session }); return; }
  if (m.error) return note(`${name(item)}: ${m.error}`, true);
  d.session = m.session;
  dvdApply(d, m);
}

function dvdClose() {
  if (!dvd) return;
  if (dvd.session) post({ op: 'dvd', do: 'close', session: dvd.session });
  clearTimeout(dvd.still);
  dvd = null;
}

async function dvdDo(what, more = {}) {
  const d = dvd;
  if (!d?.session) return;
  const m = await ask({ op: 'dvd', do: what, session: d.session, ...more });
  if (dvd === d && !m.error) dvdApply(d, m);
}

function dvdApply(d, m) {
  if (m.stop) return note(`${name(d.item)}: the disc has ended`, true);
  if (m.changed) {
    clearTimeout(d.still);
    d.seg = m;
    if (m.frame) dvdFrame(d, m);
    else if (d.v instanceof HTMLVideoElement && d.url === m.url) { d.v.currentTime = m.start ?? 0; d.v.play().catch(() => { }); }
    else dvdVideo(d, m);
  } else d.seg = { ...d.seg, selected: m.selected, overlay: m.overlay };
  dvdOverlay(d);
}

function dvdVideo(d, m) {
  shown?.line?.dispose();
  const v = document.createElement('video');
  v.autoplay = true;
  v.crossOrigin = 'anonymous';
  d.v = v;
  d.url = m.url;
  playSource(v, m.url);
  const fit = () => { placeVideo(v, shown?.width || 1600, shown?.height || 900); dvdOverlay(d); };
  v.addEventListener('loadedmetadata', () => { if (shown?.el === v && v.videoWidth) { shown.width = v.videoWidth; shown.height = v.videoHeight; fit(); } });
  // A title entered at a chapter: the run is the whole title, wound to the chapter.
  if (m.start > 0) v.addEventListener('loadedmetadata', () => { v.currentTime = m.start; }, { once: true });
  v.addEventListener('error', () => note(`${name(d.item)}: cannot be played here`));
  for (const ev of ['play', 'pause']) v.addEventListener(ev, () => { if (shown?.el === v) $('paused').style.display = v.paused && !d.seg?.buttons ? 'block' : 'none'; });
  // Its end: held while the still is 255 (a menu waiting for a button), else after the still the program goes on.
  v.addEventListener('ended', () => {
    if (dvd !== d || d.v !== v) return;
    const still = d.seg?.still ?? 0;
    if (still === 255) return;
    d.still = setTimeout(() => { if (dvd === d && d.v === v) dvdDo('ended'); }, still * 1000);
  });
  shown = { item: d.item, el: v, width: 16, height: 9 };
  placeVideo(v, 1600, 900);
  stage.replaceChildren(v, dvdOverlayImg(d));
  shown.line = videoLine(v, stage, { layout: fit, id: d.item.id, chapters: m.chapters ?? [] });
}

// The picture of the buttons, made anew with each run: the mouse over it selects, a click runs.
function dvdOverlayImg(d) {
  const img = d.overlay = Object.assign(document.createElement('img'), { className: 'dvd-overlay', draggable: false, alt: '' });
  img.addEventListener('pointermove', e => {
    const b = dvdButtonAt(d, e);
    if (b && b.n !== d.seg.selected) { d.seg.selected = b.n; dvdDo('select', { button: b.n }); }
    img.style.cursor = b ? 'pointer' : '';
  });
  img.addEventListener('click', e => {
    const b = dvdButtonAt(d, e);
    if (!b) return;
    e.stopPropagation();
    dvdDo('activate', { button: b.n });
  });
  img.addEventListener('dblclick', e => { if (dvdButtonAt(d, e)) e.stopPropagation(); });
  return img;
}

// A still menu (no sound: the host sends its picture, Still.cs): the picture at the disc's shape, its buttons over it;
// after its still the program goes on (255: until a button is run).
function dvdFrame(d, m) {
  shown?.line?.dispose();
  const pic = Object.assign(document.createElement('img'), { draggable: false, alt: '' });
  d.v = pic;
  d.url = m.url;
  const w = m.height * (m.wide ? 16 / 9 : 4 / 3), h = m.height;
  shown = { item: d.item, el: pic, width: w, height: h };
  pic.onload = () => { placeVideo(pic, w, h); dvdOverlay(d); };
  pic.src = m.frame;
  placeVideo(pic, w, h);
  stage.replaceChildren(pic, dvdOverlayImg(d));
  $('paused').style.display = 'none';
  // Shown as long as the run plays by the disc (at least a second), then its still.
  if (m.still !== 255) d.still = setTimeout(() => { if (dvd === d && d.v === pic) dvdDo('ended'); }, (Math.max(1, m.length ?? 0) + (m.still ?? 0)) * 1000);
}

// The buttons' picture over the video, its size and place; shown in a menu only.
function dvdOverlay(d) {
  const img = d.overlay, v = d.v;
  if (!img || !v) return;
  Object.assign(img.style, { left: v.style.left, top: v.style.top, width: v.style.width, height: v.style.height });
  img.hidden = !d.seg?.buttons?.length;
  if (d.seg?.overlay) { if (img.src !== d.seg.overlay) img.src = d.seg.overlay; }
  else img.removeAttribute('src');
}

// The button under the mouse, in the disc's picture's pixels.
function dvdButtonAt(d, e) {
  const r = d.overlay.getBoundingClientRect(), s = d.seg;
  if (!s?.buttons?.length || !r.width) return null;
  const x = (e.clientX - r.left) / r.width * s.width, y = (e.clientY - r.top) / r.height * s.height;
  return s.buttons.find(b => x >= b.x0 && x <= b.x1 && y >= b.y0 && y <= b.y1) ?? null;
}

// A key for the DVD; true when it took it.
function dvdKey(e) {
  if (e.key === 'Backspace' && !e.ctrlKey && !e.altKey) return dvdDo('menu', { title: e.shiftKey }), true;
  if (!dvd.seg?.buttons?.length || e.ctrlKey || e.altKey) return false;
  const keys = { ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right' };
  if (keys[e.key] && !e.shiftKey) return dvdDo('key', { key: keys[e.key] }), true;
  if (e.key === 'Tab') return dvdDo('key', { key: e.shiftKey ? 'previous' : 'next' }), true;
  if ((e.key === 'Enter' || e.key === ' ') && !e.shiftKey) return dvdDo('activate'), true;
  return false;
}

// The picture's own pixels from its details (HEIC, RAW: the host's picture is smaller); null when not known. Stored
// as the file has them, not turned (a RAW turned by its sidecar): swapped when `pic`, the picture shown, stands the
// other way.
function realSize(item, pic) {
  const p = details.get(item.id)?.props;
  const w = p?.['System.Image.HorizontalSize']?.[1], h = p?.['System.Image.VerticalSize']?.[1];
  if (!w || !h) return null;
  const swap = pic?.naturalWidth && pic.naturalHeight && w !== h && pic.naturalWidth !== pic.naturalHeight
    && w > h !== pic.naturalWidth > pic.naturalHeight;
  return swap ? { w: h, h: w } : { w, h };
}

// The pictures either side, read ahead (3.13: full screen never waits); the rest let go.
function readAhead() {
  const want = new Set();
  // The next and previous step's face, the one after; within a stack, its neighbours there too.
  const near = [1, -1, 2].map(d => items[index + d]);
  if (stackOf(index).length) near.push(itemAt(index, sub + 1), sub > 0 ? itemAt(index, sub - 1) : null);
  for (const it of near) {
    if (!it || played(it.kind)) continue;
    want.add(it.url);
    if (!ahead.has(it.url)) ahead.set(it.url, Object.assign(new Image(), { decoding: 'async', src: it.url }));
    askDetails(it);
  }
  for (const url of [...ahead.keys()]) if (!want.has(url) && url !== current()?.url) ahead.delete(url);
}

// A media server's item (an id `pidl:n`, docs/plans/executed/22-PLAN-media-server.md 3.4): the name the pane shows it by.
const name = item => item.name ?? item.id.slice(item.id.lastIndexOf('\\') + 1);

// `how`: 'enter' (Enter, a double-click) or 'escape'; full screen from Explorer shows Imostra only on Enter
// (docs/plans/executed/23-PLAN-open-from-explorer.md 3.11).
function close(how = 'escape') {
  // From the map (plan 09): the pane's cursor goes to the picture focused on it.
  const lastId = mapMode ? mapFocus : current()?.id ?? null;
  const face = !mapMode && sub > 0 ? items[index]?.id ?? null : null;   // a picture behind a stack's face (plan 25 3.4)
  mapMode = false;
  fromMap = false;
  document.body.classList.remove('map-mode');
  hoverHide?.();
  // Every video let go of: stopped and its source dropped, so nothing of it plays on once it is out of the page.
  for (const v of stage.querySelectorAll('video')) { v.pause(); v.removeAttribute('src'); v.load(); }
  dvdClose();
  shown?.line?.dispose();
  stage.replaceChildren();
  shown = null;
  ahead.clear();
  $('overview').classList.remove('on');
  $('zoom').classList.remove('on');
  $('info').hidden = true;
  panelHide();   // the information panel never outlives full screen (plan 11 3.1)
  showSeen = false;
  $('stack').hidden = true;
  post({ op: 'close', pane, id: lastId, face, how });
}

function setMode(m) {
  mode = m;
  if (played(shown?.item.kind)) placeVideo(shown.el, shown.width || 1600, shown.height || 900);
  else if (shown?.width) {
    kept.delete(shown.item.id);   // the new size mode, not the zoom it had
    sized(shown.width, shown.height, true);
  }
  note(SizeNames[m]);
  post({ op: 'size', size: m });
}

// Escape (3.3): back to the size the picture opened in; at that size, or fitted, closes.
function escape() {
  const s = shown;
  if (isPicture() && !sameView(s.view, s.opened) && !isFitted(s.view, sw(), sh())) return setView(s.opened, true);
  closeAsked('escape');
}

// Full screen ended by its keys or a double-click: changes in the information panel asked about first (plan 11 3.8).
async function closeAsked(how = 'escape') {
  if (panelState.open && !(await panelClose())) return;
  close(how);
}

// ---------- Keys ----------

function copyPath() {
  const id = mapMode ? mapFocus : current()?.id;
  if (!id) return;
  post({ op: 'copyText', text: id });
  note(`Copied ${id}`);
}

// A MIDI file without a SoundFont (docs/plans/executed/29-PLAN-midi.md 3.4; mtsplayer.js midiNotice): one chosen, it plays.
window.midiPick = async () => {
  const m = await ask({ op: 'midiSoundFontPick' });
  if (m.file && items.length) show(index, sub);
};

// ---------- Deleting (docs/plans/executed/31-PLAN-delete-in-fullscreen.md) ----------

// The question shown (3.4): { keys: { y: { value, label } }, done }. Answered by its keys or buttons alone; Esc
// cancels (null); Enter and every other key do nothing while it shows.
let asking = null, deleting = false;
function askKeys(text, keys) {
  const el = $('ask');
  const answer = value => {
    el.hidden = true;
    const done = asking?.done;
    asking = null;
    done?.(value);
  };
  const buttons = Object.entries(keys).map(([k, a]) =>
    Object.assign(document.createElement('button'), { textContent: `${a.label} (${k.toUpperCase()})`, onclick: () => answer(a.value) }));
  buttons.push(Object.assign(document.createElement('button'), { textContent: 'Cancel (Esc)', onclick: () => answer(null) }));
  el.replaceChildren(Object.assign(document.createElement('div'), { textContent: text }),
    Object.assign(document.createElement('div'), { className: 'ask-keys' }));
  el.lastChild.append(...buttons);
  el.hidden = false;
  return new Promise(done => { asking = { keys, done, answer }; });
}
function askKey(e) {
  e.preventDefault();
  const k = e.key.toLowerCase();
  if (k === 'escape') return asking.answer(null);
  if (k in asking.keys && !e.ctrlKey && !e.altKey) asking.answer(asking.keys[k].value);
}

// Del, Alt+Del (to the Recycle Bin) or Shift+Del (permanently) by keys.json, as in a pane: true for permanently,
// false for the Recycle Bin, null for another key.
function deleteKind(e) {
  const call = keyMap?.[videoKeyStroke(e)];
  const name = Array.isArray(call) ? call[0] : call;
  return name === 'item.delete' || name === 'item.deleteDisk' ? false : name === 'item.deletePermanent' ? true : null;
}

// The file shown deleted (3.2 - 3.6): on a stack's face as deleteStack says, inside a stack the picture alone; asked
// first as deleteAsk says (deleting permanently always asks); then the next one shown, the previous at the end, and
// with nothing left full screen closed.
async function deleteShown(permanent) {
  const item = current();
  if (!item || item.dvd || deleting) return;   // a DVD played as a DVD is a folder: not deleted here
  const face = sub === 0 && stackOf(index).length > 0;
  let whole = false, asked = false;
  if (face) {
    const how = fs.deleteStack ?? 'frontOnly';
    if (how === 'ask') {
      const a = await askKeys(permanent ? 'Delete permanently the front picture only, or the whole stack? This cannot be undone.'
        : 'Move the front picture only, or the whole stack, to the Recycle Bin?',
        { f: { value: 'front', label: 'Front picture only' }, w: { value: 'whole', label: 'Whole stack' } });
      if (!a) return;
      whole = a === 'whole';
      asked = true;
    } else whole = how === 'wholeStack';
  }
  if (!asked && (permanent || fs.deleteAsk !== false)) {
    const what = whole ? `${name(item)} and the rest of its stack` : name(item);
    const a = await askKeys(permanent ? `Delete ${what} permanently? This cannot be undone.` : `Move ${what} to the Recycle Bin?`,
      { y: { value: 'yes', label: 'Yes' }, n: { value: 'no', label: 'No' } });
    if (a !== 'yes') return;
  }
  const ids = whole ? [items[index].id, ...stackOf(index).map(x => x.id)] : [item.id];
  // A video or sound let go of first (3.6), so Windows can delete its file.
  for (const v of stage.querySelectorAll('video')) { v.pause(); v.removeAttribute('src'); v.load(); }
  deleting = true;
  note('Deleting...', true);
  const m = await ask({ op: 'delete', ids, permanent });
  deleting = false;
  noteHide();
  const gone = new Set((m.gone ?? []).map(id => id.toLowerCase()));
  if (!gone.size) {
    show(index, sub);   // as it was (a video started again)
    return void note(m.error ? `Not deleted: ${m.error}` : 'Not deleted', true);
  }
  removeGone(gone);
}

// The files deleted taken out of the list (3.3): a stack's next picture becomes its front; the item in the place of the
// one gone shows, the previous one when it was the last; nothing left: full screen closes.
function removeGone(gone) {
  const isGone = x => gone.has(x.id.toLowerCase());
  const at = index, atSub = sub;
  let stackLeft = 0;
  const next = [];
  items.forEach((it, i) => {
    const rest = (it.stack ?? []).filter(x => !isGone(x));
    if (i === at) stackLeft = rest.length;
    if (!isGone(it)) next.push(rest.length === (it.stack?.length ?? 0) ? it : { ...it, stack: rest });
    else if (rest.length) next.push({ ...rest[0], burst: it.burst, stack: rest.slice(1) });
  });
  if (!next.length) {
    items = [];
    return close('escape');
  }
  const kept = next.length === items.length;   // the item there stays, its stack the shorter
  items = next;
  readAhead();
  show(kept ? at : Math.min(at, items.length - 1), kept ? Math.min(atSub, stackLeft) : 0);
}

addEventListener('keydown', e => {
  const k = e.key;
  if (asking) return askKey(e);   // a question shows: its keys alone
  // Ctrl+Alt+C, as in a pane (item.copyPathsLine): the full path of the picture shown (on the map: the focused one)
  // to the clipboard.
  if (e.ctrlKey && e.altKey && !e.shiftKey && e.code === 'KeyC') { e.preventDefault(); return copyPath(); }
  if (mapMode) return void mapKey(e);   // the map's keys (fullscreenmap.js)
  // Ctrl+E, then L, R, U, H or V: the picture shown turned or flipped without loss (docs/plans/executed/13-PLAN-rotate.md 3.9).
  if (turnChord && !['Control', 'Shift', 'Alt'].includes(k)) {
    turnChord = false;
    noteHide();
    e.preventDefault();
    const how = { l: 'Left', r: 'Right', u: 'Half', h: 'FlipHorizontal', v: 'FlipVertical' }[k.toLowerCase()];
    if (how) turnShown(how);
    return;
  }
  if (e.ctrlKey && !e.altKey && !e.shiftKey && (k === 'e' || k === 'E')) {
    e.preventDefault();
    turnChord = true;
    return void note('Ctrl+E, ... (L, R, U, H, V; Esc: none)', true);
  }
  // A DVD's menu: its buttons by the keys (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7).
  if (dvd && dvdKey(e)) return e.preventDefault();
  // Delete (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.1): the file shown, by the keys a pane has for it.
  const permanent = deleteKind(e);
  if (permanent !== null) { e.preventDefault(); return void deleteShown(permanent); }
  // A video: its keys from keys.json (video.*: Space, Comma, ., /), on its control line (docs/plans/21-PLAN-video-streaming.md 3.6).
  const videoOp = shown?.line ? videoKeyOp(keyMap, videoKeyStroke(e)) : null;
  if (videoOp) { e.preventDefault(); return void shown.line[videoOp](); }
  // A picture: M to the map (back to it when opened from it), Escape back to the map when opened from it (plan 09 3.6).
  if ((k === 'm' || k === 'M') && !e.ctrlKey && !e.altKey) { e.preventDefault(); return mapBack(); }
  if (k === 'Escape' && fromMap) { e.preventDefault(); return mapBack(); }
  // Esc while a region is drawn: that region cancelled, nothing else.
  if (k === 'Escape' && drag?.button === 2) {
    drag = null;
    $('region').hidden = true;
    return e.preventDefault();
  }
  // Alt+Space: the information on or off, for every full screen while Imostra runs (3.6).
  if (e.altKey && (e.code === 'Space' || k === ' ')) {
    toggleInfo();
    return e.preventDefault();
  }
  if (e.altKey) return;
  // I: the information panel opened pinned, or closed however it was opened (plan 11 3.1).
  if ((k === 'i' || k === 'I') && !e.ctrlKey && !e.shiftKey) {
    e.preventDefault();
    return void (panelState.open ? panelClose() : panelOpen(true));
  }
  // Shift+Right, Shift+Left: within the stack only, stopping at its ends (plan 25 3.3).
  if (e.shiftKey && !e.ctrlKey && (k === 'ArrowRight' || k === 'ArrowLeft')) {
    e.preventDefault();
    const to = stackStep(stackOf(index).length, sub, k === 'ArrowRight' ? 1 : -1);
    return void (to != null && stepTo(index, to));
  }
  const picture = isPicture(), fitting = pictureFits();
  const step = d => stepTo(d === 'first' ? 0 : d === 'last' ? items.length - 1 : index + d);
  const stepKeys = { ArrowRight: 1, PageDown: 1, ArrowLeft: -1, PageUp: -1, Home: 'first', End: 'last' };
  if (e.ctrlKey && (k === 'ArrowRight' || k === 'ArrowLeft' || k === 'Home' || k === 'End')) step(stepKeys[k]);
  else if (k in stepKeys && (fitting || !picture)) step(stepKeys[k]);
  else if (picture && !fitting && moved(shown.view, k, sw(), sh())) setView(moved(shown.view, k, sw(), sh()), false);
  else if (picture && !e.ctrlKey && /^[0-9]$/.test(k)) setView(toLevel(shown.view, +k, fs.levelFactor ?? 1.5, sw(), sh()), true);
  else if (picture && (k === '+' || k === '=')) setView(zoomBy(shown.view, fs.levelFactor ?? 1.5, sw() / 2, sh() / 2, sw(), sh()), true);
  else if (picture && (k === '-' || k === '_')) setView(zoomBy(shown.view, 1 / (fs.levelFactor ?? 1.5), sw() / 2, sh() / 2, sw(), sh()), true);
  else if (k === 'Escape') escape();
  else if (k === 'Enter') closeAsked('enter');
  else if (k === ' ') {
    const v = stage.querySelector('video');
    if (!v) return void stepTo(index + 1);
    if (v.paused) v.play(); else v.pause();
    $('paused').style.display = v.paused ? 'block' : 'none';
  } else if (k === 'z' || k === 'Z') setMode(SizeModes[(SizeModes.indexOf(mode) + (e.shiftKey ? 3 : 1)) % 4]);
  else if ((k === 'p' || k === 'P') && !e.ctrlKey) {
    // P: the pixels zoomed in smooth or squares, at once; kept as the setting, as Z keeps the size mode.
    fs.pixels = fs.pixels === 'squares' ? 'smooth' : 'squares';
    draw();
    note(fs.pixels === 'squares' ? 'Pixels: squares' : 'Pixels: smooth');
    post({ op: 'pixels', pixels: fs.pixels });
  }
  else return;
  e.preventDefault();
});

// ---------- Turning (docs/plans/executed/13-PLAN-rotate.md 3.9) ----------

let turnChord = false;   // Ctrl+E pressed: the next key says which turn
async function turnShown(how) {
  if (!shown || !isPicture()) return note('Only a picture is turned.');
  if (panelState.open && panel?.dirty() && !(await panel.leave())) return;   // the panel's changes first (plan 11 3.8)
  note('Turning...', true);
  post({ op: 'turn', id: shown.item.id, how });
}
// The host's answer: the picture shown again, turned (its new address), or the reason it was not.
function turned(m) {
  if (m.error) return note(m.error, true);
  const item = allItems().find(x => x.id === m.id);
  if (!item) return;
  ahead.delete(item.url);
  Object.assign(item, { url: m.url, thumb: m.thumb });
  kept.delete(item.id);   // its zoom was of the old way round
  details.delete(item.id);
  // Its partial edge blocks dropped (docs/plans/executed/13-PLAN-rotate.md 3.5): said what went.
  if (m.dropped) note(`${m.dropped} dropped.`); else noteHide();
  if (shown?.item === item) show(index, sub);
}

// Pictures whose .xmp sidecar was made, changed or removed (FullScreenForm.Changed): their new addresses; the one shown
// is shown again (another way round, perhaps).
function sidecarChanged(m) {
  let again = false;
  for (const c of m.items ?? []) {
    const item = allItems().find(x => sameId(x.id, c.id));
    if (!item) continue;
    ahead.delete(item.url);
    Object.assign(item, { url: c.url, thumb: c.thumb });
    kept.delete(item.id);
    details.delete(item.id);
    if (shown?.item === item) again = true;
  }
  if (again) show(index, sub);
}

// Alt+Space: here, or from the host when the key went to the window (FullScreenForm).
function toggleInfo() {
  infoOn = !infoOn;
  post({ op: 'info', on: infoOn });
  info();
}

// ---------- The mouse (3.2) ----------

// The wheel zooms around the point under the mouse, by its own factor a notch.
addEventListener('wheel', e => {
  if (mapMode || !isPicture() || !e.deltaY || e.target.closest?.('#panel')) return;
  e.preventDefault();
  const f = fs.wheelFactor ?? 1.05;
  setView(zoomBy(shown.view, e.deltaY < 0 ? f : 1 / f, e.clientX, e.clientY, sw(), sh()), true);
}, { passive: false });

// Left: the picture moved while it does not fit. Right: a region drawn, zoomed to fill the screen; Esc cancels it.
let drag = null;
addEventListener('pointerdown', e => {
  if (mapMode || !isPicture() || (e.button !== 0 && e.button !== 2) || e.target.closest?.('#panel')) return;
  drag = { button: e.button, x: e.clientX, y: e.clientY, view: shown.view, id: e.pointerId };
  document.documentElement.setPointerCapture?.(e.pointerId);
});
addEventListener('pointermove', e => {
  if (!drag || !isPicture()) return;
  if (drag.button === 0) {
    if (!pictureFits()) setView(moveBy(drag.view, e.clientX - drag.x, e.clientY - drag.y, sw(), sh()), false);
    return;
  }
  const r = $('region');
  Object.assign(r.style, { left: `${Math.min(drag.x, e.clientX)}px`, top: `${Math.min(drag.y, e.clientY)}px`,
    width: `${Math.abs(e.clientX - drag.x)}px`, height: `${Math.abs(e.clientY - drag.y)}px` });
  r.hidden = Math.abs(e.clientX - drag.x) < RegionMin && Math.abs(e.clientY - drag.y) < RegionMin;
});
addEventListener('pointerup', e => {
  if (!drag) return;
  const d = drag;
  drag = null;
  $('region').hidden = true;
  if (d.button !== 2 || !isPicture()) return;
  const v = regionView(shown.view, { x: Math.min(d.x, e.clientX), y: Math.min(d.y, e.clientY),
    w: Math.abs(e.clientX - d.x), h: Math.abs(e.clientY - d.y) }, sw(), sh());
  if (v) setView(v, true);
});
addEventListener('contextmenu', e => { if (!e.target.closest?.('#panel input, #panel textarea')) e.preventDefault(); });   // full screen has no menu
addEventListener('dblclick', e => { if (!mapMode && !e.target.closest?.('#panel, .vl-line, .vl-pop')) closeAsked('enter'); });
addEventListener('resize', () => {
  if (played(shown?.item.kind)) placeVideo(shown.el, shown.width || 1600, shown.height || 900);
  else if (shown?.width) sized(shown.width, shown.height, true);
});

// ---------- The information panel (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.1) ----------

// Opened by I (pinned: until I or the end of full screen) or by the mouse pushed against the right edge (not pinned:
// it closes when the mouse leaves it); the pin in its header switches. Its width a setting, dragged at its left edge.
const panelState = { open: false, pinned: false, width: 400 };
let panel = null;
function panelWidth() { return panelState.open ? Math.min(panelState.width, Math.max(200, innerWidth - 200)) : 0; }
const answers = new Map();
let lastAsk = 0;
function ask(msg) {
  const req = ++lastAsk;
  return new Promise(done => { answers.set(req, done); post({ ...msg, req }); });
}
function infoPanel() {
  if (panel) return panel;
  panel = new InfoPanel($('panel'), {
    ask,
    settings: () => ({ keepDates: fs.infoKeepDates, unsaved: fs.infoUnsaved }),
    setSetting: (name, value) => post({ op: 'setSetting', name, value }),
    picture: () => played(shown?.item.kind) ? undefined : shown?.el ?? null,
    pin: { pinned: () => panelState.pinned, toggle: () => { panelState.pinned = !panelState.pinned; } },
  });
  // Its left edge dragged: its width, kept as the setting infoPanelWidth.
  const grip = Object.assign(document.createElement('div'), { className: 'ip-resize' });
  $('panel').append(grip);
  grip.addEventListener('pointerdown', e => {
    e.preventDefault();
    grip.setPointerCapture(e.pointerId);
    const move = m => { panelState.width = Math.round(Math.min(innerWidth - 200, Math.max(260, innerWidth - m.clientX))); panelPlaced(); };
    const up = () => {
      grip.removeEventListener('pointermove', move);
      grip.removeEventListener('pointerup', up);
      post({ op: 'setSetting', name: 'infoPanelWidth', value: panelState.width });
    };
    grip.addEventListener('pointermove', move);
    grip.addEventListener('pointerup', up);
  });
  $('panel').addEventListener('mouseleave', () => { if (panelState.open && !panelState.pinned) panelClose(); });
  return panel;
}
// The panel's room set, and the picture fitted in what is left (a zoomed picture keeps its zoom).
function panelPlaced() {
  document.body.style.setProperty('--panel-w', `${panelWidth()}px`);
  if (played(shown?.item.kind)) placeVideo(shown.el, shown.width || 1600, shown.height || 900);
  else if (shown?.width) sized(shown.width, shown.height, !shown.view || sameView(shown.view, shown.opened));
}
function panelOpen(pinned) {
  if (panelState.open || mapMode) return;
  Object.assign(panelState, { open: true, pinned });
  $('panel').hidden = false;
  panelPlaced();
  infoPanel().show(shown ? [shown.item.id] : []);
}
// Closed (changes asked about first, 3.8): false when the user stays.
async function panelClose() {
  if (!panelState.open) return true;
  if (panel && !(await panel.leave())) return false;
  panelHide();
  return true;
}
function panelHide() {
  if (!panelState.open) return;
  panelState.open = false;
  panel?.revert();
  $('panel').hidden = true;
  panelPlaced();
}
// To another picture: changes in the panel asked about first (3.8).
async function stepTo(i, s = 0) {
  if (panelState.open && panel?.dirty() && !(await panel.leave())) return;
  show(i, s);
}
// The mouse pushed against the right edge: the panel, not pinned.
addEventListener('mousemove', e => {
  if (!panelState.open && !mapMode && items.length && e.clientX >= innerWidth - 2) panelOpen(false);
});

// ---------- From the host ----------

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  if (m.event === 'answer') {   // the information panel's requests (ask)
    answers.get(m.req)?.(m);
    answers.delete(m.req);
    return;
  }
  if (m.event === 'details') {
    const d = details.get(m.id) ?? {};
    d.props = m.props ?? {};
    details.set(m.id, d);
    // HEIC, RAW: now its own size is known, the zoom is kept as it looks.
    if (shown?.item.id === m.id && !shown.item.browser && shown.view && realSize(shown.item, shown.el)) {
      const own = realSize(shown.item, shown.el);
      if (own.w !== shown.width || own.h !== shown.height) sized(own.w, own.h, sameView(shown.view, shown.opened) || kept.has(m.id));
    }
    if (shown?.item.id === m.id) info();
    return;
  }
  if (m.event === 'toggleInfo') return shown && toggleInfo();  if (m.event === 'locations') return mapLocations(m.found ?? {});
  // The window closed by Windows (Alt+F4, the taskbar): closed here as by Escape, so a video or DVD stops with it
  // (it played on, hidden, until full screen opened again).
  if (m.event === 'close') return shown || mapMode ? close('escape') : undefined;
  if (m.event === 'turned') return turned(m);
  if (m.event === 'sidecarChanged') return sidecarChanged(m);
  if (m.event === 'gone') {
    if (shown?.item.id === m.id) note(`${name(shown.item)} is not there any more: its drive or folder is gone`, true);
    return;
  }
  if (m.event === 'place') {
    const d = details.get(m.id) ?? {};
    d.place = m.place;
    details.set(m.id, d);
    if (shown?.item.id === m.id) info();
    return;
  }
  // Full screen from Explorer (docs/plans/executed/23-PLAN-open-from-explorer.md 3.9): the folder's items come after the file
  // shown, and again in a following pane's order; the one shown stays (`m.id` empty: the one shown now).
  if (m.event === 'list') {
    if (!showSeen) return void (pendingList = m);   // came before its show: taken once that is there
    pendingList = null;
    const at = locate(m.items, current()?.id ?? m.id);
    if (!at) return;
    items = m.items;
    index = at.i;
    sub = at.s;
    stackMark();
    readAhead();
    info();
    return;
  }
  if (m.event !== 'show') return;
  items = m.items;
  pane = m.pane;
  mode = SizeModes.includes(m.size) ? m.size : 'fit';
  fs = m.settings ?? {};
  keyMap = m.keys ?? {};
  infoOn = !!m.infoOn;
  // The information panel: its width, and the window's look (its colours and font, not full screen's black).
  panelState.width = Number(fs.infoWidth) || panelState.width;
  if (m.look?.colours) for (const [name, [r, g, b]] of Object.entries(m.look.colours)) $('panel').style.setProperty(name, `rgb(${r}, ${g}, ${b})`);
  if (m.look?.font) $('panel').style.setProperty('--ip-font', m.look.font);
  if (m.look?.size) $('panel').style.setProperty('--ip-size', `${m.look.size}px`);
  ahead.clear();
  details.clear();
  mapThumb = m.mapThumb ?? mapThumb;
  if (m.map) return mapOpen(items, items[m.index]?.id ?? null);   // the map (docs/plans/executed/09-PLAN-map.md)
  mapMode = false;
  fromMap = false;
  document.body.classList.remove('map-mode');
  showSeen = true;
  const start = m.id ? locate(items, m.id) : null;   // a picture behind a face asked for (plan 25 3.1)
  show(start?.i ?? m.index, start?.s ?? 0);
  if (pendingList) {   // full screen from Explorer: its folder's list came first
    const list = pendingList;
    pendingList = null;
    const at = locate(list.items, current()?.id);
    if (at) {
      items = list.items;
      index = at.i;
      sub = at.s;
      stackMark();
      readAhead();
      info();
    }
  }
});
let pendingList = null, showSeen = false;
