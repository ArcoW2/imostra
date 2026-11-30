// From Foldex src/web/renamedialog.js at d7e916d; plan numbers in it are Foldex's plans.
'use strict';
// The Rename dialog (docs/plans/executed/21-PLAN-multi-rename.md 3.1): F2 with more than one item selected. Imostra:
// Search in, Search for and Replace with (renamer.js; docs/plans/executed/15-PLAN-rename-dialog.md), the tokens picked from a list,
// and the preview: every item with its new name, live, the ones that would go
// wrong marked; nothing is renamed before Rename. Companions (the files beside one with the same name and another
// extension) go along as the setting renameCompanions says. Saved renames are kept for every project (renames.json).
// The dialog is in a modal floating window of its own (plan 14 3.7, renameHere); the preview and the tokens' examples
// are made here, where the items are, and asked for by the window.

let renames = { predefined: {} };   // renames.json (RenamesFile.cs); Imostra: its size, the dialog's window's

// Imostra: a rename as Search in, Search for and Replace with (docs/plans/executed/15-PLAN-rename-dialog.md 3.7); Foldex's dialog
// differs from here on.
const RenameDefaults = { searchIn: 'name', find: '$B', regex: false, matchCase: false, every: false, template: '$B', step: 1,
  counter: { start: 1, digits: 1 }, companions: true };
// What Search in fills in Search for, per token syntax.
const SearchTokens = { dollar: { name: '$B', ext: '$E', whole: '$N' }, bracket: { name: '[N]', ext: '[E]', whole: '[N].[E]' } };
const TakenProp = 'System.Photo.DateTaken';

// A column by the title its header shows (Date taken, Size, ...): its id (Imostra's own or Windows' property).
function columnByTitle(title) {
  const t = title.toLowerCase();
  return OwnColumns.find(c => c.title.toLowerCase() === t)?.id ?? propList?.find(p => p.title.toLowerCase() === t)?.name ?? null;
}

// A date column's value of an entry in ms, or null.
function rawDate(x, id) {
  if (!id) return null;
  const v = id.includes('.') ? x.props?.[id]?.[1] : x[id];
  return typeof v === 'number' ? v : null;
}

// An entry as renamer.js takes it. Imostra: `picture`, the entry whose date taken it takes when it has none (a
// sidecar; 3.5).
function renameItem(x, picture = null) {
  const parts = x.id.replace(/\\+$/, '').split('\\');
  const from = id => picture && id === TakenProp && rawDate(x, id) == null ? picture : x;
  return {
    id: x.id, name: x.name, folder: !!x.folder, parent: parts.at(-2) ?? '', grandparent: parts.at(-3) ?? '',
    value: (column, format) => {
      const id = columnByTitle(column) ?? column, y = from(id);
      const ms = rawDate(y, id);
      if (format && ms != null && (columnInfo(id).kind === 'date' || id.includes('Date'))) return formatDate(ms, format);
      return columnText(y, id) || '';
    },
    date: column => {
      const id = columnByTitle(column) ?? column;
      return rawDate(from(id), id);
    },
  };
}

// The tokens of the syntax in use, for the list: [label, token]; dates with a format of their own.
function renameTokens(syntax) {
  const tc = syntax === 'bracket';
  const col = (name, format) => tc ? `[=${name}${format ? ':' + format : ''}]` : `\${${name}${format ? ':' + format : ''}}`;
  // Imostra: a date's formats, then the same date changed (docs/plans/executed/15-PLAN-rename-dialog.md 3.10).
  const dates = name => [...DateFormats.map(f => [`${name} as ${f}`, col(name, f)]),
    [`${name} an hour back`, col(name, 'yyyyMMdd_HHmmss;hour:-1')], [`${name} an hour on`, col(name, 'yyyyMMdd_HHmmss;hour:1')],
    [`${name} a day on`, col(name, 'yyyy-MM-dd;day:1')], [`${name} a day on, an hour back`, col(name, 'yyyyMMdd_HHmmss;day:1;hour:-1')],
    [`${name} a year back`, col(name, 'yyyy-MM-dd;year:-1')],
    [`${name}, the camera at 1900-01-01 when it was 2026-05-01`, col(name, 'yyyy-MM-dd;base:1900-01-01=2026-05-01')],
    [`${name}, the camera at 1900-01-01 00.00 when it was 2026-05-01 09.30`, col(name, 'yyyyMMdd_HHmmss;base:1900-01-01 00.00=2026-05-01 09.30')]];
  return [
    ['Name (without the extension)', tc ? '[N]' : '$B'], ['Extension', tc ? '[E]' : '$E'], ['Whole name', tc ? '[N].[E]' : '$N'],
    ['Parent folder', tc ? '[P]' : '$P'], ['Folder above that', tc ? '[G]' : '$G'],
    ['Counter', tc ? '[C]' : '$001'], ['Counter from 101', tc ? '[C]' : '$101'],
    ['First three characters of the name', tc ? '[N1-3]' : '$B[1:3]'], ['Last three characters of the name', tc ? '[N-3,3]' : '$B[-3:3]'],
    ...tc ? [] : [['Last character of the extension', '$E[-1:1]'], ['First four characters of the folder', '$P[1:4]']],
    ['The name in upper case', tc ? '[N]:upper' : '$B:upper'], ['The name in lower case', tc ? '[N]:lower' : '$B:lower'],
    ['The name with First Letters Up', tc ? '[N]:title' : '$B:title'], ['The extension in lower case', tc ? '[E]:lower' : '$E:lower'],
    ['Date found (in what Search for matched)', dates('Date found')], ['Date taken', dates('Date taken')],
    ['Date modified', dates('Date modified')], ['Date created', dates('Date created')],
    ['Author', col('Authors')], ['Title', col('Title')], ['Camera model', col('Camera model')], ['Dimensions', col('Dimensions')],
    [tc ? 'A [' : 'A $', tc ? '[[' : '$$'],
  ];
}

// Imostra: whether a Replace with has a counter token (Step enabled; 3.3).
function hasCounter(template, syntax) {
  return [...template.matchAll(new RegExp((syntax === 'bracket' ? BracketToken : DollarToken).source, 'g'))]
    .some(m => syntax === 'bracket' ? m[5] === 'C' : !!m[2]);
}

// Imostra: `companions` given by the caller (a group's pane: off; docs/plans/executed/12-PLAN-accompanying-images.md 3.10).
// Imostra: the dialog opens with the settings it had when it last closed, Rename or Cancel (renames.json `last`;
// docs/plans/executed/15-PLAN-rename-dialog.md 3.11); companions forced off by the caller are not kept as the last.
async function openRenameMany(view, ids, companions = null) {
  const entries = view.entries.filter(x => ids.some(id => same(id, x.id)));
  if (entries.length < 2) return;
  await askPropList();
  const syntax = settings.renameTokens === 'bracket' ? 'bracket' : 'dollar';
  const last = renames.last ? renameFromOld(renames.last, syntax) : null;
  const o = { ...RenameDefaults, find: SearchTokens[syntax].name, template: SearchTokens[syntax].name, ...last, syntax,
    counter: { ...RenameDefaults.counter, ...last?.counter },
    companions: companions ?? last?.companions ?? settings.renameCompanions !== false };

  // The names in each folder now (for "exists in that folder"): the pane's own items for its folder; for items of
  // other folders (a scrap) what the host says is there.
  const existing = new Map();
  const folderKey = id => id.replace(/\\[^\\]*$/, '').toLowerCase();
  if (view.location) existing.set(view.location.replace(/\\+$/, '').toLowerCase(), new Set(view.all.map(x => x.name.toLowerCase())));

  // The values the tokens and the date ask for, read for every item once; the preview waits for them.
  // Imostra: the files of the same name beside each one too, for a sidecar's date taken (docs/plans/executed/15-PLAN-rename-dialog.md 3.5).
  const wanted = [TakenProp, 'System.Author', 'System.Title', 'System.Photo.CameraModel', 'System.Image.Dimensions'];
  const around = [...view.entries, ...view.all ?? []];
  const sameName = x => !x.folder ? around.filter(c => c !== x && !c.folder && folderKey(c.id) === folderKey(x.id)
    && splitName(c.name).base.toLowerCase() === splitName(x.name).base.toLowerCase()) : [];
  const lacking = [...new Set([...entries, ...entries.flatMap(sameName)])].filter(x => wanted.some(n => !(x.props && n in x.props)));
  const propsRead = lacking.length ? view.askProps(lacking, wanted) : null;
  // The picture whose date taken a file without one takes: the first of the same name with one, in the pane's order.
  const pictureOf = x => rawDate(x, TakenProp) == null ? sameName(x).find(c => rawDate(c, TakenProp) != null) ?? null : null;

  // Every item with its new name for the settings `s`.
  const previewOf = s => {
    // Imostra: the counter's number per item from the view when it says (a stack's files: one number per shot), when
    // companions keep one name (3.4).
    const preview = renamePreview(entries.map(x => renameItem(x, pictureOf(x))), s, existing, s.companions ? view.renameIndexes?.(entries) : null);
    // Companions along: the files beside a file whose name before the extension changes, with that name (3.5).
    if (s.companions) {
      const chosen = new Set(entries.map(x => x.id.toLowerCase()));
      for (const r of [...preview]) {
        const x = entries.find(e => e.id === r.id);
        if (!r.changed || r.problem || x.folder) continue;
        const before = splitName(x.name).base, after = splitName(r.to).base;
        if (before === after) continue;
        for (const c of view.all ?? view.entries)
          if (!c.folder && !chosen.has(c.id.toLowerCase()) && folderKey(c.id) === folderKey(x.id) && splitName(c.name).base.toLowerCase() === before.toLowerCase()) {
            const to = `${after}.${splitName(c.name).ext}`;
            preview.push({ id: c.id, name: c.name, to, changed: true, companion: true,
              problem: existing.get(folderKey(c.id))?.has(to.toLowerCase()) && to.toLowerCase() !== c.name.toLowerCase() ? 'exists in that folder' : null });
          }
      }
    }
    return preview;
  };
  // The token list, each token with what it gives for the first item.
  const tokensOf = s => {
    const first = renameItem(entries[0], pictureOf(entries[0]));
    const token = (label, t) => ({ label, token: t, sample: expandTokens(t, first, 0, s) });
    return renameTokens(syntax).map(([label, t]) => Array.isArray(t) ? { label, items: t.map(([l, x]) => token(l, x)) } : token(label, t));
  };

  const r = await dialogWindow(`Rename ${entries.length} items`, { what: 'rename', o, renames }, async m => {
    // Imostra: the window's size and the settings when it closes, kept for the next time (3.1, 3.11).
    if (m.size) {
      const kept = m.last && { ...m.last, companions: companions === false ? renames.last?.companions ?? true : m.last.companions };
      renames = { ...renames, size: m.size, ...kept && { last: kept } };
      return void post({ op: 'renamesSave', renames });
    }
    if (m.renames) {
      renames = m.renames;
      return void post({ op: 'renamesSave', renames });
    }
    if (propsRead) await propsRead;
    return { preview: previewOf(m.settings), tokens: tokensOf(m.settings) };
  });
  if (!r) return;
  const todo = previewOf(r.settings).filter(x => x.changed && !x.problem);
  // A changed extension asks first, once for all (as the rename in place).
  if (todo.some(x => !entries.find(e => e.id === x.id)?.folder && splitName(x.to).ext.toLowerCase() !== splitName(x.name).ext.toLowerCase())
    && !await askYes('If you change a file name extension, the file might become unusable. Are you sure you want to change it?'))
    return view.body.focus();
  post({ op: 'renameMany', renames: todo.map(x => [x.id, x.to]) });
  status(`Renaming ${todo.length} items...`);
  view.body.focus();
}

// The dialog itself (dialogpage.js, in its window): `a` from openRenameMany. Its answer: { settings }, or null for
// Cancel. Imostra: Search in, Search for, Replace with (docs/plans/executed/15-PLAN-rename-dialog.md 3.7); a window you can resize,
// its size kept (3.1).
function renameHere(a) {
  renames = a.renames;
  const o = a.o, syntax = o.syntax, searchTokens = SearchTokens[syntax];
  const el = (tag, props = {}, ...kids) => {
    const e = Object.assign(document.createElement(tag), props);
    e.append(...kids);
    return e;
  };
  const select = (options, value) => {
    const s = el('select', {}, ...Object.entries(options).map(([v, label]) => el('option', { value: v, textContent: label })));
    s.value = value;
    return s;
  };
  const check = (label, on) => {
    const box = el('input', { type: 'checkbox', checked: on });
    return [box, el('label', {}, box, ` ${label}`)];
  };
  const num = (value, width = '4.5em') => Object.assign(el('input', { type: 'number', value }), { style: `width: ${width}` });

  const dialog = el('dialog', { className: 'find rename-many resizable' });
  dialog.dataset.size = Array.isArray(renames.size) ? renames.size.join(',') : '';
  const form = el('form', { method: 'dialog' });
  const searchIn = select(RenameSearchIn, o.searchIn);
  const find = el('input', { value: o.find, spellcheck: false, className: 'rn-template' });
  const [regex, regexLabel] = check('Regular expression', o.regex), [matchCase, caseLabel] = check('Case counts', o.matchCase);
  const every = select({ first: 'The first match', every: 'Every match' }, o.every ? 'every' : 'first');
  every.style.flex = 'none';
  const template = el('input', { value: o.template, spellcheck: false, className: 'rn-template' });
  // The token list: a drop-down (a menu of the page would open under the dialog), each token with what it gives for
  // the first item; choosing one puts it in at the cursor of Find or Replace with, the one last in use (3.3).
  const tokens = el('select', { className: 'rn-tokens', title: 'Pick a token to put in at the cursor' });
  const step = num(o.step ?? 1), counterStart = num(o.counter?.start ?? 1), counterDigits = num(o.counter?.digits ?? 1);
  const [companions, companionsLabel] = check('Files of the same name with another extension keep one name, counter included', o.companions);
  const predefined = el('select', {}, el('option', { value: '', textContent: '' }),
    ...Object.keys(renames.predefined).sort(collator.compare).map(n => el('option', { value: n, textContent: n })));
  const save = el('button', { type: 'button', textContent: 'Save' });
  const count = el('span', { className: 'rn-count' });
  const list = el('div', { className: 'rn-list' });
  const ok = el('button', { value: 'ok', textContent: 'Rename' });
  const cancel = el('button', { value: 'cancel', textContent: 'Cancel', formNoValidate: true });

  const row = (label, ...kids) => el('div', { className: 'find-row' }, el('span', { className: 'find-label', textContent: label }), ...kids);
  const span = text => el('span', { textContent: text });
  form.append(
    row('Search in', searchIn),
    row('Search for', find, regexLabel, caseLabel, every),
    row('Replace with', template, tokens, el('label', {}, 'step ', step),
      // The bracket tokens' [C] has no start and digits of its own.
      ...syntax === 'bracket' ? [span(' start '), counterStart, span(' digits '), counterDigits] : []),
    el('div', { className: 'find-row find-checks' }, companionsLabel),
    row('Predefined', predefined, save),
    el('div', { className: 'find-row' }, count), list,
    el('div', { className: 'ask-buttons' }, el('span', { className: 'find-gap' }), ok, cancel));
  dialog.append(el('div', { className: 'find-title', textContent: 'Rename' }), form);
  document.body.append(dialog);

  // The settings as the fields have them.
  const settingsNow = () => ({
    searchIn: searchIn.value, find: find.value, regex: regex.checked, matchCase: matchCase.checked, every: every.value === 'every',
    template: template.value, step: Number(step.value) || 1,
    counter: { start: Number(counterStart.value) || 0, digits: Math.max(1, Number(counterDigits.value) || 1) },
    syntax, companions: companions.checked,
  });
  const fill = s => {
    searchIn.value = s.searchIn; find.value = s.find; regex.checked = s.regex; matchCase.checked = s.matchCase;
    every.value = s.every ? 'every' : 'first'; template.value = s.template; step.value = s.step;
    counterStart.value = s.counter.start; counterDigits.value = s.counter.digits; companions.checked = s.companions;
  };

  // The preview and the tokens' examples, from the window's page; only the last one asked is shown.
  let asked = 0;
  const update = async () => {
    const s = settingsNow();
    // What does not apply is disabled (3.2): Step without a counter token, the checks without a Find.
    step.disabled = !hasCounter(s.template, syntax);
    matchCase.disabled = every.disabled = !s.find;
    const n = ++asked;
    const got = await askWindow({ settings: s });
    if (n !== asked) return;
    const preview = got.preview ?? [];
    const changed = preview.filter(r => r.changed), wrong = preview.filter(r => r.problem);
    count.textContent = `${changed.length} of ${preview.length} renamed` + (wrong.length ? `; ${wrong.length} cannot be: see the marked lines` : '');
    ok.disabled = !changed.length || wrong.length > 0;
    list.replaceChildren(el('div', { className: 'rn-head' }, el('span', { textContent: 'Now' }), el('span', { textContent: 'New name' })),
      ...preview.map(r => el('div', { className: 'rn-row' + (r.changed ? '' : ' same') + (r.problem ? ' wrong' : '') + (r.companion ? ' companion' : ''),
        title: r.problem ? `Cannot be: ${r.problem}` : r.companion ? 'A companion: renamed along' : '' },
        el('span', { textContent: r.name }), el('span', { textContent: r.to + (r.problem ? `  (${r.problem})` : '') }))));
    const option = t => el('option', { value: t.token, textContent: `${t.label}   ${t.token}   ${t.sample}` });
    tokens.replaceChildren(el('option', { value: '', textContent: 'Tokens...' }), ...(got.tokens ?? []).map(t => t.items
      ? el('optgroup', { label: t.label }, ...t.items.map(option)) : option(t)));
  };
  let timer = 0;
  const later = () => { clearTimeout(timer); timer = setTimeout(update, 80); };
  form.addEventListener('input', later);
  form.addEventListener('change', later);

  // Search in fills in Search for with its token when Search for is empty or another place's token; text typed there
  // stays (.JPG looked for in the filename). Search for changed: Search in stays.
  searchIn.addEventListener('change', () => {
    const now = find.value.trim();
    if (!now || Object.values(searchTokens).some(t => t.toLowerCase() === now.toLowerCase())) {
      find.value = searchTokens[searchIn.value];
      regex.checked = false;
    }
  });

  // The cursor's place in Find or Replace with, the one last in use, kept for the token list.
  let field = template, cursor = null;
  for (const f of [find, template]) f.addEventListener('blur', () => { field = f; cursor = [f.selectionStart, f.selectionEnd]; });
  tokens.addEventListener('change', () => {
    const token = tokens.value;
    tokens.value = '';
    if (!token) return;
    const [at, end] = cursor ?? [field.value.length, field.value.length];
    field.value = field.value.slice(0, at) + token + field.value.slice(end);
    field.focus();
    field.setSelectionRange(at + token.length, at + token.length);
    field.dispatchEvent(new Event('input', { bubbles: true }));
  });

  // A saved rename of the old form read as Search in, Search for and Replace with (renamer.js renameFromOld); saved again
  // in the new form.
  predefined.addEventListener('change', () => {
    const s = renames.predefined[predefined.value];
    if (s) {
      const n = renameFromOld(s, syntax);
      fill({ ...RenameDefaults, ...n, counter: { ...RenameDefaults.counter, ...n.counter } });
    }
    update();
  });
  save.addEventListener('click', async () => {
    const name = await askText('Name of this rename', predefined.value);
    template.focus();
    if (!name) return;
    const s = settingsNow();
    delete s.syntax;
    renames = { ...renames, predefined: { ...renames.predefined, [name]: s } };
    askWindow({ renames });
    if (![...predefined.options].some(x => x.value === name)) predefined.append(el('option', { value: name, textContent: name }));
    predefined.value = name;
  });

  ok.disabled = true;
  // Shown with the first preview in it: the window takes its size from it, and that is its smallest (3.1).
  update().finally(() => {
    dialog.showModal();
    template.select();
  });

  form.addEventListener('submit', e => {
    if (e.submitter === ok && ok.disabled) e.preventDefault();
  });
  return new Promise(resolve => dialog.addEventListener('close', () => {
    // The window's size and the settings kept for the next time, also on Cancel (3.1, 3.11).
    const last = settingsNow();
    delete last.syntax;
    askWindow({ size: [innerWidth, innerHeight], last });
    dialog.remove();
    resolve(dialog.returnValue === 'ok' ? { settings: settingsNow() } : null);
  }, { once: true }));
}
