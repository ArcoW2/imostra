// From Foldex src/web/app.js at d7e916d; plan numbers in it are Foldex's plans.
// The page of a Imostra window. It asks the host ({ op, ... }) and is told ({ event, ... }); see MainForm.cs.
// The panes of plan 03 (docs/plans/executed/03-PLAN-connected-panes.md): panes.js decides what each pane shows, this file draws
// them. The default layout (3.5): the root, a tree of folders on the left; a list following it; a preview on request.
'use strict';

const host = window.chrome.webview;
const ThisPC = '::{20D04FE0-3AEA-1069-A2D8-08002B30309D}';
const Network = '::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}';
const RecycleBin = 'shell:RecycleBinFolder';
const TreeTop = ['shell:Profile', ThisPC, Network, RecycleBin];
// The ".." row of a pane with a folder as its top (plan 26 3.11): a tree's first row, a list's first item.
const UpRowId = '::imostra-up';
const isUpRow = x => !!x?.up;
const $ = id => document.getElementById(id);
// The page of one tree, list or scrap (view.html, viewpage.js; plan 14 3.0, stage 6): that pane's id; null: a window's page.
const PanePage = new URLSearchParams(location.search).get('pane');
let settings = {};
let themes = {};   // every theme, complete (ThemeFile.cs; look.js)
let version = '';  // Imostra's, for F1 (palette.js)

// What the test copy reads over the debugging port.
window.__spike = { lists: [], events: [] };

function post(msg) {
  host.postMessage(msg);
}

// Light or dark, the theme of that mode and the fonts (look.js).
function applyTheme() {
  applyLook(settings, themes);
  setRowHeight(paneRowHeight(settings));
  post({ op: 'look', look: hostLook() });   // for Imostra's own windows over this one (AskForm)
  sendPaneLooks();   // the panes' pages (panechannel.js)
}

// Rows of another height: every tree and list drawn again, the same rows at the top, the focused one kept in view.
function setRowHeight(height) {
  setIconSize(height);
  // The columns' widths are in em of the pane font (plan 11 3.4): the headers follow a new font size.
  for (const v of views.values()) if (v.colhead) v.drawHeader();
  if (height === RowHeight) return;
  const old = RowHeight;
  RowHeight = height;
  for (const v of views.values()) {
    if (!v.rows || isPaged(v)) continue;   // a pane of a page of its own: its page does it
    const top = v.body.scrollTop * height / old;
    v.render();   // the new height first, so the scroll position fits
    v.body.scrollTop = top;
    const items = v.flat ?? v.entries ?? [];
    const i = items.findIndex(x => same(x.id, layout.state(v.id).focus));
    if (i >= 0) scrollIntoView(v.body, i);
    v.render();
  }
}

// Ctrl+mouse wheel over a tree or a list: the pane font one point larger or smaller, every pane alike (3.3). The
// panes follow at once; the setting is written once the wheel rests.
const PaneSizes = { min: 4, max: 36, rest: 200 };
let paneSizeTimer = 0;
document.addEventListener('wheel', e => {
  if (!e.ctrlKey || !e.target.closest?.('.pane.tree, .pane.list')) return;
  e.preventDefault();
  // A pane in Thumbnails: its thumbnail size (docs/plans/executed/22-PLAN-thumbnails.md 3.2), not the font.
  const thumbPane = e.target.closest('.pane.list')?.dataset.pane;
  if (thumbPane && layout.pane(thumbPane)?.view === 'thumbs') return thumbZoom(thumbPane, e.deltaY < 0 ? 1 : -1);
  const now = pointSize(settings.paneSize);
  const next = Math.min(PaneSizes.max, Math.max(PaneSizes.min, now + (e.deltaY < 0 ? 1 : -1)));
  if (next === now) return;
  settings.paneSize = next;
  applyFonts(settings);
  setRowHeight(paneRowHeight(settings));
  clearTimeout(paneSizeTimer);
  paneSizeTimer = setTimeout(() => post({ op: 'setSetting', name: 'paneSize', value: settings.paneSize }), PaneSizes.rest);
}, { passive: false });

// The wheel scrolls the pane under the mouse, active or not, as in Explorer. A docked pane that is not active answers
// no mouse with the settings ignoreRootPaneActivationClick / ignoreChildPaneActivationClick (app.css: its frame passes
// the mouse to this page, so the first click only makes it active), so the wheel lands here: passed on to its page
// (menu.js wheelHere), at the same place in its frame.
document.addEventListener('wheel', e => {
  if (e.ctrlKey) return;   // the panes' font or thumbnails (above)
  const pane = e.target.closest?.('.pane');
  const ch = paneChannels.get(pane?.dataset.pane);
  if (!ch?.frame || ch.floating || pane.classList.contains('active') || !e.target.closest('.body')) return;
  e.preventDefault();
  const r = ch.frame.getBoundingClientRect();
  const sideways = e.shiftKey && !e.deltaX;
  ch.send({ kind: 'wheel', key: `wheel:${performance.now()}`, x: e.clientX - r.left, y: e.clientY - r.top,
    dx: sideways ? e.deltaY : e.deltaX, dy: sideways ? 0 : e.deltaY, mode: e.deltaMode });
}, { passive: false });

// The log (its pane and functions: LogView): declared here, as status() writes to it from the start.
const log = { entries: [], seen: 0 };
const LogMax = 1000, LogRepeat = 1500;
let logPane = null;

// A message in the status line, and in the log; detail 'verbose' for one only telling where a pane is (a folder shown,
// its count of items), which the log shows only at the setting logDetail's Verbose.
function status(text, warn = false, detail = 'messages') {
  if (actionMessage) {   // an action's message replaced: it no longer goes, nor brings back what it covered
    clearTimeout(actionMessage.timer);
    actionMessage = null;
  }
  $('status').textContent = text;
  $('status').classList.toggle('warn', warn);
  $('status').classList.remove('action');
  logStatus(text, warn, detail);
}

// What an action did (Copied ...): lit in the status line, flashing twice as it comes, and gone after the setting
// actionMessageSeconds, the line
// showing again what it showed before. As LexPen's toast "Copied ...", which Imostra has not.
let actionMessage = null;
function statusAction(text) {
  const el = $('status');
  const before = actionMessage?.before ?? { text: el.textContent, warn: el.classList.contains('warn') };
  status(text);
  void el.offsetWidth;   // its flash starts again for a message following another
  el.classList.add('action');
  const timer = setTimeout(() => {
    actionMessage = null;
    el.classList.remove('action');
    el.textContent = before.text;
    el.classList.toggle('warn', before.warn);
  }, 1000 * between(Number(settings.actionMessageSeconds), 1, 30, 2));
  actionMessage = { before, timer };
}

const same = (a, b) => a != null && b != null && a.toLowerCase() === b.toLowerCase();

// Scrollbars drawn full (app.css; the setting scrollbarsSlim): the scrolling elements under the mouse get .bars-full
// (the focused pane too is slim while the mouse is elsewhere). A class, not :hover in the stylesheet: Chromium repaints
// a scrollbar when its element's class changes, not when only its :hover does.
let barsHover = [];
const barsChain = el => {
  const chain = [];
  for (let e = el; e instanceof Element && e !== document.documentElement; e = e.parentElement)
    if (e.scrollHeight > e.clientHeight || e.scrollWidth > e.clientWidth) chain.push(e);
  return chain;
};
function barsUpdate() {
  const want = new Set(barsHover);
  for (const e of document.querySelectorAll('.bars-full')) if (!want.has(e)) e.classList.remove('bars-full');
  for (const e of want) e.classList.add('bars-full');
}
document.addEventListener('mouseover', e => { barsHover = barsChain(e.target); barsUpdate(); }, true);
document.addEventListener('mouseout', e => { if (!e.relatedTarget) { barsHover = []; barsUpdate(); } }, true);

// ---------- Icons: the system's, asked once per index ----------

// Icons grow with the rows (docs/plans/executed/08-PLAN-fonts.md 3.4): drawn at a size that follows the row height, from the
// system's 16, 32 or 48 px icon (the smallest not smaller than drawn, so the browser only scales down). Kept per
// "size:index"; while a size is on its way, the icon of another size stands in.
const IconSources = [16, 32, 48];
let iconSize = 16, iconSource = 16;
const icons = new Map();
const iconsAsked = new Set();
const iconUsers = new Set();   // views to draw again when icons arrive

function setIconSize(rowHeight) {
  const size = Math.round(rowHeight * 16 / 22);
  iconSize = size < 20 ? 16 : Math.min(48, size);   // up to 20 px the system's 16 px icon as it is: sharp
  iconSource = IconSources.find(s => s >= iconSize) ?? 48;
  document.documentElement.style.setProperty('--icon-size', `${iconSize}px`);
}

function iconImage(entry, missing, source = iconSource) {
  const img = document.createElement('img');
  const key = `${source}:${entry.icon}`;
  const stand = icons.get(key) ?? IconSources.map(s => icons.get(`${s}:${entry.icon}`)).find(u => u);
  if (stand) img.src = stand;
  if (!icons.has(key) && entry.icon >= 0 && !iconsAsked.has(key)) { iconsAsked.add(key); missing.push(entry.icon); }
  return img;
}

function askIcons(missing, own, source = iconSource) {
  if (missing.length) post({ op: 'icons', indexes: missing, size: source });
  if (own.length) post({ op: 'ownIcons', ids: own });
}

// ---------- Listings: per channel (a pane, a tree node); a new one on a channel replaces the old ----------

let lastReq = 0;
const listeners = new Map();

// `tree`: a tree's listing, whose folders say whether they have subfolders and files (their expanders, plan 18 3.4).
// Imostra: path, a tree's folder on the way to the one it reveals: read before the tree's others (docs/plans/
// 06-PLAN-reading-priorities.md 3.4).
function list(channel, location, foldersOnly, onPart, onDone, elevated = false, tree = false, fresh = false, path = false) {
  const req = ++lastReq;
  listeners.set(channel, { req, onPart, onDone, sent: performance.now(), got: 0, total: null });
  // fresh (F5): the host reads the folder from disk again, not from its cache.
  post({ op: elevated ? 'listElevated' : 'list', channel, location, foldersOnly, tree, req, ...(fresh ? { fresh } : {}), ...(path ? { path } : {}) });
  setTimeout(showProgress, ProgressAfter + 10);
}

// The progress bar in the status line: while a folder takes longer than ProgressAfter ms to read. It fills up as the
// items come, against the count the host sends for a folder on disk ("listCount"); without a count (another place) a
// piece of it runs from left to right.
const ProgressAfter = 400;
// Imostra: how long a pane's folder may take to read before the pane says so (ListView.watchSlow); chosen, not measured.
const SlowFolderAfter = 3000;
const progressRun = { listings: new Set(), shown: 0 };   // the listings of this run of the bar (done ones count as full)
function showProgress() {
  const now = performance.now();
  const open = new Set(listeners.values());
  const slow = [...open].filter(l => now - l.sent > ProgressAfter && !l.cached);
  $('progress').hidden = !slow.length;
  if (!slow.length) {
    progressRun.listings.clear();
    progressRun.shown = 0;
    return;
  }
  $('progress').style.left = `${$('status').offsetLeft}px`;   // over the status text, after the project
  // It fills from the listings with a count (places other than folders on disk have none), those done since the bar
  // came counting as full, and never goes back (a count coming later makes the whole larger).
  for (const l of slow) progressRun.listings.add(l);
  const counted = [...progressRun.listings].filter(l => l.total !== null);
  const total = counted.reduce((a, l) => a + l.total, 0);
  const got = counted.reduce((a, l) => a + (open.has(l) ? Math.min(l.got, l.total) : l.total), 0);
  if (total) progressRun.shown = Math.max(progressRun.shown, got / total * 100);
  $('progress').classList.toggle('counted', counted.length > 0);
  $('progress').querySelector('.track > div').style.width = counted.length ? `${Math.min(100, progressRun.shown)}%` : '';
}

// A pane's own view settings (plan 03 3.1). Hidden items: its own choice, else the setting showHidden. A filter:
// wildcards for files ("*.cs;*.md"), folders always shown.
const showsHidden = id => layout.pane(id)?.hidden ?? !!settings.showHidden;

// An item's name as the Name column and the icon views show it: a file's without its extension when the setting
// showExtensions is off (a folder's, and a name that is only an extension, whole).
const shownName = x => settings.showExtensions === false && x.folder === false && x.name?.lastIndexOf('.') > 0
  ? x.name.slice(0, x.name.lastIndexOf('.')) : x.name;

// ---------- Filter sets (docs/plans/executed/32-PLAN-filter-sets.md; the rules: filters.js) ----------

// The kept sets and the defaults (filters.json, from the host: hello, the event filters).
let filterSets = { sets: [], temp: { lines: [] }, rootDefault: null, childDefault: null };
// A field's kind for its conditions.
const filterKindOf = id => filterKind(id, columnInfo(id).kind);
// A pane's set: its own (filterSet), or the wildcards of a filter of before plan 32 (filter) as a set; null: none.
function paneFilterSet(id) {
  const pane = layout.pane(id);
  return pane?.filterSet ?? (pane?.filter ? filterOfPattern(pane.filter) : null);
}
const paneFilterTest = id => filterTestOf(paneFilterSet(id), filterKindOf);
// The fields its set reads that are not in the listing (Windows' properties, the Git status, GPS), while it is on.
const paneFilterFields = id => {
  const set = paneFilterSet(id);
  return set && !set.off ? [...new Set(set.lines.map(l => l.field).filter(slowField))] : [];
};
const keptFilter = name => filterSets.sets.find(s => s.name.toLowerCase() === String(name ?? '').toLowerCase());

// A pane filtered by `set` (a kept one: a copy with its name; null: none), shown again at once: a tree folds again, a
// list filters what it read (in its page for a pane of a page of its own: the call carries the pane).
function setPaneFilter(id, set) {
  const pane = layout.pane(id), v = views.get(id);
  if (!pane || !v || v instanceof PreviewView) return;
  delete pane.filter;
  if (set?.lines?.length) pane.filterSet = JSON.parse(JSON.stringify(set));
  else delete pane.filterSet;
  v.filterChanged?.();
  drawHeads();
  tellLayout();
  ribbonRefresh();
  if (filtersFor?.id === id) paneOfKind('filters')?.render();   // Manage filters, opened for it, sees it
}

// Its filter off and on (a click on its [name] in the head, filters.toggle): the same set.
function togglePaneFilter(id) {
  const set = paneFilterSet(id);
  if (set) setPaneFilter(id, { ...set, off: !set.off });
}

// A new pane gets the default for its sort (3.5): a root's or a child's (a tab is a child), once, when it is made.
function defaultFilterFor(id) {
  const pane = layout.pane(id);
  if (!pane || pane.kind === 'preview' || pane.kind === 'scrap') return;
  const set = keptFilter(pane.source === null ? filterSets.rootDefault : filterSets.childDefault);
  if (set) pane.filterSet = JSON.parse(JSON.stringify({ name: set.name, lines: set.lines }));
}

// Manage filters (FiltersView; its page filterspane.js), opened for a pane (Filter..., the pane menu): that pane's set
// with it, chosen; Cancel there puts back what it had now.
let filtersFor = null;   // { id, before }: the pane it was opened for
function openManageFilters(paneId = null) {
  const v = paneId ? views.get(paneId) : null;
  filtersFor = v && !(v instanceof PreviewView) && layout.pane(paneId) ? { id: paneId, before: paneFilterSet(paneId) } : null;
  // A filter of the pane without a name (a wildcard one of before, one of a version before the temporary one) becomes the
  // temporary filter, so changing it there still filters the pane at once.
  const own = filtersFor && paneFilterSet(paneId);
  if (own?.lines?.length && !own.name && !own.temp) {
    filterSets = { ...filterSets, temp: { lines: own.lines } };
    post({ op: 'filtersSave', filters: filterSets });
    setPaneFilter(paneId, { temp: true, lines: own.lines, ...(own.off ? { off: true } : {}) });   // its page told too
  }
  askPropList().then(() => paneOfKind('filters')?.render());
  openOnePane('filters');
  paneOfKind('filters')?.render(true);
}

// What its page is sent: the kept sets, the fields there are (Imostra's own columns and Windows' properties, with their
// filter kind and whether they are slow), the pane it is for with its set.
function filtersForPage(view, paneFirst = false) {
  const field = (id, title, kind) => ({ id, title, kind: filterKind(id, kind), slow: slowField(id) });
  // Contents (plan 20 3.2) and the full path: no column, fields of a filter only.
  const fields = [...OwnColumns.map(c => field(c.id, c.title, c.kind)), ...FilterOnlyFields.map(f => field(f.id, f.title, f.kind)),
    ...(propList ?? []).map(p => field(p.name, p.title, p.kind))];
  const p = filtersFor && layout.pane(filtersFor.id) ? filtersFor : null;
  return { kind: 'filters', filters: filterSets, fields, split: layout.pane(view.id)?.split,
    pane: p ? { id: p.id, title: views.get(p.id)?.tabTitle() ?? p.id, set: paneFilterSet(p.id), before: p.before } : null, paneFirst };
}

// What its page asks.
async function filtersPageAsks(view, m) {
  switch (m.kind) {
    case 'apply': return setPaneFilter(m.id, m.set);
    case 'save':
      // The temporary filter saved under a name: the panes using it use that name now.
      if (m.tempNamed) for (const [id, pane] of layout.panes) if (pane.filterSet?.temp) {
        const { temp, ...rest } = pane.filterSet;
        pane.filterSet = { ...rest, name: m.tempNamed };
        views.get(id)?.filterChanged?.();
      }
      // A kept set renamed: the panes using it keep using it, by its new name.
      if (m.renamed) for (const [id, pane] of layout.panes) if (pane.filterSet?.name?.toLowerCase() === m.renamed[0].toLowerCase()) {
        pane.filterSet = { ...pane.filterSet, name: m.renamed[1] };
        views.get(id)?.filterChanged?.();
      }
      return post({ op: 'filtersSave', filters: m.filters });
    case 'setKey': {
      const clash = m.key && filterKeyClash(m.key, m.name);
      if (clash) return view.send({ kind: 'keyRefused', key: 'keyRefused', text: clash });
      view.send({ kind: 'keyRefused', key: 'keyRefused', text: '' });
      return post({ op: 'filtersSave', filters: { ...filterSets, sets: filterSets.sets.map(s => s.name === m.name ? { ...s, key: m.key ?? undefined } : s) } });
    }
    case 'split':
      layout.pane(view.id).split = m.at;
      return tellLayout();
    case 'close': return closePane(view.id);
    case 'ask': {
      const value = m.what === 'yes' ? await askYes(m.title) : await askText(m.title, m.value ?? '');
      return view.send({ kind: 'answer', key: `answer:${m.req}`, req: m.req, value });
    }
  }
}

// What already has a key a kept set is to get (keys.json, a bookmark, another set): a line saying so, or ''.
function filterKeyClash(key, name) {
  const first = key.includes(', ') ? key.split(', ')[0] : null;
  for (const [k, call] of keys.bindings) {
    if (call[0] === 'filters.apply' && String(call[1]).toLowerCase() === name.toLowerCase()) continue;
    const what = call[0] === 'filters.apply' ? `the filter set ${call[1]}`
      : call[0].startsWith('bookmarks.open') ? 'a bookmark' : actionTitle(call[0], call.slice(1));
    if (k === key || first && k === first || !first && k.startsWith(key + ', ')) return `${k} is ${what}: not taken.`;
  }
  return '';
}

// The kept sets came or changed: a pane using one by name follows it (removed: it keeps its lines, without the name).
function filterSetsCame(m) {
  filterSets = m ?? filterSets;
  filterSets.temp ??= { lines: [] };
  for (const [id, pane] of layout.panes) {
    if (!pane.filterSet?.name && !pane.filterSet?.temp) continue;
    // A pane using the temporary filter follows it too.
    const kept = pane.filterSet.temp ? null : keptFilter(pane.filterSet.name);
    const next = pane.filterSet.temp ? { ...pane.filterSet, lines: filterSets.temp.lines }
      : kept ? { ...pane.filterSet, name: kept.name, lines: kept.lines } : { ...pane.filterSet, name: undefined };
    if (JSON.stringify(next) === JSON.stringify(pane.filterSet)) continue;
    pane.filterSet = JSON.parse(JSON.stringify(next));
    if (!PanePage || id === PanePage) views.get(id)?.filterChanged?.();
  }
  buildKeys();   // their keys (keys.js)
  if (!PanePage) { drawHeads(); paneOfKind('filters')?.render(); }
}

// What each kind of pane can be (docs/plans/executed/14-PLAN-floating-panes.md 3.7): docked, floating, or both. A pane of a page
// of its own (a PreviewView: the previews, Info, and every PageView; a tree, a list or a scrap of pagedviews.js) can
// float; the others are docked until they are pages (plan 14 3.0, the stages).
const PaneCan = { tree: ['docked', 'floating'], list: ['docked', 'floating'], scrap: ['docked', 'floating'], preview: ['docked', 'floating'], log: ['docked', 'floating'],
  bookmarks: ['docked', 'floating'], columnsets: ['docked', 'floating'], filters: ['docked', 'floating'], palette: ['docked', 'floating'],
  settings: ['docked', 'floating'], projects: ['docked', 'floating'], macros: ['docked', 'floating'],
  editinfo: ['docked', 'floating'] };   // Imostra: the Edit info pane (media.js EditInfoView)
const canFloat = id => (PaneCan[layout.pane(id)?.kind] ?? ['docked']).includes('floating')
  && (views.get(id) instanceof PreviewView || isPaged(views.get(id)));

// The view of a pane as its kind says: a tree, a list or a preview; in a window's page, of a kind in PagedKinds, the
// stand-in of its page (pagedviews.js).
function makeView(id) {
  const kind = layout.pane(id).kind;
  if (!PanePage && PagedKinds.has(kind)) return pagedView(id);
  return kind === 'tree' ? new TreeView(id) : kind === 'log' ? new LogView(id) : kind === 'bookmarks' ? new BookmarksView(id)
    : kind === 'columnsets' ? new ColumnSetsView(id) : kind === 'filters' ? new FiltersView(id) : kind === 'palette' ? new PaletteView(id)
    : kind === 'macros' ? new MacrosView(id)
    : kind === 'editinfo' ? new EditInfoView(id)   // Imostra (media.js)
    : kind === 'settings' ? new SettingsView(id) : kind === 'projects' ? new ProjectsView(id) : kind === 'profiles' ? new ProfilesView(id)
    : kind === 'preview' ? (layout.pane(id).info ? new InfoView(id) : new PreviewView(id))
    : kind === 'scrap' ? new ScrapView(id) : new ListView(id);
}

// ---------- Rows in view only ----------

let RowHeight = 22;   // follows the pane font (look.js paneRowHeight; docs/plans/executed/08-PLAN-fonts.md 3.4)

function visibleRange(body, count) {
  const first = Math.max(0, Math.floor(body.scrollTop / RowHeight) - 5);
  const last = Math.min(count, Math.ceil((body.scrollTop + body.clientHeight) / RowHeight) + 5);
  return [first, last];
}

// The rows kept in view above and below the cursor (the setting scrollMargin), so scrolling starts before the cursor
// reaches the edge: 1 starts it at the second row from the edge. Never more than fits: in a low pane at most as many as
// leave the cursor in the middle.
function scrollMargin(rows) {
  return Math.max(0, Math.min(Math.floor((rows - 1) / 2), Math.round(Number(settings.scrollMargin) || 0)));
}

function scrollIntoView(body, index) {
  const margin = scrollMargin(Math.floor(body.clientHeight / RowHeight));
  const top = (index - margin) * RowHeight, bottom = (index + 1 + margin) * RowHeight;
  if (top < body.scrollTop) body.scrollTop = Math.max(0, top);
  else if (bottom > body.scrollTop + body.clientHeight) body.scrollTop = bottom - body.clientHeight;
}

const collator = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });
// Folders first, then by name; drives (in This PC) by their letter and before the rest, as Explorer has them.
const isDrive = x => /^[A-Za-z]:\\$/.test(x.id);
const byName = (a, b) => (b.folder - a.folder) || byNameMixed(a, b);
// The same with the folders among the files (a pane's or the setting foldersFirstByName: mixed).
const byNameMixed = (a, b) => (isDrive(b) - isDrive(a))
  || (isDrive(a) && isDrive(b) ? collator.compare(a.id, b.id) : collator.compare(a.name, b.name));
const nameComparer = id => foldersFirstIn(id) ? byName : byNameMixed;

function formatSize(n) {
  if (n == null) return '';
  if (n < 1024) return `${n} B`;
  const units = ['KB', 'MB', 'GB', 'TB'];
  let v = n / 1024, u = 0;
  while (v >= 1024 && u < units.length - 1) { v /= 1024; u++; }
  return `${v.toFixed(v < 10 ? 1 : 0)} ${units[u]}`;
}


// ---------- The panes ----------

const layout = new Layout();
const views = new Map();
let activePane = null;
let previousPane = null;   // the pane active before it: the keyboard goes back there when the active one closes (closePane)

function paneElement(id, kind, title) {
  const el = document.createElement('section');
  el.className = `pane ${kind}`;
  el.dataset.pane = id;
  // A child's own round (the pin) left of the name; at the right only the marks of the branches it feeds.
  el.innerHTML = '<div class="head"><span class="connector" title="Drag onto another pane to follow it"></span>' +
    '<button class="pin" title="Pin: stop following the parent"></button><span class="filter-name" hidden></span><span class="pane-name" hidden></span><span class="title"></span>' +
    '<button class="filtered" hidden><svg viewBox="0 0 16 16"><path d="M2 3h12l-4.5 5.5V13l-3 1.5V8.5z"/></svg></button>' +
    '<span class="marks"></span></div>' +
    '<div class="body" tabindex="0"><div class="rows"></div></div>';
  el.querySelector('.title').textContent = title;
  el.querySelector('.connector').addEventListener('mousedown', e => { activate(id); dragConnector(id, e); });
  el.querySelector('.pin').addEventListener('click', () => togglePin(id));
  // Filtered by the search bar (search.js): this pane active and the keyboard in the bar.
  el.querySelector('.filtered').addEventListener('click', () => { activate(id); focusSearch(); });
  // The head dragged: the pane moves to another dock place (not from the connector, the pin, the filter mark or the
  // branch marks). A press on the head never gives it the keyboard: the pane's contents get it, as a press there does
  // (its buttons and the path's parts still act on their click).
  el.querySelector('.head').addEventListener('mousedown', e => {
    if (e.button === 0) {
      e.preventDefault();
      views.get(id)?.body.focus();
    }
    if (!e.target.closest('.connector, .pin, .filtered, .filter-name, .marks span, .scrap-button, .pv-head-tools')) dragToDock(id, e);   // Imostra: the preview's head tools
  });
  el.querySelector('.head').addEventListener('contextmenu', e => openPaneMenu(id, e));
  // Its filter set (plan 32 3.6): a click switches it off and on.
  el.querySelector('.filter-name').addEventListener('click', () => togglePaneFilter(id));
  // A part of the path in the title (plan 29): the pane goes there, as a path typed; "..." the parts left out, in a menu.
  const titleEl = el.querySelector('.title');
  titleEl.addEventListener('click', e => {
    const part = e.target.closest('.crumb');
    if (!part || part.classList.contains('here')) return;
    if (!part.classList.contains('more')) return goTo(id, part.dataset.path);
    const r = part.getBoundingClientRect();
    openMenu(r.left, r.bottom, [...titleEl.querySelectorAll('.crumb[hidden]')].map(c => ({ label: c.textContent, run: () => goTo(id, c.dataset.path) })));
  });
  new ResizeObserver(() => fitCrumbs(titleEl)).observe(titleEl);
  el.addEventListener('mousedown', e => { if (e.button < 3) activate(id); }, true);   // not the mouse's back and forward
  el.addEventListener('focusin', () => activate(id));
  return el;
}

// Rename pane... (docs/plans/executed/25-PLAN-pane-names.md 3.2): the name asked, the one it has in the box; empty
// takes it away. A scrap's stands in its folder's place: kept apart from the other scraps' (scrapName), empty a new one
// as a new scrap gets.
async function renamePane(id) {
  const view = views.get(id), pane = layout.pane(id);
  if (!view || !pane || view instanceof PreviewView) return;
  const scrap = view instanceof ScrapView;
  const name = (await askText(scrap ? 'Name of this scrap' : 'Name of this pane', pane.name ?? '', scrap ? 'Empty: Scrap and a number' : 'Empty: no name'))?.trim();
  if (name == null || !layout.pane(id)) return;
  const taken = scrapViews().filter(v => v !== view).map(v => v.tabTitle());
  if (scrap) pane.name = name ? scrapName(name, taken) : newScrapName(taken);
  else if (name) pane.name = name;
  else delete pane.name;
  if (scrap) view.showName();
  drawHeads();
}

// What a pane's head names (plan 29): a folder's path as its parts, each a button but the last (the folder shown), the
// whole path in the tooltip; else the text as it is (a link and its target, a location not on disk).
function headTitle(el, text, path = null) {
  const title = el.querySelector('.title');
  const crumbs = path && onDiskPath(path);
  if (crumbs && title.dataset.path === path) return;   // as it is (a page's sync tells it again and again)
  title.dataset.path = crumbs ? path : '';
  title.title = crumbs ? path : '';
  if (!crumbs) return void (title.textContent = text);
  const more = Object.assign(document.createElement('span'), { className: 'crumb more', textContent: '...', title: 'The folders before' });
  const parts = pathSegments(path).map((s, k, all) => {
    const part = Object.assign(document.createElement('span'), { className: 'crumb' + (k === all.length - 1 ? ' here' : ''), textContent: s.name });
    part.dataset.path = s.id;
    return part;
  });
  title.replaceChildren(more, ...parts.flatMap((p, k) => k ? [Object.assign(document.createElement('span'), { className: 'crumb-sep', textContent: '\\' }), p] : [p]));
  fitCrumbs(title);
}

// The parts at the start give way to "..." while the head is too narrow for all (bars.js crumbsLeftOut); the last
// part always shows, cut off at its end when even it does not fit.
function fitCrumbs(title) {
  if (!title.dataset.path || !title.clientWidth) return;
  const parts = [...title.querySelectorAll('.crumb:not(.more)')], more = title.querySelector('.crumb.more');
  for (const x of title.children) x.hidden = false;
  more.hidden = true;
  const widths = parts.map((p, k) => p.offsetWidth + (k ? p.previousElementSibling.offsetWidth : 0));
  more.hidden = false;
  const out = crumbsLeftOut(widths, title.clientWidth, more.offsetWidth + (parts[1]?.previousElementSibling.offsetWidth ?? 0));
  more.hidden = !out;
  parts.forEach((p, k) => {
    p.hidden = k < out;
    if (k && k <= out) p.previousElementSibling.hidden = k < out;   // the separator after "...", and those of the parts left out
  });
}

// A pane activated: the panes above it show their state for its branch (3.1).
function activate(id) {
  if (!docks.visible(id) && docks.find(id)) {   // a pane in a tab not shown: its tab comes forward
    docks.show(id);
    renderDock();
  }
  if (activePane === id || views.get(id)?.passive) return;   // F1: what it runs works on the pane that was active
  if (activePane !== null) previousPane = activePane;
  activePane = id;
  queueMicrotask(ribbonRefresh);
  if (!(views.get(id) instanceof PreviewView)) showGlobal(layout.state(id).focus);
  showSearch();   // the search bar shows this pane's text
  for (const changed of layout.activate(id)) views.get(changed)?.restore();
  for (const v of views.values()) v.el.classList.toggle('active', v.id === id);
  drawHeads();   // and the tabs (drawTabs): the active pane's tab is the bright one
  showLocation(views.get(id)?.locationText() ?? '');
}

// Each head in the colour of the path it serves (Layout.pathColour); a parent has a mark per branch it feeds, in the order the branches were made (the
// first rightmost, app.css), so a mark keeps its place; the active one full and larger. A click switches to one.
function drawHeads() {
  tellLayout();
  // The panes of the active pane's branch (its parents and the children down that branch), for their background.
  const branch = activePane !== null && layout.pane(activePane) ? branchChain(activePane).chain : [];
  for (const v of views.values()) drawHead(v, branch);
  drawTabs();
  drawHiddenPanes();
  sendPagedLayout();   // the panes' pages (pagedviews.js) draw theirs
}

// A pane's head and its colours (drawHeads); a pane's page draws its own (viewpage.js).
function drawHead(v, branch) {
  const pane = layout.pane(v.id);
  v.el.classList.toggle('in-branch', v.id !== activePane && branch.includes(v.id));
  const key = layout.pathColour(v.id);
  v.el.style.setProperty('--branch', key !== null ? `var(--branch-${key})` : '');
  // Its pane theme inside it (plan 13 3.4): the page's own variables, so every rule in the pane follows.
  for (const name of ['bg', 'bg-side', 'select', 'hover', 'accent', 'text', 'text-selected', 'text-focused', 'text-hover'])
    v.el.style.setProperty(name === 'text' ? '--branch-text' : `--${name}`, key !== null ? `var(--branch-${key}-${name})` : '');
  v.el.classList.toggle('child', pane.source !== null);
  // Its name (plan 25 3.3): a child's before its folder, a root's in the folder's place.
  const name = layout.paneName(v.id), nameEl = v.el.querySelector('.pane-name');
  nameEl.hidden = !name;
  nameEl.textContent = layout.headName(v.id);
  nameEl.title = name ?? '';
  v.el.querySelector('.title').hidden = !!name && pane.source === null;
  // Its filter set (plan 32 3.6): at the head's start, in italic between brackets; dimmed while switched off.
  const set = paneFilterSet(v.id), filterEl = v.el.querySelector('.filter-name');
  filterEl.hidden = !set?.lines?.length;
  filterEl.textContent = set ? `[${filterHeadText(set)}]` : '';
  filterEl.classList.toggle('off', !!set?.off);
  filterEl.title = set ? `Filter: ${set.lines.map(l => filterLineText(l, filterFieldTitle)).join(' / ')}\n${set.off ? 'Off: a click switches it on' : 'A click switches it off'} (Ctrl+Alt+F)` : '';
  v.el.classList.toggle('pinned', pane.pinned);
  v.el.querySelector('.pin').title = pane.kind === 'scrap'
    ? pane.pinned ? 'Pinned: comes back (empty) after a restart; click to unpin' : 'Pin: keep this scrap after a restart (it comes back empty)'
    : pane.pinned ? 'Pinned: click to follow the parent again' : 'Pin: stop following the parent';
  const marks = v.el.querySelector('.marks');
  const colours = [...new Set(layout.followers(v.id).map(f => f.colour))];
  marks.replaceChildren(...colours.map(c => {
    const dot = document.createElement('span');
    dot.style.background = `var(--branch-${c})`;
    dot.classList.toggle('on', c === layout.keyOf(v.id));
    dot.title = c === layout.keyOf(v.id) ? `Branch ${c + 1}: shown now` : `Switch to branch ${c + 1}`;
    dot.addEventListener('mousedown', e => {
      e.stopPropagation();
      activate(layout.followers(v.id, c)[0].id);
    });
    return dot;
  }));
}

// Followers take what a pane focused once the cursor rests (3.3, debounce): followDelay ms, 0 to 1000.
const followDelay = () => Math.min(1000, Math.max(0, Number(settings.followDelay ?? 150) || 0));
const focusTimers = new Map();

function focusItem(paneId, item) {
  layout.state(paneId).focus = item ? item.id : null;
  // Its history's step for this folder holds the focus at once, not only once things rest (recordStep): a folder
  // opened right after the focus moved (a double-click) is gone back to with that focus.
  layout.keepStep(paneId);
  clearTimeout(focusTimers.get(paneId));
  focusTimers.set(paneId, setTimeout(() => {
    apply(layout.focus(paneId, item));
    if (paneId === activePane) showGlobal(item?.id ?? null);
  }, followDelay()));
}

// A path on disk or a share (not a shell place).
const isDiskPath = id => /^[A-Za-z]:\\|^\\\\/.test(id ?? '');

// An item a pane shows, by id (its name, whether it is a folder): in `first` when given, else in any pane; a tree's
// node is a folder.
function itemShown(id, first) {
  for (const v of [first, ...views.values()]) {
    const x = v?.entries?.find(e => same(e.id, id));
    if (x) return x;
    const n = v instanceof TreeView ? v.node(id) : null;
    if (n) return { ...n, folder: n.folder !== false };
  }
  return null;
}

// The global preview and Info pane (the ribbon's Preview and Info, Alt+P, Alt+I): the item the active pane focuses,
// whatever pane that is (a list, a scrap, a tree). A preview or Info pane that is a child of a pane follows only that
// one (Layout.follow).
function showGlobal(id) {
  for (const v of [preview, infoPane]) if (v && !same(v.path, id)) v.show(id);
}

function apply(updates) {
  for (const u of updates) {
    const v = views.get(u.pane);
    if (!v) continue;
    if ('location' in u) {
      if (u.recalled) v.back = { selection: [...layout.state(u.pane).selection] };   // after Back: its selection too
      v.load(u.location);
      recordStep();
    }
    if ('show' in u) v.show(u.show);
  }
}

// Executing an item (3.3): a file opens as Windows opens it; a folder is opened by the pane's source, or expands in
// place in a pane without one.
function execute(paneId, item) {
  if (item.up) return views.get(paneId)?.up();   // "..": the folder above (plan 26 3.11)
  if (item.folder && views.get(paneId) instanceof ScrapView) return openFromScrap(paneId, item);
  const r = layout.execute(paneId, item);
  if (r.open) post({ op: 'execute', ids: [r.open] });
  if (r.expand) views.get(r.expand.pane)?.toggle?.(r.expand.item);
  if (r.reveal) views.get(r.reveal.pane)?.reveal?.(r.reveal.item);
  apply(r.updates);
}

// A path typed, or Backspace in a follower: its source goes there and the follower follows (open question 7,
// suggestion); the root shows it in its tree. Returns the tree's reveal, for who waits until it is there.
function goTo(paneId, path) {
  const opener = layout.ownWay(paneId) ? paneId : layout.pane(paneId).source;
  // Imostra: a tree's focus set before its reveal is asked, not after: a tree in a page of its own gets the pane's
  // record with the call, and with the old focus in it the page went back there once a slow reveal (a share) was done.
  const tree = layout.pane(opener)?.kind === 'tree';
  if (opener !== paneId || tree) apply(layout.focus(opener, { id: path, folder: true }));
  return views.get(opener)?.reveal?.(path);
}

function parentOf(path) {
  if (!/^[A-Za-z]:\\|^\\\\/.test(path) || /^[A-Za-z]:\\?$/.test(path)) return ThisPC;
  const parent = path.replace(/\\[^\\]+\\?$/, '');
  return /^[A-Za-z]:$/.test(parent) ? parent + '\\' : parent;
}

// ---------- A tree (3.5; plan 18): of folders, or folders and files, with the columns of a list ----------

// A pane's tree. Without a parent: the tree's tops (your profile folder, This PC, Network, the Recycle Bin). As a child
// (plan 18 3.3): the items of the folder its parent focuses, without a row for that folder (its head names it); the
// lines start at the head and every row is one level in. Show (plan 18 3.2): folders, or folders and files; a file is a
// row without an expander.
class TreeView {
  constructor(id) {
    this.id = id;
    // A folder can be in the tree in more than one place (your profile at the top and under This PC > C: > Users): each
    // place is a node of its own, with its own children, depth and parent. `nodes` has per id its home place (the one
    // under its own folder, where a path leads), `places` every place, and `focusNode` the place the focus is on.
    this.nodes = new Map();   // lower-case id -> its home node
    this.places = new Map();  // lower-case id -> every node of it
    this.focusNode = null;
    // The selected items (ids), apart from the focused row, as a list's: a plain click or move selects the row it goes
    // to alone; Ctrl+click one in or out, Shift+click or Shift+a move the rows from the anchor. Only rows shown: a row
    // that goes (its folder closed, filtered out) leaves the selection (flatten).
    this.selected = new Set();
    this.anchor = null;
    this.top = [];
    this.flat = [];
    this.folder = layout.pane(id).source !== null;   // a child: its parent's folder
    this.root = null;                                  // that folder
    this.el = paneElement(id, 'tree', 'Folders');
    this.body = this.el.querySelector('.body');
    this.rows = this.el.querySelector('.rows');
    // The columns, as a list's (plan 11; plan 18 3.3): the pane's generic ones, the tree in the first.
    this.colhead = document.createElement('div');
    this.colhead.className = 'colhead';
    this.body.before(this.colhead);
    this.colhead.addEventListener('contextmenu', e => {
      e.preventDefault();
      openMenu(e.clientX, e.clientY, columnHeaderMenu(this));
    });
    this.cols = paneColumns(id);
    this.drawHeader();
    this.body.addEventListener('scroll', () => {
      this.colhead.firstChild?.style.setProperty('transform', `translateX(${-this.body.scrollLeft}px)`);
      this.render();
    });
    this.body.addEventListener('mousedown', e => this.click(e));
    this.body.addEventListener('keydown', e => this.key(e));
    this.body.addEventListener('contextmenu', e => {
      e.preventDefault();
      const n = this.nodeAt(e.target);
      if (n?.qa || n?.up) return;   // the Quick access head and its hint, and "..", have no menu
      // A quick access folder (plan 27 3.3): no folder on disk, Imostra's own small menu.
      if (n?.bmGroup) return openMenu(e.clientX, e.clientY, bookmarkGroupMenu(n.bmGroup));
      // A folder or file: Windows' menu with Imostra's own items at its top (quick access, bookmarks; plan 26 3.0).
      // A quick access shortcut: its entry too, so the menu's Remove and Edit... are about that one.
      // A row of several selected: the menu is for all of them.
      if (n) {
        const ids = this.selected.size > 1 && this.selected.has(n.id) ? this.ids() : [n.id];
        itemMenu({ op: 'menu', ids, own: true, item: ids.length === 1 && n.folder === false, bookmark: ids.length === 1 ? n.bm : undefined,
          x: e.clientX * devicePixelRatio, y: e.clientY * devicePixelRatio, extended: e.shiftKey });
      }
      else emptySpaceMenu(e);   // its empty space: Windows' menu of the folder with a new folder or file (rename.js)
    });
    dropTarget(this.body, e => {
      const n = this.nodeAt(e.target), q = this.quickAccessDrop(e, n);
      if (q) return { quickAccess: q };
      return n?.folder === false ? n.parent?.id ?? this.root : n?.qa || n?.up || n?.bmGroup ? null : n?.id ?? this.root;
    });
    // Quick access (plan 23 3.5; plan 27 3.3): where a drop would go, shown by a line, or a quick access folder lit; a
    // shortcut dragged is its folder (the shell's drag, as a list's items), so dropped back in the area it moves there.
    this.body.addEventListener('dragover', e => {
      const q = this.quickAccessDrop(e, this.nodeAt(e.target));
      if (q?.node !== this.qaDrop?.node || q?.where !== this.qaDrop?.where) {
        this.qaDrop = q;
        this.render();
      }
    });
    const dropDone = () => { if (this.qaDrop) { this.qaDrop = null; this.render(); } };
    this.body.addEventListener('dragleave', e => { if (!this.body.contains(e.relatedTarget)) dropDone(); });
    this.body.addEventListener('drop', dropDone);
    this.body.addEventListener('dragstart', e => {
      const n = this.nodeAt(e.target);
      // A quick access folder: the page's own drag (it is nothing on disk); within the area it moves.
      if (n?.bmGroup) {
        qaDragging = n.bm;
        e.dataTransfer.setData('text/x-imostra-bookmark', n.bm);
        e.dataTransfer.effectAllowed = 'move';
        return;
      }
      e.preventDefault();
      // Its entry remembered: dropped back in the area it moves, rather than being added again.
      if (n?.bm) {
        qaDragging = n.bm;
        post({ op: 'dragOut', ids: [n.id] });
      }
    });
    this.body.addEventListener('dragend', () => { qaDragging = null; dropDone(); });
    this.qaHead = null;    // the Quick access area's head row, its shortcuts under it (null: not shown)
    this.qaDrop = null;    // where something dragged over the area would go: { node, where, in, at } (quickAccessDrop)
    iconUsers.add(this);
    // Made shorter (the ribbon or the status line coming in, the window resized): the focused folder, in view at the
    // old height, stays in view.
    let height = 0;
    new ResizeObserver(() => {
      const before = height;
      height = this.body.clientHeight;
      // Give way (columns.js shownWidths): the columns as drawn follow the pane's width.
      if (this.drawnWidths !== undefined && shownWidths(this).join() !== this.drawnWidths) { this.drawHeader(); this.render(); }
      if (this.flat.length) this.autoFit();
      if (height >= before) return;
      const i = this.flat.indexOf(this.focused());
      const top = i * RowHeight - this.body.scrollTop;
      if (i >= 0 && top >= 0 && top + RowHeight <= before) scrollIntoView(this.body, i);
    }).observe(this.body);
  }

  // Files shown (plan 18 3.2): Folders and files; Files alone is not for a tree.
  showsFiles() { return layout.pane(this.id).content !== 'folders'; }

  // An item's home place (see the constructor).
  node(id) { return id == null ? undefined : this.nodes.get(id.toLowerCase()); }

  // Every place of an item.
  placesOf(id) { return id == null ? [] : this.places.get(id.toLowerCase()) ?? []; }

  // An item's place for an action by its id: the focused place when the focus is on it, else its home place.
  place(id) { return this.focusNode && same(this.focusNode.id, id) && this.placesOf(id).includes(this.focusNode) ? this.focusNode : this.node(id); }

  // The focused node: the place the focus is on.
  focused() { return this.place(layout.state(this.id).focus); }

  // A row that can be selected: not the Quick access head or hint, "..", or a quick access folder (nothing on disk).
  selectable(n) { return !!n && !n.qa && !n.up && !n.bmGroup; }

  // The selected items in the order of the rows, each once (a folder in two places); a pane's page's stand-in
  // (pagedviews.js): as its page told them, in that order.
  chosen() {
    const ids = this.paged ? [...this.selected] : this.flat.filter(n => this.selected.has(n.id)).map(n => n.id);
    const seen = new Set();
    return ids.filter(id => !seen.has(id.toLowerCase()) && seen.add(id.toLowerCase()));
  }

  // What an action for the selected items works on (selectedIds): the selection, else the focused item.
  ids() {
    const ids = this.chosen(), focus = layout.state(this.id).focus;
    return ids.length ? ids : focus ? [focus] : [];
  }

  // A click or a move with Ctrl or Shift (as a list's): Ctrl a row in or out of the selection, Shift the rows from the
  // anchor to it (with Ctrl as well: added to what is selected); the focus to it.
  pick(n, e) {
    if (!this.selectable(n)) return this.select(n.id, false, n);
    const a = e.shiftKey && this.anchor ? this.flat.findIndex(x => same(x.id, this.anchor)) : -1;
    if (a >= 0) {
      const b = this.flat.indexOf(n);
      if (!e.ctrlKey) this.selected.clear();
      for (let k = Math.min(a, b); k <= Math.max(a, b); k++) if (this.selectable(this.flat[k])) this.selected.add(this.flat[k].id);
    } else if (e.ctrlKey) {
      if (this.selected.has(n.id)) this.selected.delete(n.id);
      else this.selected.add(n.id);
      this.anchor = n.id;
    } else {
      this.selected = new Set([n.id]);
      this.anchor = n.id;
    }
    this.select(n.id, false, n, true);
  }

  // Ctrl+A: every row shown that can be selected.
  selectAll() {
    this.selected = new Set(this.flat.filter(n => this.selectable(n)).map(n => n.id));
    layout.state(this.id).selection = this.chosen();
    this.render();
    ribbonRefresh();
  }

  // A place under its own folder (a top has none above it).
  isHome(n) { return !n.parent || same(n.parent.id, folderOf(n.id)); }

  add(entry, parent) {
    const key = entry.id.toLowerCase(), places = this.places.get(key) ?? [];
    // A quick access shortcut is a place of its own per entry (`bm`): one location can be two shortcuts.
    const known = places.find(n => n.parent === parent && n.bm === entry.bm);
    if (known) {
      if (!known.children) Object.assign(known, { subs: entry.subs, files: entry.files });   // it may have got or lost some
      return known;
    }
    const n = { ...entry, parent, children: null, expanded: false, depth: parent ? parent.depth + 1 : this.folder ? 1 : 0 };
    n.inQa = !!parent && (parent.qa === 'head' || !!parent.inQa);   // in the Quick access area (its own tree colour)
    this.places.set(key, [...places, n]);
    const home = this.nodes.get(key);
    if (!home || !this.isHome(home) && this.isHome(n)) this.nodes.set(key, n);
    return n;
  }

  // A node gone (and the ones under it): out of the places, another place its item's home when it was.
  forget(n) {
    for (const c of n.children ?? []) this.forget(c);
    const key = n.id.toLowerCase(), rest = (this.places.get(key) ?? []).filter(m => m !== n);
    if (rest.length) this.places.set(key, rest);
    else this.places.delete(key);
    if (this.nodes.get(key) === n) {
      if (rest.length) this.nodes.set(key, rest.find(m => this.isHome(m)) ?? rest[0]);
      else this.nodes.delete(key);
    }
    if (this.focusNode === n) this.focusNode = null;
  }

  clear() {
    this.nodes.clear();
    this.places.clear();
    this.focusNode = null;
  }

  allNodes() { return [...this.places.values()].flat(); }

  // ---------- Quick access (plan 23 3.4): an area at the top of a tree without a parent ----------

  quickAccessShown() {
    const pane = layout.pane(this.id);
    return !this.folder && pane?.source === null && settings.quickAccess !== false && pane.quickAccess !== false && !pane.top;
  }

  // ---------- Root (plan 26 3.11): a folder as the top of a tree without a parent, a ".." row above it ----------

  topFolder() { return this.folder ? null : layout.pane(this.id)?.top ?? null; }

  // A folder as the top (null: the usual tops), kept with the pane; `focus` revealed then.
  async setTop(folder, focus = folder) {
    const pane = layout.pane(this.id);
    if (folder) pane.top = folder;
    else delete pane.top;
    tellLayout();
    this.clear();
    this.top = [];
    this.qaHead = null;
    this.ready = this.init();
    await this.ready;
    if (focus) await this.reveal(focus);
  }

  // "..": the folder above becomes the top, the one left focused; a drive's (or a share's) gives the usual tops.
  goUpTop() {
    const top = this.topFolder();
    if (!top) return;
    const up = parentOf(top);
    this.setTop(/^[A-Za-z]:\\|^\\\\[^\\]+\\[^\\]+/.test(up) ? up : null, top);
  }

  // The list changed (or the setting, or the pane's choice): the area made again, its shortcuts kept where they still
  // are (each a place of its own, so what is open under one stays open).
  async quickAccessChanged() {
    if (!this.quickAccessShown()) {
      if (!this.qaHead) return;
      for (const c of this.qaHead.children) if (!c.qa) this.forget(c);
      this.qaHead = null;
      return this.flatten();
    }
    const list = quickAccessList(), seen = JSON.stringify(list);
    const entries = await quickAccessEntries(list);
    if (seen !== JSON.stringify(quickAccessList()) || !this.quickAccessShown()) return;   // changed meanwhile
    const head = this.qaHead ??= { id: QaHeadId, name: 'Quick access', qa: 'head', folder: true, depth: 0, parent: null, children: [] };
    head.expanded = !layout.pane(this.id).qaFolded;
    // Each shortcut its entry's name (the place may be there already, under its folder's own name); a quick access folder
    // (plan 27 3.3) a row with what it holds under it, opened as the pane keeps it.
    const open = new Set(layout.pane(this.id).qaOpen ?? []);
    const build = (list, parent) => {
      const old = (parent.children ?? []).filter(c => !c.qa);
      const next = list.map(e => {
        const n = Object.assign(this.add(e, parent), { missing: !!e.missing, name: e.name, folder: e.folder });
        if (e.bmGroup) {
          n.children = build(e.items, n);
          n.expanded = open.has(e.bmGroup);
        }
        return n;
      });
      for (const c of old) if (!next.includes(c)) this.forget(c);
      return next;
    };
    const next = build(entries, head);
    head.children = next.length ? next
      : [{ id: QaHintId, name: 'Right-click a folder: Add to quick access', qa: 'hint', folder: false, depth: 1, parent: head, children: null }];
    this.flatten();
  }

  // A quick access folder opened or closed: kept with the pane.
  keepQaOpen(n) {
    const pane = layout.pane(this.id), open = new Set(pane.qaOpen ?? []);
    if (n.expanded) open.add(n.bmGroup);
    else open.delete(n.bmGroup);
    pane.qaOpen = [...open];
    tellLayout();
  }

  foldQuickAccess(open) {
    if (!this.qaHead) return;
    this.qaHead.expanded = open;
    layout.pane(this.id).qaFolded = !open;
    const focus = this.focused();
    if (!open && focus?.inQa) this.select(this.top[0]?.id, false, this.top[0]);   // the focus was in the area: out of it
    this.flatten();
    tellLayout();
  }

  // Where something dragged over the area goes: { node, where, in, at }. Before an entry (its upper part) or after it
  // (its lower part), in the folder it is in (`in`: the quick access folder's id, null for the top), at its place
  // there; into a quick access folder (its middle; the row lit), at its end; first (the head, the hint). Null: not
  // into the list (the middle of a shortcut: a drop into that folder on disk, as anywhere).
  quickAccessDrop(e, n) {
    if (!this.qaHead || !n) return null;
    if (n.qa) return { node: n, where: 'after', in: null, at: 0 };
    if (!n.bm) return null;
    const row = e.target.closest('.row'), r = row.getBoundingClientRect(), y = (e.clientY - r.top) / r.height;
    const inside = n.parent?.bmGroup ?? null, k = n.parent.children.indexOf(n);
    if (y < 0.3) return { node: n, where: 'before', in: inside, at: k };
    if (y > 0.7 && !(n.bmGroup && n.expanded)) return { node: n, where: 'after', in: inside, at: k + 1 };
    if (n.bmGroup) return { node: n, where: 'into', in: n.bmGroup, at: Infinity };
    return null;
  }

  // The focused row when it is an entry of the area, a shortcut or a quick access folder (Del takes it off the list,
  // F2 renames it; actions.js).
  quickAccessShortcut() {
    const n = this.focused();
    return n && this.qaHead && n.bm ? n : null;
  }

  // Ready to show: the tops, or (a child) its folder.
  init() {
    if (this.folder) return this.load(layout.state(this.id).location);
    const top = this.topFolder();
    return new Promise(done => {
      described.set(++lastReq, entries => {
        // A top that is not there (any more): the usual tops.
        if (top && !entries.length) {
          delete layout.pane(this.id).top;
          tellLayout();
          return this.init().then(done);
        }
        this.top = entries.map(e => this.add(e, null));
        if (top) this.top.unshift({ id: UpRowId, name: '..', up: true, folder: true, depth: 0, parent: null, children: null });
        this.flatten();
        this.quickAccessChanged();
        (top ? this.expand(this.top[1]) : Promise.resolve()).then(done);
      });
      post({ op: 'describe', ids: top ? [top] : TreeTop, req: lastReq });
    });
  }

  // A child tree on a folder (following its parent, as a list loads one): its items as the top rows, its focus back
  // when it is there.
  load(location) {
    this.root = location;
    this.clear();
    this.top = [];
    this.flatten();
    headTitle(this.el, location ?? '', location);
    if (activePane === this.id) showLocation(this.locationText());
    if (!location) return Promise.resolve();
    return new Promise(done => {
      const kids = [];
      list(`tree:${this.id}:`, location, !this.showsFiles(), part => kids.push(...part), m => {
        if (this.root !== location) return done();
        this.top = kids.concat(m.entries).sort(this.comparer()).map(e => this.add(e, null));
        this.name = m.name;
        headTitle(this.el, m.name, location);
        if (m.error) status(`${m.name}: ${m.error}`, true);
        this.flatten();
        drawTabs();
        this.askColumnValues();
        const focus = layout.state(this.id).focus;
        (focus ? this.reveal(focus, true) : Promise.resolve()).then(done);
      }, false, true);
    });
  }

  // Loads a node's items (once); resolves when they are there.
  loadNode(n) {
    if (n.children) return Promise.resolve();
    if (n.loading) return n.loading;
    n.loading = new Promise(done => {
      const kids = [];
      list(`tree:${this.id}:${n.id}`, n.id, !this.showsFiles(), part => kids.push(...part), m => {
        n.children = kids.concat(m.entries).sort(this.comparer()).map(e => this.add(e, n));
        n.error = m.error;
        n.loading = null;
        this.flatten();
        this.askColumnValues();
        done();
      }, false, true, false, this.revealing > 0);   // Imostra: on a reveal's path first (docs/plans/executed/06-PLAN-reading-priorities.md 3.4)
    });
    return n.loading;
  }

  // A folder changed on disk (3.8): its items read again beside the ones shown, put in only when the names differ (a
  // folder's own date changing, as a watcher also reports, changes nothing); the focused row stays where it is on
  // screen. `n` null: a child tree's own folder.
  reread(n, fresh = false) {
    const kids = [];
    const at = n ? n.id : this.root;
    if (!at) return;
    this.filterStale(at);
    list(`tree:${this.id}:${n ? n.id : ''}`, at, !this.showsFiles(), part => kids.push(...part), m => {
      if (m.error) return;
      this.put(n, kids.concat(m.entries).sort(this.comparer()).map(e => this.add(e, n ?? null)));
    }, false, true, fresh);
  }

  // Some items of a folder open in the tree changed on disk, and the host says which (by name): only those asked
  // again; one made or gone is put in or taken out where it belongs, one changed gets its new values; the rest stays
  // as it is. Without ids (the host lost track, or too many): read again.
  patch(n, told) {
    const at = n ? n.id : this.root;
    if (!at) return;
    this.filterStale(at);
    if (!told) return this.reread(n);
    askHost({ op: 'changedEntries', location: at, ids: told, foldersOnly: !this.showsFiles(), tree: true }).then(m => {
      const shown = n ? n.children : this.top;
      if (m.whole || !shown) return this.reread(n);
      const ids = new Set(told.map(id => id.toLowerCase()));
      const came = new Map(m.entries.map(e => [e.id.toLowerCase(), e]));
      for (const c of shown) if (came.has(c.id.toLowerCase())) Object.assign(c, came.get(c.id.toLowerCase()));
      const next = shown.filter(c => !ids.has(c.id.toLowerCase()) || came.has(c.id.toLowerCase()));
      for (const e of m.entries) if (!shown.some(c => same(c.id, e.id))) next.push(this.add(e, n ?? null));
      if (!this.put(n, next.sort(this.comparer()))) this.render();
    });
  }

  // A folder's children (or the top) as `next`: the ones gone forgotten, the focused row kept where it is on screen.
  // The focused row gone (deleted, moved away): the row now in its place, the next one in line (the last one gone: the
  // one before), focused as by a move, so its children follow it. False when nothing changed.
  put(n, next) {
    const shown = n ? n.children : this.top;
    // Imostra: a drive pulled out that the tree is open on (or has the focus in) stays in This PC, striped, until it is
    // back (checkAvailable; docs/plans/executed/07-PLAN-preload.md 3.8).
    if (n && same(n.id, ThisPC)) {
      const focus = this.focusNode?.id ?? '';
      const kept = (shown ?? []).filter(c => !next.includes(c) && isUnavailable(c.id) && (c.children || isUnavailable(focus) && same(focus.slice(0, 2), c.id.slice(0, 2))));
      if (kept.length) next = next.concat(kept).sort(this.comparer());
    }
    if (shown && next.length === shown.length && next.every((c, k) => c === shown[k])) return false;
    const focus = this.focused(), was = focus ? this.flat.indexOf(focus) : -1;
    const offset = focus ? was * RowHeight - this.body.scrollTop : 0;
    for (const gone of shown ?? []) if (!next.includes(gone)) this.forget(gone);
    if (n) n.children = next;
    else this.top = next;
    this.flatten();
    const i = focus ? this.flat.indexOf(focus) : -1;
    if (i >= 0) {
      this.body.scrollTop = i * RowHeight - offset;
      this.render();
    } else if (was >= 0 && !this.focused()) {
      const there = this.flat[Math.min(was, this.flat.length - 1)];
      if (there) this.select(there.id, false, there);
    }
    return true;
  }

  async expand(n, open = true) {
    if (n.folder === false) return;
    if (open) await this.loadNode(n);
    n.expanded = open;
    if (n.bmGroup) this.keepQaOpen(n);   // a quick access folder: what it holds is there already
    this.flatten();
  }

  toggle(id) {
    const n = this.place(id);
    if (n) this.expand(n, !n.expanded);
  }

  // Open, the switch (toggleFolder): a folder opened or closed here; romChild: asked in a child, which follows it.
  async toggleOpen(item, fromChild) {
    const node = this.place(item.id);
    if (node?.expanded) return this.expand(node, false);
    if (fromChild) {
      await this.reveal(item.id);
      followNow(this.id, item);
    }
    if (this.place(item.id)) await this.expand(this.place(item.id));
  }

  flatten() {
    this.flat = [];
    const hidden = showsHidden(this.id), test = paneFilterTest(this.id), search = searchTest(this.id);
    // A filter on folders on disk is the host's (plan 36 3.7): an item shows when it passes; a folder also when
    // something under it does, dimmed while that is not known yet. Elsewhere (the tops, This PC) as before: a value not
    // read yet (a tree reads no properties) shows.
    const host = this.hostFilter();
    const filter = n => {
      n.filterUnknown = false;
      const folder = n.parent ? n.parent.id : this.folder ? this.root : null;
      if (!host) return test(n) !== false;
      if (!folder || !isDiskPath(folder) || n.qa || n.bm) return true;   // the tops, This PC's drives: the ways in
      const pass = this.hostAnswer(host, folder, 'results', n.name);
      if (pass === true) return true;
      if (n.folder === false) return false;
      const holds = this.hostAnswer(host, folder, 'holds', n.name);
      if (holds === true) return true;
      if (pass === false && holds === false) return false;
      n.filterUnknown = true;
      return true;
    };
    // The search text (search.js): the folders and files that match, and the folders leading to them (of what the
    // tree has read).
    const leads = new Map();
    const matches = n => {
      if (!leads.has(n)) leads.set(n, search(n) || !!n.children?.some(matches));
      return leads.get(n);
    };
    const walk = list => {
      for (const n of list) {
        const shortcut = n.qa || n.up || n.parent?.qa === 'head';   // the area's head, hint and shortcuts, and "..", always show
        if (!shortcut && n.hidden && !hidden && n.depth > 0) continue;
        if (!shortcut && (!filter(n) || paneSearch.has(this.id) && !matches(n))) continue;
        this.flat.push(n);
        if (n.expanded && n.children) walk(n.children);
      }
    };
    walk(this.qaHead ? [this.qaHead, ...this.top] : this.top);
    // A selected row no longer shown (its folder closed, filtered out, gone) leaves the selection: an action never
    // works on what cannot be seen.
    if (this.selected.size) {
      const shown = new Set(this.flat.map(n => n.id));
      const kept = [...this.selected].filter(id => shown.has(id));
      if (kept.length !== this.selected.size) {
        this.selected = new Set(kept);
        layout.state(this.id).selection = this.chosen();
      }
    }
    const guides = treeGuides(this.flat.map(n => n.depth));
    this.flat.forEach((n, i) => { n.guides = guides[i]; });
    this.render();
    this.autoFit();
    tellWatched();
  }

  // The host's work for the pane's filter in this tree (plan 36 3.7): per folder shown, its items' results and, for
  // its folders, whether something under each passes; each asked for until done. Null: no filter on.
  hostFilter() {
    const set = paneFilterSet(this.id);
    if (!set?.lines?.length || set.off || filterProblem(set)) return (this.filtering = null);
    const { filter, key } = filterKey(set);
    if (this.filtering?.want !== (key ?? filter))
      this.filtering = { want: key ?? filter, set, filter, key, folders: new Map(), before: new Map(), run: `${this.id}:${Date.now()}` };
    return this.filtering;
  }

  // An item's answer: the one asked anew, else (while that is under way) the one it had before its answers went, so a
  // change under a folder does not dim the rows that pass until they are worked out again.
  hostAnswer(f, folder, what, name) {
    const k = `${what}|${folder.toLowerCase()}`, now = this.hostFolder(f, folder, what).get(name?.toLowerCase());
    return now ?? f.before.get(k)?.get(name?.toLowerCase());
  }

  // A folder's answers of one kind let go: kept as the answers before, until the new ones are all there.
  dropAnswers(f, k) {
    const had = f.folders.get(k);
    if (!had) return false;
    if (had.size) f.before.set(k, had);
    return f.folders.delete(k);
  }

  // A folder's answers of one kind ('results' or 'holds'), asked for the first time they are needed.
  hostFolder(f, folder, what) {
    const k = `${what}|${folder.toLowerCase()}`;
    let got = f.folders.get(k);
    if (!got) {
      f.folders.set(k, got = new Map());
      this.askTreeFilter(f, folder, what, got);
    }
    return got;
  }

  async askTreeFilter(f, folder, what, got) {
    const fields = [...new Set(f.set.lines.map(l => l.field))];
    const ask = { op: what === 'holds' ? 'filterHolds' : 'filterResults', location: folder, key: f.key, filter: f.filter,
      run: f.run, set: f.set, kinds: Object.fromEntries(fields.map(id => [id, filterKindOf(id)])),
      props: [...new Set(fields.flatMap(propsFor))], git: fields.includes('git'), startKB: settings.searchStartKB ?? 2048 };
    for (let done = false, from = 0; !done && this.filtering === f && f.folders.get(`${what}|${folder.toLowerCase()}`) === got;) {
      const m = await askHost({ ...ask, now: Date.now(), from });
      from = m.next ?? 0;
      if (this.filtering !== f) return;
      // Drawn again only for an answer that is new (one as before changes nothing shown).
      let changed = false;
      for (const [name, v] of Object.entries(m.results ?? {})) {
        const was = got.get(name.toLowerCase()) ?? f.before.get(`${what}|${folder.toLowerCase()}`)?.get(name.toLowerCase());
        got.set(name.toLowerCase(), v);
        if (was !== v) changed = true;
      }
      done = !!m.done;
      if (done && f.folders.get(`${what}|${folder.toLowerCase()}`) === got) f.before.delete(`${what}|${folder.toLowerCase()}`);
      if (changed && !this.flattening) this.flattening = requestAnimationFrame(() => { this.flattening = 0; this.flatten(); });
    }
  }

  // The host let go of its answers for these folders (filterStale): asked anew, the tree drawn again.
  filterGone(folders) {
    const f = this.filtering;
    if (!f) return;
    let any = false;
    for (const folder of folders)
      for (const what of ['results', 'holds']) any = this.dropAnswers(f, `${what}|${folder.toLowerCase()}`) || any;
    if (any && !this.flattening) this.flattening = requestAnimationFrame(() => { this.flattening = 0; this.flatten(); });
  }

  // A folder of the tree changed or was read again: the host's answers for it, and for the folders above it whether
  // something under them passes, asked anew when next needed.
  filterStale(folder) {
    const f = this.filtering;
    if (!f || !folder) return;
    this.dropAnswers(f, `results|${folder.toLowerCase()}`);
    for (let at = parentOf(folder); at && at !== ThisPC; at = parentOf(at) === at ? null : parentOf(at))
      this.dropAnswers(f, `holds|${at.toLowerCase()}`);
  }

  // Whether a node gets an expander: a folder with something to show (plan 16; plan 18 3.4): its items once read, else
  // what the listing said (subs, and with files shown files: true, 'hidden' or false; absent, as for the tops: unknown,
  // so it gets one).
  hasItems(n) {
    if (n.folder === false || n.up) return false;
    const hidden = showsHidden(this.id);
    if (n.children) return n.children.some(c => hidden || !c.hidden);
    const some = v => v === undefined || v === true || (v === 'hidden' && hidden);
    return some(n.subs) || (this.showsFiles() && n.files !== null && some(n.files));
  }

  render() {
    placeNewRow(this, this.flat);   // a new folder or file's row while its name is asked (rename.js)
    const fontPx = this.fontPx();
    const drawn = shownWidths(this);   // Give way applied (columns.js)
    const cols = shownColumns(this.cols).map((c, k) => ({ ...columnInfo(c.id), width: drawn[k] * fontPx }));
    const sorted = new Set(this.cols.sort.map(s => s.id));
    this.rows.style.height = `${this.flat.length * RowHeight}px`;
    this.rows.style.width = `${cols.reduce((a, c) => a + c.width, 0)}px`;
    const [first, last] = visibleRange(this.body, this.flat.length);
    const focus = this.focused();
    const missing = [], nodes = [], noProps = [];
    const propNames = cols.flatMap(c => propsFor(c.id));
    for (let i = first; i < last; i++) {
      const n = this.flat[i];
      if (propNames.length && /^[A-Za-z]:\\|^\\\\/.test(n.id) && propsToAsk(n, propNames)) noProps.push(n);
      const row = document.createElement('div');
      // Selected: in the selection; with nothing selected, the focused row (what an action works on then, ids).
      const picked = this.selected.size ? this.selected.has(n.id) : n === focus;
      row.className = 'row cols' + (picked ? ' selected' : '') + (n === focus ? ' focused' : '') + (n.hidden ? ' hidden' : '') + (i % 2 ? ' odd' : '')
        + (isCompanion(this, n.id) ? ' companion' : '') + (n.qa ? ` qa-${n.qa}` : '') + (n.inQa ? ' qa' : '')
        + (n.missing || n.bm && !n.bmGroup && bookmarkMissing(n.id) ? ' missing' : '')
        + (n.filterUnknown ? ' filter-unknown' : '')   // the host not yet knows whether something under it passes (plan 36 3.7)
        + (isUnavailable(n.id) ? ' unavailable' : '');   // Imostra: not there (checkAvailable)
      // An entry of the area can be dragged; where a drag would go: a line before or after a row, a quick access folder
      // lit (plan 27 3.3).
      if (n.bm) row.draggable = true;
      if (this.qaDrop?.node === n) row.classList.add({ before: 'qa-drop-before', after: 'qa-drop-after', into: 'qa-drop-into' }[this.qaDrop.where]);
      row.style.top = `${i * RowHeight}px`;
      row.dataset.index = i;
      // What marks the node stays at the left of the row, at the start of the first column's cell whichever column that
      // is (plan 28 3.3): its indent, its expander, its icon (and a link's mark when the name is elsewhere).
      cols.forEach((c, k) => {
        const cell = columnCell(c, k, n, sorted);
        if (k === 0) {
          cell.style.paddingLeft = `${8 + n.depth * 14}px`;
          const twisty = document.createElement('span');
          const leaf = !this.hasItems(n);
          // The expanders as the setting treeExpanders says (plan 16 3.1): + and -, or a chevron drawn by app.css.
          if (settings.treeExpanders === 'chevron') twisty.className = 'twisty' + (leaf ? '' : n.expanded ? ' chev open' : ' chev');
          else {
            twisty.className = 'twisty';
            twisty.textContent = leaf ? '' : n.expanded ? '-' : '+';
          }
          cell.append(twisty);
          if (n.qa || n.up) { /* the area's head and hint, "..": no icon */ }
          else if (n.bm && bookmarkById(n.bm)) cell.append(bookmarkIcon(bookmarkById(n.bm), n));
          else cell.append(iconImage(n, missing));
          if (n.link && c.id !== 'name') cell.append(linkMark());
        }
        if (c.id === 'name') {
          const name = document.createElement('span');
          name.className = 'name';
          name.textContent = shownName(n);
          cell.append(name);
          // Two shortcuts with the same name side by side: the folder each is in, dimmed after it (plan 23 3.4).
          if (n.bm && !n.bmGroup && n.parent.children.some(c => c !== n && !c.bmGroup && c.name.toLowerCase() === n.name.toLowerCase()))
            name.after(Object.assign(document.createElement('span'), { className: 'qa-where', textContent: folderParent(n.id) }));
          if (n.link && k === 0) cell.append(linkMark());
        } else columnValue(cell, k, n.qa || n.up ? '' : columnText(n, c.id));
        row.append(cell);
      });
      // Its tree lines: the expander of level k is centred at 14 + 14k px (padding 8 + 14 per level, 12 wide).
      if (n.guides) row.append(...guideElements(n.guides, k => 14 + 14 * k, 8));
      nodes.push(row);
    }
    this.rows.replaceChildren(...nodes);
    askIcons(missing, []);
    if (noProps.length) this.askProps(noProps, propNames);
    // Folder sizes (plan 37): the folders drawn asked about once; with the setting on, counted.
    if (cols.some(c => c.id === 'size')) {
      const ask = this.flat.slice(first, last).filter(n => n.folder !== false && !n.qa && !n.up && !n.bm && isDiskPath(n.id)
        && !sizesAsked.has(sizeKey(n.id))).map(n => n.id);
      for (const id of ask) sizesAsked.add(sizeKey(id));
      if (ask.length) askFolderSizes(ask).then(() => { if (settings.folderSizesAuto) countFolderSizes(ask, true); });
    }
  }

  // Ctrl+D (plan 37 3.1): the focused folder first, then the other folders shown.
  countSizes() {
    const focus = this.focused();
    const folders = this.flat.filter(n => n.folder !== false && !n.qa && !n.up && !n.bm);
    countFolderSizes([...(focus && folders.includes(focus) ? [focus] : []), ...folders.filter(n => n !== focus)].map(n => n.id));
  }

  nodeAt(target) {
    const row = target.closest('.row');
    return row ? this.flat[Number(row.dataset.index)] : null;
  }

  click(e) {
    if (e.button !== 0) return;
    const n = this.nodeAt(e.target);
    if (!n) return;
    // The Quick access head folds the area (kept per pane); its hint does nothing; a shortcut that is gone says so.
    if (n.qa === 'head') return this.foldQuickAccess(!n.expanded);
    if (n.qa) return;
    if (n.up) return this.goUpTop();   // "..": the folder above as the top
    // A quick access folder (plan 27 3.3): focused (nothing follows it); a double click or its expander opens it.
    if (n.bmGroup) {
      if (e.detail === 2 || e.target.classList.contains('twisty')) return this.expand(n, !n.expanded);
      return this.select(n.id, false, n);
    }
    // A shortcut that is gone, an item, or Root: opened as its bookmark (a message when gone, the item focused, the
    // folder as the pane's top; plan 26 3.10, 3.12).
    const shortcut = n.bm ? bookmarkById(n.bm) : null;
    if (shortcut && (n.missing || bookmarkMissing(n.id) || shortcut.item || shortcut.root) && !e.target.classList.contains('twisty')) {
      this.select(n.id, true, n);
      return openBookmark(shortcut);
    }
    // A double-click is the second press (its count): each press draws the rows anew, so the browser sends no dblclick.
    if (e.detail === 2 && !e.target.classList.contains('twisty')) return this.open(n);
    if (!e.target.classList.contains('twisty')) return e.ctrlKey || e.shiftKey ? this.pick(n, e) : this.select(n.id, false, n);
    // The expander only opens or closes its folder; the focus stays, unless closing hides it: then the folder gets it.
    const focus = this.focused();
    const inside = n.expanded && focus && focus !== n && this.contains(n, focus);
    this.expand(n, !n.expanded);
    if (inside) this.select(n.id, false, n);
  }

  // A double-click: a file opens; a folder opens (or closes) in the tree itself as well as in its children; a child
  // tree opens it only in itself (its parent stays). A tree going its own way: executing it opens or closes it here
  // (Layout.execute); opening it first as well would close it again at once.
  open(n) {
    if (n.folder === false) return execute(this.id, { id: n.id, folder: false });
    if (this.folder) return this.expand(n, !n.expanded);
    if (!n.expanded && !layout.ownWay(this.id)) this.expand(n);
    execute(this.id, { id: n.id, folder: true });
  }

  contains(n, m) {
    for (let p = m.parent; p; p = p.parent) if (p === n) return true;
    return false;
  }

  // A row focused: its children follow it (a folder: they show it; a file: a preview shows it). `at`: the place (a row
  // clicked or walked to); without it the focused place when the focus is on that item, else its home place. The
  // selection: that row alone; `keep`: as it is (pick made it).
  select(id, quiet = false, at = null, keep = false) {
    const n = at ?? this.place(id);
    if (!n) return;
    this.focusNode = n;
    if (!keep) {
      this.selected = new Set(this.selectable(n) ? [n.id] : []);
      this.anchor = n.id;
    }
    layout.state(this.id).selection = this.chosen();
    if (quiet || n.bmGroup) layout.state(this.id).focus = n.id;   // a quick access folder: nothing follows it
    else {
      focusItem(this.id, { id: n.id, folder: n.folder !== false });
      recordStep();
    }
    const i = this.flat.indexOf(n);
    if (i >= 0) scrollIntoView(this.body, i);
    this.render();
    if (activePane === this.id) showLocation(this.locationText());
    ribbonRefresh();
  }

  // The search text changed (search.js): its files again.
  searchChanged() { this.flatten(); }

  // Typed (search.js): the first row from the focus on (then from the top) whose name passes the test.
  goToMatch(test) {
    const at = Math.max(0, this.flat.indexOf(this.focused()));
    const rows = [...this.flat.slice(at), ...this.flat.slice(0, at)];
    const n = rows.find(x => test(x.name));
    if (n) this.select(n.id, false, n);
  }

  key(e) {
    if (typeInPane(this, e)) return;
    const n = this.focused();
    const i = n ? this.flat.indexOf(n) : -1;
    // The Quick access head and hint, and "..", are passed over (a click folds the area, or goes up).
    const marker = x => x?.qa || x?.up;
    const to = (k, step = 1) => {
      while (marker(this.flat[k])) k += step;
      if (k < 0 || !this.flat[k]) for (k = i; this.flat[k + step] && marker(this.flat[k + step]); k += step);
      // With Shift: the rows from the anchor to it selected.
      if (this.flat[k] && !marker(this.flat[k])) e.shiftKey ? this.pick(this.flat[k], { shiftKey: true }) : this.select(this.flat[k].id, false, this.flat[k]);
      e.preventDefault();
    };
    if (e.key === 'ArrowDown') to(i + 1);
    else if (e.key === 'ArrowUp') to(Math.max(0, i - 1), -1);
    else if (e.key === 'Home') to(0);
    else if (e.key === 'End') to(this.flat.length - 1, -1);
    // A page down or up moves the cursor as a list's does (not only the view).
    else if (e.key === 'PageDown' || e.key === 'PageUp') {
      const page = Math.max(1, Math.floor(this.body.clientHeight / RowHeight) - 1);
      to(Math.max(0, Math.min(this.flat.length - 1, (i < 0 ? 0 : i) + (e.key === 'PageDown' ? page : -page))), e.key === 'PageDown' ? 1 : -1);
    }
    else if (e.key === 'ArrowRight' && n) { if (!n.expanded) this.expand(n); else if (n.children?.[0]) this.select(n.children[0].id, false, n.children[0]); e.preventDefault(); }
    else if (e.key === 'ArrowLeft' && n) { if (n.expanded) this.expand(n, false); else if (n.parent && !n.parent.qa) this.select(n.parent.id, false, n.parent); e.preventDefault(); }
  }

  // Shows an item in the tree: expanded down to it and focused (`quiet`: without its children following). Paths on disk
  // are found from This PC down (a child tree: from its folder down), so they come to their home place (the focused
  // place when the focus is on that item already); other places only when the tree has them already.
  async reveal(path, quiet = false) {
    // Imostra: a later reveal wins. One still opening its way (a share, slow) gives up once another is asked: else the
    // start's restore of the last folder ended after a path typed meanwhile, and the tree went back there.
    const ask = this.reveals = (this.reveals ?? 0) + 1;
    // Imostra: the folders it opens on its way are read before the tree's others (docs/plans/executed/06-PLAN-reading-priorities.md 3.4).
    this.revealing = (this.revealing ?? 0) + 1;
    try { return await this.revealOnce(path, quiet, () => ask !== this.reveals); }
    finally { this.revealing--; }
  }

  async revealOnce(path, quiet, stale) {
    const base = this.root?.replace(/\\+$/, '');
    const known = this.node(path), home = known && this.isHome(known) ? known : null;
    if (this.focusNode && same(this.focusNode.id, path) && this.placesOf(path).includes(this.focusNode)) {
      for (let p = this.focusNode.parent; p; p = p.parent) p.expanded = true;
      this.flatten();
      return this.select(path, quiet, this.focusNode);
    }
    // A folder as the top (plan 26 3.11): a path under it found from it down; one that is not under it gives the tree
    // its usual tops first.
    const top = this.topFolder();
    if (top && isDiskPath(path)) {
      const topBase = top.replace(/\\+$/, '');
      if (!same(path.replace(/\\+$/, ''), topBase) && !path.toLowerCase().startsWith(topBase.toLowerCase() + '\\')) return this.setTop(null, path);
      let here = this.top.find(n => !n.up);
      const parts = same(path.replace(/\\+$/, ''), topBase) ? [] : path.replace(/\\+$/, '').slice(topBase.length + 1).split('\\');
      for (let k = 0; here && k < parts.length; k++) {
        await this.expand(here);
        if (stale()) return;
        here = here.children?.find(c => same(c.id, `${topBase}\\${parts.slice(0, k + 1).join('\\')}`));
      }
      if (here) return this.select(path, quiet, here);
    }
    if (!home && this.folder && base && path.toLowerCase().startsWith(base.toLowerCase() + '\\')) {
      const parts = path.slice(base.length + 1).split('\\');
      for (let k = 0, at = base; k < parts.length - 1; k++) {
        at += '\\' + parts[k];
        const here = this.node(at);
        if (!here) break;
        await this.expand(here);
        if (stale()) return;
      }
    } else if (!home && !this.folder && /^[A-Za-z]:\\/.test(path)) {
      // Down from the drive, each step in the place just opened (not another place of the same folder).
      const pc = this.node(ThisPC);
      if (pc) {
        await this.expand(pc);
        if (stale()) return;
        const parts = path.replace(/\\+$/, '').split('\\');
        let here = pc.children?.find(c => same(c.id, parts[0] + '\\')) ?? this.node(parts[0] + '\\');
        for (let k = 1; here && k < parts.length; k++) {
          await this.expand(here);
          if (stale()) return;
          here = here.children?.find(c => same(c.id, parts.slice(0, k + 1).join('\\')));
        }
        if (here) return this.select(path, quiet, here);
      }
    } else if (!home && !this.folder && /^\\\\[^\\?]/.test(path)) {
      // A network path: down from Network, the machine, its share, then its folders. A machine Network has not found
      // (yet) is put under it, as Explorer does with one typed.
      const net = this.node(Network);
      if (net) {
        await this.expand(net);
        if (stale()) return;
        const parts = path.replace(/\\+$/, '').slice(2).split('\\'), server = `\\\\${parts[0]}`;
        let here = net.children?.find(c => same(c.id, server));
        if (!here && net.children) {
          const like = net.children.find(c => c.id.startsWith('\\\\'));
          here = this.add({ id: server, name: parts[0], folder: true, subs: true, icon: like?.icon ?? -1 }, net);
          net.children.push(here);
        }
        for (let k = 1; here && k < parts.length; k++) {
          await this.expand(here);
          if (stale()) return;
          here = here.children?.find(c => same(c.id, [server, ...parts.slice(1, k + 1)].join('\\')));
        }
        if (here) return this.select(path, quiet, here);
      }
    } else if ((home ?? known)?.parent) {
      for (let p = (home ?? known).parent; p; p = p.parent) p.expanded = true;
      this.flatten();
    }
    this.select(path, quiet, home ?? known ?? null);
  }

  // Back on this pane's state for the branch now active (plan 03 3.1); from history (`back`, plan 17): its folder (a
  // child tree) and its focus, which its children follow.
  restore(back = false) {
    const s = layout.state(this.id);
    if (this.folder && !same(s.location, this.root)) {
      this.load(s.location).then(() => { if (s.focus) this.reveal(s.focus, !back); });
    } else if (s.focus) this.reveal(s.focus, !back);   // in view, with the scroll margin (opened down to it)
    else this.render();
  }

  up() {
    const n = this.focused();
    if (n?.parent) this.select(n.parent.id, false, n.parent);
    else if (this.folder && this.root) goTo(this.id, parentOf(this.root));
    else if (this.topFolder()) this.goUpTop();   // on the top: as ".."
  }

  // The focused folder's items read again (a child tree on nothing focused: its folder).
  // F5: the focused folder's subfolders read again from disk (a child tree without a focused folder: its top), put in
  // where they are; the open folders, the focus and its place on screen stay.
  refresh() {
    const n = this.focused();
    if (!n || n.folder === false) {
      if (this.folder) this.reread(null, true);
      return;
    }
    if (n.children) this.reread(n, true);
    else this.expand(n, n.expanded);
  }

  // Show changed (plan 18 3.2): read again, the focus kept.
  // Its filter set changed (plan 32): folded again from what it read.
  filterChanged() { this.flatten(); }

  reshow() {
    const focus = layout.state(this.id).focus;
    if (this.folder) return this.load(this.root);
    this.clear();
    this.top = [];
    this.ready = this.init().then(() => focus ? this.reveal(focus, true) : null);
  }

  locationText() { return layout.state(this.id).focus ?? this.root ?? ''; }

  folderTitle() { return this.folder ? this.name ?? (this.root ?? '').split('\\').filter(x => x).pop() ?? 'Folders' : 'Folders'; }

  tabTitle() { return layout.paneTitle(this.id, this.folderTitle()); }

  // ---------- Columns (plan 11; plan 18 3.3): the pane's generic ones; no set per folder for a tree ----------

  fontPx() { return parseFloat(getComputedStyle(this.body).fontSize) || 13; }

  chooseColumns() { }

  drawHeader() { drawColumnHeader(this); }

  columnsChanged() {
    this.drawHeader();
    this.askColumnValues();
    this.render();
    tellLayout();
  }

  // Its own columns changed in Manage column sets (Manage sets... in its header; plan 28 3.8).
  setOwnColumns(columns) {
    layout.pane(this.id).columns = normalColumns(columns);
    this.cols = paneColumns(this.id);
    this.columnsChanged();
    this.sortEntries();
    this.autoFit();   // an auto column fitted at once, with its minimum and maximum as they are now
  }

  // By the sort's columns in turn (plan 28 3.4); without a sort as always (drives first).
  comparer() {
    return this.cols.sort.length ? sortComparer(this.cols.sort, foldersFirstIn(this.id, this.cols.sort)) : nameComparer(this.id);
  }

  // Sorted again: every level read so far; Windows' properties sorted by are read first.
  async sortEntries() {
    const names = this.cols.sort.flatMap(s => propsFor(s.id));
    if (names.length) {
      const missing = this.allNodes().filter(n => !(n.props && names.every(p => p in n.props)) && /^[A-Za-z]:\\|^\\\\/.test(n.id));
      if (missing.length) await this.askProps(missing, names);
    }
    const compare = this.comparer();
    if (this.folder) this.top.sort(compare);
    for (const n of this.allNodes()) n.children?.sort(compare);
    this.flatten();
  }

  // The Git status of the folders read so far (once each), when the Git column is there.
  askColumnValues() {
    if (!wantsGit(this.cols)) return;
    const top = this.folder && this.root && this.gitRootAsked !== this.root ? [{ id: this.root, top: true }] : [];
    for (const f of [...top, ...this.allNodes().filter(n => n.children)]) {
      if (f.gitAsked || !/^[A-Za-z]:\\|^\\\\/.test(f.id)) continue;
      f.gitAsked = true;
      if (f.top) this.gitRootAsked = this.root;
      askHost({ op: 'git', folder: f.id }).then(m => {
        if (!m.status) return;
        for (const c of f.top ? this.top : f.children ?? []) c.git = m.status[c.name] ?? null;
        this.render();
      });
    }
  }

  askProps(items, names) { return ListView.prototype.askProps.call(this, items, names); }

  // Fit columns (plan 28 3.6; `which` as fittedWidths): as a list's, the first column counting each row's indent,
  // expander and icon.
  fitColumns(which = 'all') {
    const marks = (n, measure) => n.depth * 14 + 12 + iconSize + 12 + (n.link ? measure.measureText(' link').width : 0);
    if (!fitViewColumns(this, this.flat.slice(0, 5000), marks, which)) return;
    this.drawHeader();
    this.render();
    tellLayout();
    columnsFitted(this);
  }

  // The columns whose Fit is auto, fitted once the rows changed (rows shown, values read, the pane resized).
  autoFit() {
    if (this.autoFitting || !hasAutoFit(this.cols)) return;
    this.autoFitting = true;
    requestAnimationFrame(() => {
      this.autoFitting = false;
      this.fitColumns('auto');
    });
  }
}

const described = new Map();

// ---------- A list of files and folders (a follower) ----------

class ListView {
  constructor(id) {
    this.id = id;
    this.entries = [];
    this.all = [];   // what it read, before hidden items, Show, the filter and the search text
    this.selected = new Set();
    this.anchor = null;
    this.location = null;
    this.el = paneElement(id, 'list', '');
    this.body = this.el.querySelector('.body');
    this.rows = this.el.querySelector('.rows');
    // The columns' header above the rows (plan 11 3.4), moving along when the rows scroll sideways.
    this.colhead = document.createElement('div');
    this.colhead.className = 'colhead';
    this.body.before(this.colhead);
    this.colhead.addEventListener('contextmenu', e => {
      e.preventDefault();
      openMenu(e.clientX, e.clientY, columnHeaderMenu(this));
    });
    this.cols = paneColumns(id);
    this.drawHeader();
    this.colhead.hidden = false;   // Imostra: the column bar in every view, to sort by (docs/plans/executed/10-PLAN-columns-in-every-view.md 3.1)
    this.body.addEventListener('scroll', () => {
      this.colhead.firstChild?.style.setProperty('transform', `translateX(${-this.body.scrollLeft}px)`);
      this.render();
    });
    this.body.addEventListener('mousedown', e => {
      if (e.button !== 0) return;
      const x = this.entryAt(e.target);
      // A press on an item already selected keeps the selection (it may be dragged); let go without a drag, it is the
      // only one selected (the click), as in Explorer.
      this.pressedSelected = x && this.selected.has(x.id) && !e.ctrlKey && !e.shiftKey ? x : null;
      if (x && (!this.selected.has(x.id) || e.ctrlKey || e.shiftKey)) this.select(x, e);
    });
    this.body.addEventListener('click', e => {
      const x = this.pressedSelected;
      this.pressedSelected = null;
      if (x && x === this.entryAt(e.target) && this.selected.size > 1) this.select(x, e);
    });
    this.body.addEventListener('dblclick', e => {
      const x = this.entryAt(e.target);
      if (x) execute(this.id, x);
    });
    this.body.addEventListener('keydown', e => this.key(e));
    this.body.addEventListener('contextmenu', e => {
      e.preventDefault();
      const x = this.entryAt(e.target);
      if (!x) return emptySpaceMenu(e);   // its empty space: Windows' menu of the folder with a new folder or file (rename.js)
      if (x.up) return;   // "..": no menu
      if (!this.selected.has(x.id)) this.select(x, e);
      if (this.ownMenu?.(e)) return;
      // One folder or file: Windows' menu with Imostra's own items at its top (quick access, bookmarks; plan 26 3.0).
      const one = this.ids().length === 1 ? this.entries.find(y => y.id === this.ids()[0]) : null;
      itemMenu({ op: 'menu', ids: this.ids(), own: !!one, item: !!one && !one.folder, x: e.clientX * devicePixelRatio, y: e.clientY * devicePixelRatio, extended: e.shiftKey });
    });
    // Dragging out: the host starts the shell's own drag (plan 02 3.6).
    this.body.addEventListener('dragstart', e => {
      e.preventDefault();
      const x = this.entryAt(e.target);
      if (x?.up) return;
      if (x && !this.selected.has(x.id)) this.select(x, e);
      post({ op: 'dragOut', ids: this.ids() });
    });
    dropTarget(this.body, e => this.dropAt(e));
    new ResizeObserver(() => {
      // Give way (columns.js shownWidths): the columns as drawn follow the pane's width.
      if (this.drawnWidths !== undefined && shownWidths(this).join() !== this.drawnWidths) this.drawHeader();
      this.render();
      if (this.entries.length) this.autoFit();
    }).observe(this.body);
    iconUsers.add(this);
  }

  ids() { return this.entries.filter(x => this.selected.has(x.id)).map(x => x.id); }

  // Where a drop lands: the folder dropped on, else the list's own.
  dropAt(e) {
    const x = this.entryAt(e.target);
    return x?.folder && !x.up ? x.id : this.location;
  }

  // ---------- Columns (plan 11) ----------

  fontPx() { return parseFloat(getComputedStyle(this.body).fontSize) || 13; }

  // The columns for where it is (3.2): a folder's set when it (or a folder above it, with its subfolders) has one,
  // else the pane's own generic columns. `again`: the sets changed; a set shown is taken fresh (the sort chosen in the
  // pane kept). Another folder with the same set keeps the columns and the sort as they are.
  chooseColumns(again = false) {
    const choice = setFor(columnSets.folders, this.location);
    const set = choice && setNamed(choice.set);
    const before = this.cols;
    if (set) {
      // The sort chosen here stays while the folders have the same set, the sets changed too, unless the set's own sort
      // did (`setSort`: the set's when it was taken).
      if (again || before.set !== set.name) {
        const setSort = JSON.stringify(copyColumns(set).sort);
        const kept = before.set === set.name && before.setSort === setSort ? before.sort : null;
        this.cols = { ...copyColumns(set), set: set.name, setSort };
        if (kept) this.cols.sort = kept;
      }
    } else this.cols = paneColumns(this.id);
    if (this.cols !== before) {
      this.drawHeader();
      if (again) {
        this.askColumnValues();
        this.sortEntries();
        this.autoFit();   // an auto column fitted at once, with its minimum and maximum as they are now
      }
    }
  }

  drawHeader() { drawColumnHeader(this); }

  // A change in the header: drawn again; the pane's generic columns (not a folder's set) go with the layout.
  columnsChanged() {
    this.drawHeader();
    this.askColumnValues();
    this.render();
    if (!this.cols.set) tellLayout();
  }

  // Its own columns changed in Manage column sets (Manage sets... in its header; plan 28 3.8); shown when no folder's set
  // is.
  setOwnColumns(columns) {
    layout.pane(this.id).columns = normalColumns(columns);
    if (this.cols.set) return tellLayout();
    this.cols = paneColumns(this.id);
    this.columnsChanged();
    this.sortEntries();
    this.autoFit();   // an auto column fitted at once, with its minimum and maximum as they are now
  }

  // By the sort's columns in turn (plan 28 3.4); the ".." row (plan 26 3.11) first whatever the sort.
  comparer() {
    const by = this.cols.sort.length ? sortComparer(this.cols.sort, foldersFirstIn(this.id, this.cols.sort)) : nameComparer(this.id);
    return (a, b) => (isUpRow(b) - isUpRow(a)) || by(a, b);
  }

  // A list without a parent with Root (plan 26 3.11): a ".." row at the top of its items, while it is on disk.
  upRows() {
    const pane = layout.pane(this.id);
    return pane?.top && pane.source === null && isDiskPath(this.location)
      ? [{ id: UpRowId, name: '..', up: true, folder: true }] : [];
  }

  // Its items, without the ".." row.
  itemCount() { return this.entries.filter(x => !x.up).length; }

  // Sorted again (a click on a title): by properties of Windows, their values are read for every item first.
  async sortEntries() {
    const by = this.cols.sort.filter(s => propsFor(s.id).length), names = by.flatMap(s => propsFor(s.id));
    if (names.length) {
      const missing = this.entries.filter(x => !(x.props && names.every(p => p in x.props)) && !x.propsAll);
      if (missing.length) {
        status(`Reading ${by.map(s => columnInfo(s.id).title).join(', ')} of ${missing.length} items to sort by it...`, false, 'verbose');
        await this.askProps(missing, names);
        for (const x of missing) x.propsAll = true;
        status(`${this.name ?? ''}: ${this.entries.length} items`, false, 'verbose');
      }
    }
    this.entries.sort(this.comparer());
    this.render();
  }

  // The values that are not in the listing: the Git status of the folder's items, Windows' properties for the rows in
  // view (as they come).
  askColumnValues(forFilter = false) {
    if ((forFilter || wantsGit(this.cols)) && this.location && !this.gitAsked && /^[A-Za-z]:\\|^\\\\/.test(this.location)) {
      this.gitAsked = true;
      const at = this.location;
      askHost({ op: 'git', folder: at }).then(m => {
        if (this.location !== at) return;
        // Every item of the folder (the filter, plan 32, may wait for those it does not show yet).
        for (const x of this.all) if (!x.up) x.git = m.status?.[x.name] ?? null;
        if (paneFilterFields(this.id).includes('git')) return this.searchChanged();
        if (this.cols.sort.some(s => s.id === 'git')) this.entries.sort(this.comparer());
        this.render();
      });
    }
  }

  askProps(items, names) {
    const ids = items.map(x => x.id);
    const byId = new Map(items.map(x => [x.id, x]));
    const batches = [];
    for (let k = 0; k < ids.length; k += 100) batches.push(askHost({ op: 'props', ids: ids.slice(k, k + 100), names }).then(m => {
      for (const [id, values] of Object.entries(m.values)) {
        const x = byId.get(id);
        if (x) x.props = { ...x.props, ...Object.fromEntries(names.map(n => [n, values[n] ?? null])) };
      }
      this.render();
      this.autoFit();   // an auto column widens as the values come (plan 28 3.6)
    }));
    return Promise.all(batches);
  }

  // Fit columns (plan 28 3.6; `which` as fittedWidths): the first column counting the icon and a link's mark.
  fitColumns(which = 'all') {
    const marks = (x, measure) => iconSize + 14 + (x.link ? measure.measureText(' link').width : 0);
    if (!fitViewColumns(this, this.entries.slice(0, 5000), marks, which)) return;
    this.drawHeader();
    this.render();
    if (!this.cols.set) tellLayout();
    columnsFitted(this);
  }

  // The columns whose Fit is auto, fitted once the rows changed (a listing, values read, the pane resized).
  autoFit() {
    if (this.autoFitting || !hasAutoFit(this.cols) || this.iconsView() || this.thumbsView()) return;
    this.autoFitting = true;
    requestAnimationFrame(() => {
      this.autoFitting = false;
      this.fitColumns('auto');
    });
  }

  load(location, elevated = false, fresh = false) {
    // Thumbnails still being made for the folder left: no longer (docs/plans/executed/22-PLAN-thumbnails.md 3.1).
    if (this.thumbsAsked) {
      post({ op: 'thumbs', channel: this.id, ids: [] });
      this.thumbsAsked = null;
    }
    this.location = location;
    this.filtering = null;   // the host's filter results asked anew (plan 36: a refresh restarts the filter here)
    this.entries = [];
    this.all = [];
    this.selected = new Set();
    this.anchor = null;
    this.message = null;
    this.body.scrollTop = 0;
    this.gitAsked = false;
    this.chooseColumns();
    headTitle(this.el, location ?? '', location);
    if (activePane === this.id) showLocation(location ?? '');
    this.render();
    tellWatched();
    if (!location) return;
    let first = true;
    list(this.id, location, this.content() === 'folders', part => this.take(part, first && !(first = false)), m => this.done(m, first), elevated, false, fresh);
    this.watchSlow();   // Imostra
  }

  // Imostra: a folder that takes long to read says so in its own pane, with the way back to This PC or to wait on; the
  // note goes when the folder is read (done) or the pane goes elsewhere (load). Not in Foldex.
  watchSlow() {
    this.slowNote(false);
    const req = listeners.get(this.id)?.req;
    if (!req) return;
    this.slowTimer = setTimeout(() => {
      if (listeners.get(this.id)?.req === req) this.slowNote(true);
    }, SlowFolderAfter);
  }

  slowNote(on) {
    clearTimeout(this.slowTimer);
    this.slowTimer = null;
    this.el.querySelector('.slow-folder')?.remove();
    if (!on) return;
    const note = document.createElement('div');
    note.className = 'slow-folder';
    const text = document.createElement('span');
    const name = (this.location ?? '').replace(/\\+$/, '').split('\\').pop() || this.location;
    text.textContent = `${name} takes long to read.`;
    note.append(text);
    const button = (label, run) => {
      const b = document.createElement('button');
      b.textContent = label;
      b.addEventListener('click', run);
      note.append(b);
    };
    button('Go to This PC', () => { this.slowNote(false); goTo(this.id, ThisPC); });
    button('Keep waiting', () => this.slowNote(false));
    this.body.before(note);
  }

  // Show (plan 18 3.2): folders, files or both.
  content() { return layout.pane(this.id).content ?? 'both'; }

  // The view (plan 03 3.1): details (the columns) or icons (tiles of large icons, in rows as wide as the pane).
  iconsView() { return layout.pane(this.id).view === 'icons'; }

  // The Thumbnails view (docs/plans/executed/22-PLAN-thumbnails.md): its layout (thumbs.js) and size per pane.
  thumbsView() { return layout.pane(this.id).view === 'thumbs'; }

  tile() {
    const fontPx = this.fontPx();
    const width = Math.max(80, Math.round(fontPx * 7.5));
    return { width, height: 48 + 14 + Math.round(fontPx * 2.7), perRow: Math.max(1, Math.floor(this.body.clientWidth / width)) };
  }

  // An item in view: its row of tiles, or its row.
  scrollTo(index) {
    if (this.thumbsView()) {
      const b = this.thumbBoxes?.[index];
      if (!b) return;
      if (b.y < this.body.scrollTop) this.body.scrollTop = b.y;
      else if (b.y + b.h > this.body.scrollTop + this.body.clientHeight) this.body.scrollTop = b.y + b.h - this.body.clientHeight;
      return;
    }
    if (!this.iconsView()) return scrollIntoView(this.body, index);
    const { height, perRow } = this.tile(), margin = scrollMargin(Math.floor(this.body.clientHeight / height));
    const row = Math.floor(index / perRow), top = (row - margin) * height, bottom = (row + 1 + margin) * height;
    if (top < this.body.scrollTop) this.body.scrollTop = Math.max(0, top);
    else if (bottom > this.body.scrollTop + this.body.clientHeight) this.body.scrollTop = bottom - this.body.clientHeight;
  }

  renderIcons() {
    const { width, height, perRow } = this.tile();
    this.rows.style.height = `${Math.ceil(this.entries.length / perRow) * height}px`;
    this.rows.style.width = '';
    const firstRow = Math.max(0, Math.floor(this.body.scrollTop / height) - 2);
    const lastRow = Math.ceil((this.body.scrollTop + this.body.clientHeight) / height) + 2;
    const focus = layout.state(this.id).focus;
    const missing = [], own = [], nodes = [];
    for (let i = firstRow * perRow; i < Math.min(this.entries.length, lastRow * perRow); i++) {
      const x = this.entries[i];
      if (x.own) { own.push(x.id); x.own = false; }
      const tile = document.createElement('div');
      tile.className = 'tile' + (this.selected.has(x.id) ? ' selected' : '') + (same(x.id, focus) ? ' focused' : '') + (x.hidden ? ' hidden' : '')
        + (isCompanion(this, x.id) ? ' companion' : '');
      Object.assign(tile.style, { left: `${(i % perRow) * width}px`, top: `${Math.floor(i / perRow) * height}px`,
        width: `${width}px`, height: `${height}px` });
      tile.dataset.index = i;
      tile.draggable = true;
      tile.title = x.name;
      const name = document.createElement('span');
      name.className = 'name';
      name.textContent = shownName(x);
      tile.append(iconImage(x, missing, 48), name);
      nodes.push(tile);
    }
    this.rows.replaceChildren(...nodes);
    askIcons(missing, own, 48);
  }

  // The Thumbnails view (docs/plans/executed/22-PLAN-thumbnails.md 3.3): every item placed by its layout (thumbs.js), only the
  // ones in view drawn; each its thumbnail when there (else its icon, large), its name or information, its icons.
  renderThumbs() {
    const pane = layout.pane(this.id), kind = pane.thumbLayout ?? 'grid-cut', size = pane.thumbSize ?? 160;
    // Imostra: the information on details and cards is the pane's columns in their order, but the name (plan 10 3.2).
    const line = Math.round(this.fontPx() * 1.45), info = this.cols ? shownColumns(this.cols).map(c => c.id).filter(n => n !== 'name') : [];
    const { boxes, height } = thumbLayout(kind, this.entries.map(x => thumbRatios.get(x.id.toLowerCase()) ?? 1),
      Math.max(60, this.body.clientWidth - 4), size, { line, names: pane.thumbNames !== false, info: 1 + info.length, card: 240 });
    this.thumbBoxes = boxes;
    this.rows.style.height = `${height}px`;
    this.rows.style.width = '';
    const top = this.body.scrollTop - size, bottom = this.body.scrollTop + this.body.clientHeight + size;
    const focus = layout.state(this.id).focus, bucket = thumbBucket(size, devicePixelRatio);
    const icons = thumbIcons(), missing = [], nodes = [], noProps = [], shown = [];
    const wanted = [...new Set([...info.flatMap(propsFor), ...(icons.includes('gps') ? propsFor('gps') : [])])];
    // The images' elements kept between drawings (thumbs.js thumbImg); the ones not drawn now let go.
    const imgs = this.thumbImgs ??= new Map(), used = new Set();
    boxes.forEach((b, i) => {
      if (b.y + b.h < top || b.y > bottom) return;
      const x = this.entries[i];
      shown.push(x);
      if (wanted.length && !x.folder && propsToAsk(x, wanted)) noProps.push(x);
      const el = document.createElement('div');
      const t = thumbStore.get(`${bucket}:${x.id.toLowerCase()}`);
      el.className = `thumb thumb-${kind}` + (this.selected.has(x.id) ? ' selected' : '') + (same(x.id, focus) ? ' focused' : '') + (x.hidden ? ' hidden' : '')
        + (t?.url ? '' : ' no-image');   // its icon instead of an image (a folder, a file without a thumbnail)
      Object.assign(el.style, { left: `${b.x}px`, top: `${b.y}px`, width: `${b.w}px`, height: `${b.h}px` });
      el.dataset.index = i;
      el.draggable = true;
      // Imostra: its hint the name and the pane's columns with their names, an empty one left out (plan 10 3.3).
      el.title = [x.name, ...info.map(n => [columnInfo(n).title, columnText(x, n)]).filter(([, v]) => v).map(([t, v]) => `${t}: ${v}`)].join('\n');
      const pic = document.createElement('div');
      pic.className = 'thumb-pic';
      // Imostra: the picture and the text set in from the card's edge, so the card's border (media.css: focused, selected)
      // goes round them, not over the picture.
      const inset = ThumbInset;
      Object.assign(pic.style, { left: `${b.ix + inset}px`, top: `${b.iy + inset}px`, width: `${Math.max(1, b.iw - 2 * inset)}px`, height: `${Math.max(1, b.ih - 2 * inset)}px` });
      if (t?.url) pic.append(thumbImg(imgs, x.id, t.url, used));
      else pic.append(Object.assign(iconImage(x, missing, 48), { className: 'thumb-icon', draggable: false }));
      // Its icons (3.5): a map pin for a GPS location, RAW.
      const marks = [];
      // Imostra: the GPS location is a pin at the lower right (media.js, plan 10 3.3), not a mark here.
      if (icons.includes('raw') && !x.folder && isRaw(x.name)) marks.push(['raw', 'RAW', 'A camera RAW file']);
      if (marks.length) {
        const bar = document.createElement('div');
        bar.className = 'thumb-marks';
        for (const [cls, text, title] of marks) bar.append(Object.assign(document.createElement('span'), { className: `thumb-mark ${cls}`, textContent: text, title }));
        pic.append(bar);
      }
      el.append(pic);
      if (b.th > 0) {
        const text = document.createElement('div');
        text.className = 'thumb-text';
        Object.assign(text.style, { left: `${b.tx + inset}px`, top: `${b.ty}px`, width: `${Math.max(1, b.tw - 2 * inset)}px`, height: `${Math.max(1, b.th - inset)}px` });   // Imostra: inset
        text.append(Object.assign(document.createElement('div'), { className: 'thumb-name', textContent: x.name }));
        if (kind === 'details' || kind === 'cards')
          for (const n of info) {
            const v = columnText(x, n);
            // Imostra: the value only; with the setting cardColumnNames its column's name before it (plan 10 3.2).
            text.append(Object.assign(document.createElement('div'), { className: 'thumb-info', textContent: !v ? '' : settings.cardColumnNames ? `${columnInfo(n).title}: ${v}` : v }));
          }
        el.append(text);
      }
      nodes.push(el);
    });
    this.rows.replaceChildren(...nodes);
    for (const key of imgs.keys()) if (!used.has(key)) imgs.delete(key);
    askIcons(missing, [], 48);
    if (noProps.length) this.askProps(noProps, wanted);
    this.askThumbs(shown, bucket);
  }

  // Thumbnails asked for: what is in view first, then the rest of the folder, in the background (the host replaces
  // what it still had to do for this pane). Asked again when items in view are not on their way yet.
  askThumbs(shown, bucket) {
    // Imostra: one made of the file as it was before it changed is lacking too (thumbs.js thumbStamp).
    const lacks = x => !x.folder && thumbStore.get(`${bucket}:${x.id.toLowerCase()}`)?.stamp !== thumbStamp(x);
    const first = shown.filter(lacks);
    if (!first.length || (first.every(x => this.thumbsAsked?.has(x.id + '|' + thumbStamp(x))) && this.thumbsBucket === bucket)) return;
    clearTimeout(this.thumbTimer);
    this.thumbTimer = setTimeout(() => {
      const rest = this.entries.filter(x => lacks(x) && !first.includes(x));
      this.thumbsAsked = new Set([...first, ...rest].map(x => x.id + '|' + thumbStamp(x)));   // Imostra: with its stamp
      for (const x of [...first, ...rest]) thumbStampsAsked.set(`${bucket}:${x.id.toLowerCase()}`, thumbStamp(x));
      this.thumbsBucket = bucket;
      // Imostra: inView, how many of them are in view: ranked above other panes' (docs/plans/executed/06-PLAN-reading-priorities.md 3.1).
      post({ op: 'thumbs', channel: this.id, size: bucket, ids: [...first, ...rest].map(x => x.id), inView: first.length,
        place: settings.thumbnailCache === 'folder' ? 'folder' : 'imostra', limitMB: Number(settings.thumbnailCacheMB) || 64 });
    }, 120);
  }

  shows(x) {
    const content = this.content();
    return content === 'files' ? !x.folder : content === 'folders' ? x.folder : true;
  }

  // Show changed: read again where it is.
  reshow() { if (this.location) this.load(this.location); }

  // The folder changed on disk (3.8), a file operation is done (`op`), or F5 (`fresh`: from disk, not the host's
  // cache): read again where it is, the list replaced at once when all of it came (so it does not blink). The
  // selected items stay selected (a renamed or moved one under its new name), and the focused item stays where it was
  // on screen (gone: the one now in its place). What the operation put here (pasted, dropped, moved in) becomes the
  // selection instead, the first of it focused and in view.
  reread(op = null, fresh = false) {
    if (!this.location || this.message) return;
    if (fresh) this.filtering = null;   // F5: the host read it anew, its filter results with it (plan 36 3.2)
    // The folder's watcher may read it again before this is done (and so stop it): the operation waits for that one.
    op ??= this.opPending ?? null;
    this.opPending = op;
    const moved = op?.moved ?? [];
    const now = id => moved.find(([from]) => same(from, id))?.[1] ?? id;
    const landed = op && op.kind !== 'rename' && op.kind !== 'renameMany' ? [...(op.made ?? []), ...moved.map(m => m[1]), ...(op.created ? [op.created] : [])].filter(id => same(folderOf(id), this.location)) : [];
    const keep = [...this.selected].map(now), top = this.body.scrollTop;
    const s = layout.state(this.id), focusBefore = s.focus ? now(s.focus) : null;
    const at = this.entries.findIndex(x => same(x.id, s.focus));
    const offset = at >= 0 && !this.iconsView() && !this.thumbsView() ? at * RowHeight - top : null;   // the focused row's place on screen
    const parts = [];
    this.gitAsked = false;
    list(this.id, this.location, this.content() === 'folders', part => parts.push(...part), m => {
      this.opPending = null;
      // Imostra: the folder not readable any more (its drive pulled out, a share gone, deleted or moved): what it showed
      // stays, striped once found not there (checkAvailable).
      if (m.error && this.all.length) return checkAvailable();
      this.done({ ...m, entries: parts.concat(m.entries) }, true);
      const here = id => this.entries.find(x => same(x.id, id));
      const arrived = landed.map(here).filter(Boolean).sort((a, b) => this.entries.indexOf(a) - this.entries.indexOf(b));
      // What arrived is the selection now (an action next is meant for it); otherwise the selection as it was (nothing
      // there before: what done chose, the first item).
      const before = keep.length || focusBefore ? keep : [...this.selected];
      this.selected = new Set((arrived.length ? arrived : before.map(here)).filter(Boolean).map(x => x.id));
      s.selection = [...this.selected];
      // The focus: what arrived; else the item it had; the row in its place only when that item is gone from the folder.
      // One that is there but not shown yet (a filter's answer to come; a new item too) keeps it, by its id.
      const known = id => this.all.find(x => same(x.id, id));
      const made = !arrived.length && landed.map(known).find(Boolean);   // new here, not shown yet: it gets the focus
      const unseen = made || (focusBefore && !here(focusBefore) && known(focusBefore));
      const focus = arrived[0] ?? (made ? null : (focusBefore && here(focusBefore))
        ?? (!unseen && focusBefore && at >= 0 && this.entries.length ? this.entries[Math.min(at, this.entries.length - 1)] : null));
      if (unseen) s.focus = unseen.id;
      this.body.scrollTop = top;
      if (focus) {
        s.focus = focus.id;
        const i = this.entries.indexOf(focus);
        if (arrived.length || offset === null) this.scrollTo(i);
        else this.body.scrollTop = i * RowHeight - offset;
        if (arrived.length) focusItem(this.id, { id: focus.id, folder: focus.folder });   // its children follow it
      }
      this.render();
    }, false, false, fresh);
  }

  // Some items of the folder changed on disk, and the host says which (by name): only those asked again and put in
  // where they belong (gone ones taken out, changed ones replaced), without reading the folder again; the selection,
  // the focus and the focused row's place on screen stay. Without ids (the host lost track, or too many), while
  // the folder is being read, or after a file operation: read again (reread).
  patch(told) {
    if (!told || !this.location || this.message || this.opPending || listeners.has(this.id)) return this.reread();
    const at = this.location;
    askHost({ op: 'changedEntries', location: at, ids: told, foldersOnly: this.content() === 'folders' }).then(m => {
      if (this.location !== at || listeners.has(this.id)) return;
      if (m.whole) return this.reread();
      const ids = new Set(told.map(id => id.toLowerCase()));
      // The host's filter results of these items went with their change (plan 36 3.2): asked again.
      for (const id of told) {
        const name = id.split('\\').pop().toLowerCase();
        this.filtering?.results.delete(name);
        this.filtering?.again.delete(name);
      }
      const s = layout.state(this.id), top = this.body.scrollTop;
      const was = this.entries.findIndex(x => same(x.id, s.focus));
      const offset = was >= 0 && !this.iconsView() && !this.thumbsView() ? was * RowHeight - top : null;
      const out = x => !ids.has(x.id.toLowerCase());
      this.all = this.all.filter(out).concat(m.entries);
      this.entries = this.entries.filter(out);
      const passes = this.passes(), compare = this.comparer();
      for (const e of m.entries.filter(passes)) {
        let lo = 0, hi = this.entries.length;
        while (lo < hi) {
          const mid = (lo + hi) >> 1;
          if (compare(this.entries[mid], e) <= 0) lo = mid + 1;
          else hi = mid;
        }
        this.entries.splice(lo, 0, e);
      }
      const here = new Set(this.entries.map(x => x.id));
      this.selected = new Set([...this.selected].filter(id => here.has(id)));
      s.selection = [...this.selected];
      // The focused item gone: the one now in its place.
      let focus = s.focus && this.entries.find(x => same(x.id, s.focus));
      if (s.focus && !focus && was >= 0 && this.entries.length) {
        focus = this.entries[Math.min(was, this.entries.length - 1)];
        s.focus = focus.id;
      }
      if (focus && offset !== null) this.body.scrollTop = this.entries.indexOf(focus) * RowHeight - offset;
      this.render();
      this.autoFit();   // an item come in or changed: an auto column follows (plan 28 3.6)
      if (settings.folderSizesAuto && m.entries.some(x => x.folder)) this.countSizes(true);   // a folder come in (plan 37 3.2)
      if (activePane === this.id && $('status').textContent.startsWith(`${this.name}: `))
        status(`${this.name}: ${this.entries.length} items`, false, 'verbose');
    });
  }

  take(entries, reset) {
    if (reset) this.entries = this.all = this.upRows();
    this.all = this.all.concat(entries);
    this.entries = this.entries.concat(entries.filter(this.passes())).sort(this.comparer());
    this.render();
    this.autoFit();
    this.askFilterValues();
    status(`${this.itemCount()} items so far...`, false, 'verbose');
  }

  // What it shows of what it read: hidden items, Show, its filter set (plan 32) and the search text (search.js); ".."
  // always. An item whose value for the filter is not read yet (a property, the Git status) waits: asked for
  // (askFilterValues) and shown when it comes, if it passes.
  passes() {
    const hidden = showsHidden(this.id), search = searchTest(this.id);
    // A folder on disk: its filter is the host's (plan 36 3.4), what passes known per item, the rest asked for.
    const host = this.hostFilter();
    const filter = host ? x => host.results.get(x.name.toLowerCase()) ?? 'host' : paneFilterTest(this.id);
    const waiting = this.filterWaiting = [];
    return x => {
      if (x.up) return true;
      if (!((hidden || !x.hidden) && this.shows(x) && search(x))) return false;
      const f = filter(x);
      if (f === 'host') {   // not tested yet: shown when the host says it passes
        const name = x.name.toLowerCase();   // an item come or changed since: asked again, once
        if (host.done && !host.again.has(name)) { host.again.add(name); this.askHostFilter(host, true); }
        return false;
      }
      if (f !== 'wait') return f;
      if (!isDiskPath(x.id)) return true;   // no property can be read of it: shown
      waiting.push(x);
      return false;
    };
  }

  // The host's work on this folder for the pane's filter (plan 36 3.4): its results by name, asked for until it is
  // done; another folder or another filter (its key) starts again. Null: no filter on, or not a folder on disk.
  // A filter that reads only what the listing has (name, size, dates, attributes) is worked out here as the items come:
  // the same engine, at once; keeping its results would save nothing.
  hostFilter() {
    const set = paneFilterSet(this.id);
    if (!set?.lines?.length || set.off || filterProblem(set) || !this.location || !isDiskPath(this.location)
      || !paneFilterFields(this.id).length) return (this.filtering = null);
    const { filter, key } = filterKey(set);
    const want = `${this.location}|${key ?? filter}`;
    // Its filter changed: the old one's results let go in the host, unless another pane still uses it (plan 36 3.6).
    const before = this.filtering?.filter;
    if (before && before !== filter && ![...layout.panes.keys()].some(p => { const s = paneFilterSet(p); return s?.lines?.length && filterKey(s).filter === before; }))
      post({ op: 'filterForget', filter: before });
    if (this.filtering?.want !== want) {
      this.filtering = { want, set, filter, key, location: this.location, results: new Map(), again: new Set(), done: false, asking: false,
        run: `${this.id}:${Date.now()}` };
      this.askHostFilter(this.filtering);
    }
    return this.filtering;
  }

  async askHostFilter(f, again = false) {
    if (f.asking || this.filtering !== f) return;
    f.asking = true;
    if (again) Object.assign(f, { done: false, run: `${this.id}:${Date.now()}` });
    const fields = [...new Set(f.set.lines.map(l => l.field))];
    const kinds = Object.fromEntries(fields.map(id => [id, filterKindOf(id)]));
    const ask = { op: 'filterResults', location: f.location, key: f.key, filter: f.filter, set: f.set, kinds,
      props: [...new Set(fields.flatMap(propsFor))], git: fields.includes('git'), startKB: settings.searchStartKB ?? 2048 };
    try {
      for (let from = 0; this.filtering === f && !f.done;) {
        const m = await askHost({ ...ask, run: f.run, now: Date.now(), from });
        from = m.next ?? 0;
        if (this.filtering !== f) return;
        for (const [name, pass] of Object.entries(m.results ?? {})) f.results.set(name.toLowerCase(), pass);
        f.done = !!m.done;
        this.filterShown();
      }
    } finally { f.asking = false; }
  }

  // The host's results came: shown again from what it read, without asking again (a new item meanwhile does, passes).
  // The focused item shown now for the first time: scrolled to (it kept the focus while it waited).
  filterShown() {
    const f = layout.state(this.id).focus, was = !!f && this.entries.some(x => same(x.id, f));
    this.searchChanged();
    const i = f ? this.entries.findIndex(x => same(x.id, f)) : -1;
    if (!was && i >= 0) this.scrollTo(i);
  }

  // The values the filter waits for, read: Windows' properties of the waiting items, the folder's Git status; then
  // filtered again.
  askFilterValues() {
    const waiting = this.filterWaiting ?? [];
    this.filterWaiting = [];
    if (!waiting.length) return;
    const fields = paneFilterFields(this.id), names = fields.flatMap(f => propsFor(f));
    const ask = waiting.filter(x => names.length && propsToAsk(x, names));
    if (ask.length) this.askProps(ask, names).then(() => this.searchChanged());
    if (fields.includes('git')) this.askColumnValues(true);
  }

  // The search text or the filter set changed: filtered again from what it read, without reading the folder again.
  searchChanged() {
    this.entries = this.all.filter(this.passes()).sort(this.comparer());
    this.selected = new Set([...this.selected].filter(id => this.entries.some(x => x.id === id)));
    // The focused item kept (by its id, also while a filter hides it) and, shown, in view.
    const focus = layout.state(this.id).focus, at = focus ? this.entries.findIndex(x => same(x.id, focus)) : -1;
    if (at >= 0) this.scrollTo(at);
    this.render();
    this.autoFit();   // other rows shown (a filter typed, changed or emptied): an auto column follows them
    this.askFilterValues();
    if (paneSearch.has(this.id)) status(`${this.entries.length} of ${this.all.length} items`, false, 'verbose');
  }
  filterChanged() { this.searchChanged(); }

  // Typed (search.js): the first item from the focus on (then from the top) whose name passes the test.
  goToMatch(test) {
    const at = Math.max(0, this.entries.findIndex(x => same(x.id, layout.state(this.id).focus)));
    const rows = [...this.entries.slice(at), ...this.entries.slice(0, at)];
    const x = rows.find(y => test(y.name));
    if (x) this.select(x, { shiftKey: false, ctrlKey: false });
  }

  done(m, first) {
    this.slowNote(false);   // Imostra: read (watchSlow)
    // Imostra: not readable, or read again while found not there: whether it and the folders above it are there.
    if (isDiskPath(this.location) && (m.error || isUnavailable(this.location))) checkAvailable();
    this.take(m.entries, first);
    // A link that may not be listed itself shows its target's contents (plan 05 3.1).
    headTitle(this.el, m.target ? `${m.name} -> ${m.target}` : m.name, m.target ? null : this.location);
    this.name = m.name;
    if (m.denied && !m.elevated) this.message = 'denied';
    else if (m.error) this.message = m.error;
    this.render();
    window.__spike.lists.push({ location: m.location, count: this.entries.length, enumMs: m.enumMs });
    if (m.error) status(`${m.name}: ${m.error}`, true);
    // A share that does not answer: what the cache had, said not to be current (plan 24 3.8).
    else if (m.offline) status(`${m.name}: ${this.itemCount()} items as last read; not current: ${m.offline}`, true);
    else status(`${m.name}${m.elevated ? ' (as administrator)' : ''}: ${this.itemCount()} items`, false, 'verbose');
    drawTabs();   // the tab shows the folder's name
    // The focus of this branch, as it was left, comes back when it is still there; nothing focused here yet (a pane
    // opened, another folder): the first item, as Down would. Its followers wait until the focus moves, but a preview
    // shows it at once (also when Imostra starts with one).
    // An item that is in the folder but not shown (yet: a filter's answer to come) keeps the focus: never the top
    // instead of the item it had.
    // Come up from a folder (up): that folder.
    if (this.cameFrom && same(parentOf(this.cameFrom), this.location)) layout.state(this.id).focus = this.cameFrom;
    this.cameFrom = null;
    const focus = layout.state(this.id).focus;
    const kept = focus && this.entries.find(x => same(x.id, focus));
    const there = focus && this.all.some(x => same(x.id, focus));
    const firstItem = this.entries.find(x => !x.up);
    // The focused item gone (Back to a folder where it was deleted or moved): the one now in its place in the order.
    const at = layout.state(this.id).focusAt;
    const inPlace = focus && !there && Number.isInteger(at) && at >= 0 ? this.entries[Math.min(at, this.entries.length - 1)] : null;
    if (kept) this.select(kept, {}, true);
    else if (inPlace && !inPlace.up) this.select(inPlace, {}, true);
    else if (!there && firstItem) this.select(firstItem, {}, true);
    itemListed(this);   // an item opened as a bookmark (plan 26 3.12): selected and focused
    const now = layout.state(this.id).focus;
    for (const f of layout.followers(this.id, layout.keyOf(this.id)))
      if (f.kind === 'preview' && !f.pinned && now && !same(views.get(f.id)?.path, now)) views.get(f.id)?.show(now);
    if (this.id === activePane && now) showGlobal(now);
    this.backDone();
    this.askColumnValues();
    this.askSizes();
    if (this.cols.sort.some(s => propsFor(s.id).length)) this.sortEntries();
    this.autoFit();
    ribbonRefresh();
  }

  render() {
    placeNewRow(this, this.entries);   // a new folder or file's row while its name is asked (rename.js)
    if (this.thumbsView() && !(this.message && !this.entries.length)) return this.renderThumbs();
    if (this.iconsView() && !(this.message && !this.entries.length)) return this.renderIcons();
    if (this.message && !this.entries.length) {
      const msg = document.createElement('div');
      msg.className = 'message';
      msg.textContent = this.message === 'denied' ? 'You have no access to this folder.' : this.message;
      const button = (text, run) => {
        const b = document.createElement('button');
        b.textContent = text;
        b.addEventListener('click', run);
        msg.append(b);
      };
      if (/^\\\\[^\\?]/.test(this.location ?? '')) {
        // On the network, whatever went wrong (refused, a log-on failed, no answer): a user name and password for that
        // machine or share (Windows' own prompt), then read again.
        if (this.message === 'denied') msg.textContent = 'This machine or share wants you to log on.';
        button('Log on...', () => askHost({ op: 'netLogon', path: this.location }).then(m => { if (m.ok) this.refresh(); }));
      } else if (this.message === 'denied') button('List as administrator', () => this.load(this.location, true));
      // Every error: read again (F5), a share that did not answer tried again at once.
      button('Try again', () => this.refresh());
      this.rows.style.height = '';
      this.rows.replaceChildren(msg);
      return;
    }
    // The rows as wide as the columns (a scroll bar sideways when wider than the pane), each column shown a cell at its
    // width; the first holds the icon (and a link's mark) before its value, whichever column it is (plan 28 3.3).
    const fontPx = this.fontPx();
    const drawn = shownWidths(this);   // Give way applied (columns.js)
    const cols = shownColumns(this.cols).map((c, k) => ({ ...columnInfo(c.id), width: drawn[k] * fontPx }));
    const sorted = new Set(this.cols.sort.map(s => s.id));
    this.rows.style.height = `${this.entries.length * RowHeight}px`;
    this.rows.style.width = `${cols.reduce((a, c) => a + c.width, 0)}px`;
    const [first, last] = visibleRange(this.body, this.entries.length);
    const focus = layout.state(this.id).focus;
    const missing = [], own = [], nodes = [], noProps = [];
    const propNames = cols.flatMap(c => propsFor(c.id));
    for (let i = first; i < last; i++) {
      const x = this.entries[i];
      if (x.own) { own.push(x.id); x.own = false; }   // its own icon asked once, when in view
      if (propNames.length && propsToAsk(x, propNames)) noProps.push(x);
      const row = document.createElement('div');
      row.className = 'row cols' + (this.selected.has(x.id) ? ' selected' : '') + (same(x.id, focus) ? ' focused' : '')
        + (x.hidden ? ' hidden' : '') + (i % 2 ? ' odd' : '') + (isCompanion(this, x.id) ? ' companion' : '');
      row.style.top = `${i * RowHeight}px`;
      row.dataset.index = i;
      row.draggable = true;
      cols.forEach((c, k) => {
        const cell = columnCell(c, k, x, sorted);
        if (k === 0) cell.append(iconImage(x, missing));
        if (k === 0 && x.link && c.id !== 'name') cell.append(linkMark());
        if (c.id === 'name') {
          const name = document.createElement('span');
          name.className = 'name';
          name.textContent = shownName(x);
          cell.append(name);
          if (x.link && k === 0) cell.append(linkMark());
        } else columnValue(cell, k, columnText(x, c.id));
        row.append(cell);
      });
      nodes.push(row);
    }
    this.rows.replaceChildren(...nodes);
    askIcons(missing, own);
    if (noProps.length) this.askProps(noProps, propNames);
  }

  entryAt(target) {
    const row = target.closest('.row, .tile, .thumb');
    return row ? this.entries[Number(row.dataset.index)] : null;
  }

  select(x, e, quiet = false) {
    const index = this.entries.indexOf(x);
    layout.state(this.id).focusAt = index;   // its place in the order, kept with the history: gone on Back, the one there then
    // ".." (plan 26 3.11) is focused, never selected, and nothing follows it.
    if (x.up) {
      this.selected = new Set();
      layout.state(this.id).selection = [];
      layout.state(this.id).focus = x.id;
      this.scrollTo(index);
      this.render();
      return ribbonRefresh();
    }
    if (e.shiftKey && this.anchor) {
      const a = this.entries.findIndex(y => y.id === this.anchor);
      const [lo, hi] = [Math.min(a, index), Math.max(a, index)];
      if (!e.ctrlKey) this.selected.clear();
      for (let k = lo; k <= hi; k++) if (!this.entries[k].up) this.selected.add(this.entries[k].id);
    } else if (e.ctrlKey) {
      this.selected.has(x.id) ? this.selected.delete(x.id) : this.selected.add(x.id);
      this.anchor = x.id;
    } else {
      this.selected = new Set([x.id]);
      this.anchor = x.id;
    }
    layout.state(this.id).selection = [...this.selected];
    layout.state(this.id).focus = x.id;   // before drawing: the focus outline moves with the click
    this.scrollTo(index);
    this.render();
    if (!quiet) {
      focusItem(this.id, { id: x.id, folder: x.folder });
      recordStep();   // kept with the current step (3.6)
      this.tellSelection();
    }
    ribbonRefresh();
  }

  key(e) {
    if (typeInPane(this, e)) return;
    const focus = layout.state(this.id).focus;
    const i = this.entries.findIndex(x => same(x.id, focus));
    const to = k => { const x = this.entries[Math.max(0, Math.min(this.entries.length - 1, k))]; if (x) this.select(x, e); e.preventDefault(); };
    if (this.thumbsView()) {
      // Thumbnails: left and right one, up and down to the nearest below or above (thumbs.js), a page a screen.
      const at = i < 0 ? 0 : i;
      if (['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(e.key)) to(thumbNeighbour(this.thumbBoxes ?? [], at, e.key));
      else if (e.key === 'PageDown' || e.key === 'PageUp') {
        const b = this.thumbBoxes?.[at], y = b ? b.y + (e.key === 'PageDown' ? 1 : -1) * this.body.clientHeight : 0;
        const k = (this.thumbBoxes ?? []).findIndex(c => c.y + c.h > y);
        to(k < 0 ? this.entries.length - 1 : k);
      }
      else if (e.key === 'Home') to(0);
      else if (e.key === 'End') to(this.entries.length - 1);
      return;
    }
    if (this.iconsView()) {
      // Tiles: left and right one, up and down a row of them.
      const { height, perRow } = this.tile();
      const page = perRow * Math.max(1, Math.floor(this.body.clientHeight / height) - 1);
      const step = { ArrowLeft: -1, ArrowRight: 1, ArrowUp: -perRow, ArrowDown: perRow, PageUp: -page, PageDown: page }[e.key];
      if (step) to(i < 0 ? 0 : i + step);
      else if (e.key === 'Home') to(0);
      else if (e.key === 'End') to(this.entries.length - 1);
      return;
    }
    const page = Math.max(1, Math.floor(this.body.clientHeight / RowHeight) - 1);
    if (e.key === 'ArrowDown') to(i + 1);
    else if (e.key === 'ArrowUp') to(i - 1);
    else if (e.key === 'PageDown') to(i + page);
    else if (e.key === 'PageUp') to(i - page);
    else if (e.key === 'Home') to(0);
    else if (e.key === 'End') to(this.entries.length - 1);
  }

  selectAll() {
    this.selected = new Set(this.entries.filter(x => !x.up).map(x => x.id));
    layout.state(this.id).selection = [...this.selected];
    this.render();
    this.tellSelection();
  }

  // A macro's (docs/plans/executed/34-PLAN-macros.md 3.1, 3.4; macros.js), here as the pane's page has its items: the items
  // matching wildcards (files "*.log"), as a macro's items; those selected (select "*.log": how many); one focused by
  // its name (focus "a.txt": false when it is not here).
  // Whether it shows `location` read whole within `ms` (a macro's go waits for it before its next step).
  async loaded(location, ms = 30000) {
    const want = String(location).replace(/\\+$/, '');
    for (const t0 = Date.now(); Date.now() - t0 < ms; await new Promise(r => setTimeout(r, 50)))
      if (same(String(this.location ?? '').replace(/\\+$/, ''), want) && !listeners.has(this.id)) return true;
    return false;
  }

  macroFiles(pattern) {
    const test = wildTest(pattern) ?? (() => true);
    return this.entries.filter(x => !x.up && test(x.name)).map(macroItemOf);
  }

  selectMatching(pattern) {
    const test = wildTest(pattern) ?? (() => true);
    this.selected = new Set(this.entries.filter(x => !x.up && test(x.name)).map(x => x.id));
    layout.state(this.id).selection = [...this.selected];
    this.render();
    this.tellSelection();
    ribbonRefresh();
    return this.selected.size;
  }

  focusNamed(name) {
    const index = this.entries.findIndex(x => !x.up && x.name.toLowerCase() === String(name).toLowerCase());
    if (index < 0) return false;
    const x = this.entries[index];
    layout.state(this.id).focus = x.id;
    this.scrollTo(index);
    this.render();
    focusItem(this.id, { id: x.id, folder: x.folder });
    ribbonRefresh();
    return true;
  }

  // The status line, with more than one item selected: what they take, a folder by its size (plan 37 3.4), and how many
  // selected folders have none.
  tellSelection() {
    if (this.selected.size < 2) return;
    let total = 0, without = 0, n = 0;
    for (const x of this.entries) {
      if (!this.selected.has(x.id)) continue;
      n++;
      const s = x.folder ? folderSizeOf(x) : null;
      if (!x.folder) total += x.size ?? 0;
      else if (s && s !== 'counting') total += s.size;
      else without++;
    }
    status(`${n} selected: ${formatSize(total)}${without ? `; ${without} ${without > 1 ? 'folders' : 'folder'} without a size (Ctrl+D)` : ''}`, false, 'verbose');
  }

  // Folder sizes (plan 37): what the host knows of the folders here; with the setting on, the rest counted.
  async askSizes() {
    const folders = this.all.filter(x => x.folder && !x.up).map(x => x.id);
    await askFolderSizes(folders);
    if (settings.folderSizesAuto) this.countSizes(true);
  }

  // Ctrl+D (3.1), or the setting (`auto`): the focused folder first, then the other selected ones, then the rest shown.
  countSizes(auto = false) {
    const focus = layout.state(this.id).focus;
    const folders = this.entries.filter(x => x.folder && !x.up);
    const first = folders.filter(x => same(x.id, focus));
    const picked = folders.filter(x => this.selected.has(x.id) && !same(x.id, focus));
    countFolderSizes([...first, ...picked, ...folders.filter(x => !first.includes(x) && !picked.includes(x))].map(x => x.id), auto);
  }

  // A folder opened in this list itself: a list without a parent (or pinned) goes there on its own (plan 12 3.3).
  reveal(path) {
    const s = layout.state(this.id);
    s.location = path;
    s.focus = null;
    s.selection = [];
    this.load(path);
    recordStep();
  }

  // Up through the parent (3.3).
  // Up (Backspace, Alt+Up, Ctrl+Left): the folder above, the one it came from focused there (done).
  up() {
    if (!this.location) return;
    this.cameFrom = this.location;
    goTo(this.id, parentOf(this.location));
  }

  // F5: read again from disk, where it is (reread); after an error, opened again, from disk too.
  refresh() {
    if (this.location && this.message) this.load(this.location, false, true);
    else if (this.location) this.reread(null, true);
  }

  // Back on this pane's state for the branch now active (3.1). From history (`back`, plan 17): its selection comes back
  // too, and its children follow its focused item.
  restore(back = false) {
    const s = layout.state(this.id);
    if (back) this.back = { selection: [...s.selection] };
    if (!same(s.location, this.location)) this.load(s.location);
    else {
      this.selected = new Set(s.selection);
      // Its focused item in view (another branch's child chosen: the item it shows), with the scroll margin.
      const i = this.entries.findIndex(x => same(x.id, s.focus));
      if (i >= 0) this.scrollTo(i);
      this.render();
      if (back) this.backDone();
    }
  }

  // After a step from history is loaded: its selection, and its children on its focused item.
  backDone() {
    const back = this.back, s = layout.state(this.id);
    this.back = null;
    if (!back) return;
    this.selected = new Set(back.selection.filter(id => this.entries.some(x => same(x.id, id))));
    s.selection = [...this.selected];
    this.render();
    const x = s.focus && this.entries.find(e => same(e.id, s.focus));
    if (x) focusItem(this.id, { id: x.id, folder: x.folder });
  }

  locationText() { return this.location ?? ''; }

  folderTitle() { return this.name ?? (this.location ?? '').split('\\').filter(x => x).pop() ?? 'Files'; }

  tabTitle() { return layout.paneTitle(this.id, this.folderTitle()); }
}

// ---------- A scrap (docs/plans/executed/06-PLAN-search-and-scrap.md): files and folders from anywhere ----------

// A list of its own entries instead of a folder's (3.1): never a child, but a parent (a folder focused in it shows in
// its children); filled by drops, Add to scrap, pasting and searches (3.2). Its entries' ids, its name and its search
// go with the layout (scraps.js decides what is left of them after a restart). Its ring and the edge under its head
// are dashed (app.css), its head has Stop (while it searches) and Delete (from disk, as Alt+Delete); its foot its count
// and, while it searches, a running bar (a search tells no total, so the bar cannot fill).
class ScrapView extends ListView {
  constructor(id) {
    super(id);
    this.el.classList.add('scrap');
    this.searching = false;
    const button = (cls, html, title, run) => {
      const b = Object.assign(document.createElement('button'), { className: `scrap-button ${cls}`, innerHTML: html, title });
      b.addEventListener('click', run);
      return b;
    };
    this.stopButton = button('scrap-stop', 'Stop', 'Stop the search', () => this.stop());
    this.stopButton.hidden = true;
    // In the head an X that closes the scrap (the pane, nothing on disk); deleting from disk is a file action, in a
    // bar of its own under the head, with its name, so it is never taken for closing.
    const close = button('scrap-close', '<svg viewBox="0 0 16 16"><path d="M4 3l4 4 4-4 1 1-4 4 4 4-1 1-4-4-4 4-1-1 4-4-4-4z"/></svg>',
      'Close this scrap (nothing on disk changes)', () => closePane(id));
    this.el.querySelector('.marks').before(this.stopButton, close);
    const bin = '<svg viewBox="0 0 16 16"><path d="M6 2h4l1 1h3v1.5H2V3h3zM3.5 5.5h9l-.8 9h-7.4z"/></svg>';
    const del = Object.assign(document.createElement('button'), { className: 'scrap-delete', innerHTML: `${bin}<span>Delete from disk</span>`,
      title: 'Delete the selected items from disk: to the Recycle Bin (Alt+Del)' });
    del.addEventListener('click', () => {
      activate(id);
      runAction('item.deleteDisk');
    });
    const bar = Object.assign(document.createElement('div'), { className: 'scrap-bar' });
    bar.append(del);
    this.el.querySelector('.head').after(bar);
    this.foot = Object.assign(document.createElement('div'), { className: 'scrap-foot' });
    this.foot.innerHTML = '<span class="count"></span><div class="track" hidden title="Searching"><div></div></div>';
    this.el.append(this.foot);
    this.showName();
  }

  render() {
    super.render();
    this.drawFoot();
  }

  drawFoot() {
    if (!this.foot) return;   // a render from ListView's constructor, before the foot is made
    const shown = this.entries.length, all = this.all.length, picked = this.selected.size;
    this.foot.querySelector('.count').textContent = `${shown === all ? `${all} items` : `${shown} of ${all} items`}` +
      `${picked ? `, ${picked} selected` : ''}${this.searching ? ', searching...' : ''}`;
    this.foot.querySelector('.track').hidden = !this.searching;
  }

  tabTitle() { return layout.pane(this.id).name ?? 'Scrap'; }

  showName() {
    this.el.querySelector('.title').textContent = this.tabTitle();
    drawTabs();
  }

  // The path bar: the focused item, while it is in the scrap.
  locationText() {
    const focus = layout.state(this.id).focus;
    return this.all.some(x => same(x.id, focus)) ? focus : '';
  }

  // A scrap has no folder: nothing to load, read again, go up from or open in itself.
  load() { }
  reveal() { }
  up() { }

  // Show, hidden items, the filter or the search bar changed: what it shows, from what it holds.
  reshow() { this.searchChanged(); }

  searchChanged() {
    this.entries = this.all.filter(this.passes()).sort(this.comparer());
    this.selected = new Set([...this.selected].filter(id => this.entries.some(x => x.id === id)));
    layout.state(this.id).selection = [...this.selected];
    this.render();
    this.autoFit();   // other rows shown (a filter, items added or dropped): an auto column follows them
    tellWatched();
    if (activePane === this.id) this.tellCount();
  }

  tellCount() {
    const shown = this.entries.length, all = this.all.length;
    status(`${this.tabTitle()}: ${shown === all ? `${all} items` : `${shown} of ${all} items`}${this.searching ? ', searching...' : ''}`, false, 'verbose');
  }

  // Its ids kept with the layout (they come back as long as Imostra runs).
  keep() {
    layout.pane(this.id).items = this.all.map(x => x.id);
    tellLayout();
  }

  // Entries added: each item once, in its own order; nothing on disk changes (3.2).
  add(entries) {
    const before = this.all.length;
    this.all = scrapMerge(this.all, entries);
    if (this.searching) this.addFound(this.all.slice(before));
    else this.searchChanged();
    this.keep();
  }

  // While a search runs (plan 20 3.6): what it found is put at the end, not sorted in, so nothing already shown moves
  // and a batch costs only itself; the sort comes once, when it ends (searched).
  addFound(fresh) {
    this.entries = this.entries.concat(fresh.filter(this.passes()));
    this.render();
    tellWatched();
    if (activePane === this.id) this.tellCount();
  }

  // By its sort; without one (or while it keeps the order found: Sort when done off) in its own order, the order the
  // items came in (plan 20 3.6), not by name.
  comparer() {
    if (this.cols.sort.length && !this.keepFound) return super.comparer();
    const at = new Map(this.all.map((x, k) => [x.id, k]));
    return (a, b) => at.get(a.id) - at.get(b.id);
  }

  // Sorted by a click on a title or the Sort window: it no longer keeps the order found.
  sortEntries() {
    this.keepFound = false;
    return super.sortEntries();
  }

  // Items asked from the host by their ids (a restart of the page, a paste, Add to scrap), then added.
  async addIds(ids) {
    if (!ids.length) return;
    this.add((await askHost({ op: 'entries', ids })).entries);
  }

  // Taken out (Delete, 3.5): nothing on disk changes.
  takeOut(ids) {
    const out = new Set(ids.map(id => id.toLowerCase()));
    this.all = this.all.filter(x => !out.has(x.id.toLowerCase()));
    this.searchChanged();
    this.keep();
  }

  clear() {
    this.all = [];
    this.searchChanged();
    this.keep();
  }

  // Checked again (F5, a folder of its entries changed, a file operation done): an item that is gone is dropped (3.1),
  // the rest read fresh.
  async verify(ids = this.all.map(x => x.id)) {
    if (!ids.length) return;
    const m = await askHost({ op: 'entries', ids });
    const fresh = new Map(m.entries.map(x => [x.id.toLowerCase(), x]));
    const asked = new Set(ids.map(id => id.toLowerCase()));
    this.all = this.all.flatMap(x => {
      const k = x.id.toLowerCase();
      return !asked.has(k) ? [x] : fresh.has(k) ? [fresh.get(k)] : [];
    });
    this.searchChanged();
    this.keep();
  }

  // Items moved or renamed by Imostra ([old, new]): their entries follow (3.1).
  follow(moved) {
    const before = this.all.map(x => x.id), after = scrapFollow(before, moved);
    const changed = before.filter((id, k) => id !== after[k]);
    if (!changed.length) return;
    this.takeOut(changed);
    this.addIds(after.filter((id, k) => id !== before[k]));
  }

  refresh() { this.verify(); }
  reread() { this.verify(); }

  restore() {
    this.selected = new Set(layout.state(this.id).selection);
    this.render();
  }

  // A drop onto a scrap adds what is dropped (3.2).
  dropAt() { return { scrap: this.id }; }

  // Items of more than one folder have no Explorer menu (3.5): Imostra's own.
  ownMenu(e) {
    const ids = this.ids();
    if (oneFolder(ids) && ids.every(id => /^[A-Za-z]:\\|^\\\\/.test(id))) return false;
    openMenu(e.clientX, e.clientY, scrapItemMenu(this, ids));
    return true;
  }

  // ---------- Its search (3.4) ----------

  search(options) {
    const { within, ...kept } = options;   // its items, for a search in a scrap: not kept
    layout.pane(this.id).search = kept;
    tellLayout();
    this.searching = true;
    this.sortWhenDone = options.sortWhenDone !== false;
    this.stopButton.hidden = false;
    this.drawFoot();
    if (activePane === this.id) this.tellCount();
    // The additional rules (plan 20 3.2): the host tests them with the filter engine; what their fields are and read.
    const rules = options.rules?.lines?.length ? options.rules : null, fields = rules ? [...new Set(rules.lines.map(l => l.field))] : [];
    post({ op: 'search', channel: this.id, ...options, textPattern: searchExpression(options.text, options.textMode, options.textWord),
      rules, rulesKinds: Object.fromEntries(fields.map(id => [id, filterKindOf(id)])), rulesProps: [...new Set(fields.flatMap(propsFor))],
      rulesGit: fields.includes('git') });
  }

  stop() { post({ op: 'searchStop', channel: this.id }); }

  searched(m) {
    this.searching = false;
    this.stopButton.hidden = true;
    // Done or stopped: sorted once by its sort (plan 20 3.6); Sort when done off: the order found kept until sorted.
    this.keepFound = !this.sortWhenDone;
    this.searchChanged();
    if (m.error) return status(`${this.tabTitle()}: ${m.error}`, true);
    const engine = { walk: 'Imostra walked the folders', everything: 'from Everything', windows: 'from the Windows Search index',
      scrap: 'in the scrap' }[m.engine] ?? m.engine;
    status(`${this.tabTitle()}: ${m.count} found${m.stopped ? ' (stopped)' : ''}, ${engine}, ${(m.ms / 1000).toFixed(1)} s; ${this.all.length} items in it.`);
  }
}

// A folder opened (double-click, Enter) in a scrap: the keyboard to its child, which shows it; without a child, a new
// one at its right (a scrap cannot open a folder in itself).
function openFromScrap(id, item) {
  const child = layout.followers(id, layout.keyOf(id)).find(f => f.kind !== 'preview');
  if (child) {
    apply(layout.focus(id, item));
    return focusPane(child.id);
  }
  newChildPane(id, 'right');
}

const scrapViews = () => [...views.values()].filter(v => v instanceof ScrapView);

// A new scrap (3.2): empty, docked at the right (New scrap), or for a search beside the active pane; with its own
// colour and the folder column after the name.
function newScrap(name = null, place = { area: 'right' }) {
  const taken = scrapViews().map(v => v.tabTitle());
  const id = layout.add({ kind: 'scrap' });
  const pane = layout.pane(id);
  pane.colour = layout.newColour();
  pane.name = name ? scrapName(name, taken) : newScrapName(taken);
  pane.items = [];
  const cols = genericColumns();
  if (!cols.columns.some(c => c.id === 'path')) cols.columns.splice(1, 0, { id: 'path', width: columnInfo('path').width });
  pane.columns = cols;
  const view = placeView(makeView(id), place);
  activate(id);
  drawHeads();
  view.body.focus();
  return view;
}

// Add to scrap (3.2): the selection of the active pane into a scrap: the only one, or the one chosen; with none, a
// new one.
function addToScrap(ids, x, y) {
  const scraps = scrapViews().filter(v => v.id !== activePane);
  const into = v => v.addIds(ids).then(() => status(`${ids.length} item(s) added to ${v.tabTitle()}.`));
  if (!scraps.length) return into(newScrap());
  if (scraps.length === 1) return into(scraps[0]);
  openMenu(x, y, [...scraps.map(v => ({ label: v.tabTitle(), run: () => into(v) })), '-',
    { label: 'New scrap', run: () => into(newScrap()) }]);
}

// The menu of items of more than one folder in a scrap (3.5).
function scrapItemMenu(view, ids) {
  const each = (op, extra = {}) => { for (const id of ids) post({ op, ids: [id], ...extra }); };
  return [
    { label: 'Open', run: () => each('execute') },
    '-',
    { label: 'Copy', run: () => runAction('item.copy') },
    { label: 'Cut', run: () => runAction('item.cut') },
    { label: 'Copy path', run: () => runAction('item.copyPath') },
    '-',
    { label: 'Take out of the scrap', run: () => view.takeOut(ids) },
    { label: 'Delete (Recycle Bin)', run: () => runAction('item.deleteDisk') },
    { label: 'Delete permanently...', run: () => runAction('item.deletePermanent') },
    '-',
    { label: 'Properties', run: () => each('invokeVerb', { verb: 'properties' }) },
  ];
}

// ---------- A preview (plan 04): Windows' preview handler in the host, over this pane's area ----------

// A pane whose content is a page of its own (docs/plans/executed/14-PLAN-floating-panes.md 3.0): its head and tab here as any
// pane's, its page in a frame of this pane docked (panechannel.js), or in a window of its own floating (PaneForm). It
// shows no folder: nothing follows it. What it shows: state() (sent whole when its page is ready); what is done in it:
// receive(). The preview is one (preview.html, previewpane.js): Imostra's own preview and its messages are drawn by its
// page, Windows' preview is the host's window over the pane's area docked, over its whole window floating; the Info
// pane is one too (InfoView). Every other pane of a page extends it (PageView).
// Imostra: a preview's or Info pane's title (a path) cut at its front when too long, so the file's name stays in view:
// the box runs right to left, the path in it isolated left to right, so the ellipsis falls at the start.
function frontCutTitle(el, text) {
  el.classList.add('front-cut');
  el.replaceChildren(Object.assign(document.createElement('bdi'), { dir: 'ltr', textContent: text }));
}

// Imostra: the preview head's Fit button: arrows to the four corners.
const PvFitIcon = '<svg viewBox="0 0 16 16" width="14" height="14" fill="none" stroke="currentColor" stroke-width="1.4" '
  + 'stroke-linecap="round" stroke-linejoin="round"><path d="M2 6V2h4M2 2l4.5 4.5M14 6V2h-4M14 2 9.5 6.5M2 10v4h4M2 14l4.5-4.5'
  + 'M14 10v4h-4M14 14 9.5 9.5"/></svg>';

class PreviewView {
  constructor(id, kind = 'preview', page = 'preview.html', title = 'Preview') {
    this.id = id;
    this.path = null;
    this.el = paneElement(id, 'preview', title);
    this.el.classList.add('page', kind);
    this.body = this.el.querySelector('.body');
    this.rows = this.el.querySelector('.rows');
    this.pageTitle = title;
    this.rows.replaceChildren();
    this.channel = paneChannel({ id, page, title, view: () => this.rows, state: () => this.state(), receive: m => this.receive(m),
      menu: () => paneMenu(id) });
    this.channel.frameEl();
    // The keyboard given to the pane goes into its page.
    this.body.addEventListener('focus', () => this.channel.focus());
    if (kind !== 'preview') return;
    this.shown = { kind: 'show', what: 'message', text: '' };
    // Windows' preview lies over this pane's area docked: it moves with it, goes when the pane is a tab not shown, and
    // comes back when it is shown again. Floating, it fills the pane's window (the host).
    new ResizeObserver(() => {
      if (!this.path || this.info || this.channel.floating) return;   // the Info pane has no Windows preview to move
      const r = this.body.getBoundingClientRect();
      if (r.width === 0 || r.height === 0) {
        if (!this.away) post({ op: 'previewClose', pane: this.id });
        this.away = true;
      } else if (this.away) {
        this.away = false;
        this.ask();
      } else post({ op: 'previewMove', pane: this.id, rect: this.rect(), top: previewBarTop() });
    }).observe(this.body);
    this.message('Select a file to preview it.');
  }

  rect() {
    if (this.channel.floating) return null;   // the host: its whole window
    const r = this.body.getBoundingClientRect();
    const d = devicePixelRatio;
    return { x: r.left * d, y: r.top * d, width: r.width * d, height: r.height * d };
  }

  state() { return new Map([['show', this.shown]]); }
  send(m) { this.channel.send(m); }
  // What its page shows: kept, so a page loaded again (docked, floating) shows it too.
  showing(m) {
    this.shown = { kind: 'show', ...m };
    this.send(this.shown);
  }
  message(text) { this.showing({ what: 'message', text }); }

  receive(m) {
    if (m.kind === 'still') this.still(m.withPlayer);
    // The bar above Imostra's own preview (plan 04 3.4), and a cloud file's Download and preview.
    if (m.kind === 'openLexPen' && this.path) post({ op: 'openLexPen', path: this.path });
    if (m.kind === 'openDefault' && this.path) post({ op: 'execute', ids: [this.path] });
    if (m.kind === 'copy' && typeof m.text === 'string') { post({ op: 'copyText', text: m.text }); status('The text is copied.'); }
    if (m.kind === 'showAll' && this.path) this.ask({ all: true });
    if (m.kind === 'download' && this.path) this.ask({ download: true });
    if (m.kind === 'close') closePane(this.id);   // Esc in the preview, docked or floating
    if (m.kind === 'status') status(m.text, m.warn);   // its find bar's word (previewfind.js)
    if (m.kind === 'viewer') this.choose(m.id);   // the bar's drop-down (plan 33 3.1)
    if (m.kind === 'tools') this.headTools(m);   // Imostra: docked, the own preview's controls in the head
    // That drop-down open over a native viewer: the native window hidden meanwhile (a picture of it, as for the
    // window's own menus, would lie over the pane's page and so over the drop-down too).
    if (m.kind === 'menuOver' && this.native) post({ op: 'previewHide', pane: this.id, hidden: m.on });
  }

  // Imostra: docked, Imostra's own preview has no bar of its own: its viewers (when there is a choice) and its zoom
  // (-, the percentage, +, fit for a picture) are in the pane's head; a click goes to its page (previewpane.js).
  headTools(m) {
    const head = this.el.querySelector('.head');
    let box = head.querySelector('.pv-head-tools');
    if (!box) head.querySelector('.marks').before(box = Object.assign(document.createElement('span'), { className: 'pv-head-tools' }));
    const button = (cls, text, title, run) => {
      const b = Object.assign(document.createElement('button'), { className: `pv-head-button ${cls}`, textContent: text, title });
      b.addEventListener('click', e => { e.stopPropagation(); run(b); });
      return b;
    };
    const parts = [];
    if (m.viewers?.length > 1) parts.push(button('pv-viewer', m.viewers.find(w => w.id === m.viewer)?.name ?? 'Viewer',
      'The viewer this file is shown in; choose another for this type', b => {
        const r = b.getBoundingClientRect();
        openMenu(r.left, r.bottom, m.viewers.map(w => ({ label: w.name, checked: w.id === m.viewer, run: () => this.choose(w.id) })));
      }));
    if (m.zoom != null) {
      const zoom = op => () => this.send({ kind: 'zoom', op });
      parts.push(button('', '-', 'Zoom out', zoom('out')),
        button('pv-head-zoom', m.zoom, m.image ? 'Zoom of the picture against its own pixels: click to fit it in the pane' : 'Zoom: click for 100%', zoom('fit')),
        button('', '+', 'Zoom in', zoom('in')));
      if (m.image) {
        const fit = button('pv-head-fit', '', 'Fit the picture in the pane (Ctrl+0)', zoom('fit'));
        fit.innerHTML = PvFitIcon;
        parts.push(fit);
      }
    }
    box.replaceChildren(...parts);
    box.hidden = !parts.length;
  }

  // A viewer chosen for the file shown (docs/plans/executed/33-PLAN-preview-plugins.md 3.1): shown at once, and kept for its
  // extension (the setting previewViewers).
  choose(id) {
    if (!this.path || !this.viewers?.some(v => v.id === id)) return;
    const ext = (this.path.match(/\.[^.\\/]+$/)?.[0] ?? '').toLowerCase();
    if (ext) setSetting('previewViewers', { ...(settings.previewViewers ?? {}), [ext]: id });
    this.ask({ viewer: id });
  }

  // preview.nextViewer: the next viewer of the file's list, kept as the drop-down keeps it.
  nextViewer() {
    const list = this.viewers ?? [];
    if (list.length < 2) return;
    const at = list.findIndex(v => v.id === this.viewer);
    this.choose(list[(at + 1) % list.length].id);
  }

  // Floated or docked again (app.js floatPane, dockPane): Windows' preview where the pane is now.
  moved() {
    if (!this.path || this.info) return;
    this.away = false;
    this.ask();
  }

  // The host asked for the preview of the file: its own viewer, Windows' or the properties (plan 04 3.1), with the
  // preview settings; xtra: Show all, Download and preview.
  ask(extra = {}) {
    post({ op: 'preview', pane: this.id, path: this.path, rect: this.rect(), top: previewBarTop(), textKB: this.textKB ?? settings.previewTextKB ?? 256,
      kept: settings.previewViewers ?? {}, listers: settings.previewListers ?? [], ...extra });
  }

  show(path) {
    this.native = false;   // until the host says Windows shows it (previewShown)
    this.viewers = [];
    this.viewer = null;
    const x = path && itemShown(path, views.get(layout.pane(this.id).source));
    // A folder on disk: its summary (plan 04 3.1); a place that is no folder on disk (This PC): nothing.
    if (!path || !isDiskPath(path)) {
      this.path = null;
      post({ op: 'previewClose', pane: this.id });
      this.message(path ? x?.folder ? 'A folder.' : '' : 'Select a file to preview it.');
      return;
    }
    this.path = path;
    if (layout.pane(this.id).fixed) layout.pane(this.id).path = path;   // F3's: its item kept with the layout
    frontCutTitle(this.el.querySelector('.title'), x?.name ?? path);   // Imostra: cut at its front, the name kept
    this.channel.retitle(x?.name ?? path);   // floating: its window's title bar shows it too
    this.message('');
    if (this.away && !this.channel.floating) return;   // a tab not shown: when it is (the ResizeObserver)
    this.ask();
  }

  // Imostra's own preview, when Windows has none for the file (Shell/OwnPreview.cs): drawn by its page.
  // `find`: F3 from a scrap searched for a text (plan 20 3.5): the page opens its find bar on it.
  showOwn(own) {
    this.showing({ what: 'own', own, remoteImages: settings.previewRemoteImages !== false && settings.allowOnline === true /* Imostra: the master switch */, find: this.find ?? null, viewers: this.viewers, viewer: this.viewer });
  }
  // A native viewer over the pane under the bar (Windows', LexPen's, a plugin's); `text`: why it shows nothing.
  showNative(text = '') { this.showing({ what: 'native', viewers: this.viewers, viewer: this.viewer, text }); }

  // A video or sound its page's player cannot play (a codec it lacks): the picture Windows makes of it (a frame of a
  // video), said to be a still, else that it cannot be previewed.
  still(withPlayer) {
    const path = this.path;
    if (!path) return;
    askHost({ op: 'previewPicture', path }).then(m => {
      if (!same(this.path, path)) return;
      this.showing({ what: 'still', url: m.url ?? null, withPlayer: !!withPlayer, media: this.shown.own?.kind });
    });
  }

  restore() { }

  up() { }

  refresh() { if (this.path) this.show(this.path); }

  locationText() { return this.path ?? ''; }

  tabTitle() { return this.pageTitle; }

  close() {
    post({ op: 'previewClose', pane: this.id });
    if (this.channel.floating) post({ op: 'paneDock', pane: this.id });
  }
}
// The preview's bar above a native viewer, in device pixels (its height is fixed: --pv-bar-h, app.css).
const previewBarTop = () => (parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--pv-bar-h')) || 0) * devicePixelRatio;

// The preview that preview.nextViewer works on: the active pane when it is one, else the active pane's own, else the
// global preview.
function previewTarget() {
  const v = activeView();
  if (v instanceof PreviewView && !(v instanceof InfoView) && !(v instanceof PageView)) return v;
  const child = layout.followers(activePane ?? '').find(f => f.kind === 'preview' && !f.info);
  return (child && views.get(child.id)) || preview;
}

// Windows' preview is a window of its own lying over the page, so a dialog or a menu of the page would be hidden behind
// it. While a dialog is open, or a menu lies over the preview, the preview is a picture of itself (the host's
// snapshot, the window hidden); when they are gone the window is shown again.
const previewCover = { on: false, imgs: [] };
// The docked previews of this window that Windows shows now (a floating one is in a window of its own).
const nativePreviews = () => [...views.values()].filter(v => v instanceof PreviewView && v.native && v.path && !v.channel.floating && !v.away);

function previewCoverCheck() {
  const shown = nativePreviews();
  const over = shown.length > 0 && [...document.querySelectorAll('dialog[open], .menu')].some(e => {
    if (e.tagName === 'DIALOG') return true;   // modal: over the whole window
    const b = e.getBoundingClientRect();
    return shown.some(v => {
      const r = v.body.getBoundingClientRect();
      return b.left < r.right && b.right > r.left && b.top < r.bottom && b.bottom > r.top;
    });
  });
  if (over === previewCover.on) return;
  previewCover.on = over;
  if (over) return post({ op: 'previewSnapshot' });
  for (const img of previewCover.imgs) img.remove();
  previewCover.imgs = [];
  post({ op: 'previewRestore' });
}
new MutationObserver(previewCoverCheck).observe(document.body, { childList: true });   // menus and dialogs come and go here
new MutationObserver(previewCoverCheck).observe(document.body, { attributes: true, attributeFilter: ['open'], subtree: true });

// ---------- The Info pane: everything Windows knows of an item (Shell/FileDetails.cs) ----------

// A preview pane of its own kind: it follows the list's focused item as the preview does, and lists its properties
// in groups (the image's, the video's and sound's, the other details, the file itself), a line between them, drawn by
// its page (preview.html).
class InfoView extends PreviewView {
  constructor(id) {
    super(id, 'preview', 'preview.html', 'Info');
    this.info = true;
    this.el.classList.add('info');
    this.message('Select an item to see what is known of it.');
  }

  show(path) {
    this.path = path || null;
    if (!path) return this.message('Select an item to see what is known of it.');
    const x = itemShown(path, views.get(layout.pane(this.id).source));
    frontCutTitle(this.el.querySelector('.title'), x?.name ?? path);   // Imostra: cut at its front, the name kept
    this.channel.retitle(x?.name ?? path);   // floating: its window's title bar shows it too
    if (!isDiskPath(path)) return this.message('Nothing is known of this item.');
    askHost({ op: 'fileInfo', path }).then(m => {
      if (!same(this.path, path)) return;   // another item meanwhile
      if (!m.groups?.length) return this.message(m.error ?? 'Nothing is known of this item.');
      this.showing({ what: 'info', groups: m.groups });
    });
  }
  tabTitle() { return 'Info'; }

  close() { if (this.channel.floating) post({ op: 'paneDock', pane: this.id }); }   // no Windows preview to close
  moved() { }
}

// ---------- The log: the status line's messages and the file operations, kept ----------

// Every message of the status line and every file operation (copy, move, delete, new; their state kept up to date in
// their own line), oldest first, for as long as the window is open; the host keeps the operations of all windows and
// tells a new page (hello). Shown in the Log pane (LogView), docked at the bottom and hidden until the status bar's Log
// button (or the action log.toggle) shows it. A message that follows one that is not a warning within LogRepeat ms
// takes its line (a count that runs: "Scrap: 120 items, searching..."), so the log is not flooded. What the Log pane
// shows of it: the setting logDetail (logShows).
function logStatus(text, warn, detail = 'messages') {
  if (!text) return;
  const last = log.entries.at(-1), now = Date.now();
  if (last?.kind === 'status' && !last.warn && !warn && last.detail === detail && now - last.at < LogRepeat) Object.assign(last, { text, at: now });
  else log.entries.push({ kind: 'status', text, warn, detail, at: now });
  logChanged();
}

// The setting logDetail, least first: errors and messages always; then copy and move; then delete, new and rename;
// Verbose also every folder shown. An unknown value: delete, new and rename.
const LogDetails = ['messages', 'copies', 'changes', 'verbose'];
const entryDetail = e => e.kind === 'op'
  ? e.op.error ? 'messages' : e.op.kind === 'copy' || e.op.kind === 'move' ? 'copies' : 'changes'
  : e.warn ? 'messages' : e.detail ?? 'messages';
function logShows(e) {
  const at = LogDetails.indexOf(settings.logDetail);
  return LogDetails.indexOf(entryDetail(e)) <= (at < 0 ? 2 : at);
}

// A file operation came or changed (fileOp, hello): its line, made once and kept up to date.
function logOp(op) {
  const had = log.entries.find(e => e.kind === 'op' && e.op.id === op.id);
  if (had) had.op = op;
  else log.entries.push({ kind: 'op', op, at: Date.now() });
  logChanged();
}

// An operation's line: "#3 Copy 2 items: done" (a new folder or file has no items to count).
const OpNames = { copy: 'Copy', move: 'Move', delete: 'Delete', deletePermanent: 'Delete from disk', rename: 'Rename',
  renameMany: 'Rename', newFolder: 'New folder', newFile: 'New file' };
const opText = o => `#${o.id} ${OpNames[o.kind] ?? o.kind}${o.items ? ` ${o.items} item${o.items === 1 ? '' : 's'}` : ''}: ` +
  (o.error ? `failed: ${o.error}` : o.finished ? (o.aborted ? 'stopped' : 'done') : `${o.total ? Math.round(o.done * 100 / o.total) : 0}%`);

function logChanged() {
  if (log.entries.length > LogMax) {
    const over = log.entries.length - LogMax;
    log.entries.splice(0, over);
    log.seen = Math.max(0, log.seen - over);
  }
  if (logPane) log.seen = log.entries.length;
  drawLogButton();
  logPane?.render();
}

// The log's lines as the Log pane's page draws them.
const logLines = () => log.entries.filter(logShows).map(e => ({ at: e.at, warn: !!(e.warn || e.op?.error), text: e.kind === 'op' ? opText(e.op) : e.text }));

// The status bar's Log button: lit while the pane is shown; marked when a warning or a failed operation came that
// the pane has not shown yet.
function drawLogButton() {
  const button = $('log-button');
  if (!button) return;
  button.classList.toggle('on', !!logPane);
  button.classList.toggle('warn', log.entries.slice(log.seen).some(e => e.warn || e.op?.error));
  const running = log.entries.filter(e => e.kind === 'op' && !e.op.finished).length;
  button.textContent = running ? `Log (${running} running)` : 'Log';
}

function toggleLog() {
  if (logPane) return closePane(logPane.id);
  const id = layout.add({ kind: 'log' });
  logPane = placeView(new LogView(id), { area: 'bottom' });
  logChanged();
  drawHeads();
  views.get(activePane)?.body.focus();   // the keyboard stays in the pane that had it
}

// ---------- A pane of a page of its own (docs/plans/executed/14-PLAN-floating-panes.md 3.0) ----------

// Its head and tab here as any pane's; its content a page (`page`), in a frame of this pane docked (panechannel.js), or
// in a window of its own floating (PaneForm). It shows no folder: as the preview, nothing follows it and it follows
// nothing. What it shows: state() (sent whole when its page is ready); what is done in it: receive().
class PageView extends PreviewView {
  constructor(id, kind, page, title) {
    super(id, kind, page, title);   // the frame and the channel (PreviewView)
  }

  state() { return new Map(); }
  receive() { }
  moved() { }
  show() { }
  refresh() { }
  locationText() { return ''; }
  tabTitle() { return this.pageTitle; }
  // No Windows preview to close; floating, its window goes.
  close() { if (this.channel.floating) post({ op: 'paneDock', pane: this.id }); }
}

// The Log pane (its page log.html, logpane.js): a line per entry, its time first; a warning or a failure in the
// warning colour.
class LogView extends PageView {
  constructor(id) { super(id, 'log', 'log.html', 'Log'); }
  state() { return new Map([['entries', { kind: 'entries', entries: logLines() }]]); }
  render() { this.send({ kind: 'entries', entries: logLines() }); }
  refresh() { this.render(); }
}

// Manage the bookmarks (its page bookmarks.html, bmmanage.js; bookmarks.js manageBookmarks): the bookmarks sent, what
// it asks done there.
class BookmarksView extends PageView {
  constructor(id) {
    super(id, 'bookmarks', 'bookmarks.html', 'Bookmarks');
    iconUsers.add(this);   // drawn again when a system icon it waits for comes
  }
  state() { return new Map([['bookmarks', bookmarksForPage()]]); }
  render() { this.send(bookmarksForPage()); }
  receive(m) { return bookmarksPageAsks(this, m); }
}

// Manage column sets (its page columnsets.html, colsmanage.js; columns.js openManageSets): the sets and the columns
// there are sent, what it asks done there.
class ColumnSetsView extends PageView {
  constructor(id) { super(id, 'columnsets', 'columnsets.html', 'Column sets'); }
  state() { return new Map([['sets', columnSetsForPage(this.id)]]); }
  render() { this.send(columnSetsForPage(this.id)); }
  receive(m) { return columnSetsPageAsks(this, m); }
}

// F1, all actions and keys (its page palette.html, palettepane.js; palette.js openPalette): the rows sent, a row run
// on the active pane. It never becomes the active pane itself (`passive`), so what it runs works on the pane that was.
class PaletteView extends PageView {
  constructor(id) {
    super(id, 'palette', 'palette.html', 'All actions and keys');
    this.passive = true;
  }
  state() { return new Map([['rows', paletteForPage()]]); }
  render() { this.send(paletteForPage()); }
  receive(m) { return palettePageAsks(this, m); }
}

// Settings and Manage projects (their pages settings.html and projects.html, which were the host's own windows): what
// the page sends the host and what the host sends it pass through here (hostpane.js; MainForm's paneHost). Closing
// and going back are done here.
class HostPageView extends PageView {
  constructor(id, kind, page, title) {
    super(id, kind, page, title);
    this.replies = 0;
  }
  receive(m) {
    if (m.kind !== 'host') return;
    const msg = m.msg;
    if (msg.op === 'close') return closePane(this.id);
    if (msg.op === 'back') {   // Manage projects' Esc: the keyboard back in the active pane
      activeView()?.body.focus();
      return this.fromHost({ id: msg.id, result: true });
    }
    if (msg.op === 'askName')   // Manage projects' question (a name, a copy's name): a modal floating window
      return void askText(msg.title, msg.value ?? '', msg.placeholder ?? '').then(name => this.fromHost({ id: msg.id, result: name }));
    post({ op: 'paneHost', pane: this.id, page: this.kindName, msg });
  }
  // A message of the host for the page: each answer kept apart while the page is not ready yet, an event by its name.
  fromHost(msg) { this.send({ kind: 'host', key: msg.event ? `host:${msg.event}` : `host:${++this.replies}`, msg }); }
}
class SettingsView extends HostPageView {
  constructor(id) {
    super(id, 'settings', 'settings.html', 'Settings');
    this.kindName = 'settings';
  }
}
class ProjectsView extends HostPageView {
  constructor(id) {
    super(id, 'projects', 'projects.html', 'Manage projects');
    this.kindName = 'projects';
  }
}
// Manage profiles (its page profiles.html, profilespane.js; docs/plans/executed/41-PLAN-profiles.md 3.5).
class ProfilesView extends HostPageView {
  constructor(id) {
    super(id, 'profiles', 'profiles.html', 'Manage profiles');
    this.kindName = 'profiles';
  }
}

// Manage filters (its page filters.html, filterspane.js; plan 32 3.3): the kept sets and the editor; opened by Filter...
// for a pane, that pane's set with it.
// Manage macros (its page macros.html, macrospane.js; plan 34 3.6): the macros sent, what it asks done here (macros.js
// macrosPageAsks).
class MacrosView extends PageView {
  constructor(id) {
    super(id, 'macros', 'macros.html', 'Macros');
    iconUsers.add(this);   // drawn again when an icon it waits for comes
  }
  state() { return new Map([['macros', macrosForPage(this)]]); }
  render() { this.send(macrosForPage(this)); }
  receive(m) { return macrosPageAsks(this, m); }
}

class FiltersView extends PageView {
  constructor(id) { super(id, 'filters', 'filters.html', 'Filters'); }
  state() { return new Map([['filters', filtersForPage(this, true)]]); }
  render(paneFirst = false) { this.send(filtersForPage(this, paneFirst)); }
  receive(m) { return filtersPageAsks(this, m); }
}

// ---------- Panes there is one of (plan 14 3.7): Manage the bookmarks, Manage column sets, Manage filters, F1, Settings, Projects ----------

// Opened again it comes forward; opened after it was closed, where it was last (docked at its place, or floating where
// its window was, kept with the window's layout); the first time floating beside the window.
const OnePanes = new Set(['bookmarks', 'columnsets', 'filters', 'palette', 'settings', 'projects', 'profiles', 'macros', 'editinfo']);   // Imostra: editinfo
// The first size of a floating one, when the default (narrow, beside the window) is too small for it: CSS px.
const FirstSizes = { columnsets: [980, 620], filters: [1000, 640], settings: [760, 620], projects: [900, 600], profiles: [820, 420], macros: [1000, 640] };
const paneHomes = {};   // kind -> where it was when last closed: { floating, place, bounds }
const paneOfKind = kind => [...views.values()].find(v => layout.pane(v.id)?.kind === kind) ?? null;
function openOnePane(kind) {
  const open = paneOfKind(kind);
  if (open) return open.channel.floating ? open.channel.float() : showPane(open.id);
  const id = layout.add({ kind });
  const view = makeView(id);
  views.set(id, view);
  // Imostra: the Edit info pane the first time docked at the right, as the Info pane.
  const home = paneHomes[kind] ?? (kind === 'editinfo' ? { floating: false, place: { area: 'right' } } : { floating: true, place: { area: 'right' } });
  if (home.floating) {
    layout.pane(id).floating = { place: home.place ?? { area: 'right' }, bounds: home.bounds ?? null };
    view.channel.float(home.bounds ?? null, FirstSizes[kind]);
    drawHeads();
    tellLayout();
  } else {
    placeView(view, home.place?.pane != null && docks.find(home.place.pane) ? home.place : { area: home.place?.area ?? 'right' });
    showPane(id);
  }
}

// Such a pane closed: where it was, for when it opens again.
function onePaneClosed(id) {
  const pane = layout.pane(id);
  paneHomes[pane.kind] = pane.floating ? { floating: true, place: pane.floating.place, bounds: pane.floating.bounds }
    : { floating: false, place: docks.placeOf(id) ?? { area: 'right' }, bounds: pane.floatBounds ?? null };
}

// ---------- Floating and docking back (plan 14 3.1) ----------

// A pane into a window of its own: where it is docked kept, its place there given up; its window where it was last.
// `at`: where its window goes (its top left, screen px: dragged out of the window), at the size it had floating.
function floatPane(id, at = null) {
  const view = views.get(id), pane = layout.pane(id);
  if (!canFloat(id) || view.channel.floating) return view?.channel.float();
  let bounds = pane.floating?.bounds ?? pane.floatBounds ?? null;
  if (at) bounds = [at.x, at.y, bounds?.[2] ?? Math.round(400 * devicePixelRatio), bounds?.[3] ?? Math.round(500 * devicePixelRatio)];
  pane.floating = { place: docks.placeOf(id) ?? { area: 'bottom' }, bounds };
  if (view.path) post({ op: 'previewClose', pane: id });   // a preview: Windows' preview leaves this window
  docks.remove(id);
  view.el.remove();
  renderDock();
  view.channel.float(pane.floating.bounds);
  view.moved();   // a preview: Windows' preview in its window now
  drawHeads();
  tellLayout();
}

// Back where it was docked (its menu's Dock, dragged onto this window): in its frame again, as it was.
function dockPane(id) {
  const view = views.get(id), pane = layout.pane(id);
  if (!view?.channel?.floating) return;
  const place = pane.floating?.place ?? { area: 'bottom' };
  pane.floatBounds = pane.floating?.bounds ?? null;   // where its window was, for when it floats again
  delete pane.floating;
  placeView(view, place.pane != null && docks.find(place.pane) ? place : { area: place.area ?? 'bottom' });
  view.channel.docked();
  view.moved();   // a preview: Windows' preview over its place here now
  drawHeads();
  tellLayout();
}

// A floating pane's window dragged by its title bar (PaneForm: paneDragMove, paneDragEnd), the mouse at (m.x, m.y) of
// this page: the place under it lit (dockPlaceAt, the block of a head's drag); let go on one, the pane docks there.
let floatMark = null;
function floatDrag(m, end) {
  const view = views.get(m.pane);
  setInert(false);   // the dragged window has the focus: this page answers the mouse again, so its places are found
  // Shift held: no place to dock, so the window can be moved over this one and stay floating.
  const at = view?.channel?.floating && canFloat(m.pane) && !m.shift ? dockPlaceAt(m.pane, m.x, m.y) : null;
  if (end) setInert(!document.hasFocus());
  if (!end && at) {
    if (!floatMark) {
      floatMark = Object.assign(document.createElement('div'), { className: 'dock-mark' });
      document.body.append(floatMark);
      document.body.classList.add('docking');
    }
    showLanding(floatMark, at, m.pane);   // the block, or a gap between two tabs
    return;
  }
  floatMark?.remove();
  floatMark = null;
  showLanding(null, null, m.pane);
  document.body.classList.remove('docking');
  if (!end || !at) return;
  layout.pane(m.pane).floating.place = at.place;
  dockPane(m.pane);
  showPane(m.pane);
}

// ---------- Dropping files from Explorer onto a pane ----------

// A target of { scrap } is a scrap: what is dropped becomes its entries, nothing is copied or moved (plan 06 3.2), so
// the drag is told it is a link, whatever keys are held.
function dropTarget(body, targetOf) {
  body.addEventListener('dragover', e => {
    e.preventDefault();
    if (targetOf(e)?.scrap) e.dataTransfer.dropEffect = 'link';
  });
  body.addEventListener('drop', e => {
    e.preventDefault();
    const target = targetOf(e);
    if (target?.scrap) {
      const files = e.dataTransfer.files;
      askHost({ op: 'drop', scrap: true, types: [...e.dataTransfer.types] }, m => host.postMessageWithAdditionalObjects(m, files))
        .then(m => {
          views.get(target.scrap)?.add(m.entries);
          status(`${m.entries.length} item(s) added to ${views.get(target.scrap)?.tabTitle() ?? 'the scrap'}.`);
        });
    } else if (target?.quickAccess) {
      // An entry of the area dragged within it: moved there by the page; anything else: the host adds it (plan 27 3.3).
      const q = target.quickAccess;
      if (qaDragging) moveBookmarkTo(qaDragging, q.in, true, q.at);
      else host.postMessageWithAdditionalObjects({ op: 'drop', quickAccessAt: Number.isFinite(q.at) ? q.at : 1e6, quickAccessIn: q.in ?? undefined,
        types: [...e.dataTransfer.types] }, e.dataTransfer.files);
      qaDragging = null;
    } else if (target) host.postMessageWithAdditionalObjects({ op: 'drop', target, types: [...e.dataTransfer.types] }, e.dataTransfer.files);
  });
}

// ---------- Docking (plan 12 3.1): the areas, groups as tabs, splits; docks.js decides, this draws ----------

const docks = new Docks();
let preview = null;
let infoPane = null;   // the Info pane (InfoView), as `preview` the preview

// A view docked at `place` (docks.js add) and drawn.
function placeView(view, place) {
  views.set(view.id, view);
  docks.add(view.id, place);
  renderDock();
  return view;
}

// The window's panes drawn from the dock model: top, then left | center | right, then bottom; each area its node: a
// group (its tabs when more than one, the shown pane) or a split (its nodes with splitters between). The panes' own
// elements are moved, not made again, so what they show stays; their scroll positions are put back. A pane's element
// never leaves the page while it moves (parked in a holder, then moved into its place with moveBefore): a frame in it
// (a pane of a page of its own, plan 14 3.0) would load its page again when taken out.
function renderDock() {
  tellLayout();
  const scrolls = [...views.values()].map(v => [v, v.body.scrollTop]);
  const root = $('panes');
  const hold = $('pane-hold') ?? document.body.appendChild(Object.assign(document.createElement('div'), { id: 'pane-hold', hidden: true }));
  const move = (el, parent, before = null) => el.isConnected && parent.isConnected && parent.moveBefore ? parent.moveBefore(el, before) : parent.insertBefore(el, before);
  for (const v of views.values()) if (v.el.isConnected && v.el.parentElement !== hold) move(v.el, hold);
  const middle = document.createElement('div');
  middle.className = 'dock-middle';
  const area = name => {
    const node = docks.areas[name];
    if (!node) return null;
    const el = document.createElement('div');
    el.className = `dock-area dock-${name}`;
    if (name === 'left' || name === 'right') el.style.width = `${docks.sizes[name]}px`;
    if (name === 'top' || name === 'bottom') el.style.height = `${docks.sizes[name]}px`;
    el.append(drawNode(node));
    return el;
  };
  const [top, left, center, right, bottom] = ['top', 'left', 'center', 'right', 'bottom'].map(area);
  // Nothing in the center (its pane closed, hidden or moved): a side area takes the room instead, the right one, else
  // the left, else the bottom, else the top (its own size is kept for when the center has a pane again). No pane at
  // all: the empty center.
  const fill = el => { el.style.width = el.style.height = ''; el.classList.add('dock-fill'); return el; };
  if (center) {
    middle.append(...[left, left && areaSplitter('left'), center, right && areaSplitter('right'), right].filter(x => x));
    root.replaceChildren(...[top, top && areaSplitter('top'), middle, bottom && areaSplitter('bottom'), bottom].filter(x => x));
  } else if (left || right) {
    middle.append(...(right ? [left, left && areaSplitter('left'), fill(right)] : [fill(left)]).filter(x => x));
    root.replaceChildren(...[top, top && areaSplitter('top'), middle, bottom && areaSplitter('bottom'), bottom].filter(x => x));
  } else if (top || bottom) {
    root.replaceChildren(...(bottom ? [top, top && areaSplitter('top'), fill(bottom)] : [fill(top)]).filter(x => x));
  } else {
    middle.append(Object.assign(document.createElement('div'), { className: 'dock-area dock-center dock-empty' }));
    root.replaceChildren(middle);
  }
  // Each pane from the holder into its place (drawNode left a mark there).
  for (const mark of root.querySelectorAll('[data-pane-place]')) {
    const view = views.get(mark.dataset.panePlace);
    if (view) move(view.el, mark.parentElement, mark);
    mark.remove();
  }
  for (const v of views.values()) v.el.hidden = !docks.visible(v.id);
  for (const [v, top] of scrolls) v.body.scrollTop = top;
  drawTabs();
}

function drawNode(node) {
  if (node.type === 'group') {
    const el = document.createElement('div');
    el.className = 'dock-group';
    if (node.panes.length > 1) {
      const tabs = document.createElement('div');
      tabs.className = 'dock-tabs';
      tabs.dataset.group = node.panes.join(' ');
      el.append(tabs);
    }
    // A mark where each pane goes: renderDock moves it there once the new dock is in the page.
    for (const id of node.panes) {
      if (!views.get(id)) continue;
      const mark = Object.assign(document.createElement('i'), { hidden: true });
      mark.dataset.panePlace = id;
      el.append(mark);
    }
    return el;
  }
  const el = document.createElement('div');
  el.className = `dock-split dock-${node.dir}`;   // not "row": that is a list row's class
  node.children.forEach((child, k) => {
    if (k > 0) el.append(splitSplitter(node, k));
    const cell = document.createElement('div');
    cell.className = 'dock-cell';
    cell.style.flexGrow = node.shares[k] ?? 1;
    cell.append(drawNode(child));
    el.append(cell);
  });
  return el;
}

// The tabs of each group: the pane's title, in its branch colour; a click shows that pane and makes it active (the
// parent then shows its state for that tab's branch, plan 03 3.1).
function drawTabs() {
  for (const strip of document.querySelectorAll('.dock-tabs')) {
    const shown = docks.find(strip.dataset.group.split(' ')[0])?.group.shown;
    const ids = strip.dataset.group.split(' ').filter(id => views.get(id));
    // A tab with a name (plan 25 3.4): two lines, the name above its folder; then all tabs of the group, the folders on
    // one line.
    const two = ids.some(id => layout.paneName(id));
    strip.classList.toggle('two', two);
    strip.replaceChildren(...ids.map(id => {
      const tab = document.createElement('button');
      tab.className = 'dock-tab' + (id === shown ? ' on' : '') + (id === activePane ? ' active' : '');
      if (!two) tab.textContent = views.get(id).tabTitle();
      else tab.append(Object.assign(document.createElement('span'), { className: 'tab-name', textContent: layout.paneName(id) ?? '' }),
        Object.assign(document.createElement('span'), { className: 'tab-folder', textContent: layout.paneName(id) ? views.get(id).folderTitle() : views.get(id).tabTitle() }));
      tab.title = layout.paneName(id) ?? '';
      tab.dataset.pane = id;   // dockPlaceAt: the tabs between which a dragged pane lands
      const pane = layout.pane(id);
      const key = layout.pathColour(id);
      tab.style.setProperty('--branch', key !== null ? `var(--branch-${key})` : '');
      tab.style.setProperty('--branch-text', key !== null ? `var(--branch-${key}-text)` : '');
      tab.addEventListener('mousedown', e => {
        if (e.button !== 0) return;
        e.preventDefault();
        showPane(id);
        dragToDock(id, e);
      });
      tab.addEventListener('contextmenu', e => openPaneMenu(id, e));
      return tab;
    }));
  }
  if (landing) placeGap(landing.at, landing.id);   // drawn again during a drag (its pane shown): its gap back
}

// Where a pane dragged to (x, y) of the page would land (plan 12 3.1): near an edge of the window, that side's area; over
// a group, its outer quarter at a side beside it there, its middle a tab in it; over an empty center, the center. Its
// place and the block that shows it, or null. A floating pane's window dragged over the window too (plan 14 3.1).
// Over a group's tabs (below the top quarter of their strip, which is still above the group): between the two tabs
// nearest, its own tab moved there when it is one of them; `tabs` then says where (showLanding opens a gap there).
function dockPlaceAt(id, x, y) {
  const panes = $('panes').getBoundingClientRect();
  const edge = 28;
  if (x < panes.left || x > panes.right || y < panes.top || y > panes.bottom) return null;
  const strip = document.elementFromPoint(x, y)?.closest('.dock-tabs');
  const sr = strip?.getBoundingClientRect();
  if (strip && y >= sr.top + sr.height / 4) {
    const others = strip.dataset.group.split(' ').filter(p => p !== id && views.get(p));
    const tabs = [...strip.querySelectorAll('.dock-tab')].filter(t => t.dataset.pane !== id);
    const at = tabs.filter(t => { const r = t.getBoundingClientRect(); return r.left + r.width / 2 < x; }).length;
    if (others.length) return { place: { pane: others[0], side: 'tab', at }, tabs: { strip, at } };
  }
  if (x - panes.left < edge) return { place: { area: 'left' }, rect: [panes.left, panes.top, 120, panes.height] };
  if (panes.right - x < edge) return { place: { area: 'right' }, rect: [panes.right - 120, panes.top, 120, panes.height] };
  if (y - panes.top < edge) return { place: { area: 'top' }, rect: [panes.left, panes.top, panes.width, 100] };
  if (panes.bottom - y < edge) return { place: { area: 'bottom' }, rect: [panes.left, panes.bottom - 100, panes.width, 100] };
  const el = document.elementFromPoint(x, y);
  if (el?.closest('.dock-empty')) {
    const r = el.closest('.dock-empty').getBoundingClientRect();
    return { place: { area: 'center' }, rect: [r.left, r.top, r.width, r.height] };
  }
  const groupEl = el?.closest('.dock-group');
  const target = groupEl && [...groupEl.querySelectorAll(':scope > .pane')].map(p => p.dataset.pane).find(p => views.get(p));
  if (!target) return null;
  const own = docks.find(id)?.group;
  if (own && own.panes.includes(target) && own.panes.length === 1) return null;   // onto itself, alone: nothing to do
  const r = groupEl.getBoundingClientRect();
  const fx = (x - r.left) / r.width, fy = (y - r.top) / r.height;
  const shown = docks.find(target).group.shown ?? target;
  // The nearest edge wins (low in a group near its right side is below, not right of it); its outer quarter only.
  const near = [['left', fx], ['right', 1 - fx], ['top', fy], ['bottom', 1 - fy]].sort((a, b) => a[1] - b[1])[0];
  const rects = {
    left: [r.left, r.top, r.width / 2, r.height], right: [r.left + r.width / 2, r.top, r.width / 2, r.height],
    top: [r.left, r.top, r.width, r.height / 2], bottom: [r.left, r.top + r.height / 2, r.width, r.height / 2],
  };
  if (near[1] < 0.25) return { place: { pane: shown, side: near[0] }, rect: rects[near[0]] };
  if (own?.panes.includes(target)) return null;   // a tab into its own group: it is there already
  return { place: { pane: shown, side: 'tab' }, rect: [r.left, r.top, r.width, r.height] };
}

// Where a dragged pane would land (dockPlaceAt's `at`; null: nowhere), shown: the block `mark` over the place; between
// two tabs, a gap opened there instead, as wide as the pane's tab, and its own tab out of its strip meanwhile, so the
// strip looks as it will. `mark` null: the drag is over, every gap closed.
let landing = null;   // the drag's landing while one is on: { at, id } (drawTabs puts its gap back)
function showLanding(mark, at, id) {
  if (mark) {
    mark.hidden = !at || !!at.tabs;
    if (at && !at.tabs) Object.assign(mark.style, { left: `${at.rect[0]}px`, top: `${at.rect[1]}px`, width: `${at.rect[2]}px`, height: `${at.rect[3]}px` });
  }
  landing = mark ? { at, id } : null;
  placeGap(at, id);
}

// The gap between two tabs where a dragged pane lands (showLanding), its own tab out of its strip meanwhile; `at`
// without `tabs`: every gap closed.
function placeGap(at, id) {
  const tab = document.querySelector(`.dock-tab[data-pane="${id}"]`);
  const width = tab && !tab.classList.contains('moving') ? tab.getBoundingClientRect().width : null;
  for (const t of document.querySelectorAll('.dock-tab.moving')) t.classList.remove('moving');
  let gap = document.querySelector('.dock-tab-gap');
  if (!at?.tabs) return void gap?.remove();
  if (tab?.parentElement === at.tabs.strip) tab.classList.add('moving');
  if (!gap) {
    // The pane's tab title in it: which pane lands there.
    gap = Object.assign(document.createElement('span'), { className: 'dock-tab-gap', textContent: views.get(id)?.tabTitle() ?? '' });
    if (width) gap.style.width = `${width}px`;
  }
  const rest = [...at.tabs.strip.querySelectorAll('.dock-tab')].filter(t => t !== tab);
  const before = rest[at.tabs.at] ?? null;
  if (gap.parentElement !== at.tabs.strip || gap.nextElementSibling !== before) at.tabs.strip.insertBefore(gap, before);
}

// Moving a pane by dragging its head or its tab (plan 12 3.1), to a place of dockPlaceAt. A block shows where it lands.
// It starts once the mouse has moved a few pixels, so a click stays a click.
function dragToDock(id, e) {
  if (e.button !== 0) return;
  const x0 = e.clientX, y0 = e.clientY;
  let mark = null, place = null;
  const placeAt = (x, y) => dockPlaceAt(id, x, y);
  document.body.classList.add('pane-press');   // from the press on, the frames leave the mouse to this page (app.css)
  const move = m => {
    if (!mark) {
      if (Math.hypot(m.clientX - x0, m.clientY - y0) < 10) return;   // a press that moves a little is no drag
      mark = document.createElement('div');
      mark.className = 'dock-mark';
      document.body.append(mark);
      document.body.classList.add('docking');
    }
    const at = m.shiftKey ? null : placeAt(m.clientX, m.clientY);   // Shift held: nowhere to dock (only out, floating)
    place = at?.place ?? null;
    showLanding(mark, at, id);
  };
  const up = m => {
    removeEventListener('mousemove', move);
    removeEventListener('mouseup', up);
    document.body.classList.remove('pane-press');
    if (!mark) return;
    mark.remove();
    showLanding(null, null, id);
    document.body.classList.remove('docking');
    // Let go outside the window: a pane that can float floats there, its window's top left near the mouse (plan 14 3.1).
    const outside = m.clientX < 0 || m.clientY < 0 || m.clientX >= innerWidth || m.clientY >= innerHeight;
    if (outside && canFloat(id)) return floatPane(id, { x: Math.round(m.screenX * devicePixelRatio) - 40, y: Math.round(m.screenY * devicePixelRatio) - 12 });
    if (!place || m.shiftKey) return;
    docks.add(id, place);
    renderDock();
    showPane(id);
  };
  addEventListener('mousemove', move);
  addEventListener('mouseup', up);
}

// New tab (plan 12 3.2): a copy of the pane as a tab in its group: the same kind and settings, the same parent, in a
// new branch, so it starts on the same folder and then goes its own way. A tab of a root is a new root on its folder.
function newTab(id) {
  const pane = layout.pane(id), view = views.get(id);
  if (!pane || view instanceof PreviewView) return;
  const place = { pane: id, side: 'tab' };
  if (view instanceof ScrapView) return newScrap(null, place);   // a scrap's tab: a new, empty scrap
  if (pane.source !== null) {
    const tab = layout.add({ source: pane.source, colour: layout.newColour(), kind: pane.kind, content: pane.content, columns: pane.columns });
    defaultFilterFor(tab);   // a tab is a child (plan 32 3.5)
    placeView(makeView(tab), place);
    activate(tab);   // its branch active: the parent's state for it starts as a copy of the one shown
    followParent(tab);
    drawHeads();
    return views.get(tab).body.focus();
  }
  if (view instanceof TreeView) return newRootPane(layout.state(id).focus, place);
  const root = layout.add({ kind: pane.kind, content: pane.content });
  defaultFilterFor(root);
  placeView(makeView(root), place);
  activate(root);
  views.get(root).reveal(view.location);
  drawHeads();
}

// The pane head's menu (plan 12 3.2), on a right-click on a head or a tab.
function paneMenu(id) {
  const pane = layout.pane(id);
  const child = pane.source !== null;
  const title = p => `${views.get(p)?.tabTitle() ?? p}${layout.pane(p).kind === 'tree' ? ' (tree)' : ''}`;
  const colourOf = p => {
    const k = layout.pane(p).source === null ? layout.keyOf(p) : layout.pane(p).colour;
    return k !== '' && k !== null ? `var(--branch-${k})` : 'var(--branch-0)';   // a root without children: the first
  };
  // The panes it can follow: not itself, not one below it (a cycle), not a preview, not its parent now.
  const below = p => { for (let q = p; q !== null; q = layout.pane(q).source) if (q === id) return true; return false; };
  const parents = docks.panes().filter(p => views.get(p) && !below(p) && layout.pane(p).kind !== 'preview' && p !== pane.source);
  const free = Branches.filter(b => !layout.followers(pane.source ?? '').some(f => f.colour === b && f.id !== id));
  const scrap = views.get(id) instanceof ScrapView ? views.get(id) : null;
  // A scrap's own (plan 06 3.4): clear, its search again or stopped. Its name: Rename pane... (plan 25).
  const scrapItems = scrap ? [
    { label: 'Clear scrap', enabled: scrap.all.length > 0, run: () => scrap.clear() },
    { label: 'Search again...', enabled: !!pane.search, run: () => openFind({ again: scrap }) },
    { label: 'Stop the search', enabled: scrap.searching, run: () => scrap.stop() },
    '-' ] : [];
  return [
    ...scrapItems,
    { label: 'New child pane', enabled: !(views.get(id) instanceof PreviewView), items: [
      { label: 'At the right', run: () => newChildPane(id, 'right') },
      { label: 'Below', run: () => newChildPane(id, 'below') },
      '-',
      { label: 'Preview', checked: layout.followers(id).some(f => f.kind === 'preview' && !f.info), run: () => togglePanePreview(id, false) },
      { label: 'Info', checked: layout.followers(id).some(f => f.kind === 'preview' && f.info), run: () => togglePanePreview(id, true) } ] },
    { label: 'New tab', enabled: !(views.get(id) instanceof PreviewView), run: () => newTab(id) },
    ...views.get(id) instanceof PreviewView ? [] : [{ label: 'Rename pane...', run: () => renamePane(id) }],
    { label: 'Hidden panes', enabled: layout.hiddenTops().length > 0, items: hiddenPanesMenu() },
    '-',
    { label: 'Branch', items: [
      { label: 'Detach from parent', enabled: child, run: () => detachPane(id) },
      { label: 'Attach to', enabled: parents.length > 0 && !scrap, items: parents.map(p => ({ label: title(p), swatch: colourOf(p), run: () => attachPane(id, p) })) },
      { label: 'Branch colour', enabled: child, items: Branches.map(b => ({
        label: `Branch ${b + 1}${free.includes(b) ? '' : ' (with a sibling)'}`, swatch: `var(--branch-${b})`, checked: pane.colour === b,
        run: () => setBranchColour(id, b) })) } ] },
    { label: 'Pin', enabled: child || !!scrap, checked: pane.pinned, run: () => togglePin(id) },
    '-',
    { label: 'Show', enabled: pane.kind !== 'preview', items: [['folders', 'Folders'], ['files', 'Files'], ['both', 'Folders and files']]
      .map(([content, label]) => ({ label, checked: (pane.content ?? 'both') === content,
        enabled: !(pane.kind === 'tree' && content === 'files'), run: () => setPaneContent(id, content) }))
      .concat(pane.kind === 'tree' && pane.source === null ? ['-', { label: 'Quick access', checked: pane.quickAccess !== false,
        enabled: settings.quickAccess !== false, run: () => setPaneQuickAccess(id, pane.quickAccess === false) }] : []) },
    { label: 'Shape', enabled: pane.kind !== 'preview' && !scrap, items: [['tree', 'Tree'], ['list', 'One folder']]
      .map(([kind, label]) => ({ label, checked: pane.kind === kind, run: () => setPaneShape(id, kind) })) },
    { label: 'Hidden items', enabled: pane.kind !== 'preview', checked: pane.kind !== 'preview' && showsHidden(id),
      run: () => setPaneHidden(id, !showsHidden(id)) },
    // Its filter set (plan 32 3.7): Manage filters on it, a kept one chosen, switched off and on.
    ...(['tree', 'list', 'scrap'].includes(pane.kind) ? [
      { label: 'Filter...', run: () => openManageFilters(id) },
      { label: 'Filters', items: [
        { label: 'None', checked: !paneFilterSet(id), run: () => setPaneFilter(id, null) },
        ...(filterSets.temp?.lines?.length ? [{ label: '(temp)', checked: !!paneFilterSet(id)?.temp,
          run: () => setPaneFilter(id, { temp: true, lines: filterSets.temp.lines }) }] : []),
        ...filterSets.sets.map(s => ({ label: s.name, key: s.key ?? '', checked: paneFilterSet(id)?.name === s.name,
          run: () => setPaneFilter(id, { name: s.name, lines: s.lines }) })),
        '-', { label: 'Manage filters...', run: () => openManageFilters(id) }] },
      { label: 'Filter on', enabled: !!paneFilterSet(id), checked: !!paneFilterSet(id) && !paneFilterSet(id).off, key: keyText('filters.toggle'),
        run: () => togglePaneFilter(id) }] : []),
    '-',
    // A pane that can float (plan 14 3.1, 3.7): Float, or (floating) Dock, back where it was.
    ...(canFloat(id) ? [pane.floating ? { label: 'Dock', run: () => dockPane(id) } : { label: 'Float', run: () => floatPane(id) }] : []),
    { label: 'Close pane', run: () => closePane(id) },
  ];
}

// A top tree's Quick access area shown or not (plan 23 3.4), from its pane menu.
function setPaneQuickAccess(id, on) {
  layout.pane(id).quickAccess = on ? undefined : false;
  views.get(id)?.quickAccessChanged();
  tellLayout();
}

// The view of a one-folder pane (plan 03 3.1): details (its columns) or icons.
const paneViewOf = view => view === 'icons' || view === 'thumbs' ? view : undefined;
function setPaneView(id, view) {
  const pane = layout.pane(id), v = views.get(id);
  if (!pane || !(v instanceof ListView)) return;
  pane.view = paneViewOf(view);
  v.colhead.hidden = false;   // Imostra: the column bar in every view (plan 10 3.1)
  v.body.scrollTop = 0;
  v.render();
  const i = v.entries.findIndex(x => same(x.id, layout.state(id).focus));
  if (i >= 0) v.scrollTo(i);
  tellLayout();
}

// Hidden items and a filter for one pane (plan 03 3.1): it reads or draws again.
function setPaneHidden(id, on) {
  const pane = layout.pane(id), v = views.get(id);
  if (!pane || !v || v instanceof PreviewView) return;
  pane.hidden = on;
  if (v instanceof TreeView) v.flatten();
  else v.reshow();
  drawHeads();
  tellLayout();
}

// Show (plan 18 3.2): folders, files or both; Files is not for a tree (it needs folders to open).
function setPaneContent(id, content) {
  const pane = layout.pane(id);
  if (!pane || pane.kind === 'preview' || (pane.kind === 'tree' && content === 'files') || pane.content === content) return;
  pane.content = content;
  views.get(id)?.reshow();
  tellLayout();
}

// Shape (plan 18 3.3): a tree or one folder. A new view for the pane, the same id, connections and states; it keeps
// its place: a tree without a parent made one folder shows the folder it focused; one folder made a tree opens the
// tree down to the folder it showed. A tree showing Files shows Folders and files.
function setPaneShape(id, kind) {
  const pane = layout.pane(id), old = views.get(id);
  if (!pane || !old || pane.kind === kind || pane.kind === 'preview') return;
  const s = layout.state(id);
  const shown = old instanceof ListView ? old.location : null;
  if (kind === 'tree' && pane.content === 'files') pane.content = 'both';
  if (kind === 'list' && pane.source === null && s.focus && old.node?.(s.focus)?.folder !== false) {
    s.location = s.focus;
    s.focus = null;
  }
  pane.kind = kind;
  iconUsers.delete(old);
  if (isPaged(old)) {   // its page goes (plan 14 stage 6)
    old.close();
    paneChannels.delete(id);
  }
  const view = makeView(id);
  views.set(id, view);
  renderDock();
  if (view instanceof ListView) view.load(s.location);
  else if (view.folder) view.ready = view.init();
  else view.ready = view.init().then(() => shown ? view.reveal(shown) : s.focus ? view.reveal(s.focus) : view.select(ThisPC));
  drawHeads();
  if (activePane === id) view.body.focus();
  tellLayout();
}

function openPaneMenu(id, e) {
  e.preventDefault();
  activate(id);
  openMenu(e.clientX, e.clientY, paneMenu(id));
}

// A pane brought on screen (its tab shown), made active and given the keyboard.
function showPane(id) {
  if (!docks.visible(id)) {
    docks.show(id);
    renderDock();
  }
  activate(id);
  views.get(id)?.body.focus();
}

// A splitter's drag: the mouse followed until it is let go, over the panes too: their frames answer no mouse meanwhile
// (app.css body.splitting), else the moves and the release went to the frame under the mouse and the splitter stuck to it.
function splitterDrag(move) {
  document.body.classList.add('splitting');
  const up = () => {
    document.body.classList.remove('splitting');
    removeEventListener('mousemove', move);
    removeEventListener('mouseup', up);
  };
  addEventListener('mousemove', move);
  addEventListener('mouseup', up);
}

// The splitter of a side area: dragging it sets the area's size.
function areaSplitter(side) {
  const bar = document.createElement('div');
  bar.className = `splitter ${side === 'left' || side === 'right' ? 'splitter-col' : 'splitter-row'}`;
  bar.addEventListener('mousedown', e => {
    e.preventDefault();
    const across = side === 'left' || side === 'right';
    const start = across ? e.clientX : e.clientY, size = docks.sizes[side];
    const sign = side === 'left' || side === 'top' ? 1 : -1;
    const el = document.querySelector(`.dock-${side}`);
    const move = m => {
      docks.sizes[side] = Math.max(80, size + sign * ((across ? m.clientX : m.clientY) - start));
      el.style[across ? 'width' : 'height'] = `${docks.sizes[side]}px`;
    };
    splitterDrag(move);
  });
  return bar;
}

// The splitter between two nodes of a split: dragging it moves share from one to the other.
function splitSplitter(split, k) {
  const bar = document.createElement('div');
  bar.className = `splitter ${split.dir === 'row' ? 'splitter-col' : 'splitter-row'}`;
  bar.addEventListener('mousedown', e => {
    e.preventDefault();
    const row = split.dir === 'row';
    const before = bar.previousElementSibling, after = bar.nextElementSibling;
    const a = before.getBoundingClientRect(), b = after.getBoundingClientRect();
    const total = row ? a.width + b.width : a.height + b.height;
    const shares = split.shares[k - 1] + split.shares[k];
    const start = row ? e.clientX : e.clientY, first = row ? a.width : a.height;
    const move = m => {
      const size = Math.min(total - 60, Math.max(60, first + (row ? m.clientX : m.clientY) - start));
      split.shares[k - 1] = shares * size / total;
      split.shares[k] = shares - split.shares[k - 1];
      before.style.flexGrow = split.shares[k - 1];
      after.style.flexGrow = split.shares[k];
    };
    splitterDrag(move);
  });
  return bar;
}

async function start(paths, saved) {
  if (saved && restoreLayout(saved, paths[0])) return;
  const tree = newRootPane(paths[0]);
  const list = newChildPane(tree.id, 'right', { area: 'center' });
  await tree.ready;
  list.body.focus();
}

// ---------- The layout kept (plan 12 3.4): told to the host, the window's session in its project (plan 15) ----------

let layoutTimer = 0;
// With each pane's name as its head and tab show it (tabTitle), for the Projects menu (plan 15 3.6).
let runId = '';   // this run of Imostra (AppHost.RunId): kept with the layout, for its scraps (plan 06 3.2)
const windowLayout = () => JSON.parse(JSON.stringify({ panes: layout.toJSON(), docks: docks.toJSON(), active: activePane, run: runId,
  homes: paneHomes, ribbon: rbWin,
  names: Object.fromEntries([...views].map(([id, v]) => [id, v.tabTitle()])) }));
function tellLayout() {
  clearTimeout(layoutTimer);
  layoutTimer = setTimeout(() => post({ op: 'layout', layout: windowLayout() }), 800);
}
// The window closing (MainForm OnFormClosing): the layout as it is now, at once; the window closes when it has it.
function flushLayout() {
  clearTimeout(layoutTimer);
  post({ op: 'layout', layout: windowLayout(), flushed: true });
}

// View > Projects > Save layout as default (plan 15 3.6): this window's panes and docks become defaultLayout in your
// settings.json, the layout a new project starts with.
function saveLayoutAsDefault() {
  const kept = windowLayout();
  for (const p of kept.panes.panes) delete p.histories;   // a new project starts without this window's history
  setSetting('defaultLayout', kept);
  status('The layout of this window is now the default for new projects (Reset layout puts a window back on it).');
}

// The panes, their connections and branch states, and the docks, as they were: a view per pane, each back on what it
// showed (a tree reveals its folder, a list loads its own). A path given on the command line goes to the first tree.
// False (nothing made) when the saved layout has no pane the docks place.
function restoreLayout(saved, path) {
  try {
    const panes = Layout.fromJSON(saved.panes);
    const placed = Docks.fromJSON(saved.docks);
    // Imostra started again since (plan 06 3.2): its scraps in the panes go, a docked one comes back empty.
    if (saved.run !== runId) {
      const after = scrapsAfterRestart([...panes.panes.values()], id => placed.areaOf(id));
      for (const id of after.remove) {
        panes.remove(id);
        placed.remove(id);
      }
      for (const id of after.empty) panes.pane(id).items = [];
    }
    const ids = placed.panes().filter(id => panes.pane(id));
    if (!ids.length) return false;
    Object.assign(layout, { panes: panes.panes, root: panes.root, next: panes.next });
    for (const kind of Object.keys(paneHomes)) delete paneHomes[kind];
    Object.assign(paneHomes, saved.homes ?? (saved.bookmarksHome ? { bookmarks: saved.bookmarksHome } : {}));
    rbWindow(saved.ribbon);   // its tab, height and only when wanted (plan 19 3.2)
    Object.assign(docks, { areas: placed.areas, sizes: placed.sizes });
    for (const id of placed.panes()) if (!layout.pane(id)) docks.remove(id);
    for (const id of [...layout.panes.keys()]) if (!docks.find(id) && !layout.pane(id).away && !layout.pane(id).floating) layout.remove(id);
    // F3's previews (plan 14 3.5) do not come back after a restart; their last place does (paneHomes.f3).
    for (const id of [...layout.panes.keys()]) if (layout.pane(id).fixed && !docks.find(id)) layout.remove(id);
    // The floating panes (plan 14 3.4) float again where they were.
    const floats = [...layout.panes.keys()].filter(id => layout.pane(id).floating);
    for (const id of [...docks.panes(), ...floats]) {
      const view = makeView(id);
      views.set(id, view);
      if ((view instanceof PreviewView || isPaged(view)) && layout.pane(id).floating) view.channel.float(layout.pane(id).floating.bounds);
      if (view instanceof LogView) logPane = view;
      else if (layout.pane(id).fixed) view.show(layout.pane(id).path ?? null);   // an F3 preview docked: its item
      else if (view instanceof PreviewView && !(view instanceof PageView) && layout.pane(id).source === null) {
        if (view instanceof InfoView) infoPane = view;
        else preview = view;
      }
    }
    renderDock();
    let firstTree = path ? null : true;
    for (const [id, view] of views) {
      if (view instanceof TreeView && view.folder) view.ready = view.init();
      else if (view instanceof TreeView) {
        const focus = firstTree === null ? path : layout.state(id).focus;
        firstTree = true;
        view.ready = view.init().then(() => focus ? view.reveal(focus) : view.select(ThisPC));
      } else if (view instanceof ScrapView) view.addIds(layout.pane(id).items ?? []);
      else if (view instanceof ListView) {
        const s = layout.state(id);
        if (s.location) view.load(s.location);
      }
    }
    const active = views.has(saved.active) ? saved.active : docks.panes()[0];
    activate(active);
    drawHeads();
    views.get(active)?.body.focus();
    return true;
  } catch (e) {
    status(`The saved layout could not be used: ${e.message}`, true);
    return false;
  }
}

// The presets (3.5): the window's panes made again, at the folder shown now. default: the root tree and its list;
// dual: the root drives two lists in two colours; columns: a chain of lists, each following the one before (as
// Finder's column view); preview: the default with a preview following the list.
function applyPreset(name) {
  const at = currentFolder();
  if (preview) {
    preview.close();
    preview = null;
  }
  infoPane = null;
  logPane = null;
  for (const v of views.values()) {
    v.el.remove();
    iconUsers.delete(v);
    if (v instanceof PreviewView || isPaged(v)) {   // a pane of a page of its own: its window when it floats, its channel
      if (v !== preview) v.close();
      paneChannels.delete(v.id);
    }
  }
  views.clear();
  Object.assign(layout, new Layout());
  Object.assign(docks, new Docks());
  activePane = null;
  const tree = newRootPane(at);
  const first = newChildPane(tree.id, 'right', { area: 'center' });
  if (name === 'dual') newChildPane(tree.id, 'below', { pane: first.id, side: 'bottom' });
  if (name === 'columns') {
    let last = first;
    for (let k = 0; k < 2; k++) last = newChildPane(last.id, 'right');
  }
  if (name === 'preview') {
    activate(first.id);
    togglePreview();
  }
  // Once the tree is on its folder, each of its children shows it (a child made before that, in another branch than
  // the active one, would stay empty).
  tree.ready.then(() => {
    const focus = layout.state(tree.id).focus;
    for (const f of layout.followers(tree.id)) if (f.kind !== 'preview') {
      activate(f.id);
      const state = layout.state(tree.id);   // the tree's state for that branch: copied before it had a folder
      if (!state.focus) state.focus = focus;
      followParent(f.id);
    }
    activate(first.id);
    drawHeads();
  });
  activate(first.id);
  drawHeads();
  first.body.focus();
  tellLayout();
  status(`Preset ${Presets[name]}: the window's panes made again${at ? `, at ${at}` : ''}.`);
}

// A new root: a tree of folders (3.4, New pane), in the left area (or at `place`), on `path` or else This PC; `top`:
// that folder as its top (Root, plan 26 3.11), focused.
function newRootPane(path, place = { area: 'left' }, top = null) {
  // Its own colour, not one another root is drawn in (a root without one is drawn in the first branch's).
  const drawn = [...layout.panes.values()].filter(p => p.source === null && p.colour === null).map(p => layout.pathColour(p.id));
  const id = layout.add({ kind: 'tree', content: 'folders' });
  layout.pane(id).colour = layout.newColour(drawn);
  defaultFilterFor(id);   // the default for a new root (plan 32 3.5)
  if (top) layout.pane(id).top = top;
  const tree = placeView(makeView(id), place);
  activate(id);
  tree.body.focus();   // the keyboard in it (the arrows, Page Up / Down are the pane's own)
  tree.ready = tree.init().then(() => top ? tree.reveal(top) : path ? tree.reveal(path) : tree.select(ThisPC));
  return tree;
}

// Root in an existing pane without a parent (plan 26 3.11): a tree gets the folder as its top; a list shows ".." from
// now on and goes there.
function setPaneTop(id, folder) {
  const v = views.get(id);
  if (v instanceof TreeView) return v.setTop(folder);
  layout.pane(id).top = true;
  goTo(id, folder);
}

// A new child of a pane (3.4, New child pane; plan 12 3.2): directly at the right of that pane, or below it (`where`),
// or at `place` (the default layout puts the first list in the center); with the settings of the parent's current child;
// it shows what the parent focuses. A tab is New tab, not a child.
function newChildPane(parentId, where = 'right', place = null) {
  const id = layout.add({ source: parentId, ...layout.childSettings(parentId) });
  defaultFilterFor(id);   // the default for a new child (plan 32 3.5)
  const view = placeView(makeView(id), place ?? { pane: parentId, side: where === 'below' ? 'bottom' : 'right' });
  // Its branch active first (a new one starts from a copy of the parent's state), then it shows the parent's focused
  // item when that is a folder (3.3); the other branches' children stay as they are.
  activate(id);
  followParent(id);
  drawHeads();
  return view;
}

// A child shows what its parent focuses, when that is a folder.
function followParent(id) {
  const parentId = layout.pane(id)?.source;
  if (parentId == null) return;
  const focus = layout.state(parentId).focus;
  const parent = views.get(parentId);
  const folder = parent instanceof TreeView || !!parent?.entries?.find(x => same(x.id, focus))?.folder;
  if (focus && folder) apply(layout.follow(parentId, { id: focus, folder: true }).filter(u => u.pane === id));
  // Imostra: a focused file too: a picture's group (media.js, Layout.follow; docs/plans/executed/12-PLAN-accompanying-images.md 3.4).
  else if (focus) apply(layout.follow(parentId, { id: focus, folder: false }).filter(u => u.pane === id));
}

// Closes a pane (3.4): its children get its parent; with none left, New pane makes one.
function closePane(id) {
  const view = views.get(id);
  if (!view) return;
  // Imostra: a pane that asks before it goes (the Edit info pane with changes not saved: media.js EditInfoView).
  if (view.beforeClose && !view.closeAsked) {
    view.closeAsked = true;
    view.beforeClose().then(ok => {
      view.closeAsked = false;
      if (!ok) return;
      view.beforeClose = null;
      closePane(id);
    });
    return;
  }
  // Imostra: the global preview and Info pane keep where they were, for Alt+P / Alt+I (globalPane).
  if (view === preview || view === infoPane) {
    const pane = layout.pane(id);
    paneHomes[view === preview ? 'globalPreview' : 'globalInfo'] = pane.floating
      ? { floating: true, place: pane.floating.place, bounds: pane.floating.bounds }
      : { floating: false, place: docks.placeOf(id) ?? { area: 'right' }, bounds: pane.floatBounds ?? null };
  }
  if (view === preview) preview = null;
  if (view === infoPane) infoPane = null;
  if (view === logPane) {
    logPane = null;
    queueMicrotask(drawLogButton);
  }
  if (OnePanes.has(layout.pane(id)?.kind)) onePaneClosed(id);   // where it was, for when it opens again
  // A pane of a page of its own (a preview too): its Windows preview, its window when it floats, and its channel
  // (plan 14 3.0).
  if (view instanceof PreviewView || isPaged(view)) {
    view.close();
    paneChannels.delete(id);
  }
  view.el.remove();
  views.delete(id);
  iconUsers.delete(view);
  layout.remove(id);
  docks.remove(id);
  renderDock();
  // The keyboard stays in the active pane when another one closed (the preview off with Alt+P); the active one closed
  // (an F3 window with Esc): back to the pane active before it; else the first.
  const kept = activePane !== id && views.has(activePane) ? activePane
    : previousPane !== id && views.has(previousPane) ? previousPane : null;
  activePane = null;
  const next = kept ?? docks.panes().find(p => docks.visible(p) && views.get(p));
  if (next) {
    activate(next);
    views.get(next).body.focus();
  } else status('No panes left: New pane (View > Panes, Ctrl+Alt+Shift+N) makes one.');
  drawHeads();
  ribbonRefresh();
}

// Ctrl+O (Layout.toggle, as Xplorer2's): hides the other child of a parent, shows a hidden one again, or makes a new
// one. A pane hidden goes with the panes below it; each keeps its connection, its state and where it was docked
// (Docks.placeOf), its view goes; it is in Hidden panes (View > Panes, the pane menu, the status bar) until shown.
function togglePane() {
  if (!layout.pane(activePane) || views.get(activePane) instanceof PreviewView) return;
  const r = layout.toggle(activePane);
  if (r.hide) {
    for (const id of r.hide) hidePane(id);
    renderDock();
    drawHeads();
    ribbonRefresh();
    views.get(activePane)?.body.focus();
  } else if (r.show) unhidePane(r.show);
  else {
    const view = newChildPane(r.newChild, 'right', { pane: r.beside, side: 'right' });
    view.body.focus();
  }
}

// The next other child of a pane's parent shown (of the pane itself when it is a root), in the order the children were
// made (`target`, null without one), and all its parent's children but previews (`kids`): Ctrl+Shift+O's, a macro's
// $$other.
function otherChildOf(id) {
  const pane = layout.pane(id), parent = pane.source ?? id;
  const kids = layout.followers(parent, undefined, true).filter(f => f.kind !== 'preview');
  const shown = kids.filter(f => !f.away && views.has(f.id));
  const mine = pane.source !== null ? pane : shown.find(f => f.colour === layout.keyOf(id));
  const at = shown.indexOf(mine);
  return { kids, target: [...shown.slice(at + 1), ...shown.slice(0, Math.max(at, 0))].find(f => f !== mine)?.id ?? null };
}

// ---------- Links and the elevated helper (docs/plans/executed/31-PLAN-elevated-helper-tasks.md) ----------

let clipboardLink = null;   // the clipboard's link source: { kind, path }, or null (the host tells it as it changes)
let helperRunning = false;  // whether the elevated helper runs (the shield on the ribbon)

// Windows' menu for items, asked here (a pane's page sends its request: viewpage.js), as only this page knows the
// other panes for Create link (3.2, 3.5).
function itemMenu(msg) {
  post({ ...msg, imostra: { others: linkPanes(msg.pane ?? activePane) } });
}

// The panes a link can go to from a pane: every pane showing a folder on disk (a list's folder, a tree's focused one)
// but itself and the panes above it; the one Ctrl+Shift+O opens into first.
function linkPanes(id) {
  const above = new Set();
  for (let p = layout.pane(id)?.source; p != null && !above.has(p); p = layout.pane(p)?.source) above.add(p);
  const first = layout.pane(id) ? otherChildOf(id).target : null;
  const out = [];
  for (const [pid, v] of views) {
    if (pid === id || above.has(pid) || !layout.pane(pid) || layout.pane(pid).away) continue;
    const folder = v instanceof ScrapView ? null : v instanceof ListView ? v.location : v instanceof TreeView ? layout.state(pid).focus : null;
    if (!folder || !/^[A-Za-z]:\\|^\\\\/.test(folder)) continue;
    out.push({ id: pid, folder, title: layout.paneTitle(pid, folder) });
  }
  return out.sort((a, b) => (b.id === first) - (a.id === first));
}

// Create link (3.2): a link of a kind to the focused item, to the clipboard, or into another pane (`paneId`; without:
// the one there is, or a menu of them to choose from).
async function createLink(kind, where, paneId, ctx = {}) {
  const item = focusedItem();
  if (!item) return;
  if (where === 'clipboard') {
    const m = await askHost({ op: 'linkSource', set: { kind, path: item.id } });
    if (m.error) return status(m.error, true);
    clipboardLink = m.kind ? { kind: m.kind, path: m.path } : null;
    return statusAction(`${LinkKinds[kind]} to ${nameOfPath(item.id)} on the clipboard: Paste it in a folder.`);
  }
  const panes = linkPanes(activePane);
  const to = paneId ? panes.find(p => p.id === paneId) : panes.length === 1 ? panes[0] : null;
  if (to) return makeLinkTo(kind, item.id, to.folder);
  if (!panes.length) return status('Create link: there is no other pane showing a folder.', true);
  const r = (ctx.el ?? views.get(activePane)?.body ?? document.body).getBoundingClientRect();
  openMenu(r.left, ctx.el ? r.bottom : r.top, panes.map(p => ({ label: p.title, run: () => makeLinkTo(kind, item.id, p.folder) })));
}

const nameOfPath = p => p.replace(/\\+$/, '').split('\\').pop() || p;

// A link made in a folder; a name that is there: another asked ("name (2)" offered), Cancel makes nothing.
async function makeLinkTo(kind, target, folder, name = null) {
  const m = await askHost({ op: 'makeLink', kind, target, folder, name });
  if (m.exists) {
    const other = await askText(`${nameOfPath(m.name.replace(/ \(\d+\)/, ''))} is in ${folder} already: name of the ${LinkKinds[kind].toLowerCase()}`, m.name);
    return other ? makeLinkTo(kind, target, folder, other) : null;
  }
  if (m.error) return status(`${LinkKinds[kind]}: ${m.error}`, true);
  statusAction(`${LinkKinds[kind]} made: ${m.made}`);
}

// Paste <kind> to <item> (3.2): the clipboard's link source made in a folder.
function pasteLinkTitle() {
  return clipboardLink ? `Paste ${LinkKinds[clipboardLink.kind]?.toLowerCase() ?? 'link'} to ${nameOfPath(clipboardLink.path)}` : 'Paste link';
}
async function pasteLink(folder) {
  const m = await askHost({ op: 'linkSource' });
  clipboardLink = m.kind ? { kind: m.kind, path: m.path } : null;
  if (!clipboardLink) return status('Paste link: no link on the clipboard (Create link ... to clipboard puts one there).', true);
  if (!folder) return status('Paste link: no folder to put it in.', true);
  return makeLinkTo(clipboardLink.kind, clipboardLink.path, folder);
}

// Take ownership (3.1): the selected items, everything in the folders too when you say so; the helper does it.
async function takeOwnership() {
  const ids = selectedIds().filter(id => /^[A-Za-z]:\\|^\\\\/.test(id));
  if (!ids.length) return;
  const what = ids.length === 1 ? nameOfPath(ids[0]) : `${ids.length} items`;
  if (!await askYes(`Take ownership of ${what}? You become their owner (Windows asks for administrator rights the first time).`)) return;
  const folders = ids.filter(id => views.get(activePane)?.entries?.find(x => same(x.id, id))?.folder);
  const recursive = folders.length > 0 && await askYes('Also of everything in the folders?');
  status(`Taking ownership of ${what}...`);
  const m = await askHost({ op: 'takeOwnership', ids, recursive });
  if (m.error) return status(`Take ownership: ${m.error}`, true);
  const failed = m.failed ?? [];
  if (failed.length) status(`Take ownership: ${m.done} done, ${failed.length} not: ${failed[0].path}: ${failed[0].error}`, true);
  else statusAction(`Take ownership: ${m.done} done.`);
}

// The shield on the ribbon (3.3): shown while the helper runs; a click ends it.
function showHelper(running) {
  helperRunning = !!running;
  if (typeof drawHelperShield === 'function') drawHelperShield(helperRunning);
  ribbonRefresh();
}

// Ctrl+Shift+O: the folder the active pane focuses opened in the next other child of its parent (of the pane itself
// when it is a root), in the order the children were made; with no other child shown, as Ctrl+O: a hidden one shown
// again, else a new one at its right. The keyboard stays in the active pane.
async function openInOther() {
  const id = activePane, item = focusedItem();
  if (!layout.pane(id) || views.get(id) instanceof PreviewView) return;
  if (!item?.folder) return status('Ctrl+Shift+O: the focused item is no folder.', true);
  const parent = layout.pane(id).source ?? id;
  let { kids, target } = otherChildOf(id);
  if (!target) {
    const hidden = kids.filter(f => f.away).sort((a, b) => b.away.at - a.away.at)[0];
    if (hidden) unhidePane(target = hidden.id);
    else target = newChildPane(parent, 'right', { pane: id, side: 'right' }).id;
  }
  activate(target);
  await goTo(target, item.id);
  activate(id);
  views.get(id)?.body.focus();
}

function hidePane(id) {
  const at = Date.now();
  for (const p of layout.subtree(id).reverse()) {
    const pane = layout.pane(p), view = views.get(p);
    if (pane.away || !view) continue;
    pane.away = { place: docks.placeOf(p) ?? { area: 'center' }, at, title: view.tabTitle() };
    // A pane of a page of its own: its window when it floats, and its channel (its frame goes; one is made when shown
    // again), as when it closes.
    if (view instanceof PreviewView || isPaged(view)) {
      if (view !== preview) view.close();
      paneChannels.delete(p);
    }
    if (view === preview) {
      preview.close();
      preview = null;
    }
    if (view === infoPane) infoPane = null;
    if (view === logPane) {
      logPane = null;
      queueMicrotask(drawLogButton);
    }
    view.el.remove();
    views.delete(p);
    iconUsers.delete(view);
    docks.remove(p);
  }
}

// A hidden pane shown again where it was (beside the pane it was next to, else in its area), with the panes hidden
// with it; each on what it showed, a child on what its parent shows when it is in the branch shown. The keyboard
// stays where it is.
function unhidePane(id) {
  const shown = [];
  for (const p of layout.subtree(id)) {
    const pane = layout.pane(p);
    if (!pane?.away) continue;
    const { place } = pane.away;
    delete pane.away;
    const view = makeView(p);
    if (view instanceof LogView) logPane ??= view;
    else if (view instanceof InfoView && pane.source === null) infoPane ??= view;
    else if (view instanceof PreviewView && !(view instanceof PageView) && !pane.fixed && pane.source === null && !preview) preview = view;
    placeView(view, place.pane != null && docks.find(place.pane) ? place : { area: place.area ?? 'center' });
    shown.push(view);
  }
  for (const view of shown) {
    const s = layout.state(view.id);
    if (view instanceof TreeView) view.ready = view.folder ? view.init() : view.init().then(() => s.focus ? view.reveal(s.focus) : view.select(ThisPC));
    else if (view instanceof PreviewView) view.show(layout.state(layout.pane(view.id).source).focus);
    else if (view instanceof ScrapView) view.addIds(layout.pane(view.id).items ?? []);
    else if (view instanceof ListView && s.location) view.load(s.location);
  }
  followParent(id);
  for (const v of views.values()) v.el.classList.toggle('active', v.id === activePane);
  drawHeads();
  ribbonRefresh();
  views.get(activePane)?.body.focus();
}

// The hidden panes, the last hidden first: a click shows one again.
function hiddenPanesMenu() {
  const tops = layout.hiddenTops();
  if (!tops.length) return [{ label: 'No hidden panes', enabled: false }];
  const titleOf = id => views.get(id)?.tabTitle() ?? layout.pane(id)?.away?.title ?? id;
  return tops.map(p => ({ label: p.source !== null ? `${p.away.title} (child of ${titleOf(p.source)})` : p.away.title, run: () => unhidePane(p.id) }));
}

// On the status bar while panes are hidden: how many; a click opens Hidden panes, upward.
function drawHiddenPanes() {
  const el = $('hidden-panes'), n = layout.hiddenTops().length;
  el.hidden = !n;
  el.textContent = n === 1 ? '1 hidden pane' : `${n} hidden panes`;
}
$('log-button').addEventListener('click', () => toggleLog());
$('hidden-panes').addEventListener('mousedown', e => {
  e.preventDefault();
  const r = $('hidden-panes').getBoundingClientRect();
  openMenu(r.left, r.top, hiddenPanesMenu());
  const el = document.querySelector('.menu');
  if (el) el.style.top = `${Math.max(0, r.top - el.offsetHeight - 2)}px`;
});

// The preview pane (Preview on the ribbon, Alt+P): a child of the active list, or of the first list, at its right.
// The Info pane (Alt+I): everything Windows knows of the item a list focuses; a child of the active list, or of the
// first list, below the preview when there is one, else at the list's right.
function toggleInfo() {
  if (infoPane) return closePane(infoPane.id);
  infoPane = globalPane(true);
}

// The global preview (Alt+P): a pane without a parent, in the right area (below the global Info pane when there is
// one), showing the item the active pane focuses (showGlobal).
function togglePreview() {
  if (preview) return closePane(preview.id);
  preview = globalPane(false);
}

function globalPane(info) {
  const id = layout.add({ kind: 'preview' });
  if (info) layout.pane(id).info = true;
  const other = info ? preview : infoPane;
  // Imostra: back as it was when it was last closed (Close, Alt+P, Alt+I): floating where its window was, or docked at
  // its place; the first time at the right.
  const home = paneHomes[info ? 'globalInfo' : 'globalPreview'];
  const fresh = info ? new InfoView(id) : new PreviewView(id);
  let view;
  if (home?.floating) {
    views.set(id, view = fresh);
    layout.pane(id).floating = { place: home.place ?? { area: 'right' }, bounds: home.bounds ?? null };
    view.channel.float(home.bounds ?? null, null, { beside: true });
    tellLayout();
  } else view = placeView(fresh, home?.place?.pane != null && docks.find(home.place.pane) ? home.place
    : other ? { pane: other.id, side: info ? 'bottom' : 'top' } : { area: home?.place?.area ?? 'right' });
  view.show(activePane && !(views.get(activePane) instanceof PreviewView) ? layout.state(activePane).focus : null);
  drawHeads();
  views.get(activePane)?.body.focus();   // the keyboard stays in the pane that had it
  return view;
}

// F3 (plan 14 3.5): the item the active pane focuses in a new preview, floating in a window of its own beside this
// one (the first time; then as the last one was), the keyboard going to it. It keeps that item: it follows nothing
// (`fixed`), and F3 again opens another, so two items can be compared side by side. Esc in its window closes it.
function floatPreview() {
  const item = activePane && !(views.get(activePane) instanceof PreviewView) ? layout.state(activePane).focus : null;
  if (!item) return status('F3: no item has the focus.', true);
  const id = layout.add({ kind: 'preview' });
  Object.assign(layout.pane(id), { fixed: true, path: item });
  const view = new PreviewView(id);
  views.set(id, view);
  // From a scrap searched for a text (plan 20 3.5): the preview searching it, and reading as far as the search did.
  const search = views.get(activePane) instanceof ScrapView ? layout.pane(activePane).search : null;
  if (search?.text) {
    view.find = { text: search.text, pattern: searchExpression(search.text, search.textMode, search.textWord),
      case: !!search.textCase, word: !!search.textWord, regex: search.textMode === 'regex' };
    view.textKB = search.startOnly === false ? 32 * 1024 : Math.max(settings.previewTextKB ?? 256, search.startKB ?? 0);
  }
  // Where the last one was; an F3 window open there already: the new one at its right.
  const open = [...layout.panes.values()].filter(p => p.fixed && p.id !== id && p.floating?.bounds).map(p => p.floating.bounds);
  let bounds = paneHomes.f3?.bounds ?? open.at(-1) ?? null;
  while (bounds && open.some(b => b[0] === bounds[0] && b[1] === bounds[1])) bounds = [bounds[0] + bounds[2], bounds[1], bounds[2], bounds[3]];
  layout.pane(id).floating = { place: { area: 'right' }, bounds };
  view.channel.float(bounds, null, { beside: true });
  view.show(item);
  drawHeads();
  tellLayout();
}

// A preview or Info pane of one pane (the pane menu's New child pane, the ribbon's Pane preview and Pane info): its
// child at its right, in the branch it shows, following only its focus. A second time: that one closed.
function togglePanePreview(id, info) {
  const pane = layout.pane(id);
  if (!pane || views.get(id) instanceof PreviewView) return;
  const had = layout.followers(id).find(f => f.kind === 'preview' && !!f.info === info);
  if (had) return closePane(had.id);
  const child = layout.add({ source: id, kind: 'preview', colour: layout.followers(id).length ? layout.keyOf(id) : null });
  if (info) layout.pane(child).info = true;
  const view = placeView(info ? new InfoView(child) : new PreviewView(child), { pane: id, side: 'right' });
  view.show(layout.state(id).focus);
  drawHeads();
  views.get(activePane)?.body.focus();   // the keyboard stays in the pane that had it
}
// Ctrl+Alt+arrow keys: the keyboard to the pane at that side of the active one, as they are on screen (docks.js
// paneOnSide); only panes shown (no tab behind another, no hidden pane).
function toSide(side) {
  const rect = id => { const r = views.get(id).el.getBoundingClientRect(); return { id, left: r.left, top: r.top, right: r.right, bottom: r.bottom }; };
  const shown = docks.panes().filter(id => docks.visible(id) && views.get(id));
  if (!shown.includes(activePane)) return;
  focusPane(paneOnSide(rect(activePane), shown.map(rect), side));
}

function cyclePane(step) {
  const order = docks.panes().filter(id => docks.visible(id) && views.get(id));
  const next = order[(order.indexOf(activePane) + step + order.length) % order.length];
  views.get(next)?.body.focus();
}

// ---------- Folders shown are watched (3.8) ----------

// The host is told which folders this window shows (every list's folder, the folders open in a tree, the folders of a
// scrap's entries), once that rests.
let watchTimer = 0, watchedNow = '';
const ScrapWatchMax = 100;   // folders watched for all scraps of a window: a watcher each (chosen, not measured)
function tellWatched() {
  clearTimeout(watchTimer);
  watchTimer = setTimeout(() => {
    const folders = new Set();
    let scrapFolders = 0;
    for (const v of views.values()) {
      if (isPaged(v)) {   // what its page said (viewpage.js watchedHere)
        for (const f of v.watch ?? []) folders.add(f);
        continue;
      }
      if (v instanceof ListView && v.location) folders.add(v.location);
      // A scrap: the folders its entries are in, up to ScrapWatchMax of them (plan 06 3.1); the rest are checked on F5
      // and after Imostra's own file operations.
      if (v instanceof ScrapView) for (const x of v.all) {
        if (scrapFolders >= ScrapWatchMax) break;
        if (!folders.has(folderOf(x.id))) scrapFolders++;
        folders.add(folderOf(x.id));
      }
      if (v instanceof TreeView) {
        if (v.folder && v.root) folders.add(v.root);
        for (const n of v.flat) if (n.expanded && !n.qa && !n.bmGroup) folders.add(n.id);   // not the area's head or folders
      }
    }
    const list = [...folders].sort();
    if (list.join('|') === watchedNow) return;
    watchedNow = list.join('|');
    post({ op: 'watch', folders: list });
  }, 500);
}

// ---------- Imostra: what is not there (docs/plans/executed/07-PLAN-preload.md 3.8) ----------

// The folders found not there (a drive pulled out, a share gone, a folder deleted or moved), by lower-case path without
// a trailing backslash, each with its path as asked. A list pane on one keeps what it showed, striped; in a tree its row
// and the rows of every folder under it are striped. Checked (with every folder above, src/Media/Availability.cs) when
// a drive comes or goes, a listing fails, a picture cannot be read, and every AvailableEvery ms while something is not
// there; what is there again is read again.
const unavailable = new Map();
const AvailableEvery = 10000;   // chosen, not measured
const availableKey = p => p.toLowerCase().replace(/\\+$/, '');
const available = { asking: false, again: false, timer: null };

function isUnavailable(id) {
  if (!unavailable.size || !isDiskPath(id)) return false;
  const k = availableKey(id);
  for (const u of unavailable.keys()) if (k === u || k.startsWith(u + '\\')) return true;
  return false;
}

async function checkAvailable() {
  if (available.asking) return void (available.again = true);
  const paths = new Set(unavailable.values());
  for (const v of views.values()) {
    if (isPaged(v)) continue;   // its page checks it
    if (v instanceof ListView && !(v instanceof ScrapView) && isDiskPath(v.location)) paths.add(v.location);
    if (v instanceof TreeView) for (const n of v.nodes.values()) if (isDiskPath(n.id) && (n.children || n === v.focusNode)) paths.add(n.id);
  }
  if (!paths.size) return;
  available.asking = true;
  let answer = {};
  try { answer = (await askHost({ op: 'available', paths: [...paths] })).available ?? {}; }
  finally { available.asking = false; }
  const back = [];
  for (const [path, there] of Object.entries(answer)) {
    const k = availableKey(path);
    if (!there) unavailable.set(k, path);
    else if (unavailable.delete(k)) back.push(path);
  }
  for (const v of views.values()) {
    if (isPaged(v)) continue;
    if (v instanceof ListView && !(v instanceof ScrapView)) {
      const off = isUnavailable(v.location);
      v.el.classList.toggle('unavailable', off);
      if (!off && back.some(p => same(p, v.location))) v.refresh();   // there again: what is there now
    }
    if (v instanceof TreeView) {
      v.render();
      for (const p of back) for (const n of v.placesOf(p)) if (n.children) v.reread(n, true);
    }
  }
  clearTimeout(available.timer);
  available.timer = unavailable.size ? setTimeout(checkAvailable, AvailableEvery) : null;
  if (available.again) {
    available.again = false;
    checkAvailable();
  }
}

// A folder or place shown changed: the lists showing it put in the items that changed (`ids`, from the folder cache or
// the place cache) where they are, or read it again (no ids: changes lost, or too many), a tree its subfolders.
function folderChanged(folder, ids = null) {
  // Imostra: a pane whose folder is in the one that changed: its folder may have gone (deleted, moved; checkAvailable).
  if ([...views.values()].some(v => !isPaged(v) && v instanceof ListView && v.location && same(parentOf(v.location), folder))) checkAvailable();
  for (const v of views.values()) {
    if (isPaged(v)) continue;   // its page is told (PageEvents)
    if (v instanceof ScrapView) {
      const there = v.all.filter(x => same(folderOf(x.id), folder)).map(x => x.id);
      if (there.length) v.verify(there);
    }
    if (v instanceof ListView && same(v.location, folder)) v.patch(ids);
    if (v instanceof TreeView) {
      if (v.folder && same(v.root, folder)) v.patch(null, ids);
      for (const n of v.placesOf(folder)) if (n.children) v.patch(n, ids);
    }
  }
}

// ---------- The click that brings the window back (setting ignoreActivationClick; as LexPen) ----------

// It only brings the window to the front. While Imostra is not in front, the press that brings it back goes no further:
// its press, release and click are stopped before anything sees them (on the window, in the capture phase). The title
// bar is Windows' own and works at once. A double click to bring the window back: every press, release, click and
// dblclick until Windows' double-click time has passed after the last of them is stopped as well, so it does not act
// as a click or a double click (opening an item); a click after that acts at once. Back by the keys (Alt+Tab) is no
// click.
//
// Whether Imostra is in front is the host's word (MainForm WM_ACTIVATE: the event windowActive; at the start hello's
// inFront), not this page's focus: that goes into a pane's frame (a page of its own) and to Imostra's own floating windows
// too, which is no leaving Imostra. A pane's page is told by its window (tellPagesAway; viewpage.js).
const activation = { away: false, clickBack: 0, eaten: 0, until: 0, double: 500 };
// The keyboard into the window's page with nothing in it focused (the start: the host gives it the keyboard once its
// window is in front, after the layout asked for the active pane, whose page was not there yet): to the active pane, as
// it was when the window was closed (the layout keeps it, per window of a project), so the keys work at once.
if (!PanePage) addEventListener('focus', () => {
  if (!document.activeElement || document.activeElement === document.body) views.get(activePane)?.body.focus();
});
addEventListener('keydown', () => { activation.away = false; activation.until = 0; }, true);
const activationEating = () => performance.now() < activation.until;
// Not in front, with the setting: the page answers no mouse at all, not even hovering (no hover colours, tooltips or
// wheel; app.css body[data-inert]); the click that brings it back still reaches the window (above). A drag from
// another program still lands: while it is over the window, the page answers again.
const setInert = on => document.body.toggleAttribute('data-inert', on && settings.ignoreActivationClick !== false);
// Not on dragenter alone: a drag from another program may reach the page with no dragenter at all (seen with Explorer
// and Outlook); then only its dragover finds the page inert, which, inert, passes it by the panes.
addEventListener('dragenter', () => setInert(false), true);
addEventListener('dragover', () => { if (document.body.hasAttribute('data-inert')) setInert(false); }, true);
addEventListener('dragleave', e => { if (!e.relatedTarget && activation.away) setInert(true); }, true);
// Files dragged where nothing of the page takes them: no drop (the browser would show the file in a window of its own).
addEventListener('dragover', e => {
  if (e.defaultPrevented || !e.dataTransfer?.types.includes('Files')) return;
  e.preventDefault();
  e.dataTransfer.dropEffect = 'none';
});
addEventListener('drop', e => { if (e.dataTransfer?.types.includes('Files')) e.preventDefault(); });
addEventListener('drop', () => setTimeout(() => setInert(activation.away)), true);

// The host's word: in front or not, how it came there (a click from another program: that press only brings it back;
// it may reach this page before this word or after it), whether it went to or came from another window of Imostra's
// own (then it was not away).
function windowActiveCame(m) {
  const now = performance.now();
  if (m.active) {
    activation.away = false;
    activation.clickBack = m.click && !m.own && now - activation.eaten > 1000 ? now : 0;
    setInert(false);
    tellPagesAway(false);
  } else if (!m.own) {
    activation.away = true;
    activation.clickBack = 0;
    setInert(true);
    tellPagesAway(true);
  }
}

addEventListener('pointerdown', e => {
  const now = performance.now();
  const first = activation.away || activation.clickBack > 0 && now - activation.clickBack < 1000;
  activation.away = false;
  activation.clickBack = 0;
  if ((!first && !activationEating()) || settings.ignoreActivationClick === false) return;
  // In the log (Verbose): which press only brought the window back, and why it counted as one.
  logStatus(`A click only brought the window back (${first ? 'Imostra was not in front' : 'within the double-click time after one'}).`, false, 'verbose');
  activation.eaten = now;
  activation.until = now + activation.double;
  e.preventDefault();   // no mousedown, mouseup after it
  e.stopImmediatePropagation();
}, true);
for (const type of ['mousedown', 'mouseup', 'pointerup', 'click', 'dblclick', 'auxclick', 'contextmenu'])
  addEventListener(type, e => {
    if (!activationEating()) return;
    e.preventDefault();
    e.stopImmediatePropagation();
    if (type === 'pointerup') activation.until = performance.now() + activation.double;   // a next press may follow
  }, true);

// With the settings ignoreRootPaneActivationClick (a pane without a parent, normally a tree) and
// ignoreChildPaneActivationClick (a pane following another, normally a list; a tab too): a press in the body of such a
// pane that is not the active one only makes it the active pane (the keyboard to it); it selects, opens or presses
// nothing there, a double click included (stopped as above). Its head (title, menu, close) acts at once. Nor does the
// mouse light anything in such a pane (no hover colours or tooltips; app.css body[data-pane-inert-root],
// [data-pane-inert-child]): only its body itself answers the mouse, so it still scrolls and the press still lands.
// Only a folder pane (a tree, a list, a scrap): a press in any other pane (the preview, the log, a Manage pane) acts at
// once, as its first press always did.
const ignoresFirstClick = id => !!document.querySelector(`.pane[data-pane="${id}"]:is(.tree, .list)`)
  && !!(layout.pane(id)?.source != null ? settings.ignoreChildPaneActivationClick : settings.ignoreRootPaneActivationClick);
const setPaneInert = (on = true) => {
  document.body.toggleAttribute('data-pane-inert-root', on && !!settings.ignoreRootPaneActivationClick);
  document.body.toggleAttribute('data-pane-inert-child', on && !!settings.ignoreChildPaneActivationClick);
};
// A drag answers in every pane (a drop on a folder row of a pane that is not active).
addEventListener('dragenter', () => setPaneInert(false), true);
addEventListener('dragleave', e => { if (!e.relatedTarget) setPaneInert(); }, true);
addEventListener('drop', () => setPaneInert(), true);
addEventListener('dragend', () => setPaneInert(), true);
addEventListener('pointerdown', e => {
  if (e.button !== 0) return;
  const el = e.target.closest?.('.pane[data-pane]');
  const id = el?.dataset.pane;
  if (!id || id === activePane || !e.target.closest('.body') || !views.has(id) || !ignoresFirstClick(id)) return;
  activation.until = performance.now() + activation.double;
  e.preventDefault();
  e.stopImmediatePropagation();
  views.get(id).body.focus();
  // Active even when its body had the keyboard already (no focus event then): in a pane's page its window is told, as
  // the press stopped here would have told it (viewpage.js).
  if (PanePage) toWindow({ kind: 'activate' });
  else activate(id);
}, true);

// ---------- Between panes (3.6), and back and forward per pane (plan 17) ----------

// The pane chain of the active branch: the root above the active pane, then down the active branch from there (each
// pane's first child of the colour it shows), previews left out. Its key: the root's child it goes through (each tab,
// each branch of the root, has its own history), or the root itself.
function branchChain(id) {
  let top = id;
  while (layout.pane(top)?.source != null) top = layout.pane(top).source;
  const chain = [top];
  for (let p = top; ;) {
    const next = layout.followers(p, layout.keyOf(p)).find(f => f.kind !== 'preview');
    if (!next) break;
    chain.push(next.id);
    p = next.id;
  }
  return { key: chain[1] ?? chain[0], chain };
}

// Back and forward per pane (docs/plans/executed/17-PLAN-history-per-pane.md): once things rest, every pane's state goes into
// its own history (Layout.record): what it showed, whatever made it change, also following its parent.
let recordTimer = 0;

function recordStep() {
  tellLayout();
  clearTimeout(recordTimer);
  recordTimer = setTimeout(() => {
    for (const id of layout.panes.keys()) if (views.get(id)) layout.record(id);
    tellLayout();
    ribbonRefresh();
  }, 400);
}

const canGo = step => activePane !== null && !!layout.pane(activePane) && layout.canGo(activePane, step);

// One step back or forward from the active pane: the pane whose history it is (itself, or the parent it follows, up)
// goes there; its children follow it as on any change.
function goHistory(step) {
  if (!canGo(step)) return;
  const id = layout.go(activePane, step);
  views.get(id)?.restore(true);
  recordStep();
  ribbonRefresh();
}

// To the parent, to the child in the active branch, to the next branch of the parent (the keys of 3.6).
function focusPane(id) {
  if (id && views.get(id)) views.get(id).body.focus();
}

// Along the active pane's branch (Tab, Shift+Tab): from its root down through the children of the branch shown, round.
function alongBranch(step) {
  const { chain } = branchChain(activePane);
  if (chain.length < 2) return;
  focusPane(chain[(chain.indexOf(activePane) + step + chain.length) % chain.length]);
}

function nextBranch() {
  const pane = layout.pane(activePane);
  if (!pane) return;
  const parent = pane.source ?? activePane;
  const colours = [...new Set(layout.followers(parent).map(f => f.colour))];
  if (colours.length < 2) return;
  const next = colours[(colours.indexOf(layout.keyOf(parent)) + 1) % colours.length];
  focusPane(layout.followers(parent, next)[0].id);
}

// ---------- Detach, attach, branch colour, pin (plan 12 3.2; plan 03 3.4) ----------

// A child stops following: a root on what it shows; a list then opens folders in itself.
function detachPane(id) {
  if (!layout.detach(id)) return;
  activePane = null;
  activate(id);
  drawHeads();
  ribbonRefresh();
}

// A pane follows another from now on, and shows what that one focuses when it is a folder.
function attachPane(id, target) {
  if (id === target) return;
  if (views.get(id) instanceof ScrapView) return status('A scrap follows no other pane.', true);
  if (!layout.attach(id, target)) return status('That would connect the pane to itself, through its children.', true);
  activePane = null;
  activate(id);
  const focus = layout.state(target).focus;
  const parent = views.get(target);
  if (focus && (parent instanceof TreeView || parent.entries?.find(x => same(x.id, focus))?.folder))
    apply(layout.follow(target, { id: focus, folder: true }));
  drawHeads();
  ribbonRefresh();
}

// Another branch colour for a child: a free one, a branch of its own; a sibling's, it joins that branch.
function setBranchColour(id, colour) {
  const pane = layout.pane(id);
  if (!pane?.source) return;
  apply(layout.setColour(id, colour));
  views.get(pane.source)?.restore();
  drawHeads();
  ribbonRefresh();
}

// A child stops following its parent; a scrap (never a child) is kept after a restart (plan 06 3.2).
function togglePin(id) {
  const pane = layout.pane(id);
  if (pane?.kind === 'scrap') {
    pane.pinned = !pane.pinned;
    drawHeads();
    return ribbonRefresh();
  }
  if (!pane?.source) return;
  pane.pinned = !pane.pinned;
  // Unpinned: it catches up with what its parent focuses.
  const focus = layout.state(pane.source).focus;
  if (!pane.pinned && focus) apply(layout.follow(pane.source, { id: focus, folder: !!views.get(pane.source)?.node?.(focus) || !!views.get(pane.source)?.entries?.find(x => same(x.id, focus))?.folder }).filter(u => u.pane === id));
  drawHeads();
  ribbonRefresh();
}

// The connector in a child's head (or any head): dragged onto another pane, this pane becomes its child.
function dragConnector(id, e) {
  e.preventDefault();
  e.stopPropagation();
  const paneAt = m => document.elementFromPoint(m.clientX, m.clientY)?.closest('.pane')?.dataset.pane ?? null;
  let over = null;
  const mark = to => {
    if (over) views.get(over)?.el.classList.remove('drop-target');
    over = to && to !== id ? to : null;
    if (over) views.get(over)?.el.classList.add('drop-target');
  };
  const move = m => mark(paneAt(m));
  const up = m => {
    removeEventListener('mousemove', move);
    removeEventListener('mouseup', up);
    const target = paneAt(m);
    mark(null);
    document.body.classList.remove('connecting');
    if (target && target !== id) attachPane(id, target);
  };
  document.body.classList.add('connecting');
  addEventListener('mousemove', move);
  addEventListener('mouseup', up);
}

// ---------- What the actions act on (actions.js) ----------

const activeView = () => views.get(activePane) ?? null;

// The ids selected in the active pane: a list's selection, a tree's (its focused item when nothing is selected).
function selectedIds() {
  const v = activeView();
  if (v instanceof ListView || v instanceof TreeView) return v.ids();
  return [];
}

function focusedItem() {
  const v = activeView(), focus = v && layout.state(v.id).focus;
  if (v instanceof ListView) return v.entries.find(x => same(x.id, focus)) ?? null;
  if (v instanceof TreeView && focus) return { id: focus, folder: true };
  return null;
}

// The tree that shows a pane's folders: the pane itself when it is a tree, else its parent when that is one.
function treeFor(paneId) {
  const v = views.get(paneId);
  if (v instanceof TreeView) return v;
  const parent = views.get(layout.pane(paneId)?.source);
  return parent instanceof TreeView ? parent : null;
}

// Open, the switch (actions.js): a folder is open when its tree has it expanded.
function folderOpen(item) {
  return !!item?.folder && !!treeFor(activePane)?.place(item.id)?.expanded;
}

async function toggleFolder(item) {
  if (!item?.folder) return;
  const tree = treeFor(activePane);
  if (!tree) return execute(activePane, item);   // no tree to open it in: as a double-click
  await tree.toggleOpen(item, tree.id !== activePane);
  ribbonRefresh();
}

// The children of a pane follow its focus at once (not after followDelay; a pane's page: in its window, viewpage.js).
function followNow(id, item) {
  apply(layout.focus(id, item));
}

// An entry as a macro's item (docs/plans/executed/34-PLAN-macros.md 3.2; macrolang.js): its path, name and extension and their
// parts (a folder: its name whole, no extension), its size in bytes (a folder's when counted), the rest as the columns
// show them.
function macroItemOf(x) {
  const parts = macroPathParts(x.id);
  const size = x.folder ? folderSizeOf(x)?.size : x.size;
  const shown = id => { try { return columnText(x, id) ?? ''; } catch { return ''; } };
  return { pathNameExt: x.id, ...parts, ...(x.folder ? { name: parts.nameExt, ext: '' } : {}), size: Number.isFinite(size) ? String(size) : '',
    modified: shown('modified'), created: shown('created'), accessed: shown('accessed'), attributes: shown('attributes'),
    type: shown('type'), target: shown('target') };
}

// The folder new things go into: the list's folder, the tree's focused folder; only folders on disk.
function currentFolder() {
  const v = activeView();
  const folder = v instanceof ListView ? v.location : v instanceof TreeView ? layout.state(v.id).focus : null;
  return folder && /^[A-Za-z]:\\|^\\\\/.test(folder) ? folder : null;
}

// Explorer's Rename chosen in its menu: the focused item renamed in place (menuDone).
function renameFocusedHere() { startRename(activeView(), layout.state(activePane).focus); }

function nameOf(id) {
  for (const v of views.values()) {
    const x = v.entries?.find(e => e.id === id) ?? v.node?.(id);
    if (x) return x.name;
  }
  return id;
}

// A setting changed here: kept in your settings.json (the host writes it and tells every window), shown at once.
function setSetting(name, value) {
  const before = { ...settings };
  settings[name] = value;
  post({ op: 'setSetting', name, value });
  settingsChanged(before);
}

// What follows a change of settings, here, in the settings window or in settings.json by hand.
function settingsChanged(before) {
  applyTheme();
  if (before.showHidden !== settings.showHidden) {
    for (const v of views.values()) if (layout.pane(v.id)?.hidden === undefined && !isPaged(v)) if (v instanceof TreeView) v.flatten(); else v.refresh();
  } else if (before.treeExpanders !== settings.treeExpanders || before.showExtensions !== settings.showExtensions
    || before.sizeFormat !== settings.sizeFormat || before.dateFormat !== settings.dateFormat) {
    for (const v of views.values()) if ((v instanceof TreeView || v instanceof ListView) && !isPaged(v)) v.render();
  }
  // The previews show their dates so too (they got the format with the look, applyTheme).
  if (before.dateFormat !== settings.dateFormat) for (const v of views.values()) if (v instanceof PreviewView && !(v instanceof PageView)) v.refresh();
  if (before.foldersFirst !== settings.foldersFirst || before.foldersFirstByName !== settings.foldersFirstByName)
    for (const v of views.values()) if ((v instanceof TreeView || v instanceof ListView) && !isPaged(v)) v.sortEntries();
  // Folder sizes counted by themselves switched on (plan 37 3.2): the lists here count theirs now.
  if (settings.folderSizesAuto && !before.folderSizesAuto)
    for (const v of views.values()) if (v instanceof ListView && !isPaged(v) && v.location) v.countSizes(true);
  if (before.quickAccess !== settings.quickAccess) for (const v of views.values()) if (v instanceof TreeView && !isPaged(v)) v.quickAccessChanged();
  if (before.ribbonGroupNames !== settings.ribbonGroupNames || before.ribbonLabelWidth !== settings.ribbonLabelWidth) renderRibbon();
  ribbonRefresh();
}

// The settings' and the themes' problems in the status line.
function settingsProblems(m) {
  const problems = [...m.settings.problems, ...m.themes.problems];
  if (problems.length) status(problems.join(' '), true);
}


// The mouse's back and forward buttons (plan 17 3.3): Back and Forward on the pane under the mouse, which becomes the
// active one, not the browser's own (the page has no history to go to). A press in a pane's page comes here from there
// (viewpage.js: its action, its pane activated); one in this page while another program has the focus (the page inert,
// app.js setInert: the panes' frames get no press) finds its pane by the point.
for (const type of ['mousedown', 'mouseup', 'auxclick'])
  document.addEventListener(type, e => {
    if (e.button !== 3 && e.button !== 4) return;
    e.preventDefault();
    e.stopPropagation();
    if (type !== 'mouseup') return;
    const under = PanePage ? null : paneAt(e.clientX, e.clientY);
    if (under && under !== activePane) activate(under);
    runAction(e.button === 3 ? 'history.back' : 'history.forward');
  }, true);

// The pane shown at a point of this page (docked: its element there), or null.
function paneAt(x, y) {
  for (const v of views.values()) {
    if (!v.el?.isConnected || !v.el.offsetParent) continue;   // floating, or in a tab not shown
    const r = v.el.getBoundingClientRect();
    if (x >= r.left && x < r.right && y >= r.top && y < r.bottom) return v.id;
  }
  return null;
}

// ---------- File operations (their lines: the log, logOp) ----------

// Every list read again after something changed files (a file operation `op`, a verb of Explorer's menu): its
// selection and focus kept, what the operation put there selected (ListView.reread).
function reloadLists(op = null) {
  for (const v of views.values()) if (v instanceof ListView && !isPaged(v) && v.location) v.message ? v.load(v.location) : v.reread(op);
}

// ---------- Events ----------

const events = {
  hello(m) {
    settings = m.settings.values;
    systemDate = m.settings.systemDate ?? '';
    themes = m.themes.themes;
    applyTheme();
    setPaneInert();
    setKeys(m.keys);
    setRibbon(m.ribbon);
    version = m.version + (m.commit ? ` (${m.commit})` : '');
    if (m.doubleClickTime > 0) activation.double = m.doubleClickTime;
    if (m.inFront) windowActiveCame({ active: true });   // started in front: not away
    setBars(m.bars);
    setColumnSets(m.columnSets);
    post({ op: 'drives' });
    for (const o of m.ops) logOp(o);
    settingsProblems(m);
    showProject(m.project);
    showProfile(m.profile);
    runId = m.run;
    searches = m.searches;
    renames = m.renames ?? renames;
    filterSetsCame(m.filters);
    bookmarksCame(m.bookmarks);
    if (typeof macrosCame === 'function') macrosCame(m.macros);   // the window's page (macros.js)
    clipboardLink = m.linkSource ?? null;   // plan 31
    showHelper(m.helper);
    start(m.paths, m.layout);
  },
  // Bars changed in a window (plan 10 3.3), and the drives there are now (3.2).
  bars(m) { setBars(m.bars); },
  // In front or not (MainForm WM_ACTIVATE): whether a press only brings the window back.
  windowActive(m) { windowActiveCame(m); },
  flushLayout() { flushLayout(); },
  barsFailed(m) { status(`The bars could not be written: ${m.error}`, true); },
  // The ribbon changed in a window (plan 19 3.5): this one draws it again (ribbon.js setRibbon).
  ribbon(m) { setRibbon(m.ribbon); },
  ribbonFailed(m) { status(`The ribbon could not be written: ${m.error}`, true); },
  drives(m) { setDrives(m.drives); },
  // Columns (plan 11): the sets changed, Windows' properties for columns, the Git status and property values asked.
  columnSets(m) { setColumnSets(m.columnSets); },
  columnsFailed(m) { status(`The column sets could not be written: ${m.error}`, true); },
  propList(m) { propListCame(m.list); },
  git(m) { columnReply(m); },
  // A pane's filter worked out by the host (plan 36 3.4, 3.7).
  filterResults(m) { columnReply(m); },
  // Folder sizes known or gone in the host (plan 37).
  folderSizes(m) { folderSizesCame(m); },
  filterHolds(m) { columnReply(m); },
  // Folders whose filter answers went in the host (a change in them or under them): the trees here ask again.
  filterStale(m) {
    for (const v of views.values()) if (v instanceof TreeView && !isPaged(v)) v.filterGone(m.folders ?? []);
  },
  props(m) { columnReply(m); },
  // The window's project renamed, or the window moved to another (plan 15 3.6).
  project(m) { showProject(m.project); },
  // A pane chosen in the Projects menu (plan 15 3.6): the focus to it, its tab shown.
  focusPane(m) { if (views.has(m.pane)) focusPane(m.pane); },
  projectList(m) { projectListCame(m.list); },
  // The window's profile renamed or its password changed; the Profiles menu's list (plan 41 3.5).
  profile(m) { showProfile(m.profile); },
  profileList(m) { profileListCame(m.list); },
  profiles(m) { paneOfKind('profiles')?.fromHost(m); },   // for a Manage profiles pane in it
  // The Settings and Manage projects panes (plan 14 3.7): the host's answer to one, and what it tells them unasked.
  paneHost(m) { views.get(m.pane)?.fromHost?.(m.msg); },
  projects(m) { paneOfKind('projects')?.fromHost(m); },
  cacheInfo(m) { paneOfKind('settings')?.fromHost(m); },
  // The folder cache reading from disk or a share: the disk icon at the right of the status line.
  diskReading(m) { $('disk').hidden = !m.on; },
  // Settings or themes changed (the settings window, a file edited by hand): every window is told.
  settings(m) {
    const before = settings;
    settings = m.settings.values;
    systemDate = m.settings.systemDate ?? '';
    themes = m.themes.themes;
    settingsChanged(before);
    setPaneInert();
    settingsProblems(m);
    paneOfKind('settings')?.fromHost(m);
    paneOfKind('projects')?.fromHost(m);
    paneOfKind('profiles')?.fromHost(m);
    logPane?.render();   // its lines as logDetail says
  },
  open(m) {
    const tree = views.get(layout.root);
    if (m.paths[0] && tree instanceof TreeView) tree.reveal(m.paths[0]);
  },
  listing(m) {
    const l = listeners.get(m.channel);
    if (!l || l.req !== m.req) return;
    l.got += m.entries.length;
    l.onPart(m.entries);
    showProgress();
  },
  listCount(m) {
    const l = listeners.get(m.channel);
    if (!l || l.req !== m.req) return;
    l.total = m.count;
    l.cached = !!m.cached;   // from the folder cache: no progress bar (plan 24 3.9)
    showProgress();
  },
  listed(m) {
    const l = listeners.get(m.channel);
    if (!l || l.req !== m.req) return;   // an answer for a location left already
    listeners.delete(m.channel);
    l.onDone(m);
    // Imostra: from the folder cache, which does not look at the drive: whether it is there (checkAvailable).
    if (l.cached && isDiskPath(m.location)) checkAvailable();
    showProgress();
  },
  described(m) {
    described.get(m.req)?.(m.entries);
    described.delete(m.req);
  },
  icons(m) {
    for (const [i, url] of Object.entries(m.icons)) if (url) icons.set(`${m.size ?? 16}:${i}`, url);
    for (const v of iconUsers) v.render();
  },
  ownIcons(m) {
    for (const v of views.values()) {
      if (!(v instanceof ListView) || isPaged(v)) continue;
      const byId = new Map(v.entries.map(x => [x.id, x]));
      for (const [id, icon] of Object.entries(m.icons)) if (byId.has(id) && icon >= 0) byId.get(id).icon = icon;
      v.render();
    }
  },
  menuDone(m) {
    window.__spike.events.push({ menuDone: m.verb ?? null, error: m.error ?? null });
    if (m.error) status(m.error, true);
    // Explorer's Rename: in place, in the pane's own page when it has one (the window asks the menu: itemMenu).
    else if (m.verb === 'rename') isPaged(activeView()) ? activeView().channel.send({ kind: 'global', key: 'renameFocused', fn: 'renameFocusedHere', args: [] }) : renameFocusedHere()
    else if (m.verb) setTimeout(() => {
      reloadLists();
      for (const v of scrapViews()) v.verify(v.ids());   // a scrap's own items, deleted from Explorer's menu
    }, 300);
  },
  // Plan 31: an action of the Imostra submenu chosen; the clipboard's link source; whether the elevated helper runs.
  runAction(m) { runAction(m.name, m.params ?? []); },
  linkSource(m) { clipboardLink = m.kind ? { kind: m.kind, path: m.path } : null; ribbonRefresh(); },
  helper(m) { showHelper(m.running); },
  menuTexts(m) { window.__spike.events.push({ menuTexts: m.texts, error: m.error }); },
  verbDone(m) { window.__spike.events.push({ verbDone: m.ok, error: m.error }); setTimeout(reloadLists, 300); },
  executeFailed(m) { status(m.error, true); },
  folderChanged(m) { folderChanged(m.folder, m.ids ?? null); },
  // Imostra: a drive came or went (then This PC read again in the trees), a picture was not there (src/Media/Availability.cs).
  async checkAvailable(m) {
    await checkAvailable();   // first: a drive gone that the tree is open on stays in This PC (TreeView.put)
    if (m.drives) for (const v of views.values()) if (v instanceof TreeView && !isPaged(v)) for (const n of v.placesOf(ThisPC)) if (n.children) v.reread(n, true);
  },
  clipboardDone(m) { if (m.error) status(m.error, true); },
  settingFailed(m) { status(`settings.json: ${m.error}`, true); },
  dragDone(m) {
    window.__spike.events.push({ dragDone: m.effect, error: m.error, source: m.source });
    qaDragging = null;
    if (m.error) status(m.error, true);
    else if (m.effect === 2) reloadLists();
  },
  dropped(m) {
    window.__spike.events.push({ dropped: m.count, types: m.types });
    if (!m.count) status(`Nothing to copy came with the drop (${m.types.join(', ')})`, true);
  },
  fileOp(m) {
    logOp(m.op);
    if (!m.op.finished) return;
    showFree(true);     // the status line's free space after it (bars.js)
    fileOpDone(m.op);   // a new item renamed (rename.js)
    reloadLists(m.op);
    // A scrap's entries follow what moved and drop what was deleted (plan 06 3.1).
    for (const v of scrapViews()) {
      if (isPaged(v)) continue;   // its page is told (PageEvents)
      if (m.op.moved?.length) v.follow(m.op.moved);
      if (m.op.ids?.length) v.verify(v.all.map(x => x.id).filter(id => m.op.ids.some(o => same(o, id))));
    }
  },
  // Thumbnails made (docs/plans/executed/22-PLAN-thumbnails.md 3.1).
  thumbs(m) { thumbsCame(m); },
  // A search for a scrap (plan 06 3.4): what it found so far, and its end.
  found(m) { views.get(m.channel)?.add?.(m.entries); },
  searched(m) { views.get(m.channel)?.searched?.(m); },
  entries(m) { columnReply(m); },
  searches(m) { searches = m.searches; },
  // The kept filter sets changed (plan 32 3.4): panes using one follow it, its keys bound again.
  filters(m) { filterSetsCame(m.filters); },
  // The macros changed in a window (plan 34 3.5).
  macros(m) { macrosCame(m.macros); },
  // The bookmarks changed (in any window; plan 26 3.1); Edit asked from Windows' menu (3.8); answers to plain questions.
  bookmarks(m) { bookmarksCame(m); },
  bookmarkEdit(m) { editBookmark(m.id); },
  // A floating pane (plan 14 3.2): its page's messages; its window closed by its own close button (the pane closed);
  // moved or sized (kept with the layout); got the focus (its pane the active one).
  fromPane(m) { paneChannels.get(m.pane)?.receive(m.msg, 'float'); },
  paneClosed(m) { if (views.has(m.pane)) closePane(m.pane); },
  paneBounds(m) {
    const pane = layout.pane(m.pane);
    if (!pane?.floating) return;
    pane.floating.bounds = m.bounds;
    if (pane.fixed) paneHomes.f3 = { bounds: m.bounds };   // the next F3 opens as this one is now (plan 14 3.5)
    tellLayout();
  },
  paneWindowFocus(m) { if (m.active && views.has(m.pane)) activate(m.pane); },
  // A floating pane's window dragged over this window (plan 14 3.1): the place it would dock lit as for a head's drag;
  // let go there, it docks there.
  paneDragMove(m) { floatDrag(m, false); },
  paneDragEnd(m) { floatDrag(m, true); },
  answer(m) { columnReply(m); },
  renames(m) { renames = m.renames; },
  previewShown(m) {
    window.__spike.events.push({ previewShown: m.path, handler: m.handler, error: m.error });
    // The preview it was asked for (another file meanwhile: nothing).
    const v = views.get(m.pane);
    if (v instanceof PreviewView && !(v instanceof InfoView) && same(m.path, v.path)) {
      v.native = !!m.handler && !m.error;   // Windows' own window over the pane (previewCoverCheck)
      v.viewers = m.viewers ?? [];
      v.viewer = m.viewer ?? null;
      if (m.own) v.showOwn(m.own);
      else if (m.error && v.viewers.length) v.showNative(`${v.viewers.find(x => x.id === v.viewer)?.name ?? 'The viewer'} cannot show this file: ${m.error}.`);
      else if (m.error) v.message('This item cannot be previewed.');
      else v.showNative();
      ribbonRefresh();
    }
    // Another file shown while covered: its window came up over the dialog; a picture of it instead.
    if (previewCover.on && m.handler && !m.error) post({ op: 'previewSnapshot' });
    previewCoverCheck();
  },
  // A lister plugin's helper went while it showed the file (plan 33 3.2): said so, under the bar to choose another.
  previewStopped(m) {
    const v = views.get(m.pane);
    if (!(v instanceof PreviewView) || !same(m.path, v.path)) return;
    v.native = false;
    v.showNative(m.text);
    previewCoverCheck();
  },
  // Esc in a native viewer (a plugin's window, a preview handler that did not use it): the preview closes, docked or
  // floating.
  previewEscape(m) {
    window.__spike.events.push({ previewEscape: m.pane });
    if (views.get(m.pane) instanceof PreviewView) closePane(m.pane);
  },
  // The picture of Windows' preview while a dialog or menu is over it (previewCoverCheck).
  previewSnapshot(m) {
    const v = views.get(m.pane);
    if (!previewCover.on || !m.url || !v) return;
    const img = Object.assign(document.createElement('img'), { className: 'preview-cover', src: m.url });
    previewCover.imgs.push(img);
    v.body.append(img);
  },
};

host.addEventListener('message', e => {
  events[e.data.event]?.(e.data);
  if (!PanePage) sendPagedEvent(e.data);   // the panes' pages too (pagedviews.js)
});
// The focus in another window: the active pane's ring and head dimmed (app.css), as LexPen's.
addEventListener('blur', () => document.body.toggleAttribute('data-focus-away', true));
addEventListener('focus', () => document.body.toggleAttribute('data-focus-away', false));
darkQuery.addEventListener('change', applyTheme);
if (!PanePage) post({ op: 'ready' });   // a pane's page says it is (viewpage.js)
