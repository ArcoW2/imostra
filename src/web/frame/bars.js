// From Foldex src/web/bars.js at d7e916d; plan numbers in it are Foldex's plans.
'use strict';
// Imostra: the bars themselves removed (docs/plans/executed/05-PLAN-frame-trim.md 3.2): what stays is what the panes and the
// status line use of them: the drives (the ribbon's Drives list), the active pane's location, a path's parts for a
// pane's head, and the free space in the status line.

let drives = [];
let barLocation = '';

const across = side => side === 'top' || side === 'bottom';   // a row: the bars' length is their width

const driveOf = path => /^[A-Za-z]:/.test(path ?? '') ? path.slice(0, 2).toUpperCase() + '\\' : null;

// A location as the path shows it: a folder on disk as its path; a shell folder (This PC, Network, the Recycle Bin)
// by its name as the panes show it, not its parsing name ("::{20D04FE0-...}").
const onDiskPath = id => /^[A-Za-z]:|^\\\\/.test(id ?? '');
const ShellNames = () => ({ [ThisPC]: 'This PC', [Network]: 'Network', [RecycleBin]: 'Recycle Bin' });
function shownLocation(id) {
  if (!id || onDiskPath(id)) return id ?? '';
  const name = nameOf(id);
  return name && name !== id ? name : ShellNames()[id] ?? id;
}

// The folders of a path, each with the path to go there: the path in a column, a pane's head (plan 29 3.1). A drive
// is `C:` (for `C:\`), a share `\\server\share`; a location not on disk one part, by its name.
function pathSegments(path) {
  if (!onDiskPath(path)) return path ? [{ name: shownLocation(path), id: path }] : [];
  const unc = path.startsWith('\\\\');
  const parts = path.split('\\').filter(x => x);
  if (unc && parts.length >= 2) parts.splice(0, 2, `\\\\${parts[0]}\\${parts[1]}`);
  else if (unc) parts[0] = '\\\\' + parts[0];
  return parts.map((name, k) => ({ name, id: k === 0 && /^[A-Za-z]:$/.test(name) ? name + '\\' : parts.slice(0, k + 1).join('\\') }));
}

// How many of a path's parts at its start give way to "..." in a room (plan 29 3.1): none when all fit; else the
// fewest that leave the rest and the "..." in it; never the last. `widths`: each part with its separator.
function crumbsLeftOut(widths, room, more) {
  const sum = from => widths.slice(from).reduce((a, b) => a + b, 0);
  if (sum(0) <= room) return 0;
  let k = 1;
  while (k < widths.length - 1 && more + sum(k) > room) k++;
  return Math.min(k, widths.length - 1);
}

// The active pane's folder (app.js): the status line's free space follows it.
function showLocation(text) {
  barLocation = text ?? '';
  showFree();
}

// The status line's free space (#free, the window's page): of the drive or share of the active pane's folder, asked
// of the host when that folder changes, every few seconds and after a file operation; empty for a place not on disk.
let freeOf = '';
async function showFree(again = false) {
  const el = document.getElementById('free');
  if (!el) return;
  const folder = onDiskPath(barLocation) ? barLocation : '';
  if (!again && folder === freeOf) return;
  freeOf = folder;
  if (!folder) {
    el.textContent = '';
    el.title = 'Free space of the drive of the active pane\'s folder';
    return;
  }
  const space = (await askHost({ op: 'freeSpace', folder })).value;
  if (freeOf !== folder) return;   // the active pane went elsewhere meanwhile
  const where = driveOf(folder)?.slice(0, 2) ?? folder.split('\\').slice(0, 4).join('\\');
  el.textContent = space ? `${driveOf(folder)?.slice(0, 2) ?? ''} ${formatSize(space.free)} free`.trim() : '';
  el.title = space ? `${where} ${formatSize(space.free)} free of ${formatSize(space.total)}` : `${where} free space not known`;
}
if (typeof document !== 'undefined') setInterval(() => showFree(true), 5000);

function setDrives(list) {
  drives = list;
}
