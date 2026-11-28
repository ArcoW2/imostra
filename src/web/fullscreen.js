'use strict';
// Full screen (docs/plans/01-PLAN-foundation.md 3.12, 3.13): the items of a pane's list, one at a time. Each shows at
// once from its largest thumbnail, enlarged, and is replaced by the full picture when that is decoded; the items
// either side are read ahead. Left / Right / wheel / Home / End go through the list, Escape or Enter closes, Space
// pauses a video, Z switches the size mode: Enlarge, Shrink, Fit, Stretch.

const SizeModes = ['enlarge', 'shrink', 'fit', 'stretch'];
const SizeNames = { enlarge: 'Enlarge', shrink: 'Shrink', fit: 'Fit', stretch: 'Stretch' };

let items = [], index = 0, pane = '', mode = 'fit';
const stage = document.getElementById('stage');
const ahead = new Map();   // url -> Image, the neighbours read ahead
let shown = null;          // { item, el, width, height } of what is on the screen

function post(msg) { window.chrome.webview.postMessage(msg); }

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

function place(el, w, h) {
  const box = fitBox(w, h, innerWidth, innerHeight, mode, devicePixelRatio);
  Object.assign(el.style, { width: `${box.w}px`, height: `${box.h}px`, left: `${(innerWidth - box.w) / 2}px`, top: `${(innerHeight - box.h) / 2}px` });
}

function note(text) {
  const n = document.getElementById('note');
  n.textContent = text;
  n.classList.add('on');
  clearTimeout(note.timer);
  note.timer = setTimeout(() => n.classList.remove('on'), 1400);
}

function show(i) {
  if (!items.length) return;
  index = Math.max(0, Math.min(items.length - 1, i));
  const item = items[index];
  document.getElementById('paused').style.display = 'none';
  if (item.kind === 'video') {
    const v = document.createElement('video');
    v.autoplay = true;
    v.controls = true;
    v.poster = item.thumb;
    v.src = item.url;
    v.addEventListener('loadedmetadata', () => { if (shown?.el === v) { shown.width = v.videoWidth; shown.height = v.videoHeight; place(v, v.videoWidth, v.videoHeight); } });
    v.addEventListener('error', () => note(`${name(item)}: cannot be played here`));
    shown = { item, el: v, width: 16, height: 9 };
    place(v, 16 * 100, 9 * 100);
    stage.replaceChildren(v);
  } else {
    // At once: the thumbnail, at the size the picture will have (its proportions known when it loads).
    const img = new Image();
    img.decoding = 'async';
    shown = { item, el: img, width: 0, height: 0 };
    const full = ahead.get(item.url) ?? Object.assign(new Image(), { decoding: 'async', src: item.url });
    const thumb = new Image();
    thumb.src = item.thumb;
    const sized = (w, h) => { if (shown?.el === img) { shown.width = w; shown.height = h; place(img, w, h); } };
    thumb.onload = () => {
      if (shown?.el !== img || img.dataset.full) return;
      img.src = thumb.src;
      // At the full picture's size when the pane knows it (item.width), else fitted to the screen meanwhile.
      if (item.width && item.height) return sized(item.width, item.height);
      const box = fitBox(thumb.naturalWidth, thumb.naturalHeight, innerWidth, innerHeight, 'fit');
      Object.assign(img.style, { width: `${box.w}px`, height: `${box.h}px`, left: `${(innerWidth - box.w) / 2}px`, top: `${(innerHeight - box.h) / 2}px` });
    };
    const swap = () => {
      if (shown?.el !== img) return;
      img.dataset.full = '1';
      img.src = full.src;
      sized(full.naturalWidth, full.naturalHeight);
    };
    if (full.complete && full.naturalWidth) swap();
    else {
      full.onload = swap;
      full.onerror = () => { if (shown?.el === img && !img.src) note(`${name(item)}: cannot be shown`); };
    }
    stage.replaceChildren(img);
  }
  readAhead();
  post({ op: 'seen', id: item.id });   // read ahead in the host: seen now (plan 07 3.2)
}

// The pictures either side, read ahead (3.13: full screen never waits); the rest let go.
function readAhead() {
  const want = new Set();
  for (const d of [1, -1, 2]) {
    const it = items[index + d];
    if (!it || it.kind === 'video') continue;
    want.add(it.url);
    if (!ahead.has(it.url)) ahead.set(it.url, Object.assign(new Image(), { decoding: 'async', src: it.url }));
  }
  for (const url of [...ahead.keys()]) if (!want.has(url) && url !== items[index]?.url) ahead.delete(url);
}

const name = item => item.id.slice(item.id.lastIndexOf('\\') + 1);

function close() {
  stage.querySelector('video')?.pause();
  stage.replaceChildren();
  shown = null;
  ahead.clear();
  post({ op: 'close', pane, id: items[index]?.id ?? null });
}

function setMode(m) {
  mode = m;
  if (shown) place(shown.el, shown.width || 1600, shown.height || 900);
  note(SizeNames[m]);
  post({ op: 'size', size: m });
}

addEventListener('keydown', e => {
  const k = e.key;
  if (k === 'ArrowRight' || k === 'PageDown') show(index + 1);
  else if (k === 'ArrowLeft' || k === 'PageUp') show(index - 1);
  else if (k === 'Home') show(0);
  else if (k === 'End') show(items.length - 1);
  else if (k === 'Escape' || k === 'Enter') close();
  else if (k === ' ') {
    const v = stage.querySelector('video');
    if (!v) return show(index + 1);
    if (v.paused) v.play(); else v.pause();
    document.getElementById('paused').style.display = v.paused ? 'block' : 'none';
  } else if (k === 'z' || k === 'Z') setMode(SizeModes[(SizeModes.indexOf(mode) + (e.shiftKey ? 3 : 1)) % 4]);
  else return;
  e.preventDefault();
});

addEventListener('wheel', e => {
  if (e.target instanceof HTMLVideoElement && e.ctrlKey) return;
  show(index + (e.deltaY > 0 ? 1 : -1));
}, { passive: true });

addEventListener('dblclick', close);
addEventListener('resize', () => { if (shown) place(shown.el, shown.width || 1600, shown.height || 900); });

window.chrome?.webview?.addEventListener('message', e => {
  const m = e.data;
  if (m.event !== 'show') return;
  items = m.items;
  pane = m.pane;
  mode = SizeModes.includes(m.size) ? m.size : 'fit';
  ahead.clear();
  show(m.index);
});
