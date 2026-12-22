'use strict';
// The Convert dialog (docs/plans/19-PLAN-convert.md 3.1, 3.2), in its modal floating window (dialog.html,
// dialogpage.js): on the left the pictures, each with where it goes; past a splitter the settings: where to, then how
// to convert, every setting with a check and shown only when it can apply, a setting with settings of its own a group
// box with its check in the header. The rows come from the window's page (convert.js) as the settings change; Convert
// asks the host to write them (ConvertOps.cs), its progress shown here, Cancel stopping it after the picture being
// written. The last settings, the window's size and the splitter's place are kept; presets saved by name.

const ConvertDefaults = {
  toSame: true, type: 'JPEG', folderSame: true, folder: '', fileSame: true, file: '$B', ifThere: 'ask',
  quality: { on: false, value: 90 }, subsampling: { on: false, value: '4:2:0' }, progressive: { on: false },
  pngCompression: { on: false, value: 6 }, pngInterlaced: { on: false }, tiffCompression: { on: false, value: 'lzw' },
  raw: { on: false, value: 'developed', postfix: '_preview' },
  group: { on: false, value: 'main', kind: '' },
  cut: { on: false, kind: 'edges', unit: 'px', top: 0, right: 0, bottom: 0, left: 0, shape: '16:9' },
  size: { on: false, kind: 'long', w: 2000, h: 2000, percent: 50, fit: 'fit', neverLarger: true },
  info: { on: false, what: 'all', where: 'file', place: { on: false, field: 'comment', mode: 'append' } },
  dates: { on: false },
  preview: false,   // the preview pane shown (not a conversion setting: a preset picked leaves it)
  // Sound and video (docs/plans/executed/30-PLAN-convert-sound-video.md 3.1), each kind its own; a coder '' is the container's own.
  mediaVideo: { type: 'mp4', video: { on: true, coder: '', quality: 'auto', kbps: 4000, crf: 23, longOn: false, long: 1920, fpsOn: false, fps: 25, deinterlace: true },
    sound: { on: true, coder: '', kbps: 192, rateOn: false, rate: 48000, channels: 0 }, part: { on: false, from: '', to: '' }, tags: true },
  mediaSound: { type: 'mp3', video: { on: false }, sound: { on: true, coder: '', kbps: 192, rateOn: false, rate: 48000, channels: 0 },
    part: { on: false, from: '', to: '' }, tags: true },
};
const ConvertSampleRates = [22050, 32000, 44100, 48000, 96000];

// A time typed as seconds, m:ss or h:mm:ss (a fraction allowed): seconds, or NaN.
function convertSeconds(text) {
  const t = String(text ?? '').trim();
  if (!t) return 0;
  if (!/^\d+(:\d{1,2}){0,2}(\.\d+)?$/.test(t)) return NaN;
  return t.split(':').reduce((sum, part) => sum * 60 + Number(part), 0);
}

// The settings for the host (MediaConverting.From): the container, the picture and the sound, the part, the tags.
function convertMediaHow(st, m) {
  const v = m.video, a = m.sound;
  return {
    type: m.type, datesNow: !!st.dates.on,
    media: {
      video: { on: !!v.on, coder: v.coder || null, kbps: v.quality === 'kbps' ? Number(v.kbps) || 0 : 0, crf: v.quality === 'crf' ? Number(v.crf) : null,
        longSide: v.longOn ? Number(v.long) || 0 : 0, fps: v.fpsOn ? Number(v.fps) || 0 : 0, deinterlace: v.deinterlace !== false },
      sound: { on: !!a.on, coder: a.coder || null, kbps: Number(a.kbps) || 0, sampleRate: a.rateOn ? Number(a.rate) || 0 : 0, channels: Number(a.channels) || 0, track: Number(a.track) || 0 },
      from: m.part.on ? convertSeconds(m.part.from) || 0 : 0, to: m.part.on ? convertSeconds(m.part.to) || 0 : 0, tags: m.tags !== false,
    },
  };
}
const ConvertPreviewWidth = 380;   // the preview pane's width, px [chosen, not measured]
const ConvertLossy = new Set(['JPEG', 'WebP', 'AVIF', 'HEIC', 'JPEG XL']);
const ConvertShapes = ['1:1', '4:3', '3:2', '16:9'];

// Two levels deep: a kept state over the defaults, so a setting added later has its default.
function convertMerged(kept) {
  const s = structuredClone(ConvertDefaults);
  for (const [k, v] of Object.entries(kept ?? {}))
    if (v && typeof v === 'object' && !Array.isArray(v) && s[k] && typeof s[k] === 'object')
      for (const [k2, v2] of Object.entries(v)) s[k][k2] = v2 && typeof v2 === 'object' && !Array.isArray(v2) ? { ...s[k][k2], ...v2 } : v2;
    else if (k in s) s[k] = v;
  return s;
}

// The settings for the host (Converting.How.From): what applies and is on; the quality's value always (it is used for
// pictures that are no JPEG written as one, 3.3).
function convertHow(st, applies) {
  const shape = /^(\d+(?:\.\d+)?):(\d+(?:\.\d+)?)$/.exec(st.cut.shape.trim());
  return {
    type: st.toSame ? null : st.type,
    quality: { on: applies.lossy && st.quality.on, value: Number(st.quality.value) || 90 },
    subsampling: applies.jpeg && st.subsampling.on ? st.subsampling.value : null,
    progressive: applies.jpeg && st.progressive.on ? true : null,
    pngCompression: applies.png && st.pngCompression.on ? Number(st.pngCompression.value) : null,
    pngInterlaced: applies.png && st.pngInterlaced.on ? true : null,
    tiffCompression: applies.tiff && st.tiffCompression.on ? st.tiffCompression.value : null,
    raw: applies.raw && st.raw.on ? st.raw.value : 'developed',
    rawPostfix: st.raw.postfix || '_preview',
    cut: st.cut.on ? (st.cut.kind === 'shape'
      ? { shape: true, w: Number(shape?.[1]) || 0, h: Number(shape?.[2]) || 0 }
      : { shape: false, percent: st.cut.unit === '%', top: +st.cut.top || 0, right: +st.cut.right || 0, bottom: +st.cut.bottom || 0, left: +st.cut.left || 0 }) : null,
    size: st.size.on ? { kind: st.size.kind, w: +st.size.w || 0, h: +st.size.h || 0, percent: +st.size.percent || 0,
      stretch: st.size.fit === 'stretch', neverLarger: !!st.size.neverLarger } : null,
    information: st.info.on ? st.info.what : 'all',
    where: st.info.on ? st.info.where : 'file',
    place: st.info.on && st.info.what !== 'none' && st.info.place.on ? { field: st.info.place.field, mode: st.info.place.mode } : null,
    datesNow: !!st.dates.on,
  };
}

// What of the settings is wrong as typed (Convert disabled, the field marked): { field: why }.
function convertWrong(st) {
  const wrong = {};
  if (!st.fileSame && /[\\/]/.test(st.file)) wrong.file = 'a file name only: no \\ or /';
  else if (!st.fileSame && !st.file.trim()) wrong.file = 'no name typed';
  if (st.cut.on && st.cut.kind === 'shape' && !/^\d+(\.\d+)?:\d+(\.\d+)?$/.test(st.cut.shape.trim())) wrong.shape = 'a shape is w:h (16:9)';
  if (st.cut.on && st.cut.kind === 'shape' && /(^0+(\.0+)?:)|(:0+(\.0+)?$)/.test(st.cut.shape.trim())) wrong.shape = 'a side of 0';
  if (st.size.on) {
    const need = { percent: ['percent'], width: ['w'], height: ['h'], both: ['w', 'h'], box: ['w', 'h'], long: ['w'], short: ['w'] }[st.size.kind] ?? [];
    if (need.some(k => !(Number(st.size[k]) > 0))) wrong.size = 'a size of 0';
  }
  if (st.quality.on && !(Number(st.quality.value) >= 1 && Number(st.quality.value) <= 100)) wrong.quality = 'a quality from 1 to 100';
  return wrong;
}

function convertHere(a) {
  const types = a.types ?? [];
  let presets = { ...a.presets };
  const el = (tag, props = {}, ...kids) => {
    const e = Object.assign(document.createElement(tag), props);
    e.append(...kids.filter(k => k != null));
    return e;
  };
  const style = el('style', { textContent: `
    dialog.convert, dialog.inline.convert { width: 900px; }
    dialog.inline.fills.convert { width: auto; }
    dialog.convert [hidden] { display: none !important; }
    dialog.convert > form { display: flex; flex-direction: column; gap: 6px; }
    dialog.inline.fills.convert > form { flex: 1; min-height: 0; }
    .cv-main { display: flex; flex: 1; min-height: 440px; gap: 0; }
    .cv-left { display: flex; flex-direction: column; min-width: 12em; width: 45%; gap: 4px; }
    .cv-split { flex: none; width: 7px; cursor: col-resize; }
    .cv-split:hover, .cv-split.dragging { background: var(--bg-hover, rgba(127,127,127,.2)); }
    .cv-right { flex: 1; min-width: 18em; overflow: auto; padding-right: 4px; }
    .cv-list { flex: 1; min-height: 6em; overflow: auto; border: 1px solid var(--border, #8884); }
    .cv-head, .cv-row { display: grid; grid-template-columns: var(--cv-first, minmax(6em, 2fr)) minmax(6em, 3fr); gap: 8px; padding: 1px 6px; }
    .cv-head { position: sticky; top: 0; background: var(--bg-bar); color: var(--fg-dim); z-index: 1; }
    .cv-head > span:first-child { position: relative; }
    .cv-col-size { position: absolute; top: 0; bottom: 0; right: -7px; width: 7px; cursor: col-resize; }
    .cv-col-size:hover, .cv-col-size.dragging { background: var(--bg-hover, rgba(127,127,127,.35)); }
    .cv-row { cursor: default; }
    .cv-wait { padding: 1px 6px; color: var(--fg-dim); }
    .cv-row span { overflow: hidden; white-space: nowrap; text-overflow: ellipsis; }
    .cv-row .cv-dest { direction: rtl; text-align: left; }
    .cv-row .cv-dest > bdi { direction: ltr; unicode-bidi: isolate; }
    .cv-row.focused { background: var(--bg-select, rgba(127,127,200,.25)); }
    .cv-row.skip { opacity: .55; }
    .cv-row.mark .cv-dest { color: var(--fg-warn, #c60); }
    .cv-row.wrong .cv-dest, .cv-row.failed .cv-dest { color: var(--fg-error, #d33); }
    .cv-row.done .cv-dest::before { content: '\\2713  '; }
    .cv-count, .cv-focus, .cv-note { color: var(--fg-dim); min-height: 1.3em; }
    .cv-note { color: var(--fg-warn, #c60); font-size: 90%; padding-left: 1.6em; }
    .cv-section { color: var(--fg-dim); margin: 8px 0 2px; font-weight: 600; }
    .cv-line { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; min-height: 26px; }
    .cv-line > label:first-child { min-width: 8.5em; }
    .cv-line input[type=number] { width: 5em; }
    .cv-line input.cv-wide { flex: 1; min-width: 8em; }
    .cv-box { border: 1px solid var(--border, #8884); border-radius: 4px; margin: 6px 0; padding: 2px 8px 6px; }
    .cv-box > legend { padding: 0 4px; }
    .cv-box:not(.on) { border-width: 1px 0 0; padding-bottom: 0; }
    .cv-box:not(.on) > :not(legend) { display: none; }
    .cv-bad { outline: 1px solid var(--fg-error, #d33); }
    .cv-progress { display: flex; gap: 8px; align-items: center; }
    .cv-progress progress { flex: 1; }
    dialog.convert .ask-buttons select { flex: none; width: 12em; }
    .cv-top { display: flex; justify-content: space-between; align-items: center; }
    .cv-toggle[aria-pressed=true] { background: var(--bg-select, rgba(127,127,200,.35)); }
    .cv-preview { flex: none; display: flex; flex-direction: column; gap: 4px; margin-left: 8px; min-width: 0; }
    .cv-pic { flex: 1; min-height: 8em; overflow: hidden; border: 1px solid var(--border, #8884); display: flex;
      align-items: center; justify-content: center; cursor: zoom-in; background: var(--bg-bar); }
    .cv-pic img { max-width: 100%; max-height: 100%; object-fit: contain; transition: opacity .15s; }
    .cv-pic.full { display: block; overflow: auto; cursor: grab; }
    .cv-pic.full img { max-width: none; max-height: none; }
    .cv-pic.old img { opacity: .45; }
    .cv-pic .cv-why { color: var(--fg-dim); padding: 1em; text-align: center; }
    .cv-desc { white-space: pre-wrap; color: var(--fg-dim); font-size: 90%; max-height: 5em; overflow: auto; }
  ` });
  document.head.append(style);

  const st = convertMerged(a.last);
  if (!st.quality.on) st.quality.value = a.quality ?? 90;
  const lossyTypes = types.filter(t => ConvertLossy.has(t.name));
  if (!types.some(t => t.name === st.type)) st.type = types[0]?.name ?? 'JPEG';

  // ---------- The controls ----------
  const select = (options, value) => {
    const s = el('select', {}, ...options.map(([v, label]) => el('option', { value: v, textContent: label })));
    s.value = value;
    return s;
  };
  const check = (label, on) => {
    const box = el('input', { type: 'checkbox', checked: !!on });
    return [box, el('label', {}, box, ` ${label}`)];
  };
  const num = (value, min, max) => el('input', { type: 'number', value, min, max });
  const line = (...kids) => el('div', { className: 'cv-line' }, ...kids);
  const text = t => el('span', { textContent: t });
  const box = (label, on, ...kids) => {
    const [c, l] = check(label, on);
    const f = el('fieldset', { className: 'cv-box' }, el('legend', {}, l), ...kids);
    const sync = () => f.classList.toggle('on', c.checked);
    c.addEventListener('change', sync);
    sync();
    return [c, f];
  };

  // Where to.
  const [toSame, toSameLabel] = check('Same', st.toSame);
  const type = select(types.map(t => [t.name, `${t.name} (${t.ext})`]), st.type);
  const rawNote = el('div', { className: 'cv-note', hidden: true, textContent: 'RAWs are skipped: Imostra writes no RAW. Choose a type to convert them.' });
  const [folderSame, folderSameLabel] = check('Same folder', st.folderSame);
  const folder = el('input', { value: st.folder, spellcheck: false, className: 'cv-wide', placeholder: 'D:\\Converted, or a folder inside each picture\'s own: small' });
  folder.setAttribute('list', 'cv-folders');
  const folders = el('datalist', { id: 'cv-folders' }, ...(a.folders ?? []).map(f => el('option', { value: f })));
  const browse = el('button', { type: 'button', textContent: 'Browse...' });
  const folderNote = el('div', { className: 'cv-note', hidden: true });
  const [fileSame, fileSameLabel] = check('Same', st.fileSame);
  const file = el('input', { value: st.file, spellcheck: false, className: 'cv-wide rn-template' });
  const tokens = el('select', { className: 'rn-tokens', title: 'Pick a token to put in at the cursor' }, el('option', { value: '', textContent: 'Tokens...' }));
  tokens.style.width = '7em';
  const fileNote = el('div', { className: 'cv-note', hidden: true });
  const ifThere = select([['ask', 'Ask'], ['number', 'Number it: name (2)'], ['skip', 'Skip'], ['replace', 'Replace']], st.ifThere);

  // How to convert.
  const [qualityOn, qualityLabel] = check('Quality', st.quality.on);
  const quality = num(st.quality.value, 1, 100);
  const qualityNote = el('span', { className: 'cv-count' });
  const [subOn, subLabel] = check('Chroma subsampling', st.subsampling.on);
  const sub = select([['4:2:0', '4:2:0'], ['4:2:2', '4:2:2'], ['4:4:4', '4:4:4 (full colour detail)']], st.subsampling.value);
  const [progOn, progLabel] = check('Progressive JPEG', st.progressive.on);
  const [pngOn, pngLabel] = check('PNG compression', st.pngCompression.on);
  const png = num(st.pngCompression.value, 0, 9);
  const [pngIntOn, pngIntLabel] = check('Interlaced PNG', st.pngInterlaced.on);
  const [tiffOn, tiffLabel] = check('TIFF compression', st.tiffCompression.on);
  const tiff = select([['none', 'None'], ['lzw', 'LZW'], ['zip', 'ZIP']], st.tiffCompression.value);

  const rawWay = select([['developed', 'Developed'], ['preview', 'Its embedded preview (the camera\'s JPEG)'], ['both', 'Both: two files']], st.raw.value);
  const rawPostfix = el('input', { value: st.raw.postfix, spellcheck: false, style: 'width: 8em' });
  const rawPostfixLine = line(text('The preview\'s name ends with'), rawPostfix);
  const [rawOn, rawBox] = box('RAW', st.raw.on, line(rawWay), rawPostfixLine);

  const groupWay = select([['main', 'The main picture (the one the pane shows)'], ['every', 'Every file'], ['type', 'Only the files of a type:']], st.group.value);
  const groupKind = select((a.groupKinds ?? []).map(k => [k, k]), st.group.kind || (a.groupKinds ?? [])[0] || '');
  const [groupOn, groupBox] = box('Of a group', st.group.on, line(groupWay, groupKind));

  const cutKind = select([['edges', 'Off each edge'], ['shape', 'To a shape, centred']], st.cut.kind);
  const cutUnit = select([['px', 'px'], ['%', '%']], st.cut.unit);
  const [cutTop, cutRight, cutBottom, cutLeft] = ['top', 'right', 'bottom', 'left'].map(k => num(st.cut[k], 0));
  const edgesLine = line(text('Top'), cutTop, text('Right'), cutRight, text('Bottom'), cutBottom, text('Left'), cutLeft, cutUnit);
  const shape = el('input', { value: st.cut.shape, spellcheck: false, style: 'width: 6em' });
  shape.setAttribute('list', 'cv-shapes');
  const shapes = el('datalist', { id: 'cv-shapes' }, ...ConvertShapes.map(s => el('option', { value: s })));
  const shapeLine = line(text('w:h'), shape, text('(16:9 on a portrait picture is 9:16)'));
  const [cutOn, cutBox] = box('Cut', st.cut.on, line(cutKind), edgesLine, shapeLine);

  const sizeKind = select([['percent', 'Percentage'], ['width', 'Width'], ['height', 'Height'], ['both', 'Width and height'],
    ['long', 'Long side'], ['short', 'Short side'], ['box', 'Fit within a box']], st.size.kind);
  const sizeW = num(st.size.w, 1), sizeH = num(st.size.h, 1), sizePercent = num(st.size.percent, 1);
  const sizeFit = select([['fit', 'fitted (proportions kept)'], ['stretch', 'stretched']], st.size.fit);
  const [neverLarger, neverLargerLabel] = check('Never larger', st.size.neverLarger);
  const sizeValues = line();
  const [sizeOn, sizeBox] = box('Size', st.size.on, line(sizeKind), sizeValues, line(neverLargerLabel));

  const infoWhat = select([['all', 'All of it'], ['noGps', 'All but the GPS place'], ['none', 'None']], st.info.what);
  const infoWhere = select([['file', 'In the file'], ['sidecar', 'In a sidecar (.xmp)'], ['both', 'Both']], st.info.where);
  const placeField = select([['title', 'Title'], ['subject', 'Subject'], ['comment', 'Comments']], st.info.place.field);
  const placeMode = select([['append', 'Append, on a new line'], ['start', 'Start with it, on a line of its own'], ['replace', 'Replace']], st.info.place.mode);
  const [placeOn, placeBox] = box('Place name in the description', st.info.place.on, line(text('Into'), placeField, placeMode));
  const whereLine = line(el('label', { textContent: 'Where' }), infoWhere);
  const [infoOn, infoBox] = box('Information', st.info.on, line(el('label', { textContent: 'What' }), infoWhat), placeBox, whereLine);
  const [datesOn, datesLabel] = check('Dates: now (off: the original\'s)', st.dates.on);

  // Sound and video (docs/plans/executed/30-PLAN-convert-sound-video.md 3.1): the container, then a group per part written, only
  // those for the kind selected; Video off writes the sound alone.
  const media = a.mediaKind === 'video' || a.mediaKind === 'audio';
  const mk = a.mediaKind === 'video' ? 'mediaVideo' : 'mediaSound';
  const containers = a.containers ?? [];
  const coders = new Map((a.coders ?? []).map(c => [c.name, c]));
  const m0 = st[mk];
  const mType = el('select');
  const mTypeLine = line(text('Type'), mType);
  const vCoder = el('select');
  const vQuality = select([['auto', 'For its size'], ['kbps', 'Bit rate'], ['crf', 'Constant quality']], m0.video.quality ?? 'auto');
  const vKbps = num(m0.video.kbps ?? 4000, 1), vCrf = num(m0.video.crf ?? 23, 0, 63);
  const vKbpsText = text('kb/s'), vCrfText = text('(lower: better and larger)');
  const [vLongOn, vLongLabel] = check('Long side at most', m0.video.longOn);
  const vLong = num(m0.video.long ?? 1920, 16);
  const [vFpsOn, vFpsLabel] = check('Frame rate', m0.video.fpsOn);
  const vFps = num(m0.video.fps ?? 25, 1, 120);
  const [vDeint, vDeintLabel] = check('Deinterlaced (only interlaced pictures)', m0.video.deinterlace !== false);
  const [vOn, vBox] = box('Video', m0.video.on, line(text('Encoder'), vCoder), line(text('Quality'), vQuality, vKbps, vKbpsText, vCrf, vCrfText),
    line(vLongLabel, vLong, text('px, never larger')), line(vFpsLabel, vFps, text('a second')), line(vDeintLabel));
  const sCoder = el('select');
  const sKbps = num(m0.sound.kbps ?? 192, 8, 1536);
  const sKbpsLine = line(text('Bit rate'), sKbps, text('kb/s'));
  const [sRateOn, sRateLabel] = check('Sample rate', m0.sound.rateOn);
  const sRate = select(ConvertSampleRates.map(r => [String(r), `${r} Hz`]), String(m0.sound.rate ?? 48000));
  const sChannels = select([['0', 'As they are'], ['1', 'Mono'], ['2', 'Stereo']], String(m0.sound.channels ?? 0));
  const sTrack = select([['0', 'The main one'], ...[1, 2, 3, 4, 5, 6, 7, 8].map(n => [String(n), `Track ${n}`])], String(m0.sound.track ?? 0));
  const [sOn, sBox] = box('Sound', m0.sound.on, line(text('Encoder'), sCoder), sKbpsLine, line(sRateLabel, sRate), line(text('Channels'), sChannels),
    line(text('Sound track'), sTrack, text('(a DVD\'s by its number; none such: the main one)')));
  const pFrom = el('input', { value: m0.part.from ?? '', placeholder: 'start', spellcheck: false, style: 'width: 7em' });
  const pTo = el('input', { value: m0.part.to ?? '', placeholder: 'end', spellcheck: false, style: 'width: 7em' });
  const [pOn, pBox] = box('Part', m0.part.on, line(text('From'), pFrom, text('to'), pTo, text('(h:mm:ss)')));
  const [tagsOn, tagsLabel] = check('Tags (title, artist, album, date) copied', m0.tags !== false);
  const mediaNote = el('div', { className: 'cv-note', hidden: true });
  const mediaLines = [mTypeLine, vBox, sBox, pBox, line(tagsLabel), mediaNote];
  // The lists follow the container: its types, its encoders (its own first), copy (as it is) last.
  const coderOptions = (s, names, kept) => {
    const own = s === vCoder ? containers.find(c => c.name === mType.value)?.defaultVideo : containers.find(c => c.name === mType.value)?.defaultAudio;
    s.replaceChildren(el('option', { value: '', textContent: own ? `Its own: ${own}` : 'Its own' }),
      ...names.map(n => el('option', { value: n, textContent: `${n}: ${coders.get(n)?.title ?? n}` })),
      el('option', { value: 'copy', textContent: 'As it is (copied, if it fits)' }));
    s.value = [...s.options].some(o => o.value === kept) ? kept : '';
  };
  const fillMedia = (m = null) => {
    if (!media) return;
    const videoOn = m ? m.video.on : vOn.checked;
    const kept = m?.type ?? mType.value;
    const fits = containers.filter(c => videoOn ? c.video.length : c.audio.length);
    // Two of one description (ASF's two muxers) told apart by their names.
    const twice = t => fits.filter(c => c.title === t).length > 1;
    mType.replaceChildren(...fits.map(c => el('option', { value: c.name, textContent: `${c.title} (${c.ext})${twice(c.title) ? ` [${c.name}]` : ''}` })));
    mType.value = fits.some(c => c.name === kept) ? kept : fits[0]?.name ?? '';
    const c = containers.find(x => x.name === mType.value);
    coderOptions(vCoder, c?.video ?? [], m ? m.video.coder : vCoder.value);
    coderOptions(sCoder, c?.audio ?? [], m ? m.sound.coder : sCoder.value);
  };
  fillMedia(m0);
  vOn.addEventListener('change', () => fillMedia());
  mType.addEventListener('change', () => fillMedia());

  // The conversion preview (3.12): the focused row as it will be written, right of the settings.
  const previewToggle = el('button', { type: 'button', className: 'cv-toggle', textContent: 'Preview', title: 'Show or hide the focused picture as it will be written' });
  const pic = el('div', { className: 'cv-pic', title: 'Click: 100 % and back; drag to move it' });
  const picInfo = el('div', { className: 'cv-count' });
  const picDesc = el('div', { className: 'cv-desc' });
  const partButton = el('button', { type: 'button', textContent: 'Show the embedded preview', hidden: true });
  const fullButton = el('button', { type: 'button', textContent: 'Full screen', disabled: true, title: 'The picture as it will be written, full screen (Enter in the list); Esc back here' });
  const previewPane = el('div', { className: 'cv-preview', hidden: true }, pic, picInfo, picDesc, el('div', { className: 'cv-line' }, partButton, fullButton));
  previewPane.style.width = `${ConvertPreviewWidth}px`;

  // The list, its counts, the preset row and the buttons.
  const list = el('div', { className: 'cv-list', tabIndex: 0 });
  const count = el('div', { className: 'cv-count' });
  const focusInfo = el('div', { className: 'cv-focus' });
  const progress = el('progress', { max: 1, value: 0 });
  const progressText = el('span', { className: 'cv-count' });
  const progressRow = el('div', { className: 'cv-progress', hidden: true }, progress, progressText);
  const preset = el('select', {}, el('option', { value: '', textContent: 'Presets...' }));
  const fillPresets = () => preset.replaceChildren(el('option', { value: '', textContent: 'Presets...' }),
    ...Object.keys(presets).sort(collator.compare).map(n => el('option', { value: n, textContent: n })));
  fillPresets();
  const savePreset = el('button', { type: 'button', textContent: 'Save as preset...' });
  const deletePreset = el('button', { type: 'button', textContent: 'Delete', disabled: true });
  const ok = el('button', { value: 'ok', textContent: 'Convert' });
  const cancel = el('button', { value: 'cancel', textContent: 'Cancel', formNoValidate: true });

  // Each setting's line, shown only when it can apply (3.2).
  const qualityLine = line(qualityLabel, quality, qualityNote);
  const subLine = line(subLabel, sub), progLine = line(progLabel);
  const pngLine = line(pngLabel, png), pngIntLine = line(pngIntLabel), tiffLine = line(tiffLabel, tiff);
  const typeLine = line(text('Type'), type);
  const folderLine = line(text('Folder'), folder, browse);
  const fileLine = line(text('File'), file, tokens);

  const left = el('div', { className: 'cv-left' }, list, count, focusInfo, progressRow);
  const split = el('div', { className: 'cv-split', title: 'Drag to make the list wider or narrower' });
  const right = el('div', { className: 'cv-right' },
    el('div', { className: 'cv-top' }, el('div', { className: 'cv-section', textContent: 'Where to' }), previewToggle),
    line(el('label', { textContent: 'To' }), toSameLabel), typeLine, rawNote,
    line(el('label', { textContent: 'Folder' }), folderSameLabel), folderLine, folderNote, folders,
    line(el('label', { textContent: 'Filename' }), fileSameLabel), fileLine, fileNote,
    line(el('label', { textContent: 'If it is there' }), ifThere),
    el('div', { className: 'cv-section', textContent: 'How to convert' }), ...mediaLines,
    qualityLine, subLine, progLine, pngLine, pngIntLine, tiffLine, rawBox, groupBox, cutBox, sizeBox, infoBox, line(datesLabel), shapes);
  const form = el('form', { method: 'dialog' },
    el('div', { className: 'cv-main' }, left, split, right, previewPane),
    el('div', { className: 'ask-buttons' }, preset, savePreset, deletePreset, el('span', { className: 'find-gap' }), ok, cancel));
  const others = a.others ? el('div', { className: 'cv-count', textContent: `${a.others} other item${a.others > 1 ? 's' : ''} left out: ${{ video: 'no video files', audio: 'no sound files' }[a.mediaKind] ?? 'no pictures'}.` }) : null;
  const dialog = el('dialog', { className: 'find convert resizable' }, el('div', { className: 'find-title', textContent: 'Convert' }), form);
  if (others) left.prepend(others);
  const kept = Array.isArray(a.size) ? a.size : null;
  dialog.dataset.size = kept ? kept.slice(0, 2).join(',') : '';
  let listWidth = kept?.[2] || 0;   // the splitter's place, kept (read after the dialog closed it would be 0)
  let firstColumn = kept?.[3] || 0;  // the Original column's width, dragged at its header's edge; 0: shared out
  const setFirstColumn = w => {
    firstColumn = w;
    if (w) list.style.setProperty('--cv-first', `${w}px`); else list.style.removeProperty('--cv-first');
  };
  setFirstColumn(firstColumn);
  if (listWidth) left.style.width = `${listWidth}px`;
  document.body.append(dialog);

  // ---------- The state as the controls have it, and back ----------
  const stateNow = () => ({
    toSame: toSame.checked, type: type.value, folderSame: folderSame.checked, folder: folder.value.trim(), fileSame: fileSame.checked,
    file: file.value, ifThere: ifThere.value,
    quality: { on: qualityOn.checked, value: Number(quality.value) }, subsampling: { on: subOn.checked, value: sub.value },
    progressive: { on: progOn.checked }, pngCompression: { on: pngOn.checked, value: Number(png.value) },
    pngInterlaced: { on: pngIntOn.checked }, tiffCompression: { on: tiffOn.checked, value: tiff.value },
    raw: { on: rawOn.checked, value: rawWay.value, postfix: rawPostfix.value.trim() },
    group: { on: groupOn.checked, value: groupWay.value, kind: groupKind.value },
    cut: { on: cutOn.checked, kind: cutKind.value, unit: cutUnit.value, top: Number(cutTop.value), right: Number(cutRight.value),
      bottom: Number(cutBottom.value), left: Number(cutLeft.value), shape: shape.value },
    size: { on: sizeOn.checked, kind: sizeKind.value, w: Number(sizeW.value), h: Number(sizeH.value), percent: Number(sizePercent.value),
      fit: sizeFit.value, neverLarger: neverLarger.checked },
    info: { on: infoOn.checked, what: infoWhat.value, where: infoWhere.value,
      place: { on: placeOn.checked, field: placeField.value, mode: placeMode.value } },
    dates: { on: datesOn.checked },
    preview: !previewPane.hidden,
    ...media ? { [mk]: {
      type: mType.value,
      video: { on: vOn.checked, coder: vCoder.value, quality: vQuality.value, kbps: Number(vKbps.value), crf: Number(vCrf.value),
        longOn: vLongOn.checked, long: Number(vLong.value), fpsOn: vFpsOn.checked, fps: Number(vFps.value), deinterlace: vDeint.checked },
      sound: { on: sOn.checked, coder: sCoder.value, kbps: Number(sKbps.value), rateOn: sRateOn.checked, rate: Number(sRate.value), channels: Number(sChannels.value), track: Number(sTrack.value) },
      part: { on: pOn.checked, from: pFrom.value.trim(), to: pTo.value.trim() }, tags: tagsOn.checked,
    } } : {},
  });
  const fill = s => {
    toSame.checked = s.toSame; type.value = types.some(t => t.name === s.type) ? s.type : type.value;
    folderSame.checked = s.folderSame; folder.value = s.folder; fileSame.checked = s.fileSame; file.value = s.file; ifThere.value = s.ifThere;
    qualityOn.checked = s.quality.on; quality.value = s.quality.value; subOn.checked = s.subsampling.on; sub.value = s.subsampling.value;
    progOn.checked = s.progressive.on; pngOn.checked = s.pngCompression.on; png.value = s.pngCompression.value;
    pngIntOn.checked = s.pngInterlaced.on; tiffOn.checked = s.tiffCompression.on; tiff.value = s.tiffCompression.value;
    rawOn.checked = s.raw.on; rawWay.value = s.raw.value; rawPostfix.value = s.raw.postfix;
    groupOn.checked = s.group.on; groupWay.value = s.group.value; if (s.group.kind) groupKind.value = s.group.kind;
    cutOn.checked = s.cut.on; cutKind.value = s.cut.kind; cutUnit.value = s.cut.unit;
    cutTop.value = s.cut.top; cutRight.value = s.cut.right; cutBottom.value = s.cut.bottom; cutLeft.value = s.cut.left; shape.value = s.cut.shape;
    sizeOn.checked = s.size.on; sizeKind.value = s.size.kind; sizeW.value = s.size.w; sizeH.value = s.size.h;
    sizePercent.value = s.size.percent; sizeFit.value = s.size.fit; neverLarger.checked = s.size.neverLarger;
    infoOn.checked = s.info.on; infoWhat.value = s.info.what; infoWhere.value = s.info.where;
    placeOn.checked = s.info.place.on; placeField.value = s.info.place.field; placeMode.value = s.info.place.mode;
    datesOn.checked = s.dates.on;
    if (media) {
      const m = s[mk];
      vOn.checked = m.video.on; vQuality.value = m.video.quality ?? 'auto'; vKbps.value = m.video.kbps ?? 4000; vCrf.value = m.video.crf ?? 23;
      vLongOn.checked = !!m.video.longOn; vLong.value = m.video.long ?? 1920; vFpsOn.checked = !!m.video.fpsOn; vFps.value = m.video.fps ?? 25;
      vDeint.checked = m.video.deinterlace !== false;
      sOn.checked = m.sound.on; sKbps.value = m.sound.kbps ?? 192; sRateOn.checked = !!m.sound.rateOn; sRate.value = String(m.sound.rate ?? 48000);
      sChannels.value = String(m.sound.channels ?? 0); sTrack.value = String(m.sound.track ?? 0);
      pOn.checked = m.part.on; pFrom.value = m.part.from ?? ''; pTo.value = m.part.to ?? ''; tagsOn.checked = m.tags !== false;
      fillMedia(m);
    }
    for (const c of form.querySelectorAll('fieldset.cv-box > legend input')) c.dispatchEvent(new Event('change'));
  };
  // The settings the window's page works out the rows from.
  const rowSettings = s => ({
    type: media ? s[mk].type : s.toSame ? null : s.type, soundOnly: media && !(a.mediaKind === 'video' && s[mk].video.on), folder: s.folderSame ? null : s.folder, file: s.fileSame ? null : s.file,
    group: s.group.on && (a.groupKinds ?? []).length ? (s.group.value === 'type' ? `type:${s.group.kind}` : s.group.value) : 'main',
    raw: s.raw.on ? s.raw.value : 'developed', rawPostfix: s.raw.postfix || '_preview',
  });

  // ---------- The rows, and what applies ----------
  let rows = [], applies = {}, focusRow = 0, asked = 0, folderProblem = null, running = null;
  const shownDest = r => r.dest ? (r.own ? r.dest.split('\\').pop() : r.dest) + (r.dest2 ? ` + ${r.dest2.split('\\').pop()}` : '') : '';
  const why = r => r.skip ?? r.problem ?? (r.twice ? 'the same name as another: numbered' : r.original ? 'replaces its original (asked once, the original to the Recycle Bin)'
    : r.there ? 'a file of that name is there: as If it is there says' : '');
  // The handle between the columns: dragged, the Original column that wide (at least 4em, the Destination column keeping
  // 6em); a double click shares the width out again.
  const columnSizer = () => {
    const h = el('div', { className: 'cv-col-size' });
    h.addEventListener('pointerdown', e => {
      e.preventDefault();
      e.stopPropagation();
      h.setPointerCapture(e.pointerId);
      h.classList.add('dragging');
      const x0 = e.clientX, w0 = h.parentElement.offsetWidth;
      const em = parseFloat(getComputedStyle(list).fontSize) || 13;
      const move = m => setFirstColumn(Math.round(Math.max(4 * em, Math.min(w0 + m.clientX - x0, list.clientWidth - 6 * em - 20))));
      const up = () => {
        h.classList.remove('dragging');
        h.removeEventListener('pointermove', move);
        h.removeEventListener('pointerup', up);
      };
      h.addEventListener('pointermove', move);
      h.addEventListener('pointerup', up);
    });
    h.addEventListener('dblclick', () => setFirstColumn(0));
    return h;
  };
  const drawRows = () => {
    list.replaceChildren(el('div', { className: 'cv-head' }, el('span', { textContent: 'Original' }, columnSizer()), text('Destination')),
      ...rows.map((r, k) => {
        const reason = r.result?.error ?? r.result?.skipped ?? r.result?.note ?? why(r);
        const row = el('div', {
          className: 'cv-row' + (k === focusRow ? ' focused' : '') + (r.skip ? ' skip' : '') + (r.problem ? ' wrong' : '')
            + (r.original || r.there || r.twice ? ' mark' : '') + (r.result?.written ? ' done' : '') + (r.result?.error ? ' failed' : ''),
          title: [r.source, r.dest ? `-> ${r.dest}` : '', r.dest2 ? `and ${r.dest2}` : '', reason].filter(Boolean).join('\n'),
        }, text(r.name), el('span', { className: 'cv-dest' }, el('bdi', { textContent: r.skip ? `(skipped: ${r.skip})` : shownDest(r) })));
        row.addEventListener('click', () => { focusRow = k; drawRows(); });
        return row;
      }));
    const r = rows[focusRow];
    const q = r?.type && ConvertLossy.has(r.type) ? convertQualityText(r) : '';
    focusInfo.textContent = r ? (r.skip ? `${r.name}: skipped, ${r.skip}` : `${r.name} -> ${r.type}${q}${why(r) ? `; ${why(r)}` : ''}`) : '';
    previewLater();
  };

  // ---------- The preview: made by the host in memory, the newest asked only; the last one dimmed meanwhile ----------
  let previewTimer = 0, previewAsked = 0, previewKey = null, part = 'developed', previewFor = '';
  const previewLater = () => { clearTimeout(previewTimer); previewTimer = setTimeout(makePreview, 250); };
  const makePreview = async () => {
    if (previewPane.hidden || running) return;
    const r = rows[focusRow];
    const s = stateNow();
    const how = convertHow(s, applies);
    const both = !!r?.raw && how.raw === 'both';
    partButton.hidden = !both;
    if (!both) part = 'developed';
    partButton.textContent = part === 'preview' ? 'Show the developed picture' : 'Show the embedded preview';
    const key = JSON.stringify([r?.source, how, part]);
    if (key === previewFor) return;
    previewFor = key;
    if (!r || r.skip || r.problem) {
      previewKey = null;
      fullButton.disabled = true;
      pic.replaceChildren(el('div', { className: 'cv-why', textContent: r ? `Not written: ${r.skip ?? r.problem}` : '' }));
      picInfo.textContent = picDesc.textContent = '';
      return;
    }
    const n = ++previewAsked;
    pic.classList.add('old');
    picInfo.textContent = 'Making the preview...';
    const got = await askHost({ op: 'convertPreview', source: r.source, how, part });
    if (n !== previewAsked || got.stale) return;
    pic.classList.remove('old');
    if (!got.url) {
      previewKey = null;
      fullButton.disabled = true;
      pic.replaceChildren(el('div', { className: 'cv-why', textContent: `Cannot be converted: ${got.why ?? 'unknown'}` }));
      picInfo.textContent = picDesc.textContent = '';
      return;
    }
    previewKey = got.key;
    fullButton.disabled = false;
    const img = el('img', { src: got.url, alt: r.name, draggable: false });
    pic.replaceChildren(img);
    const kb = got.bytes >= 1048576 ? `${(got.bytes / 1048576).toFixed(1)} MB` : `${Math.max(1, Math.round(got.bytes / 1024))} KB`;
    const q = got.lossless ? 'without loss' : got.quality != null ? `quality ${got.quality}${got.own ? ' (its own)' : ''}` : got.type === 'HEIC' ? 'at its highest quality' : 'lossless';
    picInfo.textContent = `${got.width} x ${got.height}, ${got.type} ${q}, ${kb}`;
    picDesc.textContent = got.description != null ? `Description: ${got.description}` : got.descriptionNote ? `Place name: ${got.descriptionNote}` : '';
  };
  // Click: 100 % and back; dragged at 100 %: moved.
  let drag = null;
  pic.addEventListener('pointerdown', e => {
    if (!pic.querySelector('img')) return;
    drag = { x: e.clientX, y: e.clientY, l: pic.scrollLeft, t: pic.scrollTop, moved: false };
    pic.setPointerCapture(e.pointerId);
  });
  pic.addEventListener('pointermove', e => {
    if (!drag) return;
    if (Math.abs(e.clientX - drag.x) + Math.abs(e.clientY - drag.y) > 3) drag.moved = true;
    if (drag.moved && pic.classList.contains('full')) {
      pic.scrollLeft = drag.l - (e.clientX - drag.x);
      pic.scrollTop = drag.t - (e.clientY - drag.y);
    }
  });
  pic.addEventListener('pointerup', e => {
    const d = drag;
    drag = null;
    if (!d || d.moved) return;
    const img = pic.querySelector('img');
    const rect = pic.getBoundingClientRect();
    const fx = (e.clientX - rect.left) / rect.width, fy = (e.clientY - rect.top) / rect.height;
    pic.classList.toggle('full');
    if (pic.classList.contains('full') && img) {
      pic.scrollLeft = fx * img.naturalWidth - pic.clientWidth / 2;
      pic.scrollTop = fy * img.naturalHeight - pic.clientHeight / 2;
    }
  });
  const fullScreen = () => {
    if (previewKey) askHost({ op: 'convertFullScreen', key: previewKey, name: rows[focusRow]?.name ?? 'preview' });
  };
  fullButton.addEventListener('click', fullScreen);
  partButton.addEventListener('click', () => { part = part === 'preview' ? 'developed' : 'preview'; makePreview(); });
  const showPreview = (on, grow) => {
    previewPane.hidden = !on;
    previewToggle.setAttribute('aria-pressed', String(on));
    if (grow) toWindow({ kind: 'size', grow: on ? ConvertPreviewWidth + 8 : -(ConvertPreviewWidth + 8) });
    previewFor = '';
    if (on) makePreview();
  };
  previewToggle.addEventListener('click', () => showPreview(previewPane.hidden, true));
  const convertQualityText = r => {
    const s = stateNow();
    if (s.quality.on) return ` ${s.quality.value}`;
    if (r.type === 'JPEG') return /\.(jpe?g|jpe|jfif)$/i.test(r.name) ? ' (its own quality)' : ` ${s.quality.value}`;
    return r.type === 'AVIF' ? ' (as near lossless as AVIF gets)' : r.type === 'HEIC' ? ' (its highest quality)' : ' (lossless)';
  };
  list.addEventListener('keydown', e => {
    if (e.key === 'Enter') { e.preventDefault(); return fullScreen(); }
    if (!['ArrowDown', 'ArrowUp', 'Home', 'End'].includes(e.key)) return;
    e.preventDefault();
    focusRow = Math.max(0, Math.min(rows.length - 1, e.key === 'Home' ? 0 : e.key === 'End' ? rows.length - 1 : focusRow + (e.key === 'ArrowDown' ? 1 : -1)));
    drawRows();
    list.querySelectorAll('.cv-row')[focusRow]?.scrollIntoView({ block: 'nearest' });
  });

  // What is shown follows the settings and the rows at once (3.2).
  const showApplying = () => {
    const s = stateNow();
    const writing = rows.filter(r => r.type);
    const types_ = new Set(writing.map(r => r.type));
    applies = {
      lossy: [...types_].some(t => ConvertLossy.has(t)), jpeg: types_.has('JPEG'), png: types_.has('PNG'), tiff: types_.has('TIFF'),
      raw: writing.some(r => r.raw), group: (a.groupKinds ?? []).length > 0,
    };
    typeLine.hidden = s.toSame;
    rawNote.hidden = !(s.toSame && rows.some(r => r.raw && r.skip));
    folderLine.hidden = s.folderSame;
    fileLine.hidden = s.fileSame;
    qualityLine.hidden = !applies.lossy;
    quality.disabled = false;
    subLine.hidden = progLine.hidden = !applies.jpeg;
    sub.disabled = !s.subsampling.on;
    pngLine.hidden = pngIntLine.hidden = !applies.png;
    png.disabled = !s.pngCompression.on;
    tiffLine.hidden = !applies.tiff;
    tiff.disabled = !s.tiffCompression.on;
    rawBox.hidden = !applies.raw;
    rawPostfixLine.hidden = s.raw.value !== 'both';
    groupBox.hidden = !applies.group;
    groupKind.hidden = s.group.value !== 'type';
    edgesLine.hidden = s.cut.kind !== 'edges';
    shapeLine.hidden = s.cut.kind !== 'shape';
    const k = s.size.kind;
    sizeValues.replaceChildren(...k === 'percent' ? [sizePercent, text('%')] : k === 'width' ? [text('Width'), sizeW, text('px')]
      : k === 'height' ? [text('Height'), sizeH, text('px')] : k === 'long' || k === 'short' ? [sizeW, text('px')]
      : k === 'both' ? [sizeW, text('x'), sizeH, text('px,'), sizeFit] : [sizeW, text('x'), sizeH, text('px')]);
    placeBox.hidden = s.info.what === 'none';
    whereLine.hidden = s.info.what === 'none';
    qualityNote.textContent = s.quality.on ? '' : applies.jpeg ? 'off: a JPEG keeps its own, other pictures get this' : 'off: lossless';
    // What is wrong as typed: marked, Convert disabled.
    const wrong = convertWrong(s);
    if (!s.folderSame && folderProblem) wrong.folder = folderProblem;
    const mark = (field, key) => { field.classList.toggle('cv-bad', !!wrong[key]); field.title = wrong[key] ?? ''; };
    mark(file, 'file'); mark(folder, 'folder'); mark(shape, 'shape'); mark(sizeW, 'size'); mark(sizeH, 'size'); mark(sizePercent, 'size'); mark(quality, 'quality');
    folderNote.hidden = !wrong.folder;
    folderNote.textContent = wrong.folder ? `Folder: ${wrong.folder}.` : '';
    const added = rows.find(r => r.extAdded);
    fileNote.hidden = !(wrong.file || added);
    fileNote.textContent = wrong.file ? `File: ${wrong.file}.` : added ? `That extension does not fit the type: it is added (${added.dest.split('\\').pop()}).` : '';
    const write = rows.filter(r => r.dest && !r.problem && !r.skip);
    const skipped = rows.length - write.length;
    const originals = write.filter(r => r.original).length, there = write.filter(r => r.there).length;
    count.textContent = `${write.length} of ${rows.length} written` + (originals ? `, ${originals} replacing the original` : '')
      + (there ? `, ${there} there already` : '') + (skipped ? `, ${skipped} skipped` : '') + '.'
      + (writing.some(r => r.type === 'GIF') ? ' GIF holds 256 colours.' : '') + (writing.some(r => r.type === 'BMP') ? ' BMP holds no information.' : '')
      + (writing.some(r => r.type === 'HEIC') && !(s.info.on && s.info.what === 'none') ? ' A HEIC\'s information goes into a sidecar.' : '');
    // Sound and video: only their own groups; the picture's settings and the preview not.
    for (const e of [toSameLabel.parentElement, typeLine, rawNote, qualityLine, subLine, progLine, pngLine, pngIntLine, tiffLine, rawBox, groupBox, cutBox, sizeBox, infoBox])
      if (media) e.hidden = true;
    for (const e of mediaLines) e.hidden = !media;
    previewToggle.hidden = media;
    if (media) {
      const m = s[mk];
      vBox.hidden = a.mediaKind !== 'video';
      const vc = coders.get(m.video.coder || containers.find(c => c.name === m.type)?.defaultVideo);
      const copyV = m.video.coder === 'copy', copyS = m.sound.coder === 'copy';
      if (vc && !vc.crf && vQuality.value === 'crf') vQuality.value = 'kbps';
      vQuality.querySelector('option[value=crf]').disabled = !vc?.crf;
      vKbps.hidden = vKbpsText.hidden = m.video.quality !== 'kbps';
      vCrf.hidden = vCrfText.hidden = m.video.quality !== 'crf';
      for (const e of [vQuality, vLong, vLongOn, vFps, vFpsOn, vDeint]) e.disabled = copyV;
      vLong.disabled ||= !m.video.longOn;
      vFps.disabled ||= !m.video.fpsOn;
      const sc = coders.get(m.sound.coder || containers.find(c => c.name === m.type)?.defaultAudio);
      sKbpsLine.hidden = !!sc?.lossless || copyS;
      for (const e of [sRate, sRateOn, sChannels]) e.disabled = copyS;
      sRate.disabled ||= !m.sound.rateOn;
      const nothing = !(a.mediaKind === 'video' && m.video.on) && !m.sound.on;
      const from = convertSeconds(m.part.from), to = convertSeconds(m.part.to);
      if (nothing) wrong.media = 'Video and Sound both off: nothing to write';
      else if (m.part.on && (Number.isNaN(from) || Number.isNaN(to))) wrong.media = 'a time is seconds, m:ss or h:mm:ss';
      else if (m.part.on && to > 0 && to <= from) wrong.media = 'the part ends before it starts';
      else if (!m.type) wrong.media = 'no type to write';
      mediaNote.hidden = !wrong.media;
      mediaNote.textContent = wrong.media ? `${wrong.media}.` : '';
    }
    ok.disabled = !!running || !write.length || Object.keys(wrong).length > 0;
  };

  // File's tokens, asked once apart from the rows: their samples wait for the values read, the rows need not.
  askWindow({ tokens: true }).then(got => {
    const option = t => el('option', { value: t.token, textContent: `${t.label}   ${t.token}   ${t.sample}` });
    tokens.append(...(got.tokens ?? []).map(t => t.items ? el('optgroup', { label: t.label }, ...t.items.map(option)) : option(t)));
  });
  // The rows asked of the window's page; only the last one asked is shown.
  const update = async () => {
    if (running) return;
    const n = ++asked;
    const got = await askWindow({ settings: rowSettings(stateNow()) });
    if (n !== asked) return;
    rows = got.rows ?? [];
    folderProblem = got.folderProblem ?? null;
    focusRow = Math.min(focusRow, Math.max(0, rows.length - 1));
    drawRows();
    showApplying();
  };
  let timer = 0;
  const later = () => { showApplying(); previewLater(); clearTimeout(timer); timer = setTimeout(update, 120); };
  form.addEventListener('input', later);
  form.addEventListener('change', later);

  // A token put in at File's cursor (as the Rename dialog's list).
  let cursor = null;
  file.addEventListener('blur', () => { cursor = [file.selectionStart, file.selectionEnd]; });
  tokens.addEventListener('change', () => {
    const token = tokens.value;
    tokens.value = '';
    if (!token) return;
    const [at, end] = cursor ?? [file.value.length, file.value.length];
    file.value = file.value.slice(0, at) + token + file.value.slice(end);
    file.focus();
    file.setSelectionRange(at + token.length, at + token.length);
    file.dispatchEvent(new Event('input', { bubbles: true }));
  });
  browse.addEventListener('click', async () => {
    const got = await askWindow({ browse: folder.value.trim() });
    if (got.folder) {
      folder.value = got.folder;
      folder.dispatchEvent(new Event('input', { bubbles: true }));
    }
  });

  // Presets (3.1): picking one fills every setting; a change afterwards is just a change.
  preset.addEventListener('change', () => {
    deletePreset.disabled = !preset.value;
    if (presets[preset.value]) fill(convertMerged(presets[preset.value]));
    later();
  });
  savePreset.addEventListener('click', async () => {
    const name = await askText('Name of this preset', preset.value);
    if (!name) return;
    presets = { ...presets, [name]: stateNow() };
    askWindow({ save: { convertPresets: presets } });
    fillPresets();
    preset.value = name;
    deletePreset.disabled = false;
  });
  deletePreset.addEventListener('click', async () => {
    const name = preset.value;
    if (!name || !await askYes(`Delete the preset ${name}?`)) return;
    const { [name]: _, ...rest } = presets;
    presets = rest;
    askWindow({ save: { convertPresets: presets } });
    fillPresets();
    deletePreset.disabled = true;
  });

  // The splitter between the list and the settings: the list's width, kept with the window's size.
  split.addEventListener('pointerdown', e => {
    e.preventDefault();
    split.setPointerCapture(e.pointerId);
    split.classList.add('dragging');
    const x0 = e.clientX, w0 = left.offsetWidth;
    const move = m => { left.style.width = `${Math.max(160, Math.min(w0 + m.clientX - x0, form.offsetWidth - 280))}px`; };
    const up = () => {
      listWidth = left.offsetWidth;
      split.classList.remove('dragging');
      split.removeEventListener('pointermove', move);
      split.removeEventListener('pointerup', up);
    };
    split.addEventListener('pointermove', move);
    split.addEventListener('pointerup', up);
  });

  // ---------- Convert ----------
  const run = async () => {
    const s = stateNow();
    // Fresh rows, then what must be asked: originals replaced (once, 3.7), files there with Ask.
    await update();
    let write = rows.filter(r => r.dest && !r.problem && !r.skip);
    const originals = write.filter(r => r.original);
    if (originals.length && !await askYes(`Replace ${originals.length} original${originals.length > 1 ? 's' : ''}?`,
      ['Each original goes to the Recycle Bin before its new file takes its name.', ...originals.slice(0, 10).map(r => r.name),
        ...originals.length > 10 ? [`and ${originals.length - 10} more`] : []]))
      write = write.filter(r => !r.original);
    let ifThere_ = s.ifThere;
    const there = write.filter(r => r.there);
    if (there.length && ifThere_ === 'ask')
      ifThere_ = await askYes(`${there.length} file${there.length > 1 ? 's are' : ' is'} there already. Replace ${there.length > 1 ? 'them' : 'it'}?`,
        ['Yes: replaced, the old one to the Recycle Bin. No: skipped.', ...there.slice(0, 10).map(r => r.dest.split('\\').pop()),
          ...there.length > 10 ? [`and ${there.length - 10} more`] : []]) ? 'replace' : 'skip';
    if (!write.length) return;
    if (!s.folderSame && s.folder) askWindow({ folderUsed: s.folder });
    const jobs = write.map(r => ({ source: r.source, dest: r.dest,
      ifThere: r.original ? 'replace' : r.twice ? 'number' : ifThere_ === 'ask' ? 'skip' : ifThere_ }));
    const how = media ? convertMediaHow(s, s[mk]) : convertHow(s, applies);
    for (const r of rows) r.result = null;
    running = { id: null, stop: false };
    right.inert = true;
    preset.disabled = savePreset.disabled = deletePreset.disabled = true;
    ok.disabled = true;
    cancel.textContent = 'Stop';
    progressRow.hidden = false;
    progress.max = jobs.length;
    progress.value = 0;
    const started = await askHost({ op: 'convertRun', jobs, how });
    running.id = started.run;
    const bySource = new Map(write.map(r => [r.source.toLowerCase(), r]));
    let written = 0, replaced = 0, failed = 0, skipped = 0, notes = 0;
    for (;;) {
      const p = await askHost({ op: 'convertProgress', run: running.id });
      for (const r of p.results ?? []) {
        const row = bySource.get(r.source.toLowerCase());
        if (row) row.result = r;
        if (r.error) { failed++; status(`Convert: ${r.source.split('\\').pop()}: ${r.error}`, true); }
        else if (r.skipped) skipped++;
        else { written += r.written?.length ?? 0; if (r.replaced) replaced++; }
        if (r.note) { notes++; status(`Convert: ${r.source.split('\\').pop()}: ${r.note}`); }
      }
      progress.value = p.done ?? 0;
      progressText.textContent = p.finished ? '' : `${p.done ?? 0} of ${p.total ?? jobs.length}${p.current ? `: ${p.current}` : ''}`;
      drawRows();
      if (p.finished) {
        const line_ = [`Converted: ${written} written`, replaced ? `${replaced} replaced` : '', skipped ? `${skipped} skipped` : '',
          failed ? `${failed} failed (see the Log)` : '', notes ? `${notes} with a note (see the Log)` : '', p.cancelled ? 'stopped' : ''].filter(Boolean).join(', ') + '.';
        status(line_, failed > 0);
        count.textContent = line_;
        progressText.textContent = '';
        break;
      }
      await new Promise(r => setTimeout(r, 250));
    }
    running = null;
    // Done: the rows show what each picture gave; a new run starts from the dialog opened again.
    ok.hidden = true;
    cancel.textContent = 'Close';
    cancel.focus();
  };

  form.addEventListener('submit', e => {
    if (e.submitter === ok) {
      e.preventDefault();
      if (!ok.disabled) run();
      return;
    }
    // Stop while running: the run stops after the picture being written; the dialog stays.
    if (running) {
      e.preventDefault();
      if (running.id) askHost({ op: 'convertStop', run: running.id });
      cancel.disabled = true;
      const again = setInterval(() => { if (!running) { clearInterval(again); cancel.disabled = false; } }, 200);
    }
  });

  ok.disabled = true;
  showApplying();
  // The preview pane as it was when the dialog last closed (the kept size has its width in it).
  showPreview(!media && !!st.preview, false);
  // Shown at once; the rows follow when the window's page has them (a folder on a slow share can take a while).
  drawRows();
  list.append(el('div', { className: 'cv-wait', textContent: media ? 'Reading the files...' : 'Reading the pictures...' }));
  dialog.showModal();
  list.focus();
  update();
  return new Promise(resolve => dialog.addEventListener('close', () => {
    // The window's size, the splitter's place and the settings kept for the next time, also on Cancel (3.1).
    askWindow({ save: { convertSize: [innerWidth, innerHeight, listWidth, firstColumn], convertLast: stateNow() } });
    dialog.remove();
    style.remove();
    resolve(null);
  }, { once: true }));
}

// The window's page says which dialog: Convert is Imostra's own, the others go on to the frame's.
{
  const frameArgs = paneHandlers.args;
  paneHandlers.args = async m => m.what === 'convert' ? done(await convertHere(m)) : frameArgs(m);
}
