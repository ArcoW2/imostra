'use strict';
// Change date taken (docs/plans/16-PLAN-change-date-taken.md), the window's side: which files (the selected pictures
// and videos, a stack's other files with them), their dates taken read, the dialog (datechangedialog.js, in a modal
// floating window) opened with them; the action, its ribbon icon and its item in the items' menu.

const DateVideoProp = 'System.Media.DateEncoded';   // a video's date taken as Windows has it (Media created)
const DateKinds = ['image', 'raw', 'video'];

// The property a file's date taken is.
const dateTakenProp = name => mediaKind(name) === 'video' ? DateVideoProp : TakenProp;

// The files of the active pane's selected items: each picture or video, and a stack's other files (its RAW, a burst's
// shots: one shot's files move together, 3.1); folders and other files counted as left out.
function dateChangeTargets(v) {
  const find = id => v.entries.find(x => same(x.id, id)) ?? v.all?.find(x => same(x.id, id));
  const files = [], seen = new Set();
  let others = 0;
  const add = x => {
    if (!x || x.folder || !DateKinds.includes(mediaKind(x.name)) || seen.has(x.id.toLowerCase())) return false;
    seen.add(x.id.toLowerCase());
    files.push(x);
    return true;
  };
  for (const id of v.ids?.() ?? []) {
    const x = find(id);
    if (!add(x) && !seen.has(id.toLowerCase())) { others++; continue; }
    for (const f of v.mediaStacks?.get(x.id) ?? []) add(find(f));
  }
  return { files, others };
}

// Change date taken... (Home > Organize, the items' menu): the dialog for the active pane's selected pictures and videos.
async function openDateChange() {
  const v = activeView();
  if (!v || v instanceof PreviewView) return;
  const t = dateChangeTargets(v);
  if (!t.files.length) return status('No picture or video selected.', true);
  await askPropList();
  const wanted = [TakenProp, DateVideoProp];
  const lacking = t.files.filter(x => wanted.some(n => !(x.props && n in x.props)));
  if (lacking.length) await v.askProps(lacking, wanted);
  const focus = focusedItem()?.id;
  const files = t.files.map(x => {
    const prop = dateTakenProp(x.name);
    return { id: x.id, name: x.name, prop, ms: rawDate(x, prop), raw: mediaKind(x.name) === 'raw' };
  });
  const n = files.length;
  await dialogWindow(`Change date taken of ${n} file${n > 1 ? 's' : ''}`, {
    what: 'dateChange', files, focus: Math.max(0, files.findIndex(f => same(f.id, focus))), others: t.others,
    last: settings.dateChangeLast ?? null, presets: settings.dateChangePresets ?? {}, size: settings.dateChangeSize ?? null,
    rawSidecar: settings.rawChanges !== 'raw',
  }, async m => {
    if (m.save) for (const [name, value] of Object.entries(m.save)) setSetting(name, value);
    return {};
  });
  v.body?.focus();
}

// Whether the active pane has a picture or video selected.
const dateChangeEnabled = () => {
  const v = activeView();
  // Not a media server's item: its file cannot be written (docs/plans/executed/22-PLAN-media-server.md 3.4).
  if (typeof anyOnServer === 'function' && anyOnServer()) return false;
  return !!v && !(v instanceof PreviewView) && (isPaged(v) || dateChangeTargets(v).files.length > 0);
};

// The action, its icon (a calendar with a clock hand), its run in the page of the active pane when that is a page of
// its own (pagedviews.js PageActions). Each part only where its file is loaded (the tests load actions.js or
// ribbonicons.js alone).
if (typeof action === 'function') action('dates.change', { title: 'Change date taken...', group: 'items',
  hint: 'the date taken of the selected pictures and videos: a fixed date or time, or shifted; the files\' and their other dates along when you choose',
  enabled: dateChangeEnabled, run: () => openDateChange() });
if (typeof RIBBON_ICONS !== 'undefined') RIBBON_ICONS.buttons['dates.change'] = ['Date taken',
  '<rect x="1.5" y="2.5" width="13" height="12" rx="1"/><path d="M1.5 6h13M5 1v3M11 1v3"/><path d="M8 8.5V11h2"/>'];
if (typeof PageActions !== 'undefined') PageActions.add('dates.change');

// The items' menu (Windows' menu, in its Imostra part): Change date taken... when a picture or video is among the items.
if (typeof itemMenu === 'function')
  addEventListener('DOMContentLoaded', () => {
    const before = itemMenu;
    itemMenu = msg => {
      if ((msg?.ids ?? []).some(id => DateKinds.includes(mediaKind(id.split('\\').pop()))))
        msg = { ...msg, imostraOwn: [...msg.imostraOwn ?? [], { label: 'Change date taken...', action: 'dates.change' }] };
      return before(msg);
    };
  });
