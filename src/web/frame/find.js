// From Foldex src/web/find.js at d7e916d; plan numbers in it are Foldex's plans.
'use strict';
// The Find dialog (docs/plans/executed/06-PLAN-search-and-scrap.md 3.3, after xplorer2's "Find files or folders"): where and
// what to look for, and the scrap the results go into. Nothing opens until OK: then a new scrap (or the one chosen
// under Into) becomes the active pane and the results stream into it (ScrapView.search, app.js). A scrap keeps its
// search, so Search again opens this with it, into that scrap, cleared first.

// searches.json (SearchesFile.cs): kept for every project; `last` the options of the last search run, where a new Find
// starts (its folder is the active pane's).
let searches = { predefined: {}, lookIn: [], named: [] };
const SearchListMax = 20;   // earlier folders and names offered (chosen, not measured)

// `again`: a scrap whose search is opened again. The dialog in a modal floating window of its own (plan 14 3.7,
// findHere); a search saved there is kept here too.
async function openFind({ again = null } = {}) {
  const active = activeView();
  const saved = again ? layout.pane(again.id).search ?? {} : {};
  // Only the start's size and Sort when done start from the settings (plan 20 3.1, 3.6).
  const defaults = { ...SearchDefaults, startKB: settings.searchStartKB ?? SearchDefaults.startKB,
    sortWhenDone: settings.findSortWhenDone ?? SearchDefaults.sortWhenDone };
  const start = { ...defaults, ...(again ? saved : searches.last) };
  // Look in: the active pane's folder, or the active scrap (a search in its items); Search again: what it had.
  const lookScrap = again ? views.get(saved.lookInScrap) ?? null : active instanceof ScrapView ? active : null;
  if (!again) start.lookIn = lookScrap ? '' : currentFolder() ?? searches.lookIn[0] ?? '';
  // The kept filter sets, for the additional rules (plan 20 3.2), each with its lines in short.
  const ruleSets = filterSets.sets.map(s => ({ name: s.name, lines: s.lines,
    text: s.lines.map((l, k) => (k ? (l.join === 'or' ? 'Or ' : 'And ') : '') + filterLineText(l, filterFieldTitle)) }));
  const r = await dialogWindow('Find files or folders', { what: 'find', start, defaults, searches, ruleSets,
    lookScrap: lookScrap && { id: lookScrap.id, title: lookScrap.tabTitle() },
    scraps: scrapViews().map(v => ({ id: v.id, title: v.tabTitle() })), again: again?.id ?? null }, m => {
    searches = m.searches;
    post({ op: 'searchesSave', searches });
  });
  if (!r) return;
  remember(r.options);
  runSearch(r.options, views.get(r.options.lookInScrap) ?? null, r.into ? views.get(r.into) : null, r.clearFirst);
}

// The dialog itself (dialogpage.js, in its window): `a` from openFind. Its answer: { options, into, clearFirst }, or
// null for Cancel.
function findHere(a) {
  searches = a.searches;
  const start = a.start, again = a.again ? { id: a.again } : null;
  let lookScrap = a.lookScrap;
  const scrapLabel = v => `Scrap: ${v.title}`;

  const dialog = document.createElement('dialog');
  dialog.className = 'find';
  const form = document.createElement('form');
  form.method = 'dialog';
  const el = (tag, props = {}, ...kids) => {
    const e = Object.assign(document.createElement(tag), props);
    e.append(...kids);
    return e;
  };
  const check = (label, on) => {
    const box = el('input', { type: 'checkbox', checked: on });
    return [box, el('label', {}, box, ` ${label}`)];
  };
  const list = (id, values) => el('datalist', { id }, ...values.map(v => el('option', { value: v })));
  // In the order of the Tab key (3.3): Files, Folders, Regular expression and Fuzzy before Named, Containing text
  // (plan 20) right after it.
  const lookIn = el('input', { value: lookScrap ? scrapLabel(lookScrap) : start.lookIn, spellcheck: false });
  lookIn.setAttribute('list', 'find-lookin');
  const [subfolders, subfoldersLabel] = check('Search subfolders', start.subfolders);
  const depth = el('input', { type: 'radio', name: 'order', checked: start.depthFirst });
  const breadth = el('input', { type: 'radio', name: 'order', checked: !start.depthFirst });
  const [followLinks, followLinksLabel] = check('Follow links', start.followLinks);
  followLinksLabel.title = 'Into junctions and symbolic links too (what is in them found under the link); a link back up, or to a folder searched already, is not followed';
  const [useIndex, useIndexLabel] = check('Use search index', start.useIndex);
  useIndexLabel.title = 'Everything or the Windows Search index where they have the folder; off: Imostra walks the folders';
  const [files, filesLabel] = check('Files', start.files);
  const [folders, foldersLabel] = check('Folders', start.folders);
  const [regex, regexLabel] = check('Regular expression', start.regex);
  const fuzzy = el('input', { type: 'number', min: 0, max: 100, value: start.fuzzy, className: 'find-fuzzy',
    title: 'How closely a name must hold Named: 100 exactly; lower finds names with a few letters different' });
  const named = el('input', { value: start.named, spellcheck: false, className: 'find-named' });
  named.setAttribute('list', 'find-named');
  // Containing text (plan 20 3.1): the text, how it is read, which files, only their start.
  const text = el('input', { value: start.text ?? '', spellcheck: false, className: 'find-text',
    title: 'Files holding this text; empty: any. Normal: * any run of characters, ? one character, ; between alternatives' });
  text.setAttribute('list', 'find-text');
  const [textCase, textCaseLabel] = check('Case sensitive', start.textCase);
  const [textWord, textWordLabel] = check('Whole words', start.textWord);
  const radio = (group, label, on, title = '') => {
    const box = el('input', { type: 'radio', name: group, checked: on });
    return [box, el('label', { title }, box, ` ${label}`)];
  };
  const [modeNormal, modeNormalLabel] = radio('textMode', 'Normal', start.textMode === 'normal', '* any run of characters, ? one character, ; between alternatives');
  const [modeVerbatim, modeVerbatimLabel] = radio('textMode', 'Verbatim', start.textMode === 'verbatim', 'every character is itself');
  const [modeRegex, modeRegexLabel] = radio('textMode', 'Regular expression', start.textMode === 'regex');
  const [known, knownLabel] = radio('textFiles', 'Known files', !start.allFiles, 'the files Imostra reads as text: fast');
  const [allFiles, allFilesLabel] = radio('textFiles', 'All files (slower)', start.allFiles, "also Word, PDF and other files: their text through Windows' filters, else their bytes");
  const [startOnly, startOnlyLabel] = check('Only the start of a file:', start.startOnly);
  const startKB = el('input', { type: 'number', min: 1, step: 1, value: start.startKB, className: 'find-start',
    title: 'How much of each file is searched, in KB' });
  // Additional rules (plan 20 3.2): a kept filter set (made and changed in Manage filters, the same lines and editor),
  // its lines in short under it; tested on what the name finds, before the text.
  const ruleSets = a.ruleSets ?? [];
  const rulesBox = el('select', {}, el('option', { value: '', textContent: 'None' }),
    ...ruleSets.map(s => el('option', { value: s.name, textContent: s.name })));
  rulesBox.value = start.rules?.name && ruleSets.some(s => s.name === start.rules.name) ? start.rules.name : '';
  const rulesText = el('div', { className: 'find-rules' });
  const syncRules = () => rulesText.replaceChildren(...(ruleSets.find(s => s.name === rulesBox.value)?.text ?? [])
    .map(t => el('div', { textContent: t })));
  rulesBox.addEventListener('change', syncRules);
  const [sortWhenDone, sortWhenDoneLabel] = check('Sort when done', start.sortWhenDone);
  sortWhenDoneLabel.title = "When the search ends, the scrap is sorted by its sort; off: it keeps the order found";
  const predefined = el('select', {}, el('option', { value: '', textContent: '' }),
    ...Object.keys(searches.predefined).sort(collator.compare).map(n => el('option', { value: n, textContent: n })));
  const save = el('button', { type: 'button', textContent: 'Save' });
  const into = el('select', {}, el('option', { value: '', textContent: 'New scrap' }),
    ...a.scraps.map(v => el('option', { value: v.id, textContent: v.title })));
  into.value = again?.id ?? '';
  const [clearFirst, clearFirstLabel] = check('Clear the scrap first', !!again);
  const clearButton = el('button', { type: 'button', textContent: 'Clear' });
  const ok = el('button', { value: 'ok', textContent: 'OK' });
  const cancel = el('button', { value: 'cancel', textContent: 'Cancel', formNoValidate: true });

  const syncFuzzy = () => { fuzzy.disabled = regex.checked; };
  const syncClear = () => { clearFirst.disabled = !into.value; };
  const syncText = () => {
    const none = !text.value;
    for (const x of [textCase, textWord, modeNormal, modeVerbatim, modeRegex, known, allFiles, startOnly]) x.disabled = none;
    startKB.disabled = none || !startOnly.checked;
  };
  regex.addEventListener('change', syncFuzzy);
  text.addEventListener('input', syncText);
  startOnly.addEventListener('change', syncText);
  into.addEventListener('change', () => {
    clearFirst.checked = !!again && into.value === again.id;   // on for the scrap's own search again, else off
    syncClear();
  });
  lookIn.addEventListener('input', () => { if (lookScrap && lookIn.value !== scrapLabel(lookScrap)) lookScrap = null; });
  const fill = o => {
    subfolders.checked = o.subfolders;
    followLinks.checked = o.followLinks ?? true;
    depth.checked = o.depthFirst;
    breadth.checked = !o.depthFirst;
    useIndex.checked = o.useIndex;
    files.checked = o.files;
    folders.checked = o.folders;
    regex.checked = o.regex;
    fuzzy.value = o.fuzzy;
    named.value = o.named;
    text.value = o.text ?? '';
    textCase.checked = !!o.textCase;
    textWord.checked = !!o.textWord;
    modeNormal.checked = (o.textMode ?? 'normal') === 'normal';
    modeVerbatim.checked = o.textMode === 'verbatim';
    modeRegex.checked = o.textMode === 'regex';
    known.checked = !o.allFiles;
    allFiles.checked = !!o.allFiles;
    startOnly.checked = o.startOnly ?? true;
    startKB.value = o.startKB ?? a.defaults.startKB;
    sortWhenDone.checked = o.sortWhenDone ?? a.defaults.sortWhenDone;
    rulesBox.value = o.rules?.name && ruleSets.some(s => s.name === o.rules.name) ? o.rules.name : '';
    syncFuzzy();
    syncText();
    syncRules();
  };
  predefined.addEventListener('change', () => {
    const o = searches.predefined[predefined.value];
    if (!o) return;
    fill({ ...a.defaults, ...o });
    if (o.lookIn) {
      lookIn.value = o.lookIn;
      lookScrap = null;
    }
  });
  const options = () => ({
    lookIn: lookScrap ? null : lookIn.value.trim(), lookInScrap: lookScrap?.id ?? null,
    subfolders: subfolders.checked, followLinks: followLinks.checked, depthFirst: depth.checked, useIndex: useIndex.checked, files: files.checked,
    folders: folders.checked, regex: regex.checked, fuzzy: Math.min(100, Math.max(0, Number(fuzzy.value) || 0)), named: named.value.trim(),
    text: text.value, textCase: textCase.checked, textWord: textWord.checked,
    textMode: modeRegex.checked ? 'regex' : modeVerbatim.checked ? 'verbatim' : 'normal', allFiles: allFiles.checked,
    startOnly: startOnly.checked, startKB: Math.max(1, Math.round(Number(startKB.value) || a.defaults.startKB)),
    sortWhenDone: sortWhenDone.checked,
    rules: (s => s ? { name: s.name, lines: s.lines } : null)(ruleSets.find(s => s.name === rulesBox.value)),
  });
  save.addEventListener('click', async () => {
    const name = await askTextOver(dialog, 'Name of this search', predefined.value);
    if (!name) return;
    const o = options();
    delete o.lookInScrap;
    if (lookScrap) delete o.lookIn;
    searches.predefined = { ...searches.predefined, [name]: o };
    askWindow({ searches });
    if (![...predefined.options].some(x => x.value === name)) predefined.append(el('option', { value: name, textContent: name }));
    predefined.value = name;
  });
  clearButton.addEventListener('click', () => {
    fill(a.defaults);
    predefined.value = '';
    named.focus();
  });

  form.append(
    el('div', { className: 'find-row' }, el('span', { className: 'find-label', textContent: 'Look in' }), lookIn),
    el('div', { className: 'find-row find-checks' }, subfoldersLabel, el('label', {}, depth, ' Go depth first'),
      el('label', {}, breadth, ' Breadth first'), followLinksLabel, useIndexLabel),
    el('div', { className: 'find-row find-checks' }, filesLabel, foldersLabel, regexLabel,
      el('label', { className: 'find-fuzzy-label' }, 'Fuzzy ', fuzzy)),
    el('div', { className: 'find-row' }, el('span', { className: 'find-label', textContent: 'Named' }), named),
    el('div', { className: 'find-row' }, el('span', { className: 'find-label', textContent: 'Containing' }), text),
    el('div', { className: 'find-row find-checks' }, textCaseLabel, textWordLabel, modeNormalLabel, modeVerbatimLabel, modeRegexLabel),
    el('div', { className: 'find-row find-checks' }, knownLabel, allFilesLabel, el('span', { className: 'find-gap' }),
      startOnlyLabel, startKB, el('span', { textContent: 'KB' })),
    el('div', { className: 'find-row' }, el('span', { className: 'find-label', textContent: 'Rules' }), rulesBox),
    rulesText,
    el('div', { className: 'find-row' }, el('span', { className: 'find-label', textContent: 'Predefined' }), predefined, save),
    el('div', { className: 'find-row' }, el('span', { className: 'find-label', textContent: 'Into' }), into, clearFirstLabel),
    el('div', { className: 'ask-buttons' }, clearButton, sortWhenDoneLabel, el('span', { className: 'find-gap' }), ok, cancel),
    list('find-lookin', searches.lookIn), list('find-named', searches.named), list('find-text', searches.text ?? []));
  dialog.append(el('div', { className: 'find-title', textContent: 'Find files or folders' }), form);
  document.body.append(dialog);
  syncFuzzy();
  syncClear();
  syncText();
  syncRules();
  dialog.showModal();
  named.select();   // the keyboard in Named (3.3)

  form.addEventListener('submit', e => {
    if (e.submitter !== ok) return;
    const o = options();
    if (!o.files && !o.folders) {
      e.preventDefault();
      return status('Find: Files, Folders or both.', true);
    }
    if (!lookScrap && !o.lookIn) {
      e.preventDefault();
      lookIn.focus();
      return status('Find: a folder to look in.', true);
    }
    try { new RegExp(searchExpression(o.text, o.textMode, o.textWord) ?? ''); }
    catch {
      e.preventDefault();
      text.focus();
      return status('Find: the containing text is no regular expression.', true);
    }
  });
  return new Promise(resolve => dialog.addEventListener('close', () => {
    dialog.remove();
    resolve(dialog.returnValue === 'ok' ? { options: options(), into: into.value, clearFirst: clearFirst.checked } : null);
  }, { once: true }));
}

// The folder and the name go to the front of their lists; the options, without the folder, are where the next Find
// starts.
function remember(o) {
  const front = (list, value) => value ? [value, ...list.filter(v => v.toLowerCase() !== value.toLowerCase())].slice(0, SearchListMax) : list;
  const { lookIn, lookInScrap, ...last } = o;
  searches = { ...searches, lookIn: front(searches.lookIn, o.lookIn), named: front(searches.named, o.named),
    text: front(searches.text ?? [], o.text), last };
  post({ op: 'searchesSave', searches });
}

// The search runs (3.4): into a new scrap at the right of the active pane in the center (or of the center's first
// pane: one docked at a side has no room), or into the one chosen (cleared first when asked); that scrap becomes the
// active pane. A search in a scrap tests only that scrap's items.
function runSearch(o, lookScrap, target, clearFirst) {
  const within = lookScrap ? lookScrap.all.map(x => x.id) : null;
  const beside = docks.areaOf(activePane) === 'center' ? activePane : docks.panes().find(p => docks.areaOf(p) === 'center' && docks.visible(p));
  const scrap = target ?? newScrap(searchScrapName(o.named, o.text),beside ? { pane: beside, side: 'right' } : { area: 'center' });
  if (target) {
    showPane(target.id);
    if (clearFirst) target.clear();
  }
  scrap.search({ ...o, within });
}

// A name asked while the Find dialog is open: the small dialog on top of it (in its window).
function askTextOver(dialog, title, value) {
  return askText(title, value).then(name => {
    dialog.querySelector('.find-named')?.focus();
    return name;
  });
}
