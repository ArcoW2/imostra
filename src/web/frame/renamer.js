// From Foldex src/web/renamer.js at d7e916d; plan numbers in it are Foldex's plans.
'use strict';
// Renaming many at once (docs/plans/executed/21-PLAN-multi-rename.md): the new names, without the DOM, so the tests run them
// under Jint. The Rename dialog (renamedialog.js) shows them as its preview and renames them.
//
// Imostra: a rename is Find and Replace with, both in tokens (docs/plans/executed/15-PLAN-rename-dialog.md 3.7); Foldex's
// modes (a pattern, a part, replace, the date in the name, the case) are only read from saved renames
// (renameFromOld). This file differs from Foldex's from here on.
//
// An item: { id, name, folder (bool), parent (its folder's name), grandparent, value(column, format) (a column's value
// as text, a date in `format` when given), date(column) (a date column's value in ms, or null) }. The settings `o`:
// { searchIn, find (Search for), regex, matchCase, every, template (Replace with), step, counter: { start, digits }
// (the bracket tokens' [C]), syntax }.

const RenameSearchIn = { whole: 'Whole name', name: 'Filename', ext: 'Extension' };
const RenameCases = { upper: 'upper case', lower: 'lower case', title: 'First Letters Up' };
const DateFormats = ['yyyy-MM-dd', 'yyyyMMdd', 'dd-MM-yyyy', 'yyyy-MM-dd HH.mm', 'yyyyMMdd_HHmmss', 'yyyy-MM', 'HHmm'];

// The tokens of each syntax (expandTokens): a token, a part of it after it, a case after that (3.6, 3.8).
const DollarToken = /\$\$|\$(?:\{([^}]*)\}|(\d+)|([BENPG])|(?=\[))(?:\[(-?\d+):(\d+)\])?(?::(upper|lower|title)\b)?/g;
const BracketToken = /\[\[|(?:\[N(-?\d+)(?:([-,])(-?\d+))?\]|\[=([^\]]+)\]|\[([NEPGCYMDhms])\])(?::(upper|lower|title)\b)?/g;
// The dates findDate knows, as a regular expression for Find (a saved rename of the old form, 3.7).
const DateRegex = '(?<!\\d)(?:\\d{4}([-_.]?)\\d{2}\\1\\d{2}|\\d{2}([-_.])\\d{2}\\2\\d{4})(?:[ _T-]\\d{2}[.:-]?\\d{2}(?:[.:-]?\\d{2})?)?(?!\\d)';

// A name as its name and extension (a folder, or a name without a dot after its first character: no extension).
function splitName(name, folder = false) {
  const dot = folder ? -1 : name.lastIndexOf('.');
  return dot > 0 ? { base: name.slice(0, dot), ext: name.slice(dot + 1) } : { base: name, ext: '' };
}

const pad = (n, digits) => String(n).padStart(digits, '0');

// A date (ms since 1970, local time) as `format` says: yyyy, yy, MM, M, dd, d, HH, H, mm, ss; other text as it is.
function formatDate(ms, format) {
  const d = new Date(ms);
  const parts = { yyyy: d.getFullYear(), yy: pad(d.getFullYear() % 100, 2), MM: pad(d.getMonth() + 1, 2), M: d.getMonth() + 1,
    dd: pad(d.getDate(), 2), d: d.getDate(), HH: pad(d.getHours(), 2), H: d.getHours(), mm: pad(d.getMinutes(), 2), ss: pad(d.getSeconds(), 2) };
  return format.replace(/yyyy|yy|MM|M|dd|d|HH|H|mm|ss/g, t => String(parts[t]));
}

// Imostra: a date shifted (3.10), the parts after the format each after a `;`, in their order: `day:1`, `hour:-1`,
// any of year, month, day, hour, minute, second; or `base:1900-01-01=2026-05-01` (a time allowed on both sides,
// 1900-01-01 00.00=2026-05-01 09.30), moved by what lies between the two, as the clock reads (a summer time change
// in between does not move it an hour); `date:` and `time:` set a part (below). A part not understood is left out.
function shiftDate(ms, parts) {
  const d = new Date(ms);
  // A local date and time as if it were UTC: the clock's reading as a number, free of summer time.
  const wall = x => Date.UTC(x.getFullYear(), x.getMonth(), x.getDate(), x.getHours(), x.getMinutes(), x.getSeconds(), x.getMilliseconds());
  for (const part of parts) {
    const base = /^\s*base\s*:(.+)=(.+)$/i.exec(part);
    if (base) {
      const from = findDate(base[1].trim()), to = findDate(base[2].trim());
      if (!from || !to) continue;
      const w = new Date(wall(d) + wall(new Date(to.ms)) - wall(new Date(from.ms)));
      d.setTime(new Date(w.getUTCFullYear(), w.getUTCMonth(), w.getUTCDate(), w.getUTCHours(), w.getUTCMinutes(), w.getUTCSeconds(), w.getUTCMilliseconds()).getTime());
      continue;
    }
    // Imostra: a fixed date or time (docs/plans/16-PLAN-change-date-taken.md 3.2): `date:2026-05-01` sets the date and
    // keeps the time, `time:09.30` (or 09.30.15, 09:30) sets the time and keeps the date; the milliseconds kept.
    const fixed = /^\s*(date|time)\s*:\s*(.+?)\s*$/i.exec(part);
    if (fixed) {
      if (fixed[1].toLowerCase() === 'date') {
        const t = /^(\d{4})[-:.](\d{1,2})[-:.](\d{1,2})$/.exec(fixed[2]);
        const [y, mo, day] = t ? [Number(t[1]), Number(t[2]) - 1, Number(t[3])] : [];
        // A day the month does not have (2026-02-30) is not understood.
        if (t && new Date(y, mo, day).getMonth() === mo && day >= 1) d.setFullYear(y, mo, day);
      } else {
        const t = /^(\d{1,2})[.:](\d{2})(?:[.:](\d{2}))?$/.exec(fixed[2]);
        if (t && Number(t[1]) < 24 && Number(t[2]) < 60 && Number(t[3] ?? 0) < 60)
          d.setHours(Number(t[1]), Number(t[2]), Number(t[3] ?? 0), d.getMilliseconds());
      }
      continue;
    }
    const m = /^\s*(year|month|day|hour|minute|second)s?\s*:\s*([-+]?\d+)\s*$/i.exec(part);
    if (!m) continue;
    const k = Number(m[2]);
    switch (m[1].toLowerCase()) {
      case 'year': d.setFullYear(d.getFullYear() + k); break;
      case 'month': d.setMonth(d.getMonth() + k); break;
      case 'day': d.setDate(d.getDate() + k); break;
      case 'hour': d.setHours(d.getHours() + k); break;
      case 'minute': d.setMinutes(d.getMinutes() + k); break;
      default: d.setSeconds(d.getSeconds() + k);
    }
  }
  return d.getTime();
}

// The first date in a text (3.3): year first (2026-11-12, 2026_11_12, 2026.11.12, 20261112) or day first (12-11-2026),
// perhaps with a time after it (14.30, 14:30:05, 143005). { start, end, ms } or null.
function findDate(text) {
  const time = '(?:[ _T-](\\d{2})[.:-]?(\\d{2})(?:[.:-]?(\\d{2}))?)?';
  const forms = [
    [new RegExp(`(?<!\\d)(\\d{4})([-_.]?)(\\d{2})\\2(\\d{2})${time}(?!\\d)`, 'g'), m => [m[1], m[3], m[4]]],
    [new RegExp(`(?<!\\d)(\\d{2})([-_.])(\\d{2})\\2(\\d{4})${time}(?!\\d)`, 'g'), m => [m[4], m[3], m[1]]],
  ];
  let best = null;
  for (const [re, ymd] of forms)
    for (const m of text.matchAll(re)) {
      const [y, mo, d] = ymd(m).map(Number);
      if (mo < 1 || mo > 12 || d < 1 || d > 31) continue;
      const ms = new Date(y, mo - 1, d, Number(m[5] ?? 0), Number(m[6] ?? 0), Number(m[7] ?? 0)).getTime();
      if (!best || m.index < best.start) best = { start: m.index, end: m.index + m[0].length, ms };
      break;
    }
  return best;
}

function caseOf(text, how) {
  if (how === 'lower') return text.toLowerCase();
  if (how === 'upper') return text.toUpperCase();
  if (how === 'title') return text.toLowerCase().replace(/(^|[\s_\-.(\[])(\p{L})/gu, (m, before, letter) => before + letter.toUpperCase());
  return text;
}

// Characters `from` (1 first; below 0 counted from the end) for `length` of a text.
function partOf(text, from, length) {
  const start = from < 0 ? Math.max(0, text.length + from) : Math.max(0, from - 1);
  return [start, Math.min(text.length, start + Math.max(0, length))];
}

// Imostra: a column's token, `Column`, `Column:format`, and a date's shift after it, each part after a `;`
// (`Date taken:yyyyMMdd;day:1;hour:-1`, `Date taken:yyyyMMdd;base:1900-01-01=2026-05-01`; 3.10). `Date found` is the
// first date in the text Search for matched (ctx.matched); none: ctx.missing, and the file keeps its name.
function tokenColumn(spec, item, ctx) {
  const [head, ...shift] = spec.split(';');
  const colon = head.indexOf(':');
  const column = (colon < 0 ? head : head.slice(0, colon)).trim(), format = colon < 0 ? '' : head.slice(colon + 1);
  if (column.toLowerCase() === 'date found') {
    const found = ctx.matched != null ? findDate(ctx.matched) : null;
    if (!found) {
      ctx.missing = true;
      return '';
    }
    return formatDate(shiftDate(found.ms, shift), format || 'yyyy-MM-dd');
  }
  if (shift.length) {
    const ms = item.date?.(column);
    if (ms != null) return formatDate(shiftDate(ms, shift), format || 'yyyy-MM-dd');
  }
  return item.value(column, format || undefined);
}

// A pattern's tokens filled in for an item, the index-th (0 first) of those renamed. The dollar syntax: $B the name,
// $E the extension, $N the whole name, $P the parent folder, $G the one above it, $1 / $003 / $101 a counter (its
// start and digits as written, o.step apart), ${Column}, ${Column:format} or ${Column:format;shift} a column's value,
// $$ a $. Any token takes a part after it, [first:length] ($B[2:3]; $[2:3] is $B[2:3]), and a case after that
// (:upper, :lower, :title). The bracket syntax: [N], [E], [P], [G], [C] (the counter's start and digits from
// o.counter), [N2-5] or [N2,4] a part of the name, [Y] [M] [D] [h] [m] [s] the date modified, [=Column],
// [=Column:format] or [=Column:format;shift], [[ a [; a case after a token as in the dollar syntax.
// `ctx`: { matched } what Find matched (for Date found); missing set when a Date found has no date.
function expandTokens(template, item, index, o, ctx = {}) {
  const { base, ext } = splitName(item.name, item.folder);
  const step = Number(o.step ?? o.counter?.step) || 1;
  const cased = (v, how) => how ? caseOf(v, how) : v;
  if (o.syntax === 'bracket') {
    const c = { start: 1, digits: 1, ...o.counter };
    const modified = format => item.value('modified', format);
    return template.replace(new RegExp(BracketToken.source, 'g'), (t, from, sep, to, col, one, how) => {
      if (t === '[[') return '[';
      // A group that did not take part comes as undefined (as the standard says) or '': either is "not there".
      if (from) {
        const f = Number(from);
        const length = sep === ',' ? Number(to) : sep === '-' ? Number(to) - f + 1 : 1;
        return cased(base.slice(...partOf(base, f, length)), how);
      }
      if (col) return cased(tokenColumn(col, item, ctx), how);
      return cased({ N: base, E: ext, P: item.parent ?? '', G: item.grandparent ?? '', C: pad(Number(c.start) + index * step, Number(c.digits) || 1),
        Y: modified('yyyy'), M: modified('MM'), D: modified('dd'), h: modified('HH'), m: modified('mm'), s: modified('ss') }[one], how);
    });
  }
  // Imostra: the dollar tokens in either case ($b is $B).
  return template.replace(new RegExp(DollarToken.source, 'gi'), (t, col, counter, one, from, length, how) => {
    if (t === '$$') return '$';
    let v;
    if (col) v = tokenColumn(col, item, ctx);
    else if (counter) v = pad(Number(counter) + index * step, counter.length);
    else if (one) v = { B: base, E: ext, N: item.name, P: item.parent ?? '', G: item.grandparent ?? '' }[one.toUpperCase()];
    else if (from) v = base;
    else return t;
    if (from) v = v.slice(...partOf(v, Number(from), Number(length)));
    return cased(v, how?.toLowerCase());
  });
}

// Imostra: Find as one token of the name (3.7): `$B`, `$E`, `$N` or a part of one (`$B[2:3]`, `$[2:3]`); bracket
// tokens [N], [E], [N].[E], [N2-5], [N2,4]. The place it stands for in the name, not text looked for:
// { within: 'base' | 'ext' | 'whole', from, length }, or null for any other Find. Only a place inside Search in
// (`searchIn`): in the filename $B and its parts, in the extension $E and its parts, in the whole name any of them;
// another token there is the text it stands for, looked for.
function findPlace(find, syntax, searchIn = 'whole') {
  let place = null;
  if (syntax === 'bracket') {
    if (find === '[N]') place = { within: 'base' };
    else if (find === '[E]') place = { within: 'ext' };
    else if (find === '[N].[E]') place = { within: 'whole' };
    else {
      const m = /^\[N(-?\d+)(?:([-,])(-?\d+))?\]$/.exec(find);
      const f = Number(m?.[1]);
      if (m) place = { within: 'base', from: f, length: m[2] === ',' ? Number(m[3]) : m[2] === '-' ? Number(m[3]) - f + 1 : 1 };
    }
  } else {
    const m = /^\$(?:([BEN])|(?=\[))(?:\[(-?\d+):(\d+)\])?$/i.exec(find);
    if (m && (m[1] || m[2]))
      place = { within: { B: 'base', E: 'ext', N: 'whole' }[(m[1] || 'B').toUpperCase()], from: m[2] ? Number(m[2]) : null, length: Number(m[3]) };
  }
  if (!place || searchIn === 'whole') return place;
  return place.within === { name: 'base', ext: 'ext' }[searchIn] ? place : null;
}

// The new name of an item (3.7): what Search for (`find`) finds in Search in (`searchIn`: the filename, the extension
// or the whole name) replaced by Replace with, its tokens filled in for that file. Search for a token of the name:
// that place in the name. A regular expression: its groups as \1 to \9 in Replace with. Else text, the first or every
// match. Not found, or a Date found without a date: the name kept.
function renameOne(item, index, o) {
  const find = o.find ?? '', template = o.template ?? '', searchIn = o.searchIn ?? 'whole';
  if (!find) return item.name;
  const { base, ext } = splitName(item.name, item.folder);
  if (searchIn === 'ext' && item.folder) return item.name;
  const join = (n, e) => e ? `${n}.${e}` : n;
  const ctx = {};
  const place = o.regex ? null : findPlace(find, o.syntax, searchIn);
  let out;
  if (place) {
    if (place.within === 'ext' && item.folder) return item.name;
    const text = place.within === 'ext' ? ext : place.within === 'base' ? base : item.name;
    const [a, b] = place.from == null ? [0, text.length] : partOf(text, place.from, place.length);
    ctx.matched = text.slice(a, b);
    const changed = text.slice(0, a) + expandTokens(template, item, index, o, ctx) + text.slice(b);
    out = place.within === 'ext' ? join(base, changed) : place.within === 'base' && !item.folder ? join(changed, ext) : changed;
  } else {
    // The text searched: Search in's part of the name; put back in its place after.
    const subject = searchIn === 'ext' ? ext : searchIn === 'name' && !item.folder ? base : item.name;
    let changed;
    if (o.regex) {
      let re;
      try { re = new RegExp(find, (o.matchCase ? '' : 'i') + (o.every ? 'g' : '')); } catch { return item.name; }
      changed = subject.replace(re, (...m) => {
        // After the groups come the match's place (a number) and the text.
        const groups = m.slice(1, m.findIndex((v, i) => i > 0 && typeof v === 'number'));
        ctx.matched = m[0];
        return expandTokens(template, item, index, o, ctx).replace(/\\([1-9])/g, (t, n) => groups[n - 1] ?? '');
      });
    } else {
      const what = expandTokens(find, item, index, o);
      const hay = o.matchCase ? subject : subject.toLowerCase(), needle = o.matchCase ? what : what.toLowerCase();
      let at = what ? hay.indexOf(needle) : -1, from = 0;
      if (at < 0) return item.name;
      changed = '';
      while (at >= 0) {
        ctx.matched = subject.slice(at, at + what.length);
        changed += subject.slice(from, at) + expandTokens(template, item, index, o, ctx);
        from = at + what.length;
        if (!o.every) break;
        at = hay.indexOf(needle, from);
      }
      changed += subject.slice(from);
    }
    out = searchIn === 'ext' ? join(base, changed) : searchIn === 'name' && !item.folder ? join(changed, ext) : changed;
  }
  return ctx.missing ? item.name : out;
}

// Imostra: a template in a case (a saved rename of the old form, "Then the case"): its text in that case, every token
// given that case as its option.
function caseTemplate(template, how, syntax) {
  if (!how) return template;
  let out = '', from = 0;
  for (const m of template.matchAll(new RegExp((syntax === 'bracket' ? BracketToken : DollarToken).source, 'g'))) {
    const t = m[0];
    out += caseOf(template.slice(from, m.index), how) + (t === '$$' || t === '[[' || t === '$' ? t : t.replace(/:(upper|lower|title)$/, '') + ':' + how);
    from = m.index + t.length;
  }
  return out + caseOf(template.slice(from), how);
}

// Imostra: a saved rename of the old form (Foldex's modes) as Search in, Search for and Replace with (3.7); one of the
// new form as it is.
function renameFromOld(s, syntax) {
  // One saved with Search for as the place (name, ext, whole or specific): that place is Search in.
  if (!s.mode && s.searchFor && !s.searchIn) {
    const { searchFor, ...rest } = s;
    return { ...rest, searchIn: searchFor in RenameSearchIn ? searchFor : 'whole' };
  }
  if (!s.mode) return s;
  const bracket = syntax === 'bracket';
  const tokens = bracket ? { name: '[N]', ext: '[E]', whole: '[N].[E]' } : { name: '$B', ext: '$E', whole: '$N' };
  const target = s.target in tokens ? s.target : 'name';
  const n = { searchIn: target, find: tokens[target], regex: false, matchCase: !!s.matchCase, every: false, template: s.template ?? '',
    step: s.counter?.step ?? 1, counter: { start: s.counter?.start ?? 1, digits: s.counter?.digits ?? 1 } };
  if ('companions' in s) n.companions = s.companions;
  if (s.mode === 'part') {
    const from = s.fromEnd ? -Math.max(1, s.from) : s.from;
    n.find = bracket && target === 'name' ? `[N${from},${s.length}]` : `$${{ name: 'B', ext: 'E', whole: 'N' }[target]}[${from}:${s.length}]`;
  } else if (s.mode === 'replace' || s.mode === 'replaceAll') {
    Object.assign(n, { find: s.match ?? '', regex: !!s.regex, every: s.mode === 'replaceAll' });
    if (s.regex) n.template = n.template.replace(/\$(\d)/g, '\\$1');
  } else if (s.mode === 'date') {
    const column = { taken: 'Date taken', modified: 'Date modified', created: 'Date created' }[s.dateFrom] ?? 'Date found';
    const shift = (s.shiftDays ? `;day:${s.shiftDays}` : '') + (s.shiftHours ? `;hour:${s.shiftHours}` : '');
    const spec = `${column}:${s.dateFormat || 'yyyy-MM-dd'}${shift}`;
    Object.assign(n, { find: DateRegex, regex: true, template: bracket ? `[=${spec}]` : `\${${spec}}` });
  } else if (s.mode === 'case') {
    n.template = s.caseTo ? `${tokens[target]}:${s.caseTo}` : tokens[target];
    if (bracket && target === 'whole') n.template = s.caseTo ? `[N]:${s.caseTo}.[E]:${s.caseTo}` : '[N].[E]';
    return n;
  }
  n.template = caseTemplate(n.template, s.caseTo, syntax);
  return n;
}

// Why a name cannot be: Windows refuses it, or it is empty. Null when it can.
function nameRefusal(name) {
  if (!name.trim()) return 'empty';
  if (/[\\/:*?"<>|]/.test(name)) return 'holds \\ / : * ? " < > |';
  if (/[. ]$/.test(name)) return 'ends with a dot or a space';
  return null;
}

// The preview (3.1): per item its new name and what is wrong with it: a name Windows refuses, the same new name for
// two items of one folder, or a name an item of that folder has that is not renamed away (`existing`: folder ->
// names there, lower case). { id, name, to, changed, problem }.
// Imostra: `indexes`, each item's number for the counter when not its place (docs/plans/executed/12-PLAN-accompanying-images.md 3.10).
function renamePreview(items, o, existing = new Map(), indexes = null) {
  const rows = items.map((item, i) => {
    const to = renameOne(item, indexes?.[i] ?? i, o);
    return { id: item.id, name: item.name, to, changed: to !== item.name, problem: to !== item.name ? nameRefusal(to) : null };
  });
  const folder = id => id.replace(/\\[^\\]*$/, '').toLowerCase();
  const leaving = new Set(rows.filter(r => r.changed).map(r => r.id.toLowerCase()));
  const taken = new Map();
  for (const r of rows) {
    const key = `${folder(r.id)}\\${r.to.toLowerCase()}`;
    taken.set(key, (taken.get(key) ?? 0) + 1);
  }
  for (const r of rows) {
    if (!r.changed || r.problem) continue;
    const key = `${folder(r.id)}\\${r.to.toLowerCase()}`;
    if (taken.get(key) > 1) r.problem = 'the same name as another';
    else if (r.to.toLowerCase() !== r.name.toLowerCase() && existing.get(folder(r.id))?.has(r.to.toLowerCase())
      && !leaving.has(key)) r.problem = 'exists in that folder';
  }
  return rows;
}
