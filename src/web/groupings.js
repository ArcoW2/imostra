'use strict';
// Grouping sets (docs/plans/executed/26-PLAN-grouping-sets.md): which files of a pane are one stack, and which of them is on top.
// Plain functions, no page: the panes (media.js) use them, the tests run them (GroupingsTests.cs), and the host has the
// same rules for the files it groups itself (src/Media/Groupings.cs).
//
// A set: { name, groupings: [grouping] }. A grouping: { name, off, lines: [line], choices: [choice] }.
// A line: { join: 'and' | 'or', open, close, not, test, text }, test one of GroupingTests; text the expression
// (regex) or the list of extensions (extensions). A Same burst line holds what a burst is (groupingBurstRule):
// seconds, sameSize, sameCamera, sameSecond; a field not there is its default. A choice: { kind, weight, list }, kind
// one of GroupingChoices, weight 1 to 10, list the extensions of an extension list.

const GroupingTests = ['name', 'burst', 'regex', 'extensions'];
const GroupingTestTitles = { name: 'Same name', burst: 'Same burst', regex: 'Name by regular expression', extensions: 'Only these extensions' };
const GroupingChoices = ['quality', 'similar', 'pixels', 'compression', 'extensions'];
const GroupingChoiceTitles = { quality: 'Best quality', similar: 'Similarity', pixels: 'Most pixels', compression: 'Least compression',
  extensions: 'Extension list' };
// The families an extension list may name, as a file's kind (media.js mediaKind).
const GroupingFamilies = { raw: ['raw'], pictures: ['image', 'raw'], videos: ['video'] };
// The choices whose scores come from the host (3.4); the extension list needs none.
const GroupingValueChoices = new Set(['quality', 'similar', 'pixels', 'compression']);

// What a burst is, as a Same burst line says (the host's Bursts.Rule): shots at most `seconds` apart; of one picture
// size (sameSize) and one camera (sameCamera); shots with no fraction of a second in the same whole second one burst
// (sameSecond). Defaults: 0.2 seconds, all on.
const GroupingBurstDefault = { seconds: 0.2, sameSize: true, sameCamera: true, sameSecond: true };
const GroupingBurstSeconds = [0.01, 60];
function groupingBurstRule(line) {
  const s = Number(line?.seconds);
  return {
    seconds: Number.isFinite(s) && s > 0 ? Math.min(GroupingBurstSeconds[1], Math.max(GroupingBurstSeconds[0], s)) : GroupingBurstDefault.seconds,
    sameSize: line?.sameSize !== false, sameCamera: line?.sameCamera !== false, sameSecond: line?.sameSecond !== false,
  };
}
// A rule's key: lines with the same rule share the host's bursts.
const groupingBurstKey = rule => `${rule.seconds}|${+rule.sameSize}${+rule.sameCamera}${+rule.sameSecond}`;
// The rules of a set's Same burst lines (of groupings that are on), each once.
function groupingBurstRules(set) {
  const rules = new Map();
  for (const g of set?.groupings ?? [])
    if (!g.off) for (const l of g.lines ?? []) if (l.test === 'burst') { const r = groupingBurstRule(l); rules.set(groupingBurstKey(r), r); }
  return [...rules.values()];
}

const groupingExt = name => { const i = name.lastIndexOf('.'); return i > 0 ? name.slice(i).toLowerCase() : ''; };
const newGroupingLine = (join = 'and') => ({ join, open: 0, close: 0, not: false, test: 'name', text: '' });

// An extension list's tokens: `.jpg`, or a family's name; spaces, commas or semicolons between them.
function groupingTokens(text) {
  return String(text ?? '').split(/[\s,;]+/).map(t => t.trim().toLowerCase()).filter(Boolean)
    .map(t => t.startsWith('.') ? t : GroupingFamilies[t] ? t : `.${t}`);
}
// Whether a file of `name` is one a token names.
const groupingTokenHas = (token, name, kindOf) => token.startsWith('.') ? groupingExt(name) === token : GroupingFamilies[token].includes(kindOf(name));

// A regular expression's key for a name: the texts of its capture groups that took part, together, else the whole
// match; null when it does not match. Case ignored.
function groupingRegexKey(re, name) {
  const m = re.exec(name);
  if (!m) return null;
  return (m.length > 1 ? m.slice(1).filter(s => s !== undefined).join('|') : m[0]).toLowerCase();
}

// Lines' values worked out as a filter's are (Foldex filters.js filterEval): And before Or, brackets first.
function groupingEval(lines, values) {
  const tokens = [];
  lines.forEach((line, k) => {
    if (k) tokens.push(line.join === 'or' ? 'or' : 'and');
    for (let i = 0; i < (line.open || 0); i++) tokens.push('(');
    tokens.push({ v: values[k] });
    for (let i = 0; i < (line.close || 0); i++) tokens.push(')');
  });
  let at = 0;
  const primary = () => {
    const t = tokens[at++];
    if (t === '(') { const v = orExpr(); at++; return v; }
    return !!t?.v;
  };
  const andExpr = () => { let v = primary(); while (tokens[at] === 'and') { at++; v = primary() && v; } return v; };
  const orExpr = () => { let v = andExpr(); while (tokens[at] === 'or') { at++; v = andExpr() || v; } return v; };
  return orExpr();
}

// What is wrong with a grouping, or null: no lines, brackets that do not match, an expression that is none, or lines
// that hold when no Same name, Same burst or Name by holds (they would join almost everything, 3.2).
function groupingProblem(g) {
  const lines = g?.lines ?? [];
  if (!lines.length) return 'No lines: it joins nothing.';
  let depth = 0;
  for (const [k, line] of lines.entries()) {
    depth += line.open || 0;
    depth -= line.close || 0;
    if (depth < 0) return `Line ${k + 1} closes a bracket that was not opened.`;
    if (!GroupingTests.includes(line.test)) return `Line ${k + 1}: no test.`;
    if (line.test === 'regex') {
      if (!line.text) return `Line ${k + 1}: no expression.`;
      try { new RegExp(line.text, 'i'); } catch (e) { return `Line ${k + 1}: ${e.message}`; }
    }
    if (line.test === 'extensions' && !groupingTokens(line.text).length) return `Line ${k + 1}: no extensions.`;
  }
  if (depth) return `${depth} bracket${depth > 1 ? 's are' : ' is'} not closed.`;
  // Every key line false, every extension line either way: may the lines still hold?
  const ext = lines.map((l, k) => l.test === 'extensions' ? k : -1).filter(k => k >= 0);
  for (let mask = 0; mask < 1 << Math.min(ext.length, 10); mask++) {
    const values = lines.map((l, k) => {
      const raw = l.test === 'extensions' ? !!(mask & (1 << ext.indexOf(k))) : false;
      return l.not ? !raw : raw;
    });
    if (groupingEval(lines, values)) return 'Each part needs a Same name, Same burst or Name by line that is not turned round: as it is, it would join almost every file.';
  }
  return null;
}

// The stacks a set makes of `files` ([{ id, name }], media files only, in the pane's order). `opts`:
// - kindOf(name): a file's kind ('image', 'raw', 'video', ...);
// - keyOf(file): its name's key (the name without extension; in a scrap with its folder);
// - burstOf(id, key): { n, at } the burst it is in by the rule of that key (groupingBurstKey) and its place there (the
//   order taken), or null;
// - bursts: whether groupings with a Same burst line take part (the bursts known: the host told them, 6.5);
// - valuesOf(ids): for a stack's members, their scores from the host per choice ({ id: { quality, ... } }, each 0 to
//   1), or null while not known.
// Returns [{ face, behind: [ids], shots, grouping }]: each stack of two or more files, `shots` its number of shots when
// a Same burst line made it.
function groupingStacks(set, files, opts) {
  let units = files.map((f, i) => ({ face: f, ids: [f.id], shots: 0, order: i, grouping: -1 }));
  (set?.groupings ?? []).forEach((g, gi) => {
    if (g.off || groupingProblem(g)) return;
    const lines = g.lines;
    const burstLine = lines.some(l => l.test === 'burst');
    if (burstLine && !opts.bursts) return;
    units = groupingJoin(units, g, gi, burstLine, opts);
  });
  return units.filter(u => u.ids.length > 1).map(u => ({ face: u.face.id, behind: u.ids.slice(1), shots: u.shots, grouping: u.grouping }));
}

// One grouping over the units left by those before it: each unit tested by its main picture (its face).
function groupingJoin(units, g, gi, burstLine, opts) {
  const lines = g.lines;
  const res = lines.map(l => l.test === 'regex' ? new RegExp(l.text, 'i') : null);
  const tokens = lines.map(l => l.test === 'extensions' ? groupingTokens(l.text) : null);
  const rules = lines.map(l => l.test === 'burst' ? groupingBurstKey(groupingBurstRule(l)) : null);
  const keyOf = (u, k) => {
    const line = lines[k], f = u.face;
    if (line.test === 'name') return opts.keyOf(f);
    if (line.test === 'burst') { const b = opts.burstOf(f.id, rules[k]); return b ? `b${b.n}` : null; }
    if (line.test === 'regex') { res[k].lastIndex = 0; return groupingRegexKey(res[k], f.name); }
    return null;
  };
  const keys = units.map(u => lines.map((l, k) => keyOf(u, k)));
  const passes = units.map(u => lines.map((l, k) => l.test === 'extensions' ? tokens[k].some(t => groupingTokenHas(t, u.face.name, opts.kindOf)) : false));
  const holds = (a, b) => groupingEval(lines, lines.map((l, k) => {
    const raw = l.test === 'extensions' ? passes[a][k] && passes[b][k] : keys[a][k] != null && keys[a][k] === keys[b][k];
    return l.not ? !raw : raw;
  }));
  // Union-find over the pairs that share a key of some line (no pair can hold otherwise, groupingProblem).
  const parent = units.map((u, i) => i);
  const root = i => { while (parent[i] !== i) i = parent[i] = parent[parent[i]]; return i; };
  lines.forEach((l, k) => {
    if (l.test === 'extensions') return;
    const buckets = new Map();
    units.forEach((u, i) => { const key = keys[i][k]; if (key != null) (buckets.get(key) ?? buckets.set(key, []).get(key)).push(i); });
    for (const bucket of buckets.values())
      for (let x = 0; x < bucket.length; x++)
        for (let y = x + 1; y < bucket.length; y++) {
          const a = root(bucket[x]), b = root(bucket[y]);
          if (a !== b && holds(bucket[x], bucket[y])) parent[Math.max(a, b)] = Math.min(a, b);
        }
  });
  const groups = new Map();
  units.forEach((u, i) => (groups.get(root(i)) ?? groups.set(root(i), []).get(root(i))).push(u));
  const out = [];
  for (const members of groups.values()) {
    if (members.length === 1) { out.push(members[0]); continue; }
    // The members' order: a burst's in the order taken, else the pane's.
    const rule = rules.find(r => r != null);   // a burst's order taken: by its grouping's first Same burst line
    if (burstLine) members.sort((a, b) => (opts.burstOf(a.face.id, rule)?.at ?? 0) - (opts.burstOf(b.face.id, rule)?.at ?? 0) || a.order - b.order);
    else members.sort((a, b) => a.order - b.order);
    const main = groupingMain(members, g.choices ?? [], opts);
    const rest = members.filter(u => u !== main);
    out.push({
      face: main.face, ids: [...main.ids, ...rest.flatMap(u => u.ids)], order: Math.min(...members.map(u => u.order)), grouping: gi,
      shots: burstLine ? members.length : members.length === 1 ? members[0].shots : 0,
    });
  }
  return out.sort((a, b) => a.order - b.order);
}

// The main picture of a stack (3.3): each choice scores every member 0 to 1, times its weight; the highest total, the
// first in the members' order at a tie.
function groupingMain(members, choices, opts) {
  const totals = members.map(() => 0);
  const needsValues = choices.some(c => GroupingValueChoices.has(c.kind));
  const values = needsValues ? opts.valuesOf?.(members.map(u => u.face.id)) ?? null : null;
  for (const c of choices) {
    const w = Math.min(10, Math.max(1, Math.round(Number(c.weight) || 1)));
    if (c.kind === 'extensions') {
      const first = groupingTokens(c.list).find(t => members.some(u => groupingTokenHas(t, u.face.name, opts.kindOf)));
      if (first) members.forEach((u, i) => { if (groupingTokenHas(first, u.face.name, opts.kindOf)) totals[i] += w; });
    } else if (values) members.forEach((u, i) => { totals[i] += w * (Number(values[u.face.id]?.[c.kind]) || 0); });
  }
  let best = 0;
  totals.forEach((t, i) => { if (t > totals[best] + 1e-9) best = i; });
  return members[best];
}

// Whether a set has a grouping that joins by burst: a pane using it asks the host for its bursts (6.5).
// The pictures of `files` a burst is told among (3.9): the pictures and RAWs not behind a main picture of the groupings
// before the set's first Same burst one (as Groupings.cs BurstPictures). `opts` as groupingStacks'.
function groupingBurstPictures(set, files, opts) {
  const gs = set?.groupings ?? [];
  const at = gs.findIndex(g => !g.off && (g.lines ?? []).some(l => l.test === 'burst'));
  const before = { ...set, groupings: at < 0 ? gs : gs.slice(0, at) };
  const behind = new Set(groupingStacks(before, files, { ...opts, burstOf: () => null, bursts: false }).flatMap(st => st.behind));
  return files.filter(f => ['image', 'raw'].includes(opts.kindOf(f.name)) && !behind.has(f.id));
}
const groupingSetHasBursts = set =>(set?.groupings ?? []).some(g => !g.off && (g.lines ?? []).some(l => l.test === 'burst'));
// Whether a set's stacks need the host's values (3.4).
const groupingSetNeedsValues = set => (set?.groupings ?? []).some(g => !g.off && (g.choices ?? []).some(c => GroupingValueChoices.has(c.kind)));

// The sets the drop-down list shows (Grouping on the ribbon, the pane head's menu): those not hidden (Manage groupings'
// Shown box off). A pane using a hidden set keeps it; only the list leaves it out.
const groupingSetsShown = all => {
  const hidden = new Set((all?.hidden ?? []).map(n => n.toLowerCase()));
  return (all?.sets ?? []).filter(s => !hidden.has(s.name.toLowerCase()));
};

// Home > Filter > Grouping (docs/plans/executed/26-PLAN-grouping-sets.md 3.5): the active pane's grouping set, and Manage
// groupings; the menu and the window are media.js's. Each part only where its file is loaded (the tests and the pages
// without actions load this file too).
if (typeof action === 'function') {
  action('groupings.menu', { title: 'Grouping', hint: 'the grouping set of the active pane of pictures: which files are one stack, and which is on top',
    group: 'view', enabled: () => isFolderList(activePane ?? '') && !isGroupLocation(layout.state(activePane)?.location),
    // On the ribbon its list under the button, as Bookmarks (frame actions.js bookmarks.menu; Foldex plan 19 3.11).
    dropDownOnly: true, dropDown: () => groupingMenu(activePane),
    run: (params, ctx) => {
      const r = (ctx?.el ?? views.get(activePane)?.body ?? document.body).getBoundingClientRect();
      openMenu(r.left, ctx?.el ? r.bottom : r.top, groupingMenu(activePane));
    } });
  action('groupings.manage', { title: 'Manage groupings', hint: 'the grouping sets: their groupings, each its lines and its choices for the picture on top',
    group: 'view', run: () => openGroupings(activePane) });
}
if (typeof RIBBON_ICONS !== 'undefined') {
  RIBBON_ICONS.buttons['groupings.menu'] = ['Grouping', '<rect x="1.5" y="4.5" width="8" height="8" rx="1"/><path d="M4 2.5h8.5V11"/><path d="M12 9.5l2.5 2.5M14.5 9.5L12 12"/>'];
  RIBBON_ICONS.buttons['groupings.manage'] = ['Manage groupings', '<rect x="1.5" y="4.5" width="8" height="8" rx="1"/><path d="M4 2.5h8.5V11"/>'];
}
