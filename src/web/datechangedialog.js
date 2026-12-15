'use strict';
// Change date taken (docs/plans/16-PLAN-change-date-taken.md 3.1, 3.2), the dialog in its modal floating window: the
// kind (a fixed value or a shift), the part (date, time), the values, the checkmarks, the list of every file with its
// date now and after, live; Change writes them through the host (DateChange.cs). The files and their dates come from
// the window's page (datechange.js); the new dates are worked out here with the Rename dialog's shiftDate (renamer.js).

const DateChangeDefaults = {
  kind: 'shift', date: true, time: true, newDate: '', newTime: '', baseDate: '', baseTime: '', how: 'by', toDate: '', toTime: '',
  by: { years: 0, months: 0, days: 0, hours: 0, minutes: 0, seconds: 0 },
  created: false, modified: false, others: false, original: false, sort: { col: 'name', desc: false },
};

// The settings kept or saved, over the defaults.
const dateChangeMerged = s => ({ ...DateChangeDefaults, ...s, by: { ...DateChangeDefaults.by, ...s?.by }, sort: { ...DateChangeDefaults.sort, ...s?.sort } });

const dcTwo = n => String(n).padStart(2, '0');
// A date as an <input type=date> has it (yyyy-MM-dd) and a time as an <input type=time step=1> (HH:mm:ss).
const dcDateText = ms => { const d = new Date(ms); return `${d.getFullYear()}-${dcTwo(d.getMonth() + 1)}-${dcTwo(d.getDate())}`; };
const dcTimeText = ms => { const d = new Date(ms); return `${dcTwo(d.getHours())}:${dcTwo(d.getMinutes())}:${dcTwo(d.getSeconds())}`; };
const dcDateOk = t => /^\d{4}-\d{2}-\d{2}$/.test(t ?? '') && !isNaN(new Date(`${t}T00:00:00`).getTime());
const dcTimeOk = t => /^\d{2}:\d{2}(:\d{2})?$/.test(t ?? '');
// The clock's reading of ms as a number, free of summer time (as shiftDate's).
const dcWall = ms => { const x = new Date(ms); return Date.UTC(x.getFullYear(), x.getMonth(), x.getDate(), x.getHours(), x.getMinutes(), x.getSeconds(), x.getMilliseconds()); };
// A date and a time typed (either may be left out: the other's of 2000-01-01 00:00:00) as the clock's reading.
const dcWallOf = (date, time) => {
  const [y, mo, d] = (date || '2000-01-01').split('-').map(Number), [h, mi, s] = (time || '00:00:00').split(':').map(Number);
  return Date.UTC(y, mo - 1, d, h, mi, s || 0);
};

/** The settings `s` as the parts of a date token's shift (3.2), or { error } naming what is missing or wrong. Shift To:
 * the difference between the base and its new value, on the clock, in seconds. */
function dateChangeParts(s) {
  if (!s.date && !s.time) return { error: 'Choose Date, Time or both' };
  if (s.kind === 'fixed') {
    if (s.date && !dcDateOk(s.newDate)) return { error: 'Fill in the new date' };
    if (s.time && !dcTimeOk(s.newTime)) return { error: 'Fill in the new time' };
    return { parts: [...s.date ? [`date:${s.newDate}`] : [], ...s.time ? [`time:${s.newTime.replace(/:/g, '.')}`] : []] };
  }
  if (s.how === 'to') {
    if (s.date && (!dcDateOk(s.baseDate) || !dcDateOk(s.toDate))) return { error: 'Fill in the base date and its new date' };
    if (s.time && (!dcTimeOk(s.baseTime) || !dcTimeOk(s.toTime))) return { error: 'Fill in the base time and its new time' };
    const base = dcWallOf(s.date ? s.baseDate : '', s.time ? s.baseTime : ''), to = dcWallOf(s.date ? s.toDate : '', s.time ? s.toTime : '');
    return { parts: [`second:${Math.round((to - base) / 1000)}`], shift: (to - base) / 1000 };
  }
  const by = s.by, n = k => Math.trunc(Number(by[k]) || 0);
  return { parts: [
    ...s.date ? [`year:${n('years')}`, `month:${n('months')}`, `day:${n('days')}`] : [],
    ...s.time ? [`hour:${n('hours')}`, `minute:${n('minutes')}`, `second:${n('seconds')}`] : [],
  ] };
}

/** A shift in seconds as read out: +1 day 2 h 13 min 5 s, or -... */
function dateChangeShiftText(seconds) {
  if (!seconds) return 'no change';
  let left = Math.abs(Math.round(seconds));
  const days = Math.floor(left / 86400); left %= 86400;
  const h = Math.floor(left / 3600); left %= 3600;
  const m = Math.floor(left / 60), sec = left % 60;
  return (seconds < 0 ? '-' : '+') + [days ? `${days} day${days > 1 ? 's' : ''}` : '', h ? `${h} h` : '', m ? `${m} min` : '', sec ? `${sec} s` : ''].filter(Boolean).join(' ');
}

/** Every file ({ id, name, ms }) with its new date (ms, or null: left as it is, and why) for the settings `s`. */
function dateChangeRows(files, s) {
  const p = dateChangeParts(s);
  return files.map(f => {
    if (p.error) return { ...f, to: null };
    // A file without a date taken: only a fixed date and time give it one.
    if (f.ms == null) return s.kind === 'fixed' && s.date && s.time
      ? { ...f, to: shiftDate(new Date(2000, 0, 1).getTime(), p.parts) } : { ...f, to: null, why: 'no date taken: only a fixed date and time give it one' };
    return { ...f, to: shiftDate(f.ms, p.parts) };
  });
}

/** The rows sorted by a column (name, old, new), ascending or descending; a file without the date last either way. */
function dateChangeSorted(rows, sort) {
  const key = { name: null, old: r => r.ms, new: r => r.to }[sort.col];
  const dir = sort.desc ? -1 : 1;
  return [...rows].sort((a, b) => {
    if (!key) return dir * collator.compare(a.name, b.name);
    const x = key(a), y = key(b);
    if (x == null || y == null) return x == null && y == null ? collator.compare(a.name, b.name) : x == null ? 1 : -1;
    return dir * (x - y) || collator.compare(a.name, b.name);
  });
}

function dateChangeHere(a) {
  const files = a.files ?? [];
  let presets = { ...a.presets };
  const el = (tag, props = {}, ...kids) => {
    const e = Object.assign(document.createElement(tag), props);
    e.append(...kids.filter(k => k != null));
    return e;
  };
  const style = el('style', { textContent: `
    dialog.date-change, dialog.inline.date-change { width: 640px; }
    dialog.inline.fills.date-change { width: auto; }
    dialog.date-change [hidden] { display: none !important; }
    dialog.date-change > form { display: flex; flex-direction: column; gap: 4px; }
    dialog.inline.fills.date-change > form { flex: 1; min-height: 0; }
    .dc-line { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; min-height: 26px; }
    .dc-line > .dc-label { min-width: 7em; color: var(--fg-dim); }
    .dc-line input[type=number] { width: 4.5em; }
    .dc-shown { color: var(--fg-dim); }
    .dc-take { position: relative; }
    .dc-take > button::after { content: ''; display: inline-block; margin-left: 6px; vertical-align: middle;
      border: 4px solid transparent; border-top-color: currentColor; border-bottom: 0; }
    .dc-menu { position: absolute; top: 100%; left: 0; z-index: 5; min-width: 12em; padding: 3px 0; background: var(--bg-menu, var(--bg));
      border: 1px solid var(--border, #8884); border-radius: 4px; box-shadow: 0 4px 12px rgba(0,0,0,.25); }
    .dc-menu > button { display: block; width: 100%; text-align: left; border: 0; border-radius: 0; background: none; padding: 3px 12px; }
    .dc-menu > button:hover:not(:disabled) { background: var(--bg-hover, rgba(127,127,127,.2)); }
    .dc-list { flex: 1; min-height: 8em; max-height: 360px; overflow: auto; border: 1px solid var(--border, #8884); }
    dialog.inline.fills .dc-list { max-height: none; }
    .dc-head, .dc-row { display: grid; grid-template-columns: minmax(8em, 2fr) minmax(9em, 1fr) minmax(9em, 1fr); gap: 8px; padding: 1px 6px; }
    .dc-head { position: sticky; top: 0; background: var(--bg-bar); color: var(--fg-dim); z-index: 1; }
    .dc-head > span { cursor: pointer; user-select: none; }
    .dc-head > span.sorted::after { content: ''; display: inline-block; margin-left: 5px; vertical-align: middle;
      border: 4px solid transparent; border-bottom-color: currentColor; border-top: 0; }
    .dc-head > span.sorted.desc::after { border-bottom: 0; border-top: 4px solid currentColor; }
    .dc-row { cursor: default; }
    .dc-row span { overflow: hidden; white-space: nowrap; text-overflow: ellipsis; }
    .dc-row.focused { background: var(--bg-select, rgba(127,127,200,.25)); }
    .dc-row.same { color: var(--fg-dim); }
    .dc-row.none { opacity: .55; }
    .dc-row.note .dc-new { color: var(--fg-warn, #c60); }
    .dc-row.failed .dc-new { color: var(--fg-error, #d33); }
    .dc-row.done .dc-new::before { content: '\\2713  '; }
    .dc-count, .dc-why { color: var(--fg-dim); min-height: 1.3em; }
    .dc-why { color: var(--fg-warn, #c60); }
  ` });
  document.head.append(style);

  const st = dateChangeMerged(a.last);
  // The base at the very first open: the focused file's date taken, else the first file's with one (3.1 row 5).
  if (!a.last?.baseDate && !a.last?.baseTime) {
    const from = files[a.focus ?? -1]?.ms ?? files.find(f => f.ms != null)?.ms;
    if (from != null) { st.baseDate = st.toDate = dcDateText(from); st.baseTime = st.toTime = dcTimeText(from); }
  }

  // ---------- The controls ----------
  const radio = (name, value, label, on) => {
    const r = el('input', { type: 'radio', name, value, checked: on });
    return [r, el('label', {}, r, ` ${label}`)];
  };
  const check = (label, on) => {
    const box = el('input', { type: 'checkbox', checked: !!on });
    return [box, el('label', {}, box, ` ${label}`)];
  };
  const date = v => el('input', { type: 'date', value: v ?? '' });
  const time = v => el('input', { type: 'time', step: 1, value: v ?? '' });
  const num = v => el('input', { type: 'number', value: v ?? 0, step: 1 });
  const line = (label, ...kids) => el('div', { className: 'dc-line' }, label != null ? el('span', { className: 'dc-label', textContent: label }) : null, ...kids);
  const text = t => el('span', { textContent: t });

  const preset = el('select', {});
  const fillPresets = () => preset.replaceChildren(el('option', { value: '', textContent: 'Predefined...' }),
    ...Object.keys(presets).sort(collator.compare).map(n => el('option', { value: n, textContent: n })));
  fillPresets();
  const savePreset = el('button', { type: 'button', textContent: 'Save...' });
  const deletePreset = el('button', { type: 'button', textContent: 'Delete', disabled: true });

  const [kindFixed, kindFixedLabel] = radio('dc-kind', 'fixed', 'Fixed date/time', st.kind === 'fixed');
  const [kindShift, kindShiftLabel] = radio('dc-kind', 'shift', 'Shift date/time', st.kind !== 'fixed');
  const [partDate, partDateLabel] = check('Date', st.date);
  const [partTime, partTimeLabel] = check('Time', st.time);
  const newDate = date(st.newDate), newTime = time(st.newTime);
  const baseDate = date(st.baseDate), baseTime = time(st.baseTime);
  const takeButton = el('button', { type: 'button', textContent: 'Take from', title: 'Fill in the base from a file' });
  const takeFocused = el('button', { type: 'button', textContent: 'Focused file', title: 'The date taken of the row focused in the list' });
  const takeOldest = el('button', { type: 'button', textContent: 'Oldest file', title: 'The oldest date taken of the files to change' });
  const takeMenu = el('div', { className: 'dc-menu', hidden: true }, takeFocused, takeOldest);
  const take = el('span', { className: 'dc-take' }, takeButton, takeMenu);
  const [howTo, howToLabel] = radio('dc-how', 'to', 'To', st.how === 'to');
  const [howBy, howByLabel] = radio('dc-how', 'by', 'By', st.how !== 'to');
  const toDate = date(st.toDate), toTime = time(st.toTime);
  const shiftShown = el('span', { className: 'dc-shown' });
  const [byYears, byMonths, byDays, byHours, byMinutes, bySeconds] = ['years', 'months', 'days', 'hours', 'minutes', 'seconds'].map(k => num(st.by[k]));
  const byDateSpan = el('span', { className: 'dc-line' }, byYears, text('years'), byMonths, text('months'), byDays, text('days'));
  const byTimeSpan = el('span', { className: 'dc-line' }, byHours, text('h'), byMinutes, text('min'), bySeconds, text('s'));
  const resultShown = el('span', { className: 'dc-shown' });
  const [created, createdLabel] = check('Also set the created date', st.created);
  const [modified, modifiedLabel] = check('Also set the modified date', st.modified);
  const [others, othersLabel] = check('Also change the other dates in the file', st.others);
  const [original, originalLabel] = check('Write in the original files, not in a sidecar', st.original);
  const why = el('div', { className: 'dc-why' });
  const list = el('div', { className: 'dc-list', tabIndex: 0 });
  const count = el('div', { className: 'dc-count' });
  const ok = el('button', { value: 'ok', textContent: 'Change' });
  const cancel = el('button', { value: 'cancel', textContent: 'Cancel', formNoValidate: true });

  const fixedLine = line('New', newDate, newTime);
  const baseLine = line('Base', baseDate, baseTime, take);
  const howLine = line('How', howToLabel, howByLabel);
  const toLine = line('To', toDate, toTime, shiftShown);
  const byLine = line('By', byDateSpan, byTimeSpan, resultShown);
  const originalLine = line(null, originalLabel);
  const hasRaw = files.some(f => f.raw);
  const form = el('form', { method: 'dialog' },
    line('Kind', kindFixedLabel, kindShiftLabel),
    line('Part', partDateLabel, partTimeLabel),
    fixedLine, baseLine, howLine, toLine, byLine,
    line(null, createdLabel, modifiedLabel), line(null, othersLabel), originalLine,
    why, list, count,
    a.others ? el('div', { className: 'dc-count', textContent: `${a.others} other item${a.others > 1 ? 's' : ''} left out: no pictures or videos.` }) : null,
    el('div', { className: 'ask-buttons' }, preset, savePreset, deletePreset, el('span', { className: 'find-gap' }), ok, cancel));
  const dialog = el('dialog', { className: 'find date-change resizable' }, el('div', { className: 'find-title', textContent: 'Change date taken' }), form);
  dialog.dataset.size = Array.isArray(a.size) ? a.size.slice(0, 2).join(',') : '';
  document.body.append(dialog);

  // ---------- The state as the controls have it, and back ----------
  let sort = { ...st.sort };
  const stateNow = () => ({
    kind: kindFixed.checked ? 'fixed' : 'shift', date: partDate.checked, time: partTime.checked,
    newDate: newDate.value, newTime: newTime.value, baseDate: baseDate.value, baseTime: baseTime.value,
    how: howTo.checked ? 'to' : 'by', toDate: toDate.value, toTime: toTime.value,
    by: { years: Number(byYears.value) || 0, months: Number(byMonths.value) || 0, days: Number(byDays.value) || 0,
      hours: Number(byHours.value) || 0, minutes: Number(byMinutes.value) || 0, seconds: Number(bySeconds.value) || 0 },
    created: created.checked, modified: modified.checked, others: others.checked, original: original.checked, sort: { ...sort },
  });
  const fill = s => {
    kindFixed.checked = s.kind === 'fixed'; kindShift.checked = s.kind !== 'fixed';
    partDate.checked = s.date; partTime.checked = s.time;
    newDate.value = s.newDate; newTime.value = s.newTime; baseDate.value = s.baseDate; baseTime.value = s.baseTime;
    howTo.checked = s.how === 'to'; howBy.checked = s.how !== 'to'; toDate.value = s.toDate; toTime.value = s.toTime;
    byYears.value = s.by.years; byMonths.value = s.by.months; byDays.value = s.by.days;
    byHours.value = s.by.hours; byMinutes.value = s.by.minutes; bySeconds.value = s.by.seconds;
    created.checked = s.created; modified.checked = s.modified; others.checked = s.others; original.checked = s.original;
    sort = { ...s.sort };
  };

  // ---------- The rows ----------
  let rows = [], focusId = files[a.focus ?? 0]?.id ?? files[0]?.id ?? null, results = null;
  const shown = ms => ms == null ? '' : formatDate(ms, 'yyyy-MM-dd HH:mm:ss');
  const drawRows = () => {
    const head = el('div', { className: 'dc-head' }, ...[['name', 'Name'], ['old', 'Old date/time'], ['new', 'New date/time']].map(([col, label]) => {
      const h = el('span', { className: sort.col === col ? `sorted${sort.desc ? ' desc' : ''}` : '', textContent: label, title: 'Sort by this column; again: the other way' });
      h.addEventListener('click', () => {
        sort = sort.col === col ? { col, desc: !sort.desc } : { col, desc: false };
        update();
      });
      return h;
    }));
    list.replaceChildren(head, ...rows.map(r => {
      const got = results?.get(r.id.toLowerCase());
      const row = el('div', {
        className: 'dc-row' + (r.id === focusId ? ' focused' : '') + (r.to == null ? ' none' : r.to === r.ms ? ' same' : '')
          + (got?.error ? ' failed' : got?.note ? ' note' : got ? ' done' : ''),
        title: [r.id, r.why ?? '', got?.error ? `Not changed: ${got.error}` : '', got?.note ?? ''].filter(Boolean).join('\n'),
      }, text(r.name), text(r.ms == null ? '(none)' : shown(r.ms)),
      el('span', { className: 'dc-new', textContent: got?.error ? `not changed: ${got.error}` : r.to == null ? '' : shown(r.to) }));
      row.addEventListener('click', () => { focusId = r.id; drawRows(); });
      return row;
    }));
  };
  list.addEventListener('keydown', e => {
    if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(e.key) || !rows.length) return;
    e.preventDefault();
    const at = Math.max(0, rows.findIndex(r => r.id === focusId));
    const next = e.key === 'Home' ? 0 : e.key === 'End' ? rows.length - 1 : Math.max(0, Math.min(rows.length - 1, at + (e.key === 'ArrowDown' ? 1 : -1)));
    focusId = rows[next].id;
    drawRows();
    list.querySelectorAll('.dc-row')[next]?.scrollIntoView({ block: 'nearest' });
  });

  // What is shown follows the choices at once (3.1: a row only when the choices above it call for it).
  const update = () => {
    const s = stateNow();
    const fixed = s.kind === 'fixed', to = s.how === 'to';
    fixedLine.hidden = !fixed;
    baseLine.hidden = howLine.hidden = fixed;
    toLine.hidden = fixed || !to;
    byLine.hidden = fixed || to;
    for (const [field, on] of [[newDate, s.date], [newTime, s.time], [baseDate, s.date], [baseTime, s.time], [toDate, s.date], [toTime, s.time]]) field.hidden = !on;
    byDateSpan.hidden = !s.date;
    byTimeSpan.hidden = !s.time;
    originalLine.hidden = !(a.rawSidecar && hasRaw);
    takeOldest.disabled = !files.some(f => f.ms != null);
    takeFocused.disabled = !files.find(f => f.id === focusId && f.ms != null);
    const p = dateChangeParts(s);
    why.textContent = p.error ? `${p.error}: nothing changes until it is.` : '';
    shiftShown.textContent = !p.error && to ? `Shift: ${dateChangeShiftText(p.shift)}` : '';
    // By: what the base becomes, shown beside the shift.
    const baseOk = (!s.date || dcDateOk(s.baseDate)) && (!s.time || dcTimeOk(s.baseTime));
    if (!p.error && !fixed && !to && baseOk) {
      const [y, mo, d] = (s.date ? s.baseDate : '2000-01-01').split('-').map(Number), [h, mi, sec] = (s.time ? s.baseTime : '00:00:00').split(':').map(Number);
      const after = shiftDate(new Date(y, mo - 1, d, h, mi, sec || 0).getTime(), p.parts);
      resultShown.textContent = `Base becomes ${formatDate(after, s.date && s.time ? 'yyyy-MM-dd HH:mm:ss' : s.date ? 'yyyy-MM-dd' : 'HH:mm:ss')}`;
    } else resultShown.textContent = '';
    rows = dateChangeSorted(dateChangeRows(files, s), sort);
    if (!rows.some(r => r.id === focusId)) focusId = rows[0]?.id ?? null;
    drawRows();
    const changing = rows.filter(r => r.to != null);
    const moved = changing.filter(r => r.to !== r.ms).length;
    count.textContent = results ? count.textContent : `${moved} of ${rows.length} changed` + (changing.length < rows.length ? `, ${rows.length - changing.length} left as they are` : '') + '.';
    ok.disabled = !!results || !!p.error || !changing.length;
  };
  form.addEventListener('input', update);
  form.addEventListener('change', update);

  // Take from: a button with its drop-down menu, closed by a second click on the button, a choice or a click elsewhere.
  const closeTake = () => { takeMenu.hidden = true; };
  takeButton.addEventListener('click', e => { e.stopPropagation(); takeMenu.hidden = !takeMenu.hidden; });
  dialog.addEventListener('click', e => { if (!take.contains(e.target)) closeTake(); });
  dialog.addEventListener('keydown', e => { if (e.key === 'Escape' && !takeMenu.hidden) { e.preventDefault(); closeTake(); takeButton.focus(); } });
  const takeBase = ms => {
    closeTake();
    if (ms == null) return;
    baseDate.value = dcDateText(ms);
    baseTime.value = dcTimeText(ms);
    update();
  };
  takeFocused.addEventListener('click', () => takeBase(files.find(f => f.id === focusId)?.ms));
  takeOldest.addEventListener('click', () => {
    const dated = files.filter(f => f.ms != null);
    takeBase(dated.length ? Math.min(...dated.map(f => f.ms)) : null);
  });

  // Predefined (3.1 row 1): picking one fills every setting; Save stores them under a name.
  preset.addEventListener('change', () => {
    deletePreset.disabled = !preset.value;
    if (presets[preset.value]) fill(dateChangeMerged(presets[preset.value]));
    update();
  });
  savePreset.addEventListener('click', async () => {
    const name = await askText('Name of this change', preset.value);
    if (!name) return;
    presets = { ...presets, [name]: stateNow() };
    askWindow({ save: { dateChangePresets: presets } });
    fillPresets();
    preset.value = name;
    deletePreset.disabled = false;
  });
  deletePreset.addEventListener('click', async () => {
    const name = preset.value;
    if (!name || !await askYes(`Delete the saved change ${name}?`)) return;
    const { [name]: _, ...rest } = presets;
    presets = rest;
    askWindow({ save: { dateChangePresets: presets } });
    fillPresets();
    deletePreset.disabled = true;
  });

  // ---------- Change ----------
  const run = async () => {
    const s = stateNow();
    const todo = rows.filter(r => r.to != null);
    if (!todo.length) return;
    ok.disabled = true;
    form.inert = true;
    count.textContent = `Changing ${todo.length} file${todo.length > 1 ? 's' : ''}...`;
    const got = await askHost({ op: 'datesChange', created: s.created, modified: s.modified, others: s.others,
      original: s.original && a.rawSidecar,
      files: todo.map(r => ({ id: r.id, prop: r.prop, old: r.ms ?? r.to, new: r.to, wall: r.ms == null ? 0 : dcWall(r.to) - dcWall(r.ms) })) });
    form.inert = false;
    results = new Map((got.results ?? []).map(r => [r.id.toLowerCase(), r]));
    const failed = [...results.values()].filter(r => r.error), noted = [...results.values()].filter(r => !r.error && r.note);
    for (const r of failed) status(`Change date taken: ${r.id.split('\\').pop()}: ${r.error}`, true);
    for (const r of noted) status(`Change date taken: ${r.id.split('\\').pop()}: ${r.note}`);
    count.textContent = got.error ? `Not changed: ${got.error}` : [`Changed: ${results.size - failed.length} of ${todo.length}`,
      failed.length ? `${failed.length} failed (see the Log)` : '', noted.length ? `${noted.length} with a note (see the Log)` : ''].filter(Boolean).join(', ') + '.';
    drawRows();
    ok.hidden = true;
    cancel.textContent = 'Close';
    cancel.focus();
  };
  form.addEventListener('submit', e => {
    if (e.submitter === ok) {
      e.preventDefault();
      if (!ok.disabled) run();
    }
  });

  update();
  dialog.showModal();
  list.focus();
  return new Promise(resolve => dialog.addEventListener('close', () => {
    // The window's size and the settings kept for the next time, also on Cancel (3.1).
    askWindow({ save: { dateChangeSize: [innerWidth, innerHeight], dateChangeLast: stateNow() } });
    dialog.remove();
    style.remove();
    resolve(null);
  }, { once: true }));
}

// The window's page says which dialog: Change date taken is Imostra's own, the others go on (Convert's, the frame's).
if (typeof paneHandlers !== 'undefined') {
  const frameArgs = paneHandlers.args;
  paneHandlers.args = async m => m.what === 'dateChange' ? done(await dateChangeHere(m)) : frameArgs(m);
}
