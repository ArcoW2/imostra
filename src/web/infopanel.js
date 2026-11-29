'use strict';
// The information panel (docs/plans/11-PLAN-fullscreen-info-panel.md): a picture's information (every property of its
// Details, grouped), its histogram and its description, editable; changes kept and marked until Save writes them all
// (the host, off the window's thread), Revert drops them. Used by full screen (fullscreen.js, its right edge) and the
// Edit info pane (3.12). Several pictures (3.6): a field the same in all shows its value, a different one is blank and
// marked; a change goes to all.
//
// new InfoPanel(root, { ask(msg) -> Promise, settings() -> { keepDates, unsaved, histogram }, setSetting(name, value),
//   picture() -> an <img> of the picture shown or null, pin: { pinned() , toggle() } | null })

const InfoTabs = [['info', 'Information'], ['histogram', 'Histogram'], ['description', 'Description']];
const DescriptionFields = ['System.Title', 'System.Subject', 'System.Keywords', 'System.Author', 'System.Copyright'];
const HistogramViews = [['lumrgb', 'Luminance and RGB'], ['lum', 'Luminance'], ['rgb', 'RGB'], ['r', 'Red'], ['g', 'Green'], ['b', 'Blue']];
const HistogramSide = 512;   // the long side the picture is counted at, CSS px; chosen, not measured
// Windows' stars as System.Rating holds them (0 to 99).
const RatingOfStars = [0, 1, 25, 50, 75, 99];
const starsOf = rating => rating == null ? 0 : rating >= 88 ? 5 : rating >= 63 ? 4 : rating >= 38 ? 3 : rating >= 13 ? 2 : rating >= 1 ? 1 : 0;

class InfoPanel {
  constructor(root, host) {
    this.root = root;
    this.host = host;
    this.ids = [];
    this.data = null;           // { groups, count } as the host read it
    this.edits = new Map();     // name -> value as edited
    this.tab = (() => { try { return localStorage.getItem('imostra.infoTab') || 'info'; } catch { return 'info'; } })();
    this.reading = 0;
    root.classList.add('ip');
    root.innerHTML = '<div class="ip-head"><span class="ip-title"></span><button class="ip-pin"></button></div>' +
      '<div class="ip-tabs"></div><div class="ip-body"></div>' +
      '<div class="ip-foot"><span class="ip-status"></span><button class="ip-revert">Revert</button><button class="ip-save">Save</button></div>';
    this.el = name => root.querySelector(`.ip-${name}`);
    for (const [id, label] of InfoTabs) {
      const b = Object.assign(document.createElement('button'), { textContent: label });
      b.dataset.tab = id;
      b.addEventListener('click', () => this.showTab(id));
      this.el('tabs').append(b);
    }
    this.el('save').addEventListener('click', () => this.save());
    this.el('revert').addEventListener('click', () => this.revert());
    const pin = this.el('pin');
    pin.hidden = !host.pin;
    pin.innerHTML = '<svg viewBox="0 0 16 16"><path d="M5 1h6l-1 5 3 3H9v6l-1 0-1-6H3l3-3z"/></svg>';
    pin.addEventListener('click', () => { host.pin?.toggle(); this.drawPin(); });
    // Keys in a field stay in the field (3.9): full screen's keys do not act. Escape leaves the field; Ctrl+S saves.
    root.addEventListener('keydown', e => {
      if (e.ctrlKey && !e.altKey && (e.key === 's' || e.key === 'S')) {
        e.preventDefault();
        e.stopPropagation();
        if (this.dirty()) this.save();
        return;
      }
      if (!e.target.closest('input, textarea, select')) return;
      if (e.key === 'Escape') {
        e.preventDefault();
        e.target.blur();
      }
      e.stopPropagation();
    });
    this.showTab(this.tab);
  }

  drawPin() {
    const on = !!this.host.pin?.pinned();
    const pin = this.el('pin');
    pin.classList.toggle('on', on);
    pin.title = on ? 'Pinned: stays open (I closes it). Click: closes when the mouse leaves it' : 'Not pinned: closes when the mouse leaves it. Click: stays open';
  }

  dirty() { return this.edits.size > 0; }

  /** Shows the information of `ids` (one or more files), read from the files. */
  async show(ids) {
    this.ids = [...ids];
    this.edits.clear();
    this.data = null;
    this.drawPin();
    this.status(ids.length ? 'Reading...' : '');
    this.render();
    if (!ids.length) return;
    const ask = ++this.reading;
    const m = await this.host.ask({ op: 'infoRead', ids: this.ids });
    if (ask !== this.reading) return;   // another picture meanwhile
    this.data = m.error ? { groups: [], count: ids.length } : m;
    this.status(m.error ?? '');
    this.render();
  }

  /** The picture shown changed (its histogram), the information not: several pictures in the Edit info pane. */
  pictureChanged() { if (this.tab === 'histogram') this.render(); }

  showTab(id) {
    this.tab = InfoTabs.some(([t]) => t === id) ? id : 'info';
    try { localStorage.setItem('imostra.infoTab', this.tab); } catch { /* none */ }
    for (const b of this.el('tabs').children) b.classList.toggle('on', b.dataset.tab === this.tab);
    this.render();
  }

  status(text, error = false) {
    const s = this.el('status');
    s.textContent = text;
    s.classList.toggle('error', error);
  }

  fields() { return (this.data?.groups ?? []).flatMap(g => g.fields); }
  field(name) { return this.fields().find(f => f.name === name); }
  valueOf(f) { return this.edits.has(f.name) ? this.edits.get(f.name) : f.value; }

  render() {
    const body = this.el('body');
    const count = this.data?.count ?? this.ids.length;
    this.el('title').textContent = count > 1 ? `${count} pictures` : this.ids[0]?.slice(this.ids[0].lastIndexOf('\\') + 1) ?? '';
    for (const b of this.el('tabs').children)
      b.classList.toggle('changed', b.dataset.tab !== 'histogram' && this.tabChanged(b.dataset.tab));
    this.el('save').disabled = this.el('revert').disabled = !this.dirty();
    body.replaceChildren();
    if (this.tab === 'histogram') return this.renderHistogram(body);
    if (!this.data) return;
    if (this.tab === 'description') return this.renderDescription(body);
    for (const g of this.data.groups) {
      const h = Object.assign(document.createElement('div'), { className: 'ip-group', textContent: g.title || 'Details' });
      body.append(h);
      for (const f of g.fields) body.append(this.row(f));
    }
  }

  tabChanged(tab) {
    if (tab === 'info') return this.dirty();
    if (tab === 'description') return [...this.edits.keys()].some(n => n === 'System.Comment' || DescriptionFields.includes(n));
    return false;
  }

  renderDescription(body) {
    const comment = this.field('System.Comment') ?? { name: 'System.Comment', title: 'Comments', kind: 'text', value: null, writable: false, reason: 'Windows does not keep comments for this file type' };
    body.append(this.row(comment, true));
    for (const name of DescriptionFields) {
      const f = this.field(name);
      if (f) body.append(this.row(f));
    }
  }

  // A field's row: its name and its value, edited in place when Windows can write it.
  row(f, big = false) {
    const row = document.createElement('div');
    row.className = 'ip-row' + (this.edits.has(f.name) ? ' changed' : '') + (big ? ' big' : '');
    row.dataset.name = f.name;
    const label = Object.assign(document.createElement('label'), { textContent: f.title });
    const mixed = f.mixed && !this.edits.has(f.name);
    if (mixed) {
      const m = document.createElement('span');
      m.className = 'ip-mixed';
      m.title = 'Different in these pictures';
      m.innerHTML = '<svg viewBox="0 0 16 16"><rect x="1" y="4" width="9" height="9"/><rect x="5" y="1" width="9" height="9"/></svg>';
      label.prepend(m);
    }
    row.append(label);
    row.append(f.writable ? this.editor(f, big) : Object.assign(document.createElement('span'), {
      className: 'ip-fixed', textContent: f.shown ?? '', title: f.reason ?? '' }));
    return row;
  }

  set(f, value) {
    const same = JSON.stringify(value ?? null) === JSON.stringify(f.value ?? null) && !f.mixed;
    if (same) this.edits.delete(f.name);
    else this.edits.set(f.name, value);
    // The marks (row, tab, buttons) without drawing the fields again, so the caret stays.
    for (const r of this.root.querySelectorAll('.ip-row')) if (r.dataset.name === f.name) r.classList.toggle('changed', this.edits.has(f.name));
    for (const b of this.el('tabs').children) b.classList.toggle('changed', b.dataset.tab !== 'histogram' && this.tabChanged(b.dataset.tab));
    this.el('save').disabled = this.el('revert').disabled = !this.dirty();
  }

  editor(f, big) {
    const value = this.valueOf(f);
    let el;
    const text = (multi) => {
      el = document.createElement(multi ? 'textarea' : 'input');
      el.value = value ?? '';
      el.addEventListener('input', () => this.set(f, el.value === '' ? null : el.value));
    };
    switch (f.kind) {
      case 'list':
        el = Object.assign(document.createElement('input'), { value: Array.isArray(value) ? value.join('; ') : value ?? '' });
        el.addEventListener('input', () => {
          const list = el.value.split(';').map(s => s.trim()).filter(Boolean);
          this.set(f, list.length ? list : null);
        });
        break;
      case 'number':
        el = Object.assign(document.createElement('input'), { type: 'number', step: 'any', value: value ?? '' });
        el.addEventListener('input', () => this.set(f, el.value === '' ? null : Number(el.value)));
        break;
      case 'date': {
        el = Object.assign(document.createElement('input'), { type: 'datetime-local', step: 1 });
        if (value != null) {
          const d = new Date(value);
          el.value = new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 19);
        }
        el.addEventListener('input', () => this.set(f, el.value ? new Date(el.value).getTime() : null));
        break;
      }
      case 'bool':
        el = Object.assign(document.createElement('input'), { type: 'checkbox', checked: !!value });
        el.addEventListener('change', () => this.set(f, el.checked));
        break;
      case 'rating': {
        el = document.createElement('span');
        el.className = 'ip-stars';
        const draw = () => {
          const n = starsOf(this.valueOf(f));
          [...el.children].forEach((s, k) => s.classList.toggle('on', k < n));
        };
        for (let k = 1; k <= 5; k++) {
          const s = Object.assign(document.createElement('button'), { title: `${k} star${k > 1 ? 's' : ''}` });
          s.innerHTML = '<svg viewBox="0 0 16 16"><path d="M8 1l2.2 4.5 4.8.7-3.5 3.4.8 4.9L8 12.2 3.7 14.5l.8-4.9L1 6.2l4.8-.7z"/></svg>';
          // The star it has clicked again: none.
          s.addEventListener('click', () => { this.set(f, starsOf(this.valueOf(f)) === k ? null : RatingOfStars[k]); draw(); });
          el.append(s);
        }
        draw();
        break;
      }
      default:
        text(big || f.name === 'System.Comment');
    }
    el.classList.add('ip-edit');
    return el;
  }

  revert() {
    this.edits.clear();
    this.status('');
    this.render();
  }

  /** Writes the changes to every file; true when all were written. */
  async save() {
    if (!this.dirty()) return true;
    const changes = Object.fromEntries(this.edits);
    this.status('Saving...');
    this.el('save').disabled = this.el('revert').disabled = true;
    const m = await this.host.ask({ op: 'infoSave', ids: this.ids, changes, keepDates: this.host.settings().keepDates !== false });
    const errors = m.error ? [{ error: m.error }] : m.errors ?? [];
    if (errors.length) {
      const name = id => id ? id.slice(id.lastIndexOf('\\') + 1) + ': ' : '';
      this.status(errors.map(e => name(e.id) + e.error).join('\n'), true);
      this.el('save').disabled = this.el('revert').disabled = false;
      return false;
    }
    await this.show(this.ids);
    this.status('Saved');
    return true;
  }

  /** The panel is about to show something else or go (3.8): true to go on. Changes not saved: asked (Save, Discard,
   *  Cancel), or saved when the setting says so. */
  async leave() {
    if (!this.dirty()) return true;
    if (this.host.settings().unsaved === 'save') return this.save();
    const answer = await this.question('The information was changed and not saved.', ['Save', 'Discard', 'Cancel']);
    if (answer === 'Save') return this.save();
    if (answer === 'Discard') { this.revert(); return true; }
    return false;
  }

  question(text, buttons) {
    return new Promise(done => {
      const q = document.createElement('div');
      q.className = 'ip-question';
      q.append(Object.assign(document.createElement('div'), { textContent: text }));
      const row = document.createElement('div');
      for (const b of buttons) {
        const el = Object.assign(document.createElement('button'), { textContent: b });
        el.addEventListener('click', () => { q.remove(); done(b); });
        row.append(el);
      }
      q.append(row);
      this.root.append(q);
      row.firstChild.focus();
    });
  }

  // ---------- Histogram (3.3) ----------

  renderHistogram(body) {
    const views = document.createElement('select');
    for (const [id, label] of HistogramViews) views.append(new Option(label, id));
    views.value = HistogramViews.some(([id]) => id === this.host.settings().histogram) ? this.host.settings().histogram : 'lumrgb';
    views.addEventListener('change', () => { this.host.setSetting('infoHistogram', views.value); this.render(); });
    body.append(views);
    const img = this.host.picture();
    if (!img || !img.naturalWidth) {
      body.append(Object.assign(document.createElement('div'), { className: 'ip-note', textContent: img === undefined ? 'The histogram is for pictures only.' : 'The picture is not there yet.' }));
      return;
    }
    const bins = histogram(img);
    const canvas = document.createElement('canvas');
    canvas.className = 'ip-histogram';
    canvas.width = 512;
    canvas.height = 220;
    body.append(canvas);
    drawHistogram(canvas, bins, views.value, getComputedStyle(this.root));
    const n = bins.count, pct = v => `${(v / n * 100).toFixed(1)}%`;
    const clip = document.createElement('div');
    clip.className = 'ip-note';
    clip.textContent = `At 0: R ${pct(bins.r[0])}, G ${pct(bins.g[0])}, B ${pct(bins.b[0])}. At 255: R ${pct(bins.r[255])}, G ${pct(bins.g[255])}, B ${pct(bins.b[255])}.`;
    body.append(clip);
    if (img.naturalWidth > HistogramSide || img.naturalHeight > HistogramSide)
      body.append(Object.assign(document.createElement('div'), { className: 'ip-note', textContent: `Counted from the picture at ${HistogramSide} pixels on its long side.` }));
  }
}

/** The picture's pixels counted per channel in 256 bins (luminance as Rec. 709), at most HistogramSide on its long side. */
function histogram(img) {
  const k = Math.min(1, HistogramSide / Math.max(img.naturalWidth, img.naturalHeight));
  const w = Math.max(1, Math.round(img.naturalWidth * k)), h = Math.max(1, Math.round(img.naturalHeight * k));
  const c = document.createElement('canvas');
  c.width = w;
  c.height = h;
  const g = c.getContext('2d', { willReadFrequently: true });
  g.drawImage(img, 0, 0, w, h);
  return countBins(g.getImageData(0, 0, w, h).data);
}

/** RGBA bytes counted: { r, g, b, lum: 256 bins each, count }. */
function countBins(data) {
  const r = new Uint32Array(256), g = new Uint32Array(256), b = new Uint32Array(256), lum = new Uint32Array(256);
  for (let i = 0; i < data.length; i += 4) {
    r[data[i]]++;
    g[data[i + 1]]++;
    b[data[i + 2]]++;
    lum[Math.round(0.2126 * data[i] + 0.7152 * data[i + 1] + 0.0722 * data[i + 2])]++;
  }
  return { r, g, b, lum, count: data.length / 4 };
}

function drawHistogram(canvas, bins, view, css) {
  const g = canvas.getContext('2d');
  const W = canvas.width, H = canvas.height;
  g.clearRect(0, 0, W, H);
  const channels = { lum: bins.lum, r: bins.r, g: bins.g, b: bins.b };
  const shown = view === 'lumrgb' ? ['lum', 'r', 'g', 'b'] : view === 'rgb' ? ['r', 'g', 'b'] : [view];
  const max = Math.max(1, ...shown.flatMap(c => [...channels[c]].slice(1, 255)));   // the ends left out: clipping
  const colour = { lum: css.getPropertyValue('--fg').trim() || '#ccc', r: '#e5484d', g: '#30a46c', b: '#3e8ef7' };
  const path = (c, fill) => {
    g.beginPath();
    g.moveTo(0, H);
    for (let x = 0; x < 256; x++) g.lineTo(x / 255 * W, H - Math.min(1, channels[c][x] / max) * H);
    g.lineTo(W, H);
    if (fill) { g.globalAlpha = view === 'rgb' ? 0.45 : 0.6; g.fillStyle = colour[c]; g.fill(); g.globalAlpha = 1; }
    else { g.strokeStyle = colour[c]; g.lineWidth = 1.5; g.stroke(); }
  };
  if (view === 'lumrgb') {
    path('lum', true);
    for (const c of ['r', 'g', 'b']) path(c, false);
  } else for (const c of shown) path(c, true);
}
