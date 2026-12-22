'use strict';
// Convert (docs/plans/19-PLAN-convert.md), the window's side: which pictures (the selected items that are pictures, a
// group's files as Of a group says), where each goes (the folder, the name by the Rename dialog's tokens, the type's
// extension) and what is there already, worked out here where the items and their values are, for the dialog
// (convertdialog.js, in a modal floating window) as it asks. The run itself the dialog asks of the host (ConvertOps.cs).

// The extensions that fit a type as typed (3.2): a name ending in one keeps it.
const ConvertFits = { JPEG: ['.jpg', '.jpeg', '.jpe', '.jfif'], TIFF: ['.tif', '.tiff'], HEIC: ['.heic', '.heif'] };
const ConvertRecentFolders = 10;
// A container's extension for sound alone, where it has one (iPod's .m4a, not .m4v; plan 30 3.2).
const ConvertSoundExts = ['.m4a', '.mka', '.oga', '.opus', '.mp3', '.wav', '.flac', '.wma'];   // the folders kept for Folder's list [chosen, not measured]

// The type a picture of this name is written as with To Same: its own (as Converting.TypeOf); null for a RAW or a type
// Imostra does not write.
function convertOwnType(name, types) {
  let ext = extOf(name);
  if (['.jpeg', '.jpe', '.jfif'].includes(ext)) ext = '.jpg';
  if (ext === '.tiff') ext = '.tif';
  if (ext === '.heif') ext = '.heic';
  return types.find(t => t.ext === ext)?.name ?? null;
}

// A group's file as Of a group's type list names it: RAW for every RAW, else its extension (JPG, HEIC).
const convertKindLabel = name => mediaKind(name) === 'raw' ? 'RAW' : extOf(name).slice(1).toUpperCase();

// A file's name with its extension: a media server's item has none in its name, the server gives it (`ext`;
// docs/plans/executed/22-PLAN-media-server.md 3.4).
const convertName = x => x.server && !extOf(x.name) ? x.name + (x.ext ?? '') : x.name;

// The kind Convert takes an item as (docs/plans/executed/30-PLAN-convert-sound-video.md 3.1): a picture, a video (a DVD too),
// a sound file (a MIDI file too), or null.
const convertKind = x => {
  if (!x) return null;
  if (x.folder) return typeof isDvd === 'function' && isDvd(x) ? 'video' : null;
  const k = x.mediaKind ?? mediaKind(convertName(x));
  return k === 'image' || k === 'raw' ? 'picture' : k === 'video' || k === 'audio' ? k : null;
};

// What to convert of the active pane: per selected picture its files (itself, and a stack's other pictures: its RAW,
// a burst's shots); a sound or video file itself. One kind at a time (plan 30 3.1): `mixed` when the selection holds
// more than one; folders and other files counted as left out. A media server's picture counts too: read from the
// server, written to a folder on disk (convertRows); its sound and video do not.
function convertTargets(v) {
  const find = id => v.entries.find(x => same(x.id, id)) ?? v.all?.find(x => same(x.id, id));
  const items = [];
  const kinds = new Set();
  let others = 0;
  for (const id of v.ids?.() ?? []) {
    const x = find(id);
    const kind = convertKind(x);
    if (!kind || kind !== 'picture' && x.server) { others++; continue; }
    kinds.add(kind);
    const files = kind !== 'picture' ? [x]
      : [x, ...(v.mediaStacks?.get(x.id) ?? []).map(find).filter(f => f && ['image', 'raw'].includes(mediaKind(f.name)))];
    items.push({ x, files });
  }
  return { items, others, kind: kinds.size === 1 ? [...kinds][0] : null, mixed: kinds.size > 1 };
}

const convertRooted = folder => /^[a-z]:\\|^\\\\/i.test(folder);

// The rows for the dialog's settings `s` ({ type, folder, file, group, raw, rawPostfix }): per file to write its source,
// type and destination, or why it is skipped; checked against the disk (`check`: the host's convertCheck).
async function convertRows(t, s, types, check) {
  const pick = files => {
    if (files.length < 2 || !s.group || s.group === 'main') return [files[0]];
    if (s.group === 'every') return files;
    return files.filter(f => convertKindLabel(f.name) === s.group.slice(5));
  };
  const rows = [];
  let index = 0;
  for (const { files } of t.items)
    for (const f of pick(files)) {
      const fname = convertName(f);
      const raw = mediaKind(fname) === 'raw';
      const own = f.id.replace(/\\[^\\]*$/, '');
      const row = { source: f.id, name: fname, raw };
      const type = s.type ?? convertOwnType(fname, types);
      rows.push(row);
      if (!type) { row.skip = raw ? 'a RAW is not written as a RAW: choose a type under To' : 'Imostra does not write this type'; continue; }
      // A media server's picture has no folder on disk: only a folder given in full takes it (not Same, not one under
      // its own folder).
      if (f.server && !(s.folder != null && convertRooted(s.folder))) { row.skip = 'on a media server: choose a folder on disk under Folder'; continue; }
      const ext = s.soundOnly && types.find(x => x.name === type).exts?.find(e => ConvertSoundExts.includes(e)) || types.find(x => x.name === type).ext;
      const fits = types.find(x => x.name === type).exts ?? ConvertFits[type] ?? [ext];
      const folder = s.folder == null ? own : convertRooted(s.folder) ? s.folder.replace(/\\+$/, '') : `${own}\\${s.folder.replace(/^\\+|\\+$/g, '')}`;
      // Filename Same: its own name; its own extension as written when it fits the type (PICT3807.JPG stays .JPG).
      let name = s.file != null ? expandTokens(s.file, renameItem(f), index, { syntax: 'dollar', step: 1 })
        : fits.includes(extOf(fname)) ? fname : f.folder && !f.ext ? fname : splitName(fname).base;   // a DVD folder its whole name, a disc image without .iso
      index++;
      // An extension typed that does not fit the type: the type's added, said under File (3.2).
      const typed = extOf(name);
      if (!fits.includes(typed)) {
        if (typed && mediaKind(name)) row.extAdded = true;
        name += ext;
      }
      Object.assign(row, { type, folder, dest: `${folder}\\${name}`, own: same(folder, own) });
      row.problem = nameRefusal(name);
      if (raw && s.raw === 'both') row.dest2 = row.dest.replace(/(\.[^.\\]*)$/, `${s.rawPostfix || '_preview'}$1`);
    }
  // What is there: the destinations on disk, an original replaced, the same name made twice (3.7).
  const writing = rows.filter(r => r.dest && !r.problem);
  const got = await check({ folder: s.folder, dests: writing.map(r => r.dest) });
  const seen = new Set();
  writing.forEach((r, k) => {
    const key = r.dest.toLowerCase();
    if (seen.has(key)) r.twice = true;
    seen.add(key);
    if (same(r.dest, r.source)) r.original = true;
    else if (got.exists?.[k] && !r.twice) r.there = true;
  });
  return { rows, folderProblem: got.folderProblem ?? null };
}

// The dialog's answers to the dialog page: the settings kept, the folders used, Browse, the tokens, the rows.
function convertAnswers(v, t, types, propsRead) {
  return async m => {
    if (m.save) {
      for (const [name, value] of Object.entries(m.save)) setSetting(name, value);
      return {};
    }
    if (m.folderUsed) {
      const kept = [m.folderUsed, ...(settings.convertFolders ?? []).filter(f => !same(f, m.folderUsed))].slice(0, ConvertRecentFolders);
      setSetting('convertFolders', kept);
      return {};
    }
    if (m.browse !== undefined) return { folder: await pickFolder(m.browse || v.location || '') };
    // File's tokens with their samples: once the values are read.
    if (m.tokens) {
      if (propsRead) await propsRead;
      return { tokens: convertTokens(t) };
    }
    // Only a filename made of tokens waits for the values read (Filename Same does not).
    if (propsRead && m.settings?.file != null) await propsRead;
    return convertRows(t, m.settings, types, c => askHost({ op: 'convertCheck', ...c }));
  };
}

// Convert for sound or video files (plan 30): the types the ffmpeg build writes, the same dialog with their groups.
async function openConvertMedia(v, t) {
  const info = await askHost({ op: 'convertMediaTypes' });
  if (!info.containers) return status(`Convert: ${info.why ?? 'ffmpeg\'s types cannot be read'}.`, true);
  // Video files: every container (Video off writes the sound alone); sound files: those that hold sound.
  const containers = info.containers.filter(c => t.kind === 'video' ? c.video.length || c.audio.length : c.audio.length);
  const types = containers.map(c => ({ name: c.name, ext: c.ext, exts: c.exts }));
  const n = t.items.length;
  const what = t.kind === 'video' ? `video file${n > 1 ? 's' : ''}` : `sound file${n > 1 ? 's' : ''}`;
  await dialogWindow(`Convert ${n} ${what}`, {
    what: 'convert', mediaKind: t.kind, types: [], containers, coders: info.coders ?? [], others: t.others, groupKinds: [],
    last: settings.convertLast ?? null, presets: settings.convertPresets ?? {}, size: settings.convertSize ?? null,
    folders: settings.convertFolders ?? [],
  }, convertAnswers(v, t, types, null));
  v.body?.focus();
}

// The tokens for File's list, each with what it gives for the first picture (as the Rename dialog's).
function convertTokens(t) {
  const first = renameItem(t.items[0].x);
  const token = (label, x) => ({ label, token: x, sample: expandTokens(x, first, 0, { syntax: 'dollar', step: 1 }) });
  return renameTokens('dollar').filter(([label]) => !label.startsWith('Date found'))
    .map(([label, x]) => Array.isArray(x) ? { label, items: x.map(([l, y]) => token(l, y)) } : token(label, x));
}

// Convert... (Home > Edit): the dialog for the active pane's selected pictures.
async function openConvert() {
  const v = activeView();
  if (!v || v instanceof PreviewView) return;
  const t = convertTargets(v);
  if (t.mixed) return status('Convert takes one kind at a time: pictures, sound files or video files.', true);
  if (!t.items.length) return status('No picture, sound or video file selected.', true);
  if (t.kind !== 'picture') return openConvertMedia(v, t);
  const info = await askHost({ op: 'convertTypes' });
  const types = info.types ?? [];
  // The values the tokens ask for, read for every file once; the rows wait for them (as the Rename dialog's).
  await askPropList();
  const wanted = [TakenProp, 'System.Author', 'System.Title', 'System.Photo.CameraModel', 'System.Image.Dimensions'];
  const files = t.items.flatMap(i => i.files);
  // Not a media server's: the shell would ask the server per item, slowly; its tokens give what is known.
  const lacking = files.filter(x => !x.server && wanted.some(n => !(x.props && n in x.props)));
  const propsRead = lacking.length ? v.askProps(lacking, wanted) : null;
  const groupKinds = [...new Set(t.items.filter(i => i.files.length > 1).flatMap(i => i.files.map(f => convertKindLabel(convertName(f)))))];
  const n = t.items.length;
  await dialogWindow(`Convert ${n} picture${n > 1 ? 's' : ''}`, {
    what: 'convert', types, quality: info.quality ?? 90, others: t.others, groupKinds,
    last: settings.convertLast ?? null, presets: settings.convertPresets ?? {}, size: settings.convertSize ?? null,
    folders: settings.convertFolders ?? [],
  }, convertAnswers(v, t, types, propsRead));
  v.body?.focus();
}

// The action (Home > Edit), its icon (a picture and its converted copy), and its run in the page of the active pane
// when that is a page of its own (pagedviews.js PageActions): the selection and the items are there.
// Each part only where its file is loaded (the tests load actions.js or ribbonicons.js alone).
if (typeof action === 'function') action('convert.open', { title: 'Convert...', group: 'items',
  hint: 'the selected pictures, sound files or video files (one kind at a time) as another type, size, cut, part or quality: new files, the originals left as they are unless you choose to replace them',
  enabled: () => {
    const v = activeView();
    if (!v || v instanceof PreviewView) return false;
    if (isPaged(v)) return true;
    const t = convertTargets(v);
    return t.items.length > 0 && !t.mixed;
  },
  run: () => openConvert() });
if (typeof RIBBON_ICONS !== 'undefined') RIBBON_ICONS.buttons['convert.open'] = ['Convert', '<rect x="1.5" y="1.5" width="7" height="6" rx="1"/><rect x="7.5" y="8.5" width="7" height="6" rx="1"/>'
  + '<path d="M3.5 9.5v3h2.5"/><path d="M5 11l1.5 1.5L5 14"/><path d="M12.5 6.5v-3H10"/>'];
if (typeof PageActions !== 'undefined') PageActions.add('convert.open');
