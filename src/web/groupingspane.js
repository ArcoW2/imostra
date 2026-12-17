'use strict';
// Manage groupings, the page of its pane (docs/plans/executed/26-PLAN-grouping-sets.md 3.7; its pane: media.js GroupingsView),
// docked in a frame of its window's page or floating; laid out as Foldex's Manage colouring. At the left the grouping
// sets (the shipped ones read-only: copy one to change it), at the right the set chosen: its groupings in the order
// they are applied, and under them the grouping chosen: its name, its lines (and, or, not, brackets, the test and its
// text) and its choices for the main picture with their weights. Every change is written at once (save); the panes
// using the set follow.

let groupings = { sets: [], default: null };
let pane = null;          // { id, title, set, sample }: the pane it was opened for, its set's name, its focused file's name
let chosenSet = null;     // a set's name
let chosenGrouping = 0;

const manageEl = document.getElementById('manage');
const clone = x => JSON.parse(JSON.stringify(x));
const setNamed = name => groupings.sets.find(s => s.name.toLowerCase() === String(name ?? '').toLowerCase()) ?? null;
const el = (tag, props = {}, ...kids) => { const e = Object.assign(document.createElement(tag), props); e.append(...kids); return e; };

paneHandlers.groupings = m => {
  groupings = m.groupings ?? groupings;
  if (m.pane !== undefined) pane = m.pane;
  if (m.split) manageEl.style.setProperty('--cs-left', `${m.split}px`);
  if (m.first || !setNamed(chosenSet)) chosenSet = (pane?.set && setNamed(pane.set)?.name) ?? groupings.default ?? groupings.sets[0]?.name ?? null;
  draw();
};

// A name or a Yes asked of the window's page: its answer.
let asks = 0;
const asked = new Map();
function askWindowPage(m) {
  const req = ++asks;
  toWindow({ kind: 'ask', req, ...m });
  return new Promise(resolve => asked.set(req, resolve));
}
paneHandlers.answer = m => { asked.get(m.req)?.(m.value ?? null); asked.delete(m.req); };
const askText = (title, value) => askWindowPage({ what: 'text', title, value });
const askYes = async title => !!await askWindowPage({ what: 'yes', title });

// Written: every set not shipped, and the default; the window's page sends it on to the host.
function save() { toWindow({ kind: 'save', groupings: { sets: groupings.sets.filter(s => !s.shipped), default: groupings.default } }); }
// A change of the set chosen (not a shipped one), written and drawn.
function change(edit, redraw = true) {
  const set = setNamed(chosenSet);
  if (!set || set.shipped) return;
  edit(set);
  save();
  if (redraw) draw();
}
const freeName = base => { let name = base, n = 2; while (setNamed(name)) name = `${base} (${n++})`; return name; };

function draw() {
  drawSets();
  drawSet();
}

// ---------- The sets ----------

function drawSets() {
  const list = manageEl.querySelector('.cs-setlist');
  list.replaceChildren(...groupings.sets.map(s => {
    const marks = [s.shipped ? 'shipped' : '', s.name === groupings.default ? 'default' : '', pane && (pane.set ?? groupings.default) === s.name ? 'this pane' : '']
      .filter(Boolean).join(', ');
    const row = el('div', { className: 'cs-row cs-setrow' + (s.name === chosenSet ? ' selected' : '') },
      el('span', { className: 'cs-name', textContent: s.name + (marks ? ` (${marks})` : '') }));
    row.addEventListener('click', () => { chosenSet = s.name; chosenGrouping = 0; draw(); });
    return row;
  }));
  const own = groupings.sets.filter(s => !s.shipped);
  const at = own.findIndex(s => s.name === chosenSet);
  manageEl.querySelector('.cs-sets .up').disabled = at <= 0;
  manageEl.querySelector('.cs-sets .down').disabled = at < 0 || at >= own.length - 1;
  const set = setNamed(chosenSet);
  const button = (text, title, run, enabled = true) => { const b = el('button', { textContent: text, title, disabled: !enabled }); b.addEventListener('click', run); return b; };
  manageEl.querySelector('.gp-setbuttons').replaceChildren(
    button('New', 'A new set of your own, without groupings', async () => {
      const name = (await askText('Name of the new grouping set', ''))?.trim();
      if (!name) return;
      if (setNamed(name)) return void await askYes(`There is a set named ${name} already.`);
      groupings.sets.push({ name, groupings: [] });
      chosenSet = name;
      chosenGrouping = 0;
      save();
      draw();
    }),
    button('Copy', 'A set of your own with the chosen set\'s groupings', () => {
      if (!set) return;
      const name = freeName(`${set.name} (copy)`);
      groupings.sets.push({ name, groupings: clone(set.groupings) });
      chosenSet = name;
      save();
      draw();
    }, !!set),
    button('Delete', 'The set chosen gone; the panes using it use the default', async () => {
      if (!await askYes(`Delete the grouping set ${set.name}?`)) return;
      groupings.sets = groupings.sets.filter(s => s !== set);
      if (groupings.default === set.name) groupings.default = groupings.sets[0]?.name ?? null;
      chosenSet = groupings.default;
      save();
      draw();
    }, !!set && !set.shipped),
    button('Default', 'New panes use the set chosen (and files opened from Explorer)', () => {
      groupings.default = set.name;
      save();
      draw();
    }, !!set && groupings.default !== set?.name),
    button('This pane', pane ? `The pane ${pane.title} uses the set chosen` : 'Opened for no pane', () => {
      toWindow({ kind: 'usePane', pane: pane.id, set: set.name });
      pane.set = set.name;
      draw();
    }, !!set && !!pane));
}

function moveSet(by) {
  const own = groupings.sets.filter(s => !s.shipped);
  const at = own.findIndex(s => s.name === chosenSet);
  if (at < 0 || at + by < 0 || at + by >= own.length) return;
  const [moved] = own.splice(at, 1);
  own.splice(at + by, 0, moved);
  groupings.sets = [...groupings.sets.filter(s => s.shipped), ...own];
  save();
  draw();
}
manageEl.querySelector('.cs-sets .up').addEventListener('click', () => moveSet(-1));
manageEl.querySelector('.cs-sets .down').addEventListener('click', () => moveSet(1));

// ---------- The set chosen: its groupings ----------

// The set's name at the top of the right part, edited in place (a shipped set's read-only): Enter or leaving the field
// renames it; Esc, an empty name or one another set has puts the old name back.
function drawSetName(set) {
  const box = manageEl.querySelector('.cs-setname');
  if (!set) return void box.replaceChildren('No set chosen');
  const input = el('input', { type: 'text', className: 'gp-setname', value: set.name, disabled: !!set.shipped,
    title: set.shipped ? 'A shipped set keeps its name' : 'The set\'s name' });
  const rename = async () => {
    const name = input.value.trim();
    if (name === set.name) return void (input.value = set.name);
    if (!name || setNamed(name) && setNamed(name) !== set) {
      input.value = set.name;
      if (name) await askYes(`There is a set named ${name} already.`);
      return;
    }
    if (groupings.default === set.name) groupings.default = name;
    toWindow({ kind: 'renamed', from: set.name, to: name });
    set.name = name;
    chosenSet = name;
    save();
    draw();
  };
  input.addEventListener('keydown', e => {
    if (e.key === 'Enter') { e.preventDefault(); input.blur(); }
    else if (e.key === 'Escape') { e.preventDefault(); input.value = set.name; input.blur(); }
  });
  input.addEventListener('change', rename);
  box.replaceChildren(input);
}

function drawSet() {
  const set = setNamed(chosenSet);
  drawSetName(set);
  manageEl.querySelector('.gp-setnote').textContent = set?.shipped ? 'A shipped set: read-only. Copy it to change it.'
    : set ? 'Applied in this order; a later grouping takes the stacks made before it as one picture each.' : '';
  const gs = set?.groupings ?? [];
  chosenGrouping = Math.max(0, Math.min(gs.length - 1, chosenGrouping));
  const list = manageEl.querySelector('.gp-list');
  list.replaceChildren(...gs.map((g, k) => {
    const on = el('input', { type: 'checkbox', checked: !g.off, disabled: !!set.shipped, title: 'On: the grouping joins files; off: it does nothing' });
    on.addEventListener('click', e => e.stopPropagation());
    on.addEventListener('change', () => change(() => { if (on.checked) delete g.off; else g.off = true; }));
    const row = el('div', { className: 'cs-row' + (k === chosenGrouping ? ' selected' : '') + (g.off ? ' gp-row-off' : '') + (groupingProblem(g) ? ' gp-row-wrong' : '') },
      on, el('span', { className: 'cs-name', textContent: g.name || `Grouping ${k + 1}` }));
    row.addEventListener('click', () => { chosenGrouping = k; drawSet(); });
    return row;
  }));
  manageEl.querySelector('.cs-set .up').disabled = !set || set.shipped || chosenGrouping <= 0;
  manageEl.querySelector('.cs-set .down').disabled = !set || set.shipped || chosenGrouping >= gs.length - 1;
  const g = gs[chosenGrouping];
  const button = (text, title, run, enabled = true) => { const b = el('button', { textContent: text, title, disabled: !enabled }); b.addEventListener('click', run); return b; };
  const others = groupings.sets.filter(s => !s.shipped && s !== set);
  const copyTo = button('Copy to...', 'The grouping chosen added to another set of yours', e => {
    const r = e.currentTarget.getBoundingClientRect();
    openMenu(r.left, r.bottom, others.map(s => ({ label: s.name, run: () => {
      s.groupings.push(clone(g));
      save();
      draw();
    } })));
  }, !!g && others.length > 0);
  manageEl.querySelector('.gp-groupingbuttons').replaceChildren(
    button('New', 'A new grouping: Same name, the first file in the pane on top', () => change(s => {
      s.groupings.push({ name: 'New grouping', lines: [newGroupingLine()], choices: [] });
      chosenGrouping = s.groupings.length - 1;
    }), !!set && !set.shipped),
    button('Copy', 'A copy of the grouping chosen, after it', () => change(s => {
      s.groupings.splice(chosenGrouping + 1, 0, { ...clone(g), name: `${g.name} (copy)` });
      chosenGrouping++;
    }), !!g && !set.shipped),
    button('Delete', 'The grouping chosen gone', () => change(s => s.groupings.splice(chosenGrouping, 1)), !!g && !set.shipped),
    copyTo);
  drawGrouping(set, g);
}
function moveGrouping(by) {
  change(s => {
    const to = chosenGrouping + by;
    if (to < 0 || to >= s.groupings.length) return;
    const [moved] = s.groupings.splice(chosenGrouping, 1);
    s.groupings.splice(to, 0, moved);
    chosenGrouping = to;
  });
}
manageEl.querySelector('.cs-set .up').addEventListener('click', () => moveGrouping(-1));
manageEl.querySelector('.cs-set .down').addEventListener('click', () => moveGrouping(1));

// ---------- The grouping chosen: its name, lines and choices ----------

function drawGrouping(set, g) {
  const box = manageEl.querySelector('.gp-grouping');
  box.hidden = !g;
  if (!g) return box.replaceChildren();
  const ro = !!set.shipped;
  const problem = el('div', { className: 'gp-problem' });
  const showProblem = () => {
    const p = groupingProblem(g);
    problem.textContent = p ?? '';
    problem.hidden = !p;
  };

  const name = el('input', { type: 'text', value: g.name ?? '', disabled: ro });
  name.addEventListener('change', () => change(() => { g.name = name.value.trim(); }));

  // The lines: And / Or, brackets, Not, the test, its text, what the expression gives for the pane's focused file.
  const lines = el('div', { className: 'gp-lines' },
    ...['', '(', 'Not', 'Test', 'Expression or extensions', ')', ''].map(t => el('span', { className: 'gp-head', textContent: t })));
  const select = (options, value, onChange, title = '') => {
    const s = el('select', { disabled: ro, title }, ...options.map(([v, t]) => el('option', { value: v, textContent: t })));
    s.value = String(value);
    s.addEventListener('change', () => onChange(s.value));
    return s;
  };
  const counts = [['0', ''], ['1', '('], ['2', '(('], ['3', '(((']];
  g.lines.forEach((line, k) => {
    const join = k ? select([['and', 'And'], ['or', 'Or']], line.join ?? 'and', v => change(() => { line.join = v; })) : el('span');
    const open = select(counts, line.open || 0, v => change(() => { line.open = +v; }), 'Brackets opened before the line');
    const not = el('input', { type: 'checkbox', checked: !!line.not, disabled: ro, title: 'Not: the line turned round' });
    not.addEventListener('change', () => change(() => { line.not = not.checked; }));
    const test = select(GroupingTests.map(t => [t, GroupingTestTitles[t]]), line.test, v => change(() => { line.test = v; }));
    const needsText = line.test === 'regex' || line.test === 'extensions';
    const text = el('input', { type: 'text', value: line.text ?? '', disabled: ro || !needsText,
      placeholder: line.test === 'regex' ? '(\\d{4})-?(\\d{2})-?(\\d{2})' : line.test === 'extensions' ? 'raw .jpg .png' : '',
      title: line.test === 'regex' ? 'A regular expression on the file name: files with the same text (its groups together) are joined'
        : line.test === 'extensions' ? 'Extensions (.jpg) and families (raw, pictures, videos): two files are joined only when both are in the list' : '' });
    const key = el('div', { className: 'gp-key' });
    const showKey = () => {
      key.textContent = '';
      if (line.test !== 'regex' || !pane?.sample) return;
      try { const got = groupingRegexKey(new RegExp(text.value, 'i'), pane.sample); key.textContent = `${pane.sample}: ${got ?? 'no match'}`; }
      catch { key.textContent = ''; }
    };
    text.addEventListener('input', () => { line.text = text.value; showKey(); showProblem(); });
    text.addEventListener('change', () => change(() => { line.text = text.value; }));
    showKey();
    const close = select(counts.map(([v, t]) => [v, t.replaceAll('(', ')')]), line.close || 0, v => change(() => { line.close = +v; }), 'Brackets closed after the line');
    const remove = el('button', { textContent: 'x', title: 'The line gone', disabled: ro || g.lines.length < 2 });
    remove.addEventListener('click', () => change(() => g.lines.splice(k, 1)));
    lines.append(join, open, not, test, el('div', {}, text, key), close, remove);
  });
  const addLine = el('button', { textContent: 'Add line', disabled: ro });
  addLine.addEventListener('click', () => change(() => g.lines.push(newGroupingLine())));

  // The choices: on or off, a weight, an extension list's own list.
  const choices = el('div', { className: 'gp-choices' });
  const hints = { quality: 'resolution, format and compression, bit depth, information, size; as Duplicates picks the best',
    similar: 'the picture most like the others of the stack', pixels: 'width times height',
    compression: 'lossless over lossy, then the JPEG quality', extensions: 'the first extension present in the stack' };
  for (const kind of GroupingChoices) {
    const c = (g.choices ?? []).find(x => x.kind === kind);
    const on = el('input', { type: 'checkbox', checked: !!c, disabled: ro });
    on.addEventListener('change', () => change(() => {
      g.choices ??= [];
      if (on.checked) g.choices.push({ kind, weight: 1, ...(kind === 'extensions' ? { list: '.jpg .jpeg .png' } : {}) });
      else g.choices = g.choices.filter(x => x.kind !== kind);
    }));
    const weight = el('input', { type: 'number', min: 1, max: 10, step: 1, value: c?.weight ?? 1, disabled: ro || !c, title: 'Its weight: 1 to 10', style: 'width: 4em' });
    weight.addEventListener('change', () => change(() => { c.weight = Math.max(1, Math.min(10, Math.round(+weight.value || 1))); }));
    const extra = kind === 'extensions'
      ? el('input', { type: 'text', value: c?.list ?? '', disabled: ro || !c, placeholder: '.jpg .png raw', title: 'In order: the first one present in the stack' })
      : el('span', { className: 'gp-hint', textContent: hints[kind] });
    if (kind === 'extensions') extra.addEventListener('change', () => change(() => { c.list = extra.value; }));
    choices.append(el('label', {}, on, ` ${GroupingChoiceTitles[kind]}`), el('span', { className: 'gp-hint', textContent: kind === 'extensions' ? hints[kind] : '' }), weight, extra);
  }

  box.replaceChildren(
    el('div', { className: 'gp-field' }, el('label', { textContent: 'Name' }), name),
    el('div', { className: 'gp-section', textContent: 'Joined when' }),
    lines, problem, addLine,
    el('div', { className: 'gp-section', textContent: 'On top: the highest total of the choices, each 0 to 1 times its weight' }),
    choices,
    el('div', { className: 'gp-note', textContent: 'No choice, or none known yet: the first in the pane\'s order (a burst: the first taken) is on top.' }));
  showProblem();
}

// The line between the parts dragged: the sets' part wider or narrower; where it is, kept with the pane.
manageEl.querySelector('.cs-split').addEventListener('mousedown', e => {
  e.preventDefault();
  const left = manageEl.querySelector('.cs-sets'), x0 = e.clientX, w0 = left.getBoundingClientRect().width;
  const width = x => Math.round(Math.max(160, Math.min(manageEl.clientWidth - 320, w0 + x - x0)));
  const move = m => manageEl.style.setProperty('--cs-left', `${width(m.clientX)}px`);
  const up = m => {
    removeEventListener('mousemove', move);
    removeEventListener('mouseup', up);
    toWindow({ kind: 'split', at: width(m.clientX) });
  };
  addEventListener('mousemove', move);
  addEventListener('mouseup', up);
});

const closeButton = el('button', { textContent: 'Close' });
closeButton.addEventListener('click', () => toWindow({ kind: 'close' }));
manageEl.querySelector('.gp-bottom').append(closeButton);
