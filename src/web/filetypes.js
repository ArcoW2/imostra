'use strict';
// Imostra's own rows of the Settings pane (settings.js asks them by their kind): the File types dialog and the project
// for files from Explorer (docs/plans/23-PLAN-open-from-explorer.md 3.1, 3.6). Loaded by settings.html after
// settingrows.js, before settings.js. The dialog lies over the Settings pane (a <dialog> of its page): it is no pane,
// so neither docked nor floating.

const fileTypesHost = paneHost;
const KindNames = { image: 'Picture', raw: 'RAW', video: 'Video', audio: 'Sound', auto: 'Automatic' };
const ownKinds = ['auto', 'image', 'raw', 'video', 'audio'];

// ---------- The project for files from Explorer (3.6) ----------

let explorerProjects = null;   // [{ id, display }], asked once a row shows
const projectSelects = [];

function projectControl(def) {
  const select = document.createElement('select');
  let value = 0;
  const fill = () => {
    const list = explorerProjects ?? [];
    select.replaceChildren(new Option('The window used last', '0'), ...list.map(p => new Option(p.display, String(p.id))));
    if (value && !list.some(p => p.id === value)) select.append(new Option(`Project ${value} (gone: as the window used last)`, String(value)));
    select.value = String(value);
  };
  select.addEventListener('change', () => fileTypesHost.postMessage({ op: 'setSetting', name: def.name, value: Number(select.value) }));
  projectSelects.push(fill);
  if (!explorerProjects) fileTypesHost.postMessage({ op: 'explorerProjects' });
  return { el: select, show: v => { value = Number(v) || 0; fill(); } };
}

// ---------- The File types dialog (3.1) ----------

function fileTypesControl() {
  const button = Object.assign(document.createElement('button'), { textContent: 'File types...' });
  button.addEventListener('click', openFileTypes);
  return { el: button, show: () => { } };
}

const ft = { dialog: null, rows: [], filter: '', sort: { by: 'extension', desc: false }, folderEntry: false, debug: false, before: '' };

const el = (tag, props = {}, ...kids) => { const e = Object.assign(document.createElement(tag), props); e.append(...kids); return e; };

function fileTypesStyle() {
  if (document.getElementById('ft-style')) return;
  document.head.append(el('style', { id: 'ft-style', textContent: `
    .ft { width: min(900px, 94vw); height: min(640px, 90vh); padding: 0; border: 1px solid var(--border, #888); color: inherit; background: var(--bg, Canvas); }
    .ft[open] { display: flex; flex-direction: column; }
    .ft-head, .ft-foot, .ft-add { display: flex; gap: 8px; align-items: center; padding: 8px 12px; flex-wrap: wrap; }
    .ft-head h2 { margin: 0 auto 0 0; font-size: 1.1em; }
    .ft-table { flex: 1; overflow: auto; border-top: 1px solid var(--border, #888); border-bottom: 1px solid var(--border, #888); }
    .ft-table table { border-collapse: collapse; width: 100%; }
    .ft-table th { position: sticky; top: 0; background: var(--bg, Canvas); text-align: left; cursor: pointer; padding: 4px 8px; white-space: nowrap; }
    .ft-table td { padding: 2px 8px; white-space: nowrap; }
    .ft-table tr.ft-own td:first-child::after { content: ' own'; opacity: 0.6; font-size: 0.85em; }
    .ft-imostra { color: var(--accent, Highlight); }
    .ft-note { padding: 0 12px; min-height: 1.3em; }
    .ft-legend { padding: 6px 12px 0; opacity: 0.8; font-size: 0.92em; }
    .ft-legend p { margin: 0 0 3px; }
    .ft-note.ft-bad { color: #c33; }
    .ft-mark { outline: 2px solid var(--accent, Highlight); }
  ` }));
}

function openFileTypes() {
  fileTypesStyle();
  if (!ft.dialog) buildFileTypes();
  ft.note.textContent = 'Reading the file types and the app Windows opens each with...';
  ft.note.classList.remove('ft-bad');
  ft.body.replaceChildren();
  ft.dialog.showModal();
  fileTypesHost.postMessage({ op: 'fileTypes' });
}

// The checkbox columns explained (under the list, and as their headers' hints).
const Explained = {
  show: 'files of this type are listed in Imostra\'s panes and full screen. Off: left out, except where they belong to a picture or video that is shown (the same name: a RAW, another format), which they come along with.',
  open: 'Windows opens files of this type with Imostra (a double click or Enter in Explorer shows them in full screen). Off: Imostra is not the app Windows opens them with; the column Opens now with shows which one is.',
};

function buildFileTypes() {
  const d = ft.dialog = el('dialog', { className: 'ft' });
  const filter = el('input', { type: 'search', placeholder: 'Filter: an extension or a kind', spellcheck: false });
  filter.addEventListener('input', () => { ft.filter = filter.value.trim().toLowerCase(); render(); });
  ft.filterInput = filter;
  const head = el('div', { className: 'ft-head' }, el('h2', { textContent: 'File types' }), filter);
  const cols = [['extension', 'Extension'], ['kind', 'Kind'], ['show', 'Show in Imostra'], ['open', 'Open with Imostra'], ['opensWith', 'Opens now with'], ['', '']];
  const tr = el('tr');
  for (const [by, text] of cols) {
    const th = el('th', { textContent: text, title: by ? (Explained[by] ? Explained[by] + '\n' : '') + 'Click: sort by this column; again: the other way' : '' });
    if (by) th.addEventListener('click', () => { ft.sort = { by, desc: ft.sort.by === by ? !ft.sort.desc : false }; render(); });
    tr.append(th);
  }
  ft.body = el('tbody');
  const table = el('div', { className: 'ft-table' }, el('table', {}, el('thead', {}, tr), ft.body));
  // Buttons that act on the rows the filter shows.
  const shown = () => ft.rows.filter(visible);
  const both = (kind, on) => { for (const r of shown().filter(r => (r.own ? r.found ?? r.kind : r.kind) === kind)) { r.show = on; r.open = on; } render(); };
  const button = (text, title, fn) => { const b = el('button', { textContent: text, title }); b.addEventListener('click', fn); return b; };
  const tools = el('div', { className: 'ft-head' },
    'Show:', button('All', 'Show every row shown here', () => { for (const r of shown()) r.show = true; render(); }),
    button('None', 'Show none of the rows shown here', () => { for (const r of shown()) r.show = false; render(); }),
    'Open:', button('All', 'Open every row shown here with Imostra', () => { for (const r of shown()) r.open = true; render(); }),
    button('None', 'Open none of the rows shown here with Imostra', () => { for (const r of shown()) r.open = false; render(); }),
    'Both on:', ...[['image', 'Pictures'], ['raw', 'RAW'], ['video', 'Video'], ['audio', 'Sound']]
      .map(([kind, text]) => button(text, `Show and Open on for the ${text.toLowerCase()} shown here`, () => both(kind, true))));
  // Adding extensions of your own.
  const add = el('input', { type: 'text', placeholder: '*.music; .bmov; mp5', spellcheck: false, style: 'flex: 1; min-width: 12em' });
  const kind = el('select', {}, ...ownKinds.map(k => new Option(KindNames[k], k)));
  const addNow = () => addExtensions(add, kind.value);
  add.addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); addNow(); } });
  const adding = el('div', { className: 'ft-add' }, 'Add extensions:', add, 'as', kind, button('Add', 'Add these extensions as rows of their own', addNow));
  // The folder entry (3.5).
  ft.folderBox = el('input', { type: 'checkbox' });
  ft.folderBox.addEventListener('change', () => { ft.folderEntry = ft.folderBox.checked; });
  const folders = el('label', { className: 'ft-add' }, ft.folderBox, ' "Open with Imostra" on folders and drives in Explorer\'s menu (Windows 11: under Show more options)');
  ft.note = el('div', { className: 'ft-note' });
  ft.applyButton = button('Apply', 'Keep these choices; register Imostra with Windows for the rows with Open on', askApply);
  ft.cancelButton = button('Close', 'Close without changing anything', () => d.close());
  ft.foot = el('div', { className: 'ft-foot' }, el('span', { style: 'margin-right: auto' }), ft.applyButton, ft.cancelButton);
  // What the two checkbox columns do, under the list.
  const legend = el('div', { className: 'ft-legend' },
    el('p', {}, el('b', { textContent: 'Show in Imostra: ' }), Explained.show),
    el('p', {}, el('b', { textContent: 'Open with Imostra: ' }), Explained.open));
  d.append(head, tools, table, legend, adding, folders, ft.note, ft.foot);
  d.addEventListener('cancel', e => { if (ft.asking) { e.preventDefault(); endAsk(); } });
  document.body.append(d);
}

const kindOf = r => r.own ? r.kind === 'auto' ? `Automatic${r.found ? `: ${r.found === 'none' ? 'cannot show' : KindNames[r.found] ?? r.found}` : ': not yet known'}` : KindNames[r.kind] ?? r.kind : KindNames[r.kind] ?? r.kind;
const visible = r => !ft.filter || r.extension.includes(ft.filter) || kindOf(r).toLowerCase().includes(ft.filter);
const state = () => JSON.stringify([ft.rows.map(r => [r.extension, r.kind, r.show, r.open]), ft.folderEntry]);

function render() {
  const { by, desc } = ft.sort;
  const value = r => by === 'kind' ? kindOf(r) : by === 'opensWith' ? (r.opensWith ?? '') : by === 'show' || by === 'open' ? (r[by] ? 0 : 1) : r.extension;
  const rows = ft.rows.filter(visible).sort((a, b) => {
    const x = value(a), y = value(b);
    const c = typeof x === 'number' ? x - y : String(x).localeCompare(String(y), undefined, { numeric: true, sensitivity: 'base' });
    return (desc ? -c : c) || a.extension.localeCompare(b.extension);
  });
  ft.body.replaceChildren(...rows.map(r => {
    const tr = el('tr', { className: r.own ? 'ft-own' : '' });
    tr.dataset.ext = r.extension;
    let kindCell = kindOf(r);
    if (r.own) {
      kindCell = el('select', {}, ...ownKinds.map(k => new Option(k === 'auto' ? kindOf({ ...r, kind: 'auto' }) : KindNames[k], k)));
      kindCell.value = r.kind;
      kindCell.addEventListener('change', () => { r.kind = kindCell.value; r.found = null; changed(); });
    }
    const check = key => { const c = el('input', { type: 'checkbox', checked: !!r[key] }); c.addEventListener('change', () => { r[key] = c.checked; changed(); }); return c; };
    const opens = el('span', { textContent: r.imostra ? 'Imostra' : r.opensWith ?? '-', className: r.imostra ? 'ft-imostra' : '' });
    const extra = el('td');
    if (r.own) {
      const remove = el('button', { textContent: 'Remove', title: 'Take this extension of your own off the list (Apply: Imostra no longer opens it)' });
      remove.addEventListener('click', () => { ft.rows = ft.rows.filter(x => x !== r); render(); });
      extra.append(remove);
      if (r.kind === 'auto' && r.found) {
        const again = el('button', { textContent: 'Find again', title: 'Forget what was found: the next file of it decides' });
        again.addEventListener('click', () => { r.found = null; r.again = true; changed(); render(); });
        extra.append(' ', again);
      }
    }
    tr.append(el('td', { textContent: r.extension }), el('td', {}, kindCell), el('td', {}, check('show')), el('td', {}, check('open')), el('td', {}, opens), extra);
    return tr;
  }));
  changed();
}

function changed() {
  ft.cancelButton.textContent = state() === ft.before ? 'Close' : 'Cancel';
}

function addExtensions(input, kind) {
  const parts = input.value.split(';').map(t => t.trim()).filter(t => t);
  const normal = t => {
    let e = t.startsWith('*') ? t.slice(1) : t;
    if (e.startsWith('.')) e = e.slice(1);
    return e && !/[\\/:*?"<>|.\s]/.test(e) ? '.' + e.toLowerCase() : null;
  };
  const refused = [];
  let mark = null;
  for (const t of parts) {
    const ext = normal(t);
    if (!ext) { refused.push(t); continue; }
    const there = ft.rows.find(r => r.extension === ext);
    if (there) { mark = ext; continue; }
    ft.rows.push({ extension: ext, kind, own: true, show: true, open: false, opensWith: null, imostra: false, found: null });
    mark = ext;
  }
  input.value = refused.join('; ');
  ft.note.classList.toggle('ft-bad', refused.length > 0);
  ft.note.textContent = refused.length ? `Not an extension: ${refused.join(', ')} (no \\ / : * ? " < > | or space, no inner dot).` : '';
  ft.filter = '';
  ft.filterInput.value = '';
  render();
  const row = mark && ft.body.querySelector(`tr[data-ext="${CSS.escape(mark)}"]`);
  if (row) { row.classList.add('ft-mark'); row.scrollIntoView({ block: 'nearest' }); setTimeout(() => row.classList.remove('ft-mark'), 1500); }
}

// Apply asks first (3.1): what will be shown, hidden, opened and taken off.
function askApply() {
  ft.filter = '';
  ft.filterInput.value = '';
  render();
  const was = new Map(ft.original.map(r => [r.extension, r]));
  const list = (label, xs) => xs.length ? `${label} ${xs.slice(0, 8).join(', ')}${xs.length > 8 ? ` and ${xs.length - 8} more` : ''}` : '';
  const exts = f => ft.rows.filter(f).map(r => r.extension);
  const parts = [
    list('Show', exts(r => r.show && was.get(r.extension)?.show === false)),
    list('hide', exts(r => !r.show && was.get(r.extension)?.show !== false)),
    list('add', exts(r => !was.has(r.extension))),
    list('remove', [...was.keys()].filter(e => !ft.rows.some(r => r.extension === e))),
    list('open in Imostra', exts(r => r.open && !was.get(r.extension)?.open)),
    list('take Imostra off', [...was.values()].filter(r => r.open && !ft.rows.some(x => x.extension === r.extension && x.open)).map(r => r.extension)),
    ft.folderEntry !== ft.folderBefore ? (ft.folderEntry ? 'add' : 'remove') + ' "Open with Imostra" on folders' : '',
  ].filter(p => p);
  if (!parts.length && !ft.rows.some(r => r.again)) { ft.note.textContent = 'Nothing changed.'; return; }
  ft.asking = true;
  ft.note.classList.remove('ft-bad');
  ft.note.textContent = (parts.join('; ') || 'Find the kinds again') + '?';
  const yes = el('button', { textContent: 'Yes, apply' }), no = el('button', { textContent: 'No' });
  yes.addEventListener('click', () => { endAsk(); apply(); });
  no.addEventListener('click', endAsk);
  ft.foot.replaceChildren(el('span', { style: 'margin-right: auto' }), yes, no);
  yes.focus();
}

function endAsk() {
  ft.asking = false;
  ft.note.textContent = '';
  ft.foot.replaceChildren(el('span', { style: 'margin-right: auto' }), ft.applyButton, ft.cancelButton);
}

function apply() {
  const own = {};
  for (const r of ft.rows) if (r.own) own[r.extension] = r.again && r.kind === 'auto' ? 'auto:again' : r.kind;
  ft.note.textContent = 'Applying...';
  fileTypesHost.postMessage({
    op: 'fileTypesApply', own,
    hidden: ft.rows.filter(r => !r.show).map(r => r.extension),
    open: ft.rows.filter(r => r.open).map(r => r.extension),
    folderEntry: ft.folderEntry,
  });
}

fileTypesHost.addEventListener('message', e => {
  const m = e.data;
  if (m.event === 'explorerProjects') {
    explorerProjects = (m.list ?? []).map(p => ({ id: p.id, display: p.display }));
    for (const fill of projectSelects) fill();
    return;
  }
  if (!ft.dialog) return;
  if (m.event === 'fileTypes') {
    if (m.error) { ft.note.textContent = `The file types could not be read: ${m.error}`; ft.note.classList.add('ft-bad'); return; }
    ft.rows = m.rows.map(r => ({ ...r }));
    ft.original = m.rows.map(r => ({ ...r }));
    ft.folderEntry = ft.folderBefore = !!m.folderEntry;
    ft.folderBox.checked = ft.folderEntry;
    ft.debug = !!m.debug;
    ft.note.textContent = ft.pendingNote ?? (ft.debug ? 'A debug build: Show and your own extensions are applied, Open with Imostra and the folder entry are not registered.' : '');
    ft.pendingNote = null;
    ft.note.classList.remove('ft-bad');
    ft.before = state();
    render();
    return;
  }
  if (m.event === 'fileTypesApplied') {
    if (m.error) { ft.note.textContent = `Not applied: ${m.error}`; ft.note.classList.add('ft-bad'); return; }
    const notes = [m.refused, m.kept?.length ? `Windows still opens ${m.kept.join(', ')} with another app: confirm Imostra for them in Default apps (opened).` : ''].filter(t => t);
    if (!notes.length) return ft.dialog.close();
    ft.pendingNote = notes.join(' ');
    fileTypesHost.postMessage({ op: 'fileTypes' });   // the rows as they are now
  }
});
