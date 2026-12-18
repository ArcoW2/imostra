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
function save() { toWindow({ kind: 'save', groupings: { sets: groupings.sets.filter(s => !s.shipped), default: groupings.default, hidden: groupings.hidden ?? [] } }); }
// Shown in the drop-down list (Grouping on the ribbon, the pane head's menu): not among the hidden names.
const isHidden = name => (groupings.hidden ?? []).some(n => n.toLowerCase() === name.toLowerCase());
const unhide = name => { groupings.hidden = (groupings.hidden ?? []).filter(n => n.toLowerCase() !== name.toLowerCase()); };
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
    // Shown in the list (frame pane.js shownBox, as Foldex's Manage windows): off, left out of the drop-down list only.
    const shown = shownBox(!isHidden(s.name), on => {
      unhide(s.name);
      if (!on) groupings.hidden.push(s.name);
      save();
      draw();
    });
    const row = el('div', { className: 'cs-row cs-setrow' + (s.name === chosenSet ? ' selected' : '') + (isHidden(s.name) ? ' cs-hidden' : '') },
      shown, el('span', { className: 'cs-name', textContent: s.name + (marks ? ` (${marks})` : '') }));
    // A double click: the cursor into the set's name (frame pane.js editBeside; a shipped set's is read-only).
    row.addEventListener('click', e => { chosenSet = s.name; chosenGrouping = 0; draw(); editBeside(e, '.gp-setname'); });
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
      unhide(set.name);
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
    if (isHidden(set.name)) { unhide(set.name); groupings.hidden.push(name); }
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
    row.addEventListener('click', e => { if (k !== chosenGrouping) chosenLine = 0; chosenGrouping = k; drawSet(); editBeside(e, '.gp-grouping .fl-name'); });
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
  const select = (options, value, onChange, title = '') => {
    const s = el('select', { disabled: ro, title }, ...options.map(([v, t]) => el('option', { value: v, textContent: t })));
    s.value = String(value);
    s.addEventListener('change', () => onChange(s.value));
    return s;
  };
  const button = (text, title, run, enabled = true) => { const b = el('button', { textContent: text, title, disabled: !enabled }); b.addEventListener('click', run); return b; };
  const label = text => el('div', { className: 'cs-label', textContent: text });

  const name = el('input', { type: 'text', className: 'fl-name', value: g.name ?? '', disabled: ro, spellcheck: false, title: 'The name of this grouping' });
  name.addEventListener('change', () => change(() => { g.name = name.value.trim(); }));

  // Joined when: the lines as Foldex's Manage colouring shows a filter's (filterlines.js drawLineRows): a list, each line
  // And / Or, indented per bracket open before it, its brackets, a Not toggle and what it tests; the line chosen edited
  // under it.
  chosenLine = Math.max(0, Math.min(g.lines.length - 1, chosenLine));
  const list = el('div', { className: 'cs-list fl-lines', tabIndex: 0 });
  const depth = [];
  g.lines.reduce((d, l, k) => { depth[k] = Math.max(0, d); return d + (l.open || 0) - (l.close || 0); }, 0);
  const brackets = closing => [[0, ' '], [1, '('], [2, '(('], [3, '(((']].map(([v, t]) => [String(v), closing ? t.replaceAll('(', ')') : t]);
  list.replaceChildren(...g.lines.map((line, k) => {
    const row = el('div', { className: 'cs-row fl-linerow' + (k === chosenLine ? ' selected' : '') });
    // A double click on the line (not on one of its fields): the cursor into the line's editor under the list.
    row.addEventListener('click', e => { if (!e.target.closest('select, input, button')) editBeside(e, '.fl-editor :is(select, input):not([disabled])'); });
    row.addEventListener('mousedown', e => {
      if (e.target.closest('select, input, button') || k === chosenLine) return;
      chosenLine = k;
      drawGrouping(set, g);
    });
    const join = k ? select([['and', 'And'], ['or', 'Or']], line.join === 'or' ? 'or' : 'and', v => change(() => { line.join = v; }), 'How this line joins the ones before')
      : el('span');
    join.classList.add('fl-join');
    const open = select(brackets(false), line.open || 0, v => change(() => { line.open = +v; }), 'Brackets opened before this line');
    const close = select(brackets(true), line.close || 0, v => change(() => { line.close = +v; }), 'Brackets closed after this line');
    open.className = close.className = 'fl-bracket';
    const indent = el('span', { className: 'fl-indent' });
    indent.style.width = `${depth[k] * 1.6}em`;
    const not = el('button', { className: 'fl-not' + (line.not ? ' on' : ''), textContent: 'Not', type: 'button', disabled: ro,
      title: line.not ? 'Turned round: two files are joined when this line does not hold. A click: as it is' : 'A click turns the line round: two files are joined when it does not hold' });
    not.addEventListener('click', () => change(() => { line.not = !line.not; }));
    const text = el('span', { className: 'fl-text', textContent: lineText(line), title: (line.not ? 'Not ' : '') + lineText(line) });
    row.append(join, indent, open, not, text, close);
    return row;
  }));
  const problem = el('div', { className: 'fl-problem' });
  const showProblem = () => {
    const p = groupingProblem(g);
    problem.textContent = p ? `${p} Until it is right, this grouping joins nothing.` : '';
    problem.hidden = !p;
  };
  const arrows = el('div', { className: 'bm-arrows' },
    button('', 'Move the line chosen up', () => change(() => { g.lines.splice(chosenLine - 1, 0, ...g.lines.splice(chosenLine, 1)); chosenLine--; }), !ro && chosenLine > 0),
    button('', 'Move the line chosen down', () => change(() => { g.lines.splice(chosenLine + 1, 0, ...g.lines.splice(chosenLine, 1)); chosenLine++; }), !ro && chosenLine < g.lines.length - 1));
  arrows.children[0].className = 'up';
  arrows.children[1].className = 'down';
  arrows.children[0].innerHTML = '<svg viewBox="0 0 10 10"><path d="M1 7l4-4 4 4"/></svg>';
  arrows.children[1].innerHTML = '<svg viewBox="0 0 10 10"><path d="M1 3l4 4 4-4"/></svg>';
  const lineButtons = el('div', { className: 'ask-buttons' },
    button('Add', 'A new line after the one chosen, joined with And', () => change(() => {
      g.lines.splice(chosenLine + 1, 0, newGroupingLine());
      chosenLine++;
    }), !ro),
    button('Remove', 'The line chosen out of the grouping', () => change(() => { g.lines.splice(chosenLine, 1); }), !ro && g.lines.length > 1));

  // The line chosen: its test, and the expression or the extensions it needs.
  const line = g.lines[chosenLine];
  const editor = el('div', { className: 'fl-editor fl-framed' });
  if (line) {
    const test = select(GroupingTests.map(t => [t, GroupingTestTitles[t]]), line.test, v => change(() => { line.test = v; }));
    const rows = [el('div', { className: 'fl-edhead', textContent: `Line ${chosenLine + 1}: ${(line.not ? 'Not ' : '') + lineText(line)}` }),
      el('div', { className: 'fl-row' }, el('span', { className: 'cs-caption', textContent: 'Test' }), test)];
    if (line.test === 'regex' || line.test === 'extensions') {
      const regex = line.test === 'regex';
      const text = el('input', { type: 'text', className: 'gp-text', value: line.text ?? '', disabled: ro, spellcheck: false,
        placeholder: regex ? '(\\d{4})-?(\\d{2})-?(\\d{2})' : 'raw .jpg .png',
        title: regex ? 'A regular expression on the file name: files with the same text (its groups together) are joined'
          : 'Extensions (.jpg) and families (raw, pictures, videos): two files are joined only when both are in the list' });
      const key = el('div', { className: 'fl-note' });
      const showKey = () => {
        key.textContent = regex ? '' : 'Extensions (.jpg) and families: raw, pictures, videos. Two files are joined only when both are in the list.';
        if (!regex || !pane?.sample) return;
        try { const got = groupingRegexKey(new RegExp(text.value, 'i'), pane.sample); key.textContent = `${pane.sample} gives: ${got ?? 'no match'}`; }
        catch { key.textContent = 'Not a regular expression yet.'; }
      };
      text.addEventListener('input', () => { line.text = text.value; showKey(); showProblem(); });
      text.addEventListener('change', () => change(() => { line.text = text.value; }));
      showKey();
      rows.push(el('div', { className: 'fl-row' }, el('span', { className: 'cs-caption', textContent: regex ? 'Expression' : 'Extensions' }), text), key);
    }
    // What a burst is, for this line (groupings.js groupingBurstRule): a field at its default is not written.
    if (line.test === 'burst') {
      const rule = groupingBurstRule(line);
      const setRule = (field, value) => change(() => {
        if (value === GroupingBurstDefault[field]) delete line[field];
        else line[field] = value;
      });
      const seconds = el('input', { type: 'number', className: 'gp-weight gp-seconds', min: GroupingBurstSeconds[0], max: GroupingBurstSeconds[1],
        step: 0.05, value: rule.seconds, disabled: ro, title: 'At most this long between two shots of one burst (seconds)' });
      seconds.addEventListener('change', () => setRule('seconds', groupingBurstRule({ seconds: seconds.value }).seconds));
      const check = (field, text, hint) => {
        const box = el('input', { type: 'checkbox', checked: rule[field], disabled: ro });
        box.addEventListener('change', () => setRule(field, box.checked));
        return el('label', { className: 'fl-check', title: hint }, box, ` ${text}`);
      };
      rows.push(
        el('div', { className: 'fl-row' }, el('span', { className: 'cs-caption', textContent: 'Between shots' }), seconds,
          el('span', { className: 'fl-note', textContent: 'seconds at most' })),
        el('div', { className: 'fl-row' }, el('span', { className: 'cs-caption', textContent: 'Shots of' }),
          check('sameCamera', 'one camera', 'Only the shots of one camera (make and model) are one burst'),
          check('sameSize', 'one picture size', 'Only shots of one picture size (either way round) are one burst: a resized or cropped copy is none')),
        el('div', { className: 'fl-row' }, el('span', { className: 'cs-caption', textContent: '' }),
          check('sameSecond', 'Shots in the same second as one burst', 'For pictures whose date taken has no fraction of a second: those of the same whole second are one burst; off, such pictures are never in one')));
    }
    editor.replaceChildren(...rows);
  }

  // Main picture: which file of the stack is on top. Each choice a row: ticked or not, its weight, what it weighs.
  const hints = { quality: 'resolution, format and compression, bit depth, information, size; as Duplicates picks the best',
    similar: 'the picture most like the others of the stack', pixels: 'width times height',
    compression: 'lossless over lossy, then the JPEG quality', extensions: 'the first one of the list present in the stack' };
  const choices = GroupingChoices.map(kind => {
    const c = (g.choices ?? []).find(x => x.kind === kind);
    const on = el('input', { type: 'checkbox', checked: !!c, disabled: ro });
    on.addEventListener('change', () => change(() => {
      g.choices ??= [];
      if (on.checked) g.choices.push({ kind, weight: 1, ...(kind === 'extensions' ? { list: '.jpg .jpeg .png' } : {}) });
      else g.choices = g.choices.filter(x => x.kind !== kind);
    }));
    const weight = el('input', { type: 'number', className: 'gp-weight', min: 1, max: 10, step: 1, value: c?.weight ?? 1, disabled: ro || !c, title: 'Its weight: 1 to 10' });
    weight.addEventListener('change', () => change(() => { c.weight = Math.max(1, Math.min(10, Math.round(+weight.value || 1))); }));
    const row = el('div', { className: 'fl-row gp-choice' + (c ? '' : ' gp-choice-off') },
      el('label', { className: 'fl-check gp-choicename' }, on, ` ${GroupingChoiceTitles[kind]}`),
      el('span', { className: 'cs-caption', textContent: 'Weight' }), weight);
    if (kind === 'extensions') {
      const list = el('input', { type: 'text', className: 'gp-text', value: c?.list ?? '', disabled: ro || !c, spellcheck: false, placeholder: '.jpg .png raw', title: hints[kind] });
      list.addEventListener('change', () => change(() => { c.list = list.value; }));
      row.append(list);
    } else row.append(el('span', { className: 'fl-note', textContent: hints[kind] }));
    return row;
  });

  box.replaceChildren(
    el('div', { className: 'fl-row' }, el('span', { className: 'cs-caption', textContent: 'Name' }), name),
    label('Joined when'),
    el('div', { className: 'bm-body gp-linesbody' }, arrows, list),
    problem, lineButtons, editor,
    el('div', { className: 'gp-main' },
      label('Main picture: which file of the stack is on top'),
      el('div', { className: 'fl-note', textContent: 'The highest total wins: each choice ticked scores every file 0 to 1, times its weight. '
        + 'None ticked, or not known yet: the first in the pane\'s order (a burst: the first taken).' }),
      ...choices));
  showProblem();
}
// A line as text: its test and what it needs ("Only these extensions: raw .jpg").
const lineText = line => GroupingTestTitles[line.test] + (['regex', 'extensions'].includes(line.test) ? `: ${line.text || '...'}`
  : line.test === 'burst' ? `: ${burstRuleText(groupingBurstRule(line))}` : '');
// A burst's rule as text ("0.2 s, one camera, one size").
const burstRuleText = r => [`${r.seconds} s`, r.sameCamera && 'one camera', r.sameSize && 'one size', !r.sameSecond && 'not by the second'].filter(Boolean).join(', ');
let chosenLine = 0;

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
