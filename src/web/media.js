'use strict';
// Imostra's own part of the main page (docs/plans/01-PLAN-foundation.md 3.5, 3.6, 3.12), registered from outside the
// frame (3.4): it wraps a few of the frame's functions instead of editing them.
// - A list shows folders and only the files Imostra can show (the host's list, from the codecs present).
// - A RAW with a JPEG or PNG of the same name is shown once, as that one, with a RAW mark; it goes along with copy,
//   cut, drag and delete (rename: the frame's renameCompanions).
// - The folders pane is a tree of names; a child pane shows files and (optionally) folders, in Grid thumbnails; a
//   video carries a mark with its duration.
// - Enter or a double click on a picture or video: full screen.

// ---------- The types (3.5) ----------

// Until the host's list comes: the common ones, so a folder shown at start is not empty for a moment.
let mediaTypes = Object.fromEntries([
  ...['.jpg', '.jpeg', '.jpe', '.jfif', '.png', '.gif', '.bmp', '.tif', '.tiff', '.webp', '.heic', '.heif', '.avif', '.ico', '.jxr', '.wdp']
    .map(e => [e, 'image']),
  ...['.mp4', '.m4v', '.mov', '.avi', '.wmv', '.mkv', '.webm', '.mpg', '.mpeg', '.mts', '.m2ts', '.vob', '.3gp'].map(e => [e, 'video']),
]);
let mediaTypesKnown = false;
// The extensions whose Show is off in the file types list (docs/plans/executed/23-PLAN-open-from-explorer.md 3.3): a group of files
// (a picture's files of one name, a burst) is shown when any of its pictures or videos has an extension not in it; then
// all its files come along as before. The kinds above (grouping, stacks) never change by it.
let mediaHidden = new Set();
// An own extension Imostra finds the kind of by itself (`auto`, 3.2): the host asked once per extension.
const kindsAsked = new Set();

const extOf = name => { const i = name.lastIndexOf('.'); return i > 0 ? name.slice(i).toLowerCase() : ''; };
const stemOf = name => { const i = name.lastIndexOf('.'); return (i > 0 ? name.slice(0, i) : name).toLowerCase(); };
const mediaKind = name => mediaTypes[extOf(name)] ?? null;
// An entry's kind: a media server's item has no extension in its name, the host says what it is (`mediaKind`,
// docs/plans/executed/22-PLAN-media-server.md 3.1).
const itemKind = x => x?.mediaKind ?? mediaKind(x?.name ?? '');
// The kind full screen gets: played (a video, music) or shown (a picture).
const screenKind = x => ({ video: 'video', audio: 'audio' })[itemKind(x)] ?? 'image';

// ---------- The list's filter, and its stacks (3.5; docs/plans/executed/26-PLAN-grouping-sets.md) ----------

// The grouping sets (groupings.json, src/Media/Groupings.cs) as the host gave them; until they come, the shipped
// default's groupings, so a folder shown at start is grouped as it will be.
let groupingSets = { sets: [{ name: 'Standard', shipped: true, groupings: [
  { name: 'RAW with its JPEG', lines: [{ join: 'and', test: 'name' }, { join: 'and', test: 'extensions', text: 'raw .jpg .jpeg .jpe .png' }],
    choices: [{ kind: 'extensions', weight: 1, list: '.jpg .jpeg .jpe .png' }] },
  { name: 'Bursts', lines: [{ join: 'and', test: 'burst' }], choices: [] }] }], default: 'Standard' };
const groupingSetNamed = name => groupingSets.sets.find(s => s.name.toLowerCase() === String(name ?? '').toLowerCase()) ?? null;
// A pane's set (3.5): the one it names, none when it names none (''), else the default.
function paneGroupingSet(id) {
  const name = layout.pane(id)?.grouping;
  if (name === '') return null;
  return groupingSetNamed(name) ?? groupingSetNamed(groupingSets.default) ?? null;
}

// The stacks of a list: the pictures behind each face; the RAW one goes with for its mark; the files shown as part of
// one hidden.
function mediaPairs(view) {
  // A scrap holds files of several folders: a name is one in its folder (docs/plans/executed/05-PLAN-frame-trim.md 3.4).
  const scrap = view instanceof ScrapView;
  const keyOf = x => (scrap ? folderOf(x.id).toLowerCase() + '|' : '') + stemOf(x.name);
  const media = [], byName = new Map();
  for (const x of view.all) {
    if (x.folder || x.up) continue;
    (byName.get(keyOf(x)) ?? byName.set(keyOf(x), []).get(keyOf(x))).push(x);
    // A media server's item is named by its title, without the extension: grouped as its kind's file (plan 22 3.4).
    if (x.server && x.ext && !mediaKind(x.name)) media.push({ ...x, name: x.name + x.ext });
    else if (mediaKind(x.name)) media.push(x);
  }
  // The stacks the pane's grouping set makes (docs/plans/executed/26-PLAN-grouping-sets.md 3.6): a burst as the host found it,
  // the main pictures' values as the host gave them (3.4).
  const set = paneGroupingSet(view.id);
  const burstAt = new Map();
  // By rule (a Same burst line's, groupings.js groupingBurstRule): its bursts as the host told them.
  for (const [rule, found] of view.mediaBursts ?? new Map())
    found.forEach((b, n) => b.forEach((id, at) => burstAt.set(`${rule}|${id.toLowerCase()}`, { n, at })));
  const opts = {
    kindOf: mediaKind, keyOf, burstOf: (id, rule) => burstAt.get(`${rule}|${id.toLowerCase()}`) ?? null, bursts: showsBursts(view.id),
    valuesOf: ids => groupValuesOf(view, ids),
  };
  const made = groupingStacks(set, media, opts);
  // The pictures the host tells the bursts among (3.9): not those behind a main picture of an earlier grouping.
  view.mediaBurstPictures = opts.bursts && groupingSetHasBursts(set) ? groupingBurstPictures(set, media, opts).map(x => x.id) : null;
  const hidden = new Set(), pairOf = new Map(), stacks = new Map(), bursts = new Map(), kinds = new Map();
  for (const st of made) {
    for (const id of st.behind) hidden.add(id);
    stacks.set(st.face, st.behind);
    kinds.set(st.face, st.grouping);
    if (st.shots) bursts.set(st.face, st.shots);
    // The RAW mark: the first RAW behind a face that is no RAW.
    const raw = mediaKind(st.face) !== 'raw' && st.behind.find(id => mediaKind(id) === 'raw');
    if (raw) pairOf.set(st.face, raw);
  }
  view.mediaPairs = pairOf;
  // Its sidecars (.xmp and other files of its names that are no pictures): a mark on it, and they go along (plan 12
  // 3.7): those of every file it stands for.
  const sidecars = new Map(), byId = new Map(media.map(x => [x.id, x]));
  for (const x of media) {
    if (hidden.has(x.id)) continue;
    const others = [x.id, ...(stacks.get(x.id) ?? [])].flatMap(id => (byName.get(keyOf(byId.get(id) ?? x)) ?? []).filter(y => !mediaKind(y.name)).map(y => y.id));
    if (others.length) sidecars.set(x.id, [...new Set(others)]);
  }
  view.mediaStacks = stacks;
  view.mediaStackGrouping = kinds;
  view.mediaSidecars = sidecars;
  view.mediaBurstTops = bursts;
  // The names (keys) of the groups with a picture or video whose extension is shown (docs/plans/executed/23-PLAN-open-from-explorer.md 3.3).
  view.mediaKeyOf = keyOf;
  view.mediaShownKeys = !mediaHidden.size ? null
    : new Set([...byName.entries()].filter(([, files]) => files.some(x => mediaKind(x.name) && !mediaHidden.has(extOf(x.name)))).map(([k]) => k));
  return hidden;
}

// ---------- A scrap's groups in part (docs/plans/executed/05-PLAN-frame-trim.md 3.4) ----------

// An item of a scrap whose group (the files of its folder with its name before the extension) has files that are not
// in the scrap gets a mark; its hint says how many, as the others stay as they are when it is renamed, moved or
// deleted. The host counts each group's files off the window's thread; asked again when the scrap's items change or a
// folder of theirs changes (events.folderChanged).
function askGroupCounts(view) {
  const ids = view.all.filter(x => !x.folder && !x.up).map(x => x.id);
  const key = ids.join('|').toLowerCase();
  if (view.groupCountsKey === key) return;
  view.groupCountsKey = key;
  if (!ids.length) return (view.groupCounts = new Map());
  askHost({ op: 'groupCounts', ids }).then(m => {
    if (view.groupCountsKey !== key) return;
    view.groupCounts = new Map(Object.entries(m.counts ?? {}).map(([id, n]) => [id.toLowerCase(), n]));
    view.render();
  });
}

// A shown item of a scrap whose group is there only in part: [its files in the scrap, its files in all, its name
// without the extension]; null when the whole group is in the scrap, or not known yet.
const groupKeyOf = x => folderOf(x.id).toLowerCase() + '|' + stemOf(x.name);
function partialGroup(view, x) {
  if (!(view instanceof ScrapView) || x.folder || x.up || !view.groupCounts) return null;
  const total = view.groupCounts.get(x.id.toLowerCase());
  if (!total) return null;
  const key = groupKeyOf(x);
  const here = view.all.filter(y => !y.folder && !y.up && groupKeyOf(y) === key).length;
  return here < total ? [here, total, x.name.replace(/\.[^.]*$/, '')] : null;
}
const partialHint = ([here, total, stem]) => `${here} of ${total} files of ${stem}; the others stay as they are`;

// The mark in a row (Details and the other views of rows): after the name, as the thumbnails have it in their marks.
const frameRenderRows = ListView.prototype.render;
ListView.prototype.render = function (...args) {
  const result = frameRenderRows.apply(this, args);
  if (this instanceof ScrapView && this.groupCounts && !this.thumbsView?.())
    for (const row of this.rows?.children ?? []) {
      const x = this.entries[+row.dataset.index], part = x && partialGroup(this, x);
      if (!part) continue;
      row.querySelector(':scope > .cell')?.append(Object.assign(document.createElement('span'),
        { className: 'row-mark partial', textContent: `${part[0]}/${part[1]}`, title: partialHint(part) }));
    }
  return result;
};

// ---------- Bursts (docs/plans/executed/12-PLAN-accompanying-images.md 3.2, 3.6) ----------

// Bursts as one stack in a pane: when its grouping set has a Same burst grouping on (docs/plans/executed/26-PLAN-grouping-sets.md
// 6.5; there is no switch of its own any more).
const showsBursts = id => groupingSetHasBursts(paneGroupingSet(id));
// The host tells which of the pane's pictures are bursts (from their date taken, camera and size, read in the
// background), once per rule of the pane's set's Same burst lines; asked again when its pictures or the rules change;
// the pane shown again with them.
function askBursts(view, ids) {
  const rules = groupingBurstRules(paneGroupingSet(view.id));
  const key = JSON.stringify([ids, rules]);
  if (view.burstsKey === key) return;
  view.burstsKey = key;
  Promise.all(rules.map(rule => askHost({ op: 'bursts', ids, ...rule }).then(m => [groupingBurstKey(rule), m.bursts ?? []]))).then(found => {
    if (view.burstsKey !== key) return;
    view.mediaBursts = new Map(found);
    if (showsBursts(view.id)) view.searchChanged();
  });
}
// The main pictures' values (docs/plans/executed/26-PLAN-grouping-sets.md 3.3, 3.4): per stack the host scores its members for
// best quality, similarity, most pixels and least compression, from what the media store has or makes; asked once per
// stack, the pane made again when they come.
const groupValues = new Map();
function groupValuesOf(view, ids) {
  const key = ids.map(id => id.toLowerCase()).sort().join('|');
  const got = groupValues.get(key);
  if (got !== undefined) return got === 'asked' ? null : got;
  groupValues.set(key, 'asked');
  askHost({ op: 'groupValues', ids }).then(m => {
    groupValues.set(key, m.values ?? {});
    if (views.get(view.id) === view) view.searchChanged();
  });
  return null;
}


// All files (docs/plans/executed/32-PLAN-all-files.md): the pane's own choice, off unless set; kept with the pane in the layout.
const paneAllFiles = id => !!layout.pane(id)?.allFiles;
function setPaneAllFiles(id, on) {
  const pane = layout.pane(id), v = views.get(id);
  if (!pane || !(v instanceof ListView)) return;
  pane.allFiles = on || undefined;
  v.searchChanged();   // filtered again from what it read, the folder not read again
  tellLayout();
}

const framePasses = ListView.prototype.passes;
ListView.prototype.passes = function () {
  const frame = framePasses.call(this);
  // A scrap is a pane of pictures too (docs/plans/executed/05-PLAN-frame-trim.md 3.4): its stacks made of its own items only.
  if (this instanceof ScrapView) askGroupCounts(this);
  if (isGroupLocation(this.location)) {                  // a picture's group: every file of it, sidecars and the RAW too (plan 12 3.5)
    this.mediaPairs = this.mediaStacks = this.mediaSidecars = null;
    return frame;
  }
  const hidden = mediaPairs(this);
  // Its pictures not behind a main picture of a grouping before the bursts (not what the bursts hide: the question
  // stays the same).
  if (this.mediaBurstPictures) askBursts(this, this.mediaBurstPictures);
  // An own extension whose kind is not known yet: the host finds it from the first file of it (docs/plans/executed/23-PLAN-open-from-explorer.md 3.2).
  for (const x of this.all) {
    if (x.folder || x.up || mediaKind(x.name) !== 'auto' || kindsAsked.has(extOf(x.name))) continue;
    kindsAsked.add(extOf(x.name));
    post({ op: 'findKind', path: x.id });
  }
  // A media server's items: all of them, whatever they are (plan 22 3.1), but for those behind a stack's face.
  // All files (docs/plans/executed/32-PLAN-all-files.md): every file, also one Imostra cannot show or whose type the file types
  // list hides, but for those behind a stack's face (they are in its stack).
  if (paneAllFiles(this.id)) return x => frame(x) && (x.up || x.folder || !hidden.has(x.id));
  return x => frame(x) && (x.up || x.folder || (x.server ? !hidden.has(x.id) : !!mediaKind(x.name) && !hidden.has(x.id) && typeShown(this, x)));
};

// Whether an item stands in a list by the file types list (docs/plans/executed/23-PLAN-open-from-explorer.md 3.3): its group has a
// picture or video whose extension is shown (its own name's files, or a burst's shots behind it).
function typeShown(view, x) {
  if (!view.mediaShownKeys) return true;
  if (view.mediaShownKeys.has(view.mediaKeyOf(x))) return true;
  return (view.mediaStacks?.get(x.id) ?? []).some(id => mediaKind(id) && !mediaHidden.has(extOf(id)));
}

// A face come after a file it stands for (a listing in parts, a JPEG after its RAW): the file shown meanwhile goes.
const frameTake = ListView.prototype.take;
ListView.prototype.take = function (entries, reset) {
  frameTake.call(this, entries, reset);
  if (isGroupLocation(this.location)) return;
  const behind = [...(this.mediaStacks?.values() ?? [])].flat(), shownIds = new Set(this.entries.map(x => x.id));
  if (behind.some(id => shownIds.has(id))) this.searchChanged();
};

// ---------- A picture's group in a child pane (docs/plans/executed/12-PLAN-accompanying-images.md) ----------

// A group's location: the host lists the picture's same-name files (src/Media/Groups.cs).
const isGroupLocation = location => typeof location === 'string' && /^(group|burst):/i.test(location);
// `group:<picture>|<set>` or `burst:<picture>|<set>` (docs/plans/executed/26-PLAN-grouping-sets.md 3.9): the stack the pane's
// set makes of the picture, the host making it the same way; burst: with the pane's bursts as one stack. No set
// named (a location kept from before): the picture's files of its name.
const groupPicture = location => { const rest = location.slice(location.indexOf(':') + 1), bar = rest.indexOf('|'); return bar < 0 ? rest : rest.slice(0, bar); };
const groupSetPart = location => { const bar = location.indexOf('|'); return bar < 0 ? '' : location.slice(bar); };
const stackLocation = (paneId, picture) => `${showsBursts(paneId) ? 'burst' : 'group'}:${picture}|${paneGroupingSet(paneId)?.name ?? ''}`;

// A list child of a pane of pictures follows a focused picture too, not only a folder: its group (3.4); as a child of a
// folders tree follows the tree. The frame's rule moves a list follower for a focused folder only.
const frameFollow = Layout.prototype.follow;
Layout.prototype.follow = function (id, item) {
  const updates = frameFollow.call(this, id, item);
  if (!item || item.folder || !item.id || this.pane(id)?.kind !== 'list' || isGroupLocation(this.state(id).location)) return updates;
  if (!['image', 'raw', 'video'].includes(mediaKind(item.id.split('\\').pop()))) return updates;
  for (const f of this.followers(id, this.keyOf(id))) {
    if (f.pinned || f.kind !== 'list') continue;
    // A pane showing bursts as one stack: the focused picture's whole burst (the host finds it; alone, its group).
    const location = stackLocation(id, item.id), s = this.state(f.id);
    if ((s.location ?? '').toLowerCase() === location.toLowerCase()) continue;
    Object.assign(s, { location, focus: item.id, selection: [], focusAt: null });
    updates.push({ pane: f.id, location });
  }
  return updates;
};

// ---------- The panes' shapes (3.6) ----------

// Imostra's panes have fixed shapes, where Foldex lets each pane choose: the folders pane (a pane without a parent) is
// always a tree of folders by their names alone, no other column and no header; a child pane is always one folder,
// its files and, unless switched off, its folders, in Grid thumbnails until another view is chosen. Applied to every
// pane as its view is made, so a layout kept from before follows them too.
const NameOnly = () => ({ columns: [{ id: 'name', width: 22, fit: 'both' }], sort: [] });
function paneRules(pane) {
  if (!pane) return;
  if (pane.kind === 'tree' && pane.source !== null) pane.kind = 'list';
  if (pane.kind === 'tree') {
    pane.content = 'folders';
    const c = pane.columns?.columns;
    if (!(c?.length === 1 && c[0].id === 'name')) pane.columns = NameOnly();
  } else if (pane.kind === 'list') {
    pane.content = pane.content === 'files' ? 'files' : 'both';
    if (pane.view === undefined) {
      pane.view = 'thumbs';
      pane.thumbLayout ??= 'grid-cut';
    }
  }
}

const frameMakeView = makeView;
makeView = function (id) {
  paneRules(layout.pane(id));
  const v = frameMakeView(id);
  if (v instanceof TreeView && v.colhead) v.colhead.hidden = true;   // a stand-in for a pane in its own page has none
  return v;
};

// The preview and Info follow the child panes only: the folders pane holds nothing but folders, so while it is active
// they keep what the last child pane showed. A preview or Info pane of the folders pane itself is not offered.
const isFoldersPane = id => !!id && layout.pane(id)?.source === null && layout.pane(id)?.kind === 'tree';
let lastPreviewed = null;   // the item a child pane last had the preview show
const frameShowGlobal = showGlobal;
showGlobal = function (id) {
  if (isFoldersPane(activePane)) return;
  lastPreviewed = id;
  return frameShowGlobal(id);
};
const frameGlobalPane = globalPane;
globalPane = function (info) {
  const view = frameGlobalPane(info);
  if (isFoldersPane(activePane)) view.show(lastPreviewed);
  return view;
};
addEventListener('DOMContentLoaded', () => {
  for (const name of ['preview.pane', 'info.pane']) {
    const def = actions.get(name);
    if (!def) continue;
    const enabled = def.enabled;
    def.enabled = params => !isFoldersPane(activePane) && (!enabled || enabled(params));
  }
  // Enter (or Open) in the folders pane goes to the pane of images it feeds (execute, below): marked here, in the page
  // whose keys ran it (the folders pane's own page hands execute on to the window's page).
  const exec = actions.get('item.execute');
  if (exec) {
    const run = exec.run;
    exec.run = (params, ctx) => isFoldersPane(activePane) && focusedItem()
      ? execute(activePane, { ...focusedItem(), enterChild: true }) : run(params, ctx);
  }
  // Views only for a pane of images itself, not for the folders pane (the frame would go to the pane following it).
  const views_ = actions.get('view.menu');
  if (views_) {
    const { enabled, dropDown, run } = views_;
    const ok = () => isFolderList(activePane) && enabled();
    views_.enabled = ok;
    views_.dropDown = () => ok() ? dropDown() : [];
    views_.run = (params, ctx) => ok() ? run(params, ctx) : undefined;
  }
});

// Details chosen is kept as such (the frame keeps it as no view, which the rules above would make Grid again).
const frameSetPaneView = setPaneView;
setPaneView = function (id, view) {
  frameSetPaneView(id, view);
  const pane = layout.pane(id);
  if (pane && view === 'details' && pane.view === undefined) {
    pane.view = 'details';
    tellLayout();
  }
};

// The pane menu: no Shape; Show becomes Folders on or off for a child, and for the folders pane only Quick access.
const framePaneMenu = paneMenu;
paneMenu = function (id) {
  const pane = layout.pane(id);
  return framePaneMenu(id).flatMap(item => {
    if (item?.label === 'Shape') return [];
    // The folders pane: New child pane without Preview and Info (see showGlobal above).
    if (item?.label === 'New child pane' && isFoldersPane(id))
      return [{ ...item, items: item.items.filter(x => x?.label !== 'Preview' && x?.label !== 'Info').filter((x, i, a) => !(x === '-' && (i === a.length - 1))) }];
    if (item?.label !== 'Show') return [item];
    if (pane.kind === 'tree') return item.items.filter(x => x?.label === 'Quick access');
    if (pane.kind !== 'list') return [];
    return [{ label: 'Show folders', checked: pane.content !== 'files', run: () => setPaneContent(id, pane.content === 'files' ? 'both' : 'files') },
      // Its grouping set (docs/plans/executed/26-PLAN-grouping-sets.md 3.5).
      ...isFolderList(id) && !isGroupLocation(layout.state(id)?.location) ? [{ label: 'Grouping', items: groupingMenu(id) }] : []];
  });
};

// ---------- Marks on thumbnails (3.6) ----------

// The icons at a picture's lower right (plan 10 3.3), drawn in its text colour.
const PinIcon = '<svg viewBox="0 0 16 16" width="12" height="12"><path fill="currentColor" d="M8 1a4.5 4.5 0 0 0-4.5 4.5C3.5 9 8 15 8 15s4.5-6 4.5-9.5A4.5 4.5 0 0 0 8 1zm0 6.2A1.7 1.7 0 1 1 8 3.8a1.7 1.7 0 0 1 0 3.4z"/></svg>';
const TitleIcon = '<svg viewBox="0 0 16 16" width="12" height="12"><path fill="currentColor" d="M2.5 2h11v3h-1.6V3.6H8.8v9.3h1.8V14.5H5.4v-1.6h1.8V3.6H4.1V5H2.5z"/></svg>';
const PageIcon = '<svg viewBox="0 0 16 16" width="12" height="12"><path fill="currentColor" d="M3 1h6.5L13 4.5V15H3zm6 1v3h3zM5 7.2h6v1.2H5zm0 2.4h6v1.2H5zm0 2.4h4v1.2H5z" fill-rule="evenodd"/></svg>';
const PenIcon = '<svg viewBox="0 0 16 16" width="12" height="12"><path fill="currentColor" d="M11.3 1.6a1.5 1.5 0 0 1 2.1 0l1 1a1.5 1.5 0 0 1 0 2.1L5.6 13.5 1.8 14.5l1-3.8z"/></svg>';
const StackOffset = 7;   // px the second sheet of a stack shows at the lower right [chosen, not measured]

const frameRenderThumbs = ListView.prototype.renderThumbs;
ListView.prototype.renderThumbs = function () {
  frameRenderThumbs.call(this);
  const icons = thumbIcons(), ask = new Map();   // property -> items to ask it for
  const want = (x, name) => { if (propsToAsk(x, [name])) (ask.get(name) ?? ask.set(name, []).get(name)).push(x); };
  for (const el of this.rows.querySelectorAll('.thumb')) {
    const x = this.entries[+el.dataset.index];
    if (!x || x.folder) continue;
    // A picture shown for more than one file (a JPEG with its RAW): drawn as a stack of two, the second sheet at its
    // lower right, in room taken from the picture (the cell clips anything outside it).
    if (this.mediaStacks?.has(x.id)) {
      const pic = el.querySelector('.thumb-pic');
      el.classList.add('stacked');
      for (const side of ['width', 'height']) pic.style[side] = `${Math.max(8, parseFloat(pic.style[side]) - StackOffset)}px`;
    }
    const marks = [];
    // Not read yet: no thumbnail so far (the store has not seen it, or it is being read).
    if (icons.includes('unread') && el.classList.contains('no-image') && mediaKind(x.name)) marks.push(['unread', '...', 'Not read yet']);
    if (icons.includes('rating')) {
      const r = x.props?.['System.Rating']?.[1];
      if (r == null) want(x, 'System.Rating');
      else if (r > 0) marks.push(['rating', Star.repeat(stars(r)), `Rated ${stars(r)} of 5`]);
    }
    const part = partialGroup(this, x);   // a scrap holding its group in part (docs/plans/executed/05-PLAN-frame-trim.md 3.4)
    if (part) marks.push(['partial', `${part[0]}/${part[1]}`, partialHint(part)]);
    if (this.mediaBurstTops?.has(x.id)) marks.push(['burst', `${this.mediaBurstTops.get(x.id)} shots`, `A burst of ${this.mediaBurstTops.get(x.id)} shots`]);
    if (icons.includes('raw') && this.mediaPairs?.has(x.id)) marks.push(['raw', 'RAW', `With its RAW: ${this.mediaPairs.get(x.id).split('\\').pop()}`]);
    if (icons.includes('video') && itemKind(x) === 'video') {
      const d = columnText(x, 'System.Media.Duration');
      if (!d) want(x, 'System.Media.Duration');
      marks.push(['video', d ? shortDuration(d) : 'Video', 'A video']);
    }
    // At the lower right (plan 10 3.3): a pin for a GPS location, a pen for a description (its comments), a T for a
    // title, a page for a sidecar (plan 12 3.6); whatever the columns.
    const right = [];
    // The frame asks only the latitude for its GPS mark; the pin needs both, and their N/S, E/W for its hint.
    if (icons.includes('gps')) for (const n of GpsProps) if (x.props?.[n] === undefined) want(x, n);
    if (icons.includes('gps') && hasGps(x)) right.push(['gps', PinIcon, gpsText(x) ? `A GPS location: ${gpsText(x)}` : 'A GPS location']);
    if (icons.includes('desc')) {
      const d = x.props?.['System.Comment'];
      if (d === undefined) want(x, 'System.Comment');
      else if (d?.[0]) right.push(['desc', PenIcon, `A description: ${d[0]}`]);
    }
    if (icons.includes('title')) {
      const t = x.props?.['System.Title'];
      if (t === undefined) want(x, 'System.Title');
      else if (t?.[0]) right.push(['title', TitleIcon, `A title: ${t[0]}`]);
    }
    if (icons.includes('sidecar') && this.mediaSidecars?.has(x.id))
      right.push(['sidecar', PageIcon, `A sidecar: ${this.mediaSidecars.get(x.id).map(id => id.split('\\').pop()).join(', ')}`]);
    if (right.length) {
      const bar = Object.assign(document.createElement('div'), { className: 'thumb-icons' });
      for (const [cls, svg, title] of right) {
        const span = Object.assign(document.createElement('span'), { className: `thumb-icon-mark ${cls}`, title });
        span.innerHTML = svg;
        bar.append(span);
      }
      el.querySelector('.thumb-pic').append(bar);
    }
    if (!marks.length) continue;
    const pic = el.querySelector('.thumb-pic');
    let bar = pic.querySelector('.thumb-marks');
    if (!bar) pic.append(bar = Object.assign(document.createElement('div'), { className: 'thumb-marks' }));
    for (const [cls, text, title] of marks) bar.append(Object.assign(document.createElement('span'), { className: `thumb-mark ${cls}`, textContent: text, title }));
  }
  for (const [name, items] of ask) this.askProps(items, [name]).then(() => this.render());
};

// Windows' rating (1 to 99) as stars, as Explorer shows it; the star by its code, the file stays ASCII.
const Star = String.fromCharCode(0x2605);
const stars = r => r >= 88 ? 5 : r >= 63 ? 4 : r >= 38 ? 3 : r >= 13 ? 2 : 1;

// "00:01:05" as 1:05, "01:02:03" as 1:02:03.
function shortDuration(d) {
  const parts = d.split(':').map(Number);
  if (parts.some(isNaN)) return d;
  while (parts.length > 2 && parts[0] === 0) parts.shift();
  return parts.map((p, i) => (i ? String(p).padStart(2, '0') : String(p))).join(':');
}

// ---------- A RAW along with its JPEG (3.5) ----------

// Copy, cut, drag out and delete of a picture take the rest of its stack too: its RAW behind it, its sidecars (plan 12
// 3.7). Not in a group's pane: every file is there on its own, and one acted on alone is acted on alone.
const PairOps = new Set(['clipboard', 'dragOut', 'fileOp']);
const framePost = post;
post = function (msg) {
  if (PairOps.has(msg?.op) && Array.isArray(msg.ids)) {
    const v = activeView(), stacks = v?.mediaStacks, sidecars = v?.mediaSidecars;
    if ((stacks?.size || sidecars?.size) && !isGroupLocation(v.location)) {
      // A delete of a stack's front picture only (deleteStack, docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.5): the
      // pictures behind it stay, and so do the sidecars of a name one of them still has.
      const frontOnly = msg.op === 'fileOp' && msg.frontOnly;
      const stem = id => id.slice(0, id.length - extOf(id).length).toLowerCase();
      const own = id => (sidecars?.get(id) ?? []).filter(s => stem(s) === stem(id) && !(stacks?.get(id) ?? []).some(m => stem(m) === stem(id)));
      const more = msg.ids.flatMap(id => frontOnly && stacks?.get(id)?.length ? own(id) : [...(stacks?.get(id) ?? []), ...(sidecars?.get(id) ?? [])]);
      if (more.length) msg = { ...msg, ids: [...msg.ids, ...more.filter(id => !msg.ids.includes(id))] };
    }
  }
  return framePost(msg);
};

// What Delete takes of the stacks among `ids` (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.5; actions.js deleteItems):
// { frontOnly, asked }, or null when the question was cancelled. The setting deleteStack: the front picture only (the
// default), the whole stack, or asked once for all of them; `asked`: that question was the confirmation too.
async function deleteStackChoice(ids, permanent) {
  const v = activeView();
  const any = !isGroupLocation(v?.location) && ids.some(id => v?.mediaStacks?.get(id)?.length);
  if (!any) return { frontOnly: false, asked: false };
  const how = settings.deleteStack ?? 'frontOnly';
  if (how !== 'ask') return { frontOnly: how !== 'wholeStack', asked: false };
  const m = await askHost({ op: 'choose',
    text: permanent ? 'Delete permanently the front picture only, or the whole stack? This cannot be undone.'
      : 'Move the front picture only, or the whole stack, to the Recycle Bin?',
    lines: ids.length > 1 ? [`${ids.length} items are selected; this goes for every stack among them.`] : [],
    buttons: [['front', 'Front picture only'], ['whole', 'Whole stack'], [null, 'Cancel']] });
  activeView()?.body.focus();
  return m.choice ? { frontOnly: m.choice === 'front', asked: true } : null;
}

// ---------- Renaming a stack (docs/plans/executed/12-PLAN-accompanying-images.md 3.10) ----------

// The files a stack stands for: the picture, the pictures behind it (its RAW, a burst's other shots and theirs), its
// sidecars; a picture that is no stack: itself.
const stackFiles = (v, id) => [id, ...(v.mediaStacks?.get(id) ?? []), ...(v.mediaSidecars?.get(id) ?? [])];
// The counter's number per item in the Rename dialog: one per shot, the files of one name sharing it.
function shotIndexes(entries) {
  const stems = new Map();
  return entries.map(x => {
    const key = x.id.slice(0, x.id.length - extOf(x.name).length).toLowerCase();
    if (!stems.has(key)) stems.set(key, stems.size);
    return stems.get(key);
  });
}
// The pane as the Rename dialog takes it, with every file of the folder as an item (a RAW behind its JPEG is in none
// of its rows), the counter per shot.
const renameView = v => Object.create(v, { entries: { value: v.all }, renameIndexes: { value: shotIndexes } });

addEventListener('DOMContentLoaded', () => {
  const def = actions.get('item.rename');
  if (!def) return;
  const run = def.run;
  def.run = (params, ctx) => {
    const v = activeView();
    if (!(v instanceof ListView)) return run(params, ctx);
    const ids = selectedIds();
    // A group's pane: each file alone, no companions (renamed in place below: companionsOf).
    if (isGroupLocation(v.location)) return ids.length > 1 ? openRenameMany(v, ids, false) : run(params, ctx);
    // A scrap: several items without a stack in the dialog with the companions option off (docs/plans/executed/05-PLAN-frame-trim.md 3.4).
    if (v instanceof ScrapView && ids.length > 1 && !ids.some(id => v.mediaStacks?.has(id))) return openRenameMany(v, ids, false);
    // A stack among them: the dialog with all its files and the other items; else as the frame does.
    if (!ids.some(id => v.mediaStacks?.has(id))) return run(params, ctx);
    const all = [...new Set(ids.flatMap(id => stackFiles(v, id)).map(id => id.toLowerCase()))];
    // A scrap: exactly its items, no same-name file of the disk along (docs/plans/executed/05-PLAN-frame-trim.md 3.4).
    return openRenameMany(renameView(v), v.all.filter(x => all.includes(x.id.toLowerCase())).map(x => x.id), v instanceof ScrapView ? false : null);
  };
  // F2 in a group's pane: the file alone, whatever the companions setting (rename.js).
  const frameCompanions = companionsOf;
  companionsOf = (view, item) => isGroupLocation(view?.location) || view instanceof ScrapView ? [] : frameCompanions(view, item);
});

// ---------- DVDs (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.5, 3.6) ----------

// A folder or disc image holding VIDEO_TS\VIDEO_TS.IFO is a DVD, one holding BDMV\index.bdmv a Blu-ray (3.11; played
// the same way, `isDvd` true for both): the host says which, for the folders in view after the listing (nothing waits
// on it), and for one double-clicked before it is known. Kept for the session.
const dvdKnown = new Map();   // id in lower case -> true, false, or the promise of the answer
const blurays = new Set();   // ids in lower case of the discs that are Blu-rays
const isDvd = x => x?.folder && dvdKnown.get(x.id.toLowerCase()) === true;
function askDvds(view, items) {
  const ids = items.filter(x => x.folder && !x.up && !x.server && isDiskPath(x.id) && !dvdKnown.has(x.id.toLowerCase())).map(x => x.id);
  if (!ids.length) return Promise.resolve();
  const asked = askHost({ op: 'dvds', ids }).then(m => {
    for (const id of m.bluray ?? []) blurays.add(id.toLowerCase());
    const found = new Set((m.dvds ?? []).map(id => id.toLowerCase()));
    for (const id of ids) dvdKnown.set(id.toLowerCase(), found.has(id.toLowerCase()));
    for (const x of view.entries ?? []) if (found.has(x.id.toLowerCase())) x.dvd = true;
    if (found.size && views.get(view.id) === view) { view.thumbsAsked = null; view.render(); }
  });
  for (const id of ids) dvdKnown.set(id.toLowerCase(), asked);
  return asked;
}

// Open as folder: the focused DVD walked into, in any pane.
if (typeof action === 'function') action('dvd.openAsFolder', { title: 'Open as folder', group: 'items',
  hint: "the focused DVD's files (VIDEO_TS), as a folder's, instead of playing it",
  enabled: () => !!activePane && !!layout.state(activePane)?.focus, run: () => goTo(activePane, layout.state(activePane).focus) });
// Run in the page of the active pane (pagedviews.js PageActions, which loads after this file: added once all are
// loaded). Deleting too (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.5): its stacks are known there, so Delete takes the
// front picture, the whole stack or asks (deleteStackChoice, the PairOps in post).
addEventListener('DOMContentLoaded', () => {
  if (typeof PageActions === 'undefined') return;
  for (const name of ['dvd.openAsFolder', 'item.delete', 'item.deleteDisk', 'item.deletePermanent']) PageActions.add(name);
});

// A DVD played in full screen as a DVD (3.7): the disc's program, its menus and titles; run by the host, shown and
// steered in full screen (fullscreen.js dvdOpen).
function playDvd(paneId, item) {
  post({ op: 'fullScreen', pane: paneId, index: 0, items: [{ id: item.id, kind: 'video', dvd: true, name: item.name, changed: item.modified }] });
}

addEventListener('DOMContentLoaded', () => {
  // Its tile: the frame of its main title (thumbs.js asks a DVD's thumbnail as a file's), a DVD mark.
  const before = ListView.prototype.renderThumbs;
  ListView.prototype.renderThumbs = function () {
    before.call(this);
    const shown = [...this.rows.querySelectorAll('.thumb')].map(el => this.entries[+el.dataset.index]).filter(Boolean);
    askDvds(this, shown);
    for (const el of this.rows.querySelectorAll('.thumb')) {
      const x = this.entries[+el.dataset.index];
      if (!isDvd(x)) continue;
      const pic = el.querySelector('.thumb-pic');
      let bar = pic.querySelector('.thumb-marks');
      if (!bar) pic.append(bar = Object.assign(document.createElement('div'), { className: 'thumb-marks' }));
      const bd = blurays.has(x.id.toLowerCase());
      bar.append(Object.assign(document.createElement('span'), { className: bd ? 'thumb-mark dvd bd' : 'thumb-mark dvd', textContent: bd ? 'BD' : 'DVD',
        title: `${bd ? 'A Blu-ray' : 'A DVD'}: double-click plays it; Open as folder shows its files` }));
    }
  };
  // A double-click (or Enter) on it in a pane without tree plays it; in a tree it opens as a folder (the tree's own).
  const frameExecute = execute;
  execute = function (paneId, item) {
    const v = views.get(paneId);
    if (!item?.folder || item.up || item.openAsFolder || !(v instanceof ListView) || !isDiskPath(item.id) || item.server)
      return frameExecute(paneId, item);
    const known = dvdKnown.get(item.id.toLowerCase());
    if (known === false) return frameExecute(paneId, item);
    if (known === true) return playDvd(paneId, item);
    (known ?? askDvds(v, [item])).then(() => isDvd(item) ? playDvd(paneId, item) : frameExecute(paneId, item));
  };
  // Its menu (Windows' menu, in its Imostra part): Open as folder, which walks into it in any pane.
  const frameItemMenu = itemMenu;
  itemMenu = msg => {
    const id = msg?.ids?.length === 1 ? msg.ids[0] : null;
    if (id && dvdKnown.get(id.toLowerCase()) === true)
      msg = { ...msg, imostraOwn: [{ label: 'Open as folder', action: 'dvd.openAsFolder' }, ...msg.imostraOwn ?? []] };
    return frameItemMenu(msg);
  };
});

// ---------- Show individual images (3.6) ----------

// A stack's menu (Windows' menu, in its Imostra part): Show individual images. Asked in the page that has the pane's
// rows (its stacks); the window's page passes the item on.
addEventListener('DOMContentLoaded', () => {
  const frameItemMenu = itemMenu;
  itemMenu = msg => {
    const v = views.get(typeof PanePage !== 'undefined' && PanePage ? PanePage : msg?.pane ?? activePane), id = msg?.ids?.length === 1 ? msg.ids[0] : null;
    if (id && v instanceof ListView && !isGroupLocation(v.location) && (v.mediaStacks?.has(id) || v.mediaSidecars?.has(id)))
      msg = { ...msg, imostraOwn: [{ label: 'Show individual images', action: 'stack.individual' }, ...msg.imostraOwn ?? []] };
    return frameItemMenu(msg);
  };
});

// The focused picture's files in a list child that follows the pane (made active), else in the Group pane (opened when
// closed, made active; docs/plans/17-PLAN-group-pane.md 3.3).
function showIndividual(paneId) {
  const focus = layout.state(paneId)?.focus;
  if (!focus) return;
  const child = layout.followers(paneId, layout.keyOf(paneId)).find(f => f.kind === 'list' && !f.pinned);
  if (!child) {
    if (!groupPaneId()) toggleGroupPane();
    followGroupPane(paneId, focus);
    activate(groupPaneId());
    return drawHeads();
  }
  apply(layout.follow(paneId, { id: focus, folder: false }).filter(u => u.pane === child.id));
  activate(child.id);
  drawHeads();
}

// ---------- The Group pane (docs/plans/17-PLAN-group-pane.md) ----------

// One list pane without a parent (`groupPane` on it, kept with the layout) that shows the group of the item focused in
// the active pane of pictures, whichever pane or tab that is (3.2): a picture's files (its whole burst when that pane
// shows bursts as one stack), a folder's items. The Group pane itself, a folders tree, a preview, a pane at a group's
// location (a child pane of plan 12) or a scrap active: it keeps what it shows. Pinned: it stays.
const groupPaneId = () => [...layout.panes.values()].find(p => p.groupPane && views.has(p.id))?.id ?? null;

function followGroupPane(paneId, id) {
  const gp = groupPaneId();
  if (!gp || !paneId || paneId === gp || layout.pane(gp).pinned || !id) return;
  if (!isFolderList(paneId) || isGroupLocation(layout.state(paneId)?.location)) return;
  const folder = !!views.get(paneId)?.entries?.find(x => same(x.id, id))?.folder;
  const picture = !folder && ['image', 'raw', 'video'].includes(mediaKind(id.split('\\').pop()));
  if (!folder && !picture) return;
  const location = folder ? id : stackLocation(paneId, id), s = layout.state(gp);
  if ((s.location ?? '').toLowerCase() === location.toLowerCase()) return;
  Object.assign(s, { location, focus: folder ? null : id, selection: [], focusAt: null });
  apply([{ pane: gp, location }]);
  drawHeads();
}

// Opened and closed (Ctrl+G, the ribbon's Group pane; 3.3), back where it was when closed, docked or floating (3.4); the
// first time docked at the right of the active pane.
function toggleGroupPane() {
  const open = groupPaneId();
  if (open) return closePane(open);
  const from = activePane, id = layout.add({ kind: 'list' });
  layout.pane(id).groupPane = true;
  const home = paneHomes.groupPane;
  let view;
  if (home?.floating) {
    views.set(id, view = makeView(id));
    layout.pane(id).floating = { place: home.place ?? { area: 'right' }, bounds: home.bounds ?? null };
    view.channel?.float(home.bounds ?? null, null, { beside: true });
    tellLayout();
  } else view = placeView(makeView(id), home?.place?.pane != null && docks.find(home.place.pane) ? home.place
    : from != null && docks.find(from) ? { pane: from, side: 'right' } : { area: home?.place?.area ?? 'right' });
  if (from != null) followGroupPane(from, layout.state(from)?.focus);
  drawHeads();
  if (from != null) views.get(from)?.body.focus();   // the keyboard stays in the pane that had it
  return view;
}

if (!(typeof PanePage !== 'undefined' && PanePage)) {
  // It follows the active pane as the global preview does (app.js showGlobal: a focus that rests, a pane activated).
  const frameShowGlobalForGroup = showGlobal;
  showGlobal = function (id) {
    followGroupPane(activePane, id);
    return frameShowGlobalForGroup(id);
  };
  // A pane in a page of its own tells its new focus (showGlobal) before what it lists reaches its stand-in here (its
  // sync): after Back or Forward a folder focused was not known as one and the Group pane stayed. Followed again on each
  // sync of the active pane, which carries the focused item; nothing happens when the Group pane already shows it.
  // (pagedviews.js comes after this file: hooked once all are loaded.)
  addEventListener('DOMContentLoaded', () => {
    if (typeof pagedReceive !== 'function') return;
    const framePagedReceive = pagedReceive;
    pagedReceive = function (v, m) {
      const r = framePagedReceive(v, m);
      if (m.kind === 'sync' && v.id === activePane) followGroupPane(v.id, layout.state(v.id)?.focus);
      return r;
    };
  });
  // Closed, where it was is kept for the next time (as paneHomes keeps the global preview's).
  const frameClosePaneForGroup = closePane;
  closePane = function (id) {
    const pane = layout.pane(id);
    if (pane?.groupPane) paneHomes.groupPane = pane.floating
      ? { floating: true, place: pane.floating.place, bounds: pane.floating.bounds }
      : { floating: false, place: docks.placeOf(id) ?? { area: 'right' }, bounds: pane.floatBounds ?? null };
    return frameClosePaneForGroup(id);
  };
  // The ribbon's New child pane (and Ctrl+Alt+N) on a pane of pictures: the Group pane, made active when it is open
  // (3.3). A folders tree gets a child pane as before; the pane's own menu still makes a child pane of that pane only.
  addEventListener('DOMContentLoaded', () => {
    const def = actions.get('pane.newChild');
    if (!def) return;
    const run = def.run;
    def.run = (params, ctx) => {
      if (!isFolderList(activePane ?? '') || isGroupLocation(layout.state(activePane)?.location)) return run(params, ctx);
      const from = activePane;
      if (!groupPaneId()) toggleGroupPane();
      else followGroupPane(from, layout.state(from)?.focus);
      activate(groupPaneId());
      drawHeads();
    };
  });
}

// A media server folder's names from the server down (docs/plans/executed/22-PLAN-media-server.md 3.4; MainForm after a
// listing): the path bars and the pane heads show them (bars.js shownLocation, pathSegments).
// A media server's items the server described late (MainForm after a listing, plan 22 3.4): their kind, extension and
// size in the pane's items, which shows them again (thumbnails asked anew: the size is in their stamp).
events.serverDescribed = m => {
  const v = views.get(m.channel);
  if (!v || !same(v.location ?? '', m.location ?? '') || !m.entries) return;
  let changed = false;
  for (const x of v.all ?? v.entries ?? []) {
    const d = m.entries[x.id];
    if (d) { Object.assign(x, d); changed = true; }
  }
  if (changed) v.searchChanged();
};

// A media server's pictures' own details (date taken, camera) come with their thumbnails (plan 22 3.3): a pane that
// tells bursts among them asks again once its thumbnails stop coming, so the server's date gives way to them.
const frameThumbsEvent = events.thumbs;
events.thumbs = function (m) {
  frameThumbsEvent.call(this, m);
  const v = views.get(m.channel);
  if (!v?.mediaBurstPictures || !(v.all ?? []).some(x => x.server)) return;
  clearTimeout(v.serverBurstsTimer);
  v.serverBurstsTimer = setTimeout(() => {
    if (views.get(v.id) !== v || !v.mediaBurstPictures) return;
    v.burstsKey = null;
    askBursts(v, v.mediaBurstPictures);
  }, 1500);   // [chosen, not measured]
};

// A pane's own page gets it (it listed the folder) and hands it on to the window's page, whose bars show the path.
function locationTrailCame(location, trail) {
  if (!location || !Array.isArray(trail) || typeof LocationTrails === 'undefined') return;
  // A name the shell did not give (the id itself): the one a pane or the tree shows, when it has it.
  trail = trail.map(t => t.name === t.id ? { ...t, name: nameOf(t.id) } : t);
  LocationTrails.set(location.toLowerCase(), trail);
  // A pane whose folder the shell did not name in time (its id shown): the trail's last name in its head.
  const last = trail.at(-1)?.name;
  if (typeof views !== 'undefined' && last && last !== trail.at(-1).id)
    for (const v of views.values())
      if (v.location?.toLowerCase() === location.toLowerCase() && v.name === v.location) { v.name = last; headTitle(v.el, last, v.location); }
  if (typeof drawHeads === 'function') drawHeads();
  if (typeof PanePage !== 'undefined' && PanePage) return void toWindow({ kind: 'windowFn', fn: 'locationTrailCame', args: [location, trail] });
  if (typeof showLocation === 'function') showLocation(barLocation);
}
events.locationTrail = m => locationTrailCame(m.location, m.trail);

// After a rename or move: a group's pane whose picture got another name goes to it under the new name (3.5, 3.10);
// the pane of pictures rebuilds its stacks from the new names as it reads its folder again (passes).
const frameFileOp = events.fileOp;
events.fileOp = function (m) {
  frameFileOp.call(this, m);
  if (!m.op?.finished || !m.op.moved?.length || (typeof PanePage !== 'undefined' && PanePage)) return;
  const updates = [];
  for (const [id] of layout.panes) {
    const s = layout.state(id), location = s?.location;
    if (!isGroupLocation(location)) continue;
    const to = m.op.moved.find(([from]) => same(from, groupPicture(location)))?.[1];
    if (!to) continue;
    const moved = location.slice(0, location.indexOf(':') + 1) + to + groupSetPart(location);
    Object.assign(s, { location: moved, focus: to });
    updates.push({ pane: id, location: moved });
  }
  if (updates.length) apply(updates);
};

// A group's picture gone (deleted, moved away; plan 12 3.5): its pane goes to what its parent focuses now. The host's
// answer for it is an error; the parent pane's focus may reach the window's layout a moment later, so asked again a
// few times while it is still the picture that went.
const frameList = list;
list = function (channel, location, foldersOnly, onPart, onDone, ...rest) {
  if (!isGroupLocation(location)) return frameList(channel, location, foldersOnly, onPart, onDone, ...rest);
  return frameList(channel, location, foldersOnly, onPart, m => {
    onDone(m);
    if (m?.error) {
      if (typeof PanePage !== 'undefined' && PanePage) toWindow({ kind: 'windowFn', fn: 'groupGone', args: [channel, location] });
      else groupGone(channel, location);
    }
  }, ...rest);
};
const GroupGoneTries = 5, GroupGoneMs = 200;   // [chosen, not measured]
function groupGone(id, location, tries = GroupGoneTries) {
  const parent = layout.pane(id)?.source, s = layout.state(id);
  if (parent == null || !s || s.location !== location || layout.pane(id)?.pinned) return;
  const focus = layout.state(parent)?.focus;
  if (!focus || same(focus, groupPicture(location))) {
    if (tries > 0) setTimeout(() => groupGone(id, location, tries - 1), GroupGoneMs);
    return;
  }
  apply(layout.follow(parent, { id: focus, folder: !!views.get(parent)?.entries?.find(x => same(x.id, focus))?.folder }).filter(u => u.pane === id));
}

// The address box (and the path bars) for a group's pane: the folder of its files, not the `group:` location (3.3).
addEventListener('DOMContentLoaded', () => {
  if (typeof PanePage !== 'undefined' && PanePage) return;
  const frameShowLocation = showLocation;
  showLocation = text => {
    if (!isGroupLocation(text)) return frameShowLocation(text);
    const picture = groupPicture(text);
    return frameShowLocation(picture.slice(0, picture.lastIndexOf('\\')));
  };
});

// ---------- Full screen (3.12) ----------

// Wrapped once every script has run: a pane's own page (viewpage.js) puts its execute in place after this file, and
// hands an item to its window's page, whose stand-in for the pane holds only the focused item. So the pane's own page,
// which holds them all, opens full screen: a double click there does so at once; Enter and the ribbon's Open run in
// the window's page, which hands the item back to the pane's page. An item that page could not show full screen comes
// back marked (`noFullScreen`) and goes on as before, so it is not handed back and forth.
let fullScreenAsks = 0;
addEventListener('DOMContentLoaded', () => {
  const frameExecute = execute;
  execute = function (paneId, item) {
    // Enter (or Open) in the folders pane: as Enter in the pane of images it feeds, on that pane's focused item.
    // In the window's page only: a pane's own page hands it on (its execute), the mark kept.
    if (item?.enterChild && isFoldersPane(paneId) && !(typeof PanePage !== 'undefined' && PanePage)) {
      const child = layout.followers(paneId, layout.keyOf(paneId)).map(f => f.id).find(isFolderList);
      const focus = child && layout.state(child).focus;
      if (!focus) return status(child ? 'Enter: no item has the focus in the pane of images.' : 'Enter: no pane of images follows the folders.', true);
      const entry = views.get(child).entries?.find(x => same(x.id, focus)) ?? { id: focus, folder: false };
      return execute(child, entry);
    }
    const v = views.get(paneId);
    const kind = item && !item.folder && !item.up && !item.noFullScreen ? item.mediaKind ?? mediaKind(item.name ?? item.id.split('\\').pop()) : null;
    if (kind && isPaged(v)) {
      v.channel.send({ kind: 'global', key: `global:fullScreen:${++fullScreenAsks}`, fn: 'execute', args: [paneId, { id: item.id, folder: false }] });
      return;
    }
    const files = kind && v instanceof ListView ? v.entries.filter(x => !x.folder && !x.up && itemKind(x)) : [];
    if (!files.length) return frameExecute(paneId, kind ? { ...item, noFullScreen: true } : item);
    const index = Math.max(0, files.findIndex(x => same(x.id, item.id)));
    post({ op: 'fullScreen', pane: paneId, index, items: files.map(x => screenItem(v, x)) });
  };
});

// A pane's item as full screen gets it: a stack's face with the pictures behind it, in the pane's order of them (a
// burst's other shots with theirs), sidecars not among them (docs/plans/executed/25-PLAN-fullscreen-stack.md 3.1).
function screenItem(v, x) {
  const item = { id: x.id, kind: screenKind(x), changed: x.modified };
  if (x.server) item.name = x.name;   // a media server's item: its id is a token (docs/plans/executed/22-PLAN-media-server.md 3.4)
  const byId = new Map(v.all.map(y => [y.id.toLowerCase(), y]));
  const stack = (v.mediaStacks?.get(x.id) ?? []).map(id => byId.get(id.toLowerCase())).filter(y => y && itemKind(y));
  if (stack.length) item.stack = stack.map(y => ({ id: y.id, kind: screenKind(y), changed: y.modified }));
  if (v.mediaBurstTops?.has(x.id)) item.burst = true;
  return item;
}

// Enter in full screen on a picture behind a stack's face (3.4): the stack's group shown with the focus on it, in the
// window's Group pane, else the pane's child pane of individual files, else a Group pane opened. In the window's page.
function showStackMember(paneId, face, member) {
  if (typeof PanePage !== 'undefined' && PanePage) return toWindow({ kind: 'windowFn', fn: 'showStackMember', args: [paneId, face, member] });
  const location = stackLocation(paneId, face);
  let target = groupPaneId();
  if (target && layout.pane(target).pinned) target = null;
  target ??= layout.followers(paneId, layout.keyOf(paneId)).find(f => f.kind === 'list' && !f.pinned)?.id ?? null;
  if (target == null && !groupPaneId()) {
    toggleGroupPane();
    target = groupPaneId();
  }
  if (target == null) return;
  const s = layout.state(target);
  if (same(s.location, location)) focusItem(target, { id: member, folder: false });
  else {
    Object.assign(s, { location, focus: member, selection: [], focusAt: null });
    apply([{ pane: target, location }]);
  }
  drawHeads();
}

// ---------- The preview kept on the files pane's focus ----------

// The preview and Info follow the focused item of a pane of images: the active one, else the one active last, else the
// first. The frame shows the active pane's focus when it moves (after followDelay); this also covers a focus that
// moves in a pane that is not active (its folder changed while the folders pane is active) and the start (nothing
// shown yet), checked with the reading ahead's tick (below).
let previewList = null;
function previewFollow() {
  if (!preview && !infoPane) return;
  if (isFolderList(activePane)) previewList = activePane;
  const src = previewList && views.has(previewList) ? previewList : [...views.keys()].find(isFolderList);
  const focus = src && layout.state(src).focus;
  const now = (preview ?? infoPane).path;
  if (!focus || same(now ?? '', focus) || (src === activePane && now)) return;
  lastPreviewed = focus;
  frameShowGlobal(focus);
}

// ---------- Reading ahead (docs/plans/executed/07-PLAN-preload.md 3.3) ----------

// The host reads the panes' pictures ahead into memory: each page tells it, when that changes, the folder of each list
// pane whose items it holds (a pane in its own page tells it there), its media files in its order and its focused
// item; the window's page also tells which list panes there are and which pane is active.
const preloadTold = new Map();   // pane id -> what was told last
let preloadPanesTold = '';
setInterval(() => {
  for (const v of views.values()) {
    if (!(v instanceof ListView) || v instanceof ScrapView || isPaged(v) || !v.location) continue;
    const focus = layout.state(v.id)?.focus ?? null, e = v.entries;
    const told = [v.location, e.length, e[0]?.id, e.at(-1)?.id, focus].join('|');
    if (preloadTold.get(v.id) === told) continue;
    preloadTold.set(v.id, told);
    post({ op: 'preloadPane', pane: v.id, folder: v.location, focus,
      ids: e.filter(x => !x.folder && !x.up && mediaKind(x.name)).map(x => x.id) });
  }
  if (typeof PanePage !== 'undefined' && PanePage) return;
  previewFollow();
  const lists = [...layout.panes.values()].filter(p => p.kind === 'list').map(p => p.id);
  const told = [activePane, ...lists].join('|');
  if (told === preloadPanesTold) return;
  preloadPanesTold = told;
  post({ op: 'preloadPanes', active: activePane, panes: lists });
}, 500);

// ---------- The memory in use, at the far right of the bottom bar (plan 07 3.6) ----------

function appMemoryShown(m) {
  const line = document.getElementById('statusline');
  if (!line) return;
  let el = document.getElementById('app-memory');
  if (!el) line.append(el = Object.assign(document.createElement('span'), { id: 'app-memory' }));
  el.textContent = formatSize(m.host + m.web);
  el.title = `Memory in use by Imostra: ${formatSize(m.host + m.web)}\n- Imostra itself: ${formatSize(m.host)}`
    + ` (of which pictures read ahead: ${formatSize(m.preload)})\n- its pages (WebView2): ${formatSize(m.web)}`;
}

// ---------- Esc twice closes the window ----------

// Two quick Escs that nothing else took (a menu, a rename, the search bar, a filter: they prevent it) close the window,
// as its close button does; the last window closing ends Imostra. In a text box Esc is the box's.
const EscTwiceMs = 500;   // [chosen, not measured]
let escAt = 0;
// An Esc nothing took: the second within EscTwiceMs closes the window.
function escUnused() {
  const now = performance.now();
  if (now - escAt < EscTwiceMs) {
    escAt = 0;
    post({ op: 'closeWindow' });
    return true;
  }
  escAt = now;
  return false;
}
addEventListener('keydown', e => {
  if (e.key !== 'Escape' || e.defaultPrevented || e.repeat || e.ctrlKey || e.altKey || e.shiftKey || e.metaKey
    || document.querySelector('dialog[open]') || document.activeElement?.matches('input, textarea, select, [contenteditable]:not([contenteditable=false])')) {
    if (e.key !== 'Escape') escAt = 0;
    return;
  }
  if (escUnused()) e.preventDefault();
});
// In a pane's own page the frame hands Esc to this window as its action (clear the filter) and counts it handled
// there: such an Esc that finds no filter to clear counts here (the window's page only).
if (!(typeof PanePage !== 'undefined' && PanePage)) {
  const frameRunAction = runAction;
  runAction = function (name, params = [], ctx = {}) {
    const unused = name === 'filters.escape' && ctx.from === 'page' && !actionEnabled(name, params);
    const result = frameRunAction(name, params, ctx);
    if (unused) escUnused();
    return result;
  };
}

// ---------- The map (docs/plans/executed/09-PLAN-map.md 3.6) ----------

// The map of a pane's pictures in full screen: its selection when two or more are selected, else every picture and
// video it shows; its focused one focused on the map. Run in the page that holds the pane's items (a pane's own page).
function openMap(paneId) {
  const v = views.get(paneId);
  if (!(v instanceof ListView)) return;
  const media = v.entries.filter(x => !x.folder && !x.up && mediaKind(x.name));
  const chosen = media.filter(x => v.selected.has(x.id));
  const list = chosen.length >= 2 ? chosen : media;
  if (!list.length) return status('Map: no pictures here.', true);
  const focus = layout.state(paneId).focus;
  post({ op: 'fullScreen', pane: paneId, map: true, index: Math.max(0, list.findIndex(x => same(x.id, focus))),
    items: list.map(x => ({ id: x.id, kind: mediaKind(x.name) === 'video' ? 'video' : 'image', changed: x.modified })) });
}
let mapAsks = 0;
// The action map.open (frame actions.js, marked Imostra) runs these: for a pane of pictures, or the folders pane's.
const mapPane = () => isFolderList(activePane) ? activePane
  : isFoldersPane(activePane) ? layout.followers(activePane, layout.keyOf(activePane)).map(f => f.id).find(isFolderList) : null;
function mapOpenEnabled() { return !!mapPane(); }
function mapOpenRun() {
  const id = mapPane(), v = id && views.get(id);
  if (!v) return status('Map: no pane of pictures.', true);
  if (isPaged(v)) v.channel.send({ kind: 'global', key: `global:map:${++mapAsks}`, fn: 'openMap', args: [id] });
  else openMap(id);
}

// ---------- Space: the previewed video ----------

// Space in a pane (not while typing a name to find, search.js) plays or pauses the video the preview shows, wherever
// the keyboard is: the pane of images or the folders pane. A pane's own page hands it to the window's page.
function previewPlayPause() {
  for (const v of [preview, ...[...views.values()].filter(x => x instanceof PreviewView && x !== preview)])
    if (v?.shown?.what === 'own' && v.shown.own?.kind === 'video') return v.send({ kind: 'playPause' });
}
// The video keys' preview (frame actions.js video.*): the active pane when it is a preview showing a video; else null.
function previewVideo() {
  const v = typeof activeView === 'function' ? activeView() : null;
  return v instanceof PreviewView && v.shown?.what === 'own' && v.shown.own?.kind === 'video' ? v : null;
}
addEventListener('keydown', e => {
  if (e.key !== ' ' || e.defaultPrevented || e.ctrlKey || e.altKey || e.shiftKey || e.metaKey || e.repeat
    || document.querySelector('dialog[open], .menu') || document.activeElement?.matches('input, textarea, select, [contenteditable]:not([contenteditable=false])')) return;
  e.preventDefault();
  if (typeof PanePage !== 'undefined' && PanePage) toWindow({ kind: 'windowFn', fn: 'previewPlayPause', args: [] });
  else previewPlayPause();
});

// ---------- Turning and flipping (docs/plans/executed/13-PLAN-rotate.md) ----------

// The pictures an action works on: the active pane's selected items (the focused one when none is selected), only
// pictures (no folders, no videos).
const turnIds = () => {
  const v = activeView();
  if (!v || v instanceof PreviewView) return [];
  return (v.ids?.() ?? []).filter(id => ['image', 'raw'].includes(mediaKind(id.split('\\').pop())));
};
function turnEnabled() { return turnIds().length > 0; }
const TurnHow = { 'rotate.left': 'Left', 'rotate.right': 'Right', 'rotate.180': 'Half', 'flip.horizontal': 'FlipHorizontal',
  'flip.vertical': 'FlipVertical', 'orientation.correct': 'Correct' };
async function turnSelected(action) {
  const ids = turnIds();
  if (!ids.length) return status('No picture selected.', true);
  status(`Turning ${ids.length} picture${ids.length > 1 ? 's' : ''}...`, false, 'verbose');
  const m = await askHost({ op: 'turn', ids, how: TurnHow[action] });
  const done = m.done?.length ?? 0, refused = m.refused ?? [];
  const name = id => id.split('\\').pop();
  if (m.error) return status(m.error, true);
  if (m.cancelled) return status('Turning cancelled: nothing turned.');
  status([done ? `Turned ${done} picture${done > 1 ? 's' : ''}.` : '', m.skipped ? `${m.skipped} skipped.` : '',
    // A JPEG whose partial edge blocks were dropped (docs/plans/executed/13-PLAN-rotate.md 3.5): each named with what went.
    ...(m.trimmed ?? []).map(t => `${name(t.id)}: ${t.dropped} dropped.`),
    ...refused.map(r => `${name(r.id)}: ${r.error}`)].filter(Boolean).join(' '), refused.length > 0);
}

// ---------- Grouping sets per pane, and Manage groupings (docs/plans/executed/26-PLAN-grouping-sets.md 3.5, 3.7) ----------

// A pane's set chosen: a set's name, '' for none; the pane makes its stacks again.
function setPaneGrouping(id, name) {
  const pane = layout.pane(id), v = views.get(id);
  if (!pane || !v) return;
  pane.grouping = name;
  drawHeads();
  tellLayout();
  if (isPaged(v)) v.reshow();
  else v.searchChanged();
  paneOfKind('groupings')?.render();
}
// The Grouping menu of a pane of pictures (its head menu, Home > Filter > Grouping): its set chosen, or none; Manage.
function groupingMenu(id) {
  const name = layout.pane(id)?.grouping;
  const current = name === '' ? '' : (groupingSetNamed(name) ?? groupingSetNamed(groupingSets.default))?.name ?? '';
  const sets = groupingSetsShown(groupingSets).map(s => ({ label: s.name + (s.name === groupingSets.default ? ' (default)' : ''), checked: s.name === current,
    run: () => setPaneGrouping(id, s.name) }));
  return [
    ...sets,
    ...(sets.length ? ['-'] : []),   // None apart from the sets
    { label: 'None: every file apart', checked: current === '', run: () => setPaneGrouping(id, '') },
    '-',
    { label: 'Manage groupings...', run: () => openGroupings(id) },
  ];
}

// Manage groupings, docked or floating (its page groupingspane.html, groupingspane.js): the sets, the pane it was
// opened for with its set and its focused file's name (for a Name by line's example); what it asks done here.
let groupingsPaneFor = null;
class GroupingsView extends PageView {
  constructor(id) { super(id, 'groupings', 'groupingspane.html', 'Groupings'); }
  message(first = false) {
    const p = groupingsPaneFor && layout.pane(groupingsPaneFor) ? groupingsPaneFor : null;
    const focus = p ? layout.state(p)?.focus : null;
    return { kind: 'groupings', groupings: groupingSets, first, split: layout.pane(this.id)?.split ?? null,
      pane: p ? { id: p, title: views.get(p)?.tabTitle() ?? p, set: paneGroupingSet(p)?.name ?? '', sample: focus ? focus.split('\\').pop() : null } : null };
  }
  state() { return new Map([['groupings', this.message(true)]]); }
  render(first = false) { this.send(this.message(first)); }
  receive(m) {
    switch (m.kind) {
      case 'save': return post({ op: 'groupingsSave', groupings: m.groupings });
      case 'usePane': return setPaneGrouping(m.pane, m.set);
      case 'renamed':
        for (const [id, pane] of layout.panes) if (pane.grouping?.toLowerCase() === m.from.toLowerCase()) { pane.grouping = m.to; tellLayout(); }
        return;
      case 'split': layout.pane(this.id).split = m.at; return tellLayout();
      case 'close': return closePane(this.id);
      case 'ask':
        return (async () => {
          const value = m.what === 'yes' ? await askYes(m.title) : await askText(m.title, m.value ?? '');
          this.send({ kind: 'answer', key: `answer:${m.req}`, req: m.req, value });
        })();
    }
  }
  tabTitle() { return 'Groupings'; }
}
// Opened for a pane (its set chosen there), or brought forward.
function openGroupings(forPane = activePane) {
  if (forPane && isFolderList(forPane)) groupingsPaneFor = forPane;
  openOnePane('groupings');
  paneOfKind('groupings')?.render(true);
}

// ---------- The Edit info pane (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.12) ----------

// The information panel (infopanel.js) as a pane of its own, docked or floating: it follows the pane with the keyboard
// and works on its selected pictures and videos (the focused one when none is selected); folders and other files are
// left out. Its page (editinfo.html) asks the host to read and save through this one (kind host).
class EditInfoView extends PageView {
  constructor(id) {
    super(id, 'editinfo', 'editinfo.html', 'Edit info');
    this.target = { kind: 'target', ids: [], others: 0, focus: null, settings: editInfoSettings() };
    this.followKey = '';
    this.source = activePane;   // the pane it follows: the last pane of items that had the keyboard (not itself)
    // The selection looked at now and then (every pane's page tells its stand-in here what it selects).
    this.timer = setInterval(() => {
      if (!views.has(this.id)) return clearInterval(this.timer);
      this.follow();
    }, 300);
  }
  state() { return new Map([['target', this.target]]); }
  receive(m) {
    if (m.kind === 'host') askHost(m.msg).then(value => this.send({ kind: 'answer', key: `answer:${m.req}`, req: m.req, value }));
    else if (m.kind === 'setSetting') post({ op: 'setSetting', name: m.name, value: m.value });
    else if (m.kind === 'leaving') this.leaving?.get(m.req)?.ack();
    else if (m.kind === 'left') this.leaving?.get(m.req)?.done(m.ok);
  }
  // Closing (app.js closePane, marked Imostra): its page asks about changes not saved, or saves them (3.8); a page that
  // does not say within a second that it is asking (a window already going) lets it close.
  beforeClose() {
    this.leaving ??= new Map();
    const req = ++editInfoAsks;
    return new Promise(resolve => {
      const done = ok => { this.leaving.delete(req); resolve(ok); };
      const timer = setTimeout(() => done(true), 1000);
      this.leaving.set(req, { ack: () => clearTimeout(timer), done });
      this.send({ kind: 'leave', key: `leave:${req}`, req });
    });
  }
  follow() {
    const pane = id => { const v = views.get(id); return v && !(v instanceof PreviewView) && (v instanceof ListView || v instanceof TreeView) ? v : null; };
    if (pane(activePane)) this.source = activePane;   // itself, a preview active: the one it followed
    const v = pane(this.source);
    if (!v) return;
    const ids = (v.ids?.() ?? []).filter(Boolean);
    const media = ids.filter(id => mediaKind(id.split('\\').pop()));
    const focus = layout.state(this.source).focus ?? null;
    const key = JSON.stringify([media, focus]);
    if (key === this.followKey) return;
    this.followKey = key;
    this.target = { kind: 'target', ids: media, others: ids.length - media.length, focus: media.some(id => same(id, focus)) ? focus : media[0] ?? null,
      video: !!focus && mediaKind(focus.split('\\').pop()) === 'video', settings: editInfoSettings() };
    this.send(this.target);
  }
  tabTitle() { return 'Edit info'; }
}
let editInfoAsks = 0;
const editInfoSettings = () => ({ keepDates: settings.infoKeepDates !== false, unsaved: settings.infoUnsaved === 'save' ? 'save' : 'ask' });
// Ctrl+Alt+I, View > Edit info (the action info.edit, frame actions.js): opened, or closed when it is open.
function editInfoToggle() {
  const open = paneOfKind('editinfo');
  if (open) return closePane(open.id);
  openOnePane('editinfo');
}

// ---------- From the host ----------

const frameFolderChanged = events.folderChanged;

// ---------- Files from Explorer (docs/plans/executed/23-PLAN-open-from-explorer.md 3.10, 3.11) ----------

// The pane of images a file from Explorer goes to: the active one, else the first; not a scrap, not a picture's group.
function explorerList() {
  const fits = id => {
    const v = views.get(id);
    if (!v || isGroupLocation(layout.state(id)?.location)) return false;
    return isFolderList(id) || (isPaged(v) && layout.pane(id)?.kind !== 'tree' && !(v instanceof PreviewView));
  };
  if (activePane && fits(activePane)) return views.get(activePane);
  for (const id of views.keys()) if (fits(id)) return views.get(id);
  return null;
}

// The cursor on a file (its stack's when it stands behind one), the selection left as it is.
function focusOnly(v, x) {
  const index = v.entries.indexOf(x);
  layout.state(v.id).focusAt = index;
  layout.state(v.id).focus = x.id;
  v.scrollTo(index);
  v.render();
  focusItem(v.id, { id: x.id, folder: false });
}

// In the page that holds the pane (the window's, or its own): to the folder, the cursor on the file once it is listed;
// `order`: the pane's order told to the host for full screen's list (3.9).
let explorerAsks = 0;
function explorerFocusHere(paneId, folder, id, order, enter) {
  const v = views.get(paneId);
  if (!v) return;
  const ask = ++explorerAsks;
  const bare = p => String(p ?? '').replace(/\\+$/, '');
  const here = () => same(bare(v.location), bare(folder));
  if (!here()) goTo(paneId, folder);
  let tries = 0;
  const tryFocus = () => {
    if (ask !== explorerAsks) return;
    if (here() && v.entries?.length) {
      const x = v.entries.find(y => same(y.id, id)) ?? v.entries.find(y => (v.mediaStacks?.get(y.id) ?? []).some(s => same(s, id)));
      if (order) {
        order = false;
        post({ op: 'explorerOrder', items: v.entries.filter(y => !y.folder && !y.up && itemKind(y)).map(y => screenItem(v, y)) });
      }
      if (x) {
        focusOnly(v, x);
        // Enter on a picture behind the stack's face: its group shown too (docs/plans/executed/25-PLAN-fullscreen-stack.md 3.4).
        if (enter && !same(x.id, id)) showStackMember(paneId, x.id, id);
        return;
      }
    }
    if (++tries < 80) setTimeout(tryFocus, 150);
  };
  tryFocus();
}

Object.assign(events, {
  // Full screen from Explorer shows a file: the pane goes there (3.10); Enter after it (3.11).
  explorerFocus(m) {
    const v = explorerList();
    if (!v) return;
    if (isPaged(v)) v.channel.send({ kind: 'global', key: `global:explorerFocus:${++fullScreenAsks}`, fn: 'explorerFocusHere', args: [v.id, m.folder, m.id, !!m.order, !!m.enter] });
    else explorerFocusHere(v.id, m.folder, m.id, !!m.order, !!m.enter);
  },
  // Pictures turned (plan 13 3.8): their thumbnails asked again (the host's new address shows the new picture), and a
  // preview showing one shows it again.
  mediaChanged(m) {
    const ids = new Set((m.ids ?? []).map(id => id.toLowerCase()));
    for (const key of [...thumbStore.keys()]) if (ids.has(key.slice(key.indexOf(':') + 1))) thumbStore.delete(key);
    for (const id of ids) thumbRatios.delete(id);
    for (const v of views.values()) {
      if (isPaged(v)) continue;
      // Their values asked again too (a RAW's sidecar may have given it another title, rating, ...: plan 14 3.4).
      if (v instanceof ListView) for (const x of v.all) if (ids.has(x.id.toLowerCase())) { delete x.props; delete x.propsAsked; }
      if (v instanceof ListView) { v.thumbsAsked = null; v.render(); }
      else if (v instanceof PreviewView && !(v instanceof PageView) && v.path && ids.has(v.path.toLowerCase())) v.show(v.path);
    }
  },
  // A RAW's .xmp sidecar changed (turned here or edited elsewhere): its RAW's thumbnail asked again (plan 13 3.6).
  folderChanged(m) {
    frameFolderChanged(m);
    // A scrap with items in that folder: its groups counted again (docs/plans/executed/05-PLAN-frame-trim.md 3.4).
    for (const v of views.values())
      if (v instanceof ScrapView && !isPaged(v) && v.all.some(x => same(folderOf(x.id), m.folder))) {
        v.groupCountsKey = null;
        askGroupCounts(v);
      }
    // A picture's group (plan 12 3.5): read again when a file of its name changed in its folder (a sidecar made by a
    // turn, a RAW come or gone), or the whole folder (no ids).
    const stem = id => id.slice(id.lastIndexOf('\\') + 1).replace(/\.[^.]*$/, '').toLowerCase();
    for (const v of views.values()) {
      if (isPaged(v) || !(v instanceof ListView) || !isGroupLocation(v.location)) continue;
      const picture = groupPicture(v.location);
      if (!same(picture.slice(0, picture.lastIndexOf('\\')), m.folder)) continue;
      if (!m.ids || m.ids.some(id => stem(id) === stem(picture))) v.reread();
    }
    const xmps = (m.ids ?? []).filter(id => /\.xmp$/i.test(id));
    if (!xmps.length) return;
    const stems = new Set(xmps.map(id => id.slice(0, id.lastIndexOf('.')).toLowerCase()));
    const raws = [];
    for (const v of views.values()) if (v instanceof ListView && !isPaged(v))
      // Any picture's (plan 13 3.11: an orientation in a sidecar), not only a RAW's.
      for (const x of v.all) if (!x.folder && ['raw', 'image'].includes(mediaKind(x.name)) && stems.has(x.id.slice(0, x.id.lastIndexOf('.')).toLowerCase())) raws.push(x.id);
    // A preview showing one, here while its list is in a page of its own (none of the lists above): shown again too.
    for (const v of views.values())
      if (v instanceof PreviewView && !(v instanceof PageView) && !isPaged(v) && v.path && ['raw', 'image'].includes(mediaKind(v.path))
        && stems.has(v.path.slice(0, v.path.lastIndexOf('.')).toLowerCase())) raws.push(v.path);
    if (raws.length) events.mediaChanged({ ids: raws });
  },
  // The grouping sets changed (Manage groupings, another window) or came (docs/plans/executed/26-PLAN-grouping-sets.md 3.1):
  // every list makes its stacks again.
  groupings(m) {
    groupingSets = m.groupings ?? groupingSets;
    for (const v of views.values()) if (v instanceof ListView && v.location) v.searchChanged();
    if (typeof paneOfKind === 'function') paneOfKind('groupings')?.render();
    if (!(typeof PanePage !== 'undefined' && PanePage)) drawHeads();
  },
  groupingsFailed(m) { status(`The grouping sets could not be written: ${m.error}`, true); },
  mediaTypes(m) {
    mediaTypes = m.types;
    mediaHidden = new Set(m.hidden ?? []);
    for (const ext of [...kindsAsked]) if (mediaTypes[ext] !== 'auto') kindsAsked.delete(ext);   // found: may be asked again once Find again forgets it
    mediaTypesKnown = true;
    for (const v of views.values()) if (v instanceof ListView && !(v instanceof ScrapView) && v.location) v.searchChanged();
  },
  // Full screen closed: the cursor on the item shown last.
  // A picture behind a stack's face (`face`): the cursor on the stack, and on Enter its group shown with the focus on
  // that picture (docs/plans/executed/25-PLAN-fullscreen-stack.md 3.4).
  fullScreenClosed(m) {
    const v = views.get(m.pane);
    if (!(v instanceof ListView) || !m.id) return;
    const x = v.entries.find(y => same(y.id, m.face ?? m.id));
    if (x) v.select(x, {});
    if (x && m.face && m.how === 'enter') showStackMember(v.id, x.id, m.id);
  },
  appMemory: appMemoryShown,
});

post({ op: 'mediaTypes' });
post({ op: 'groupings' });

