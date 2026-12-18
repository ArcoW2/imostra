// From Foldex src/web/pane.js at d7e916d; plan numbers in it are Foldex's plans.
'use strict';
// A pane's page (docs/plans/executed/14-PLAN-floating-panes.md 3.0; as LexPen's pane.js): a frame in its window's page, from the
// panes' site, so it runs in a process of its own; or floating, a window of its own (PaneForm.cs), where the host passes
// its messages. Either way it talks to its window's page only: what it shows comes from there (paneHandlers), what is
// done in it goes there (toWindow). The window gives it its look, and gets every key the pane does not use itself, so
// the window's keys (F1, Alt+P, ...) work here too. Floating, a right-click asks the window for the pane's menu, which
// this page draws (menu.js): a choice goes back as menuPick.

const APP_ORIGIN = 'https://imostra.example';
const floating = parent === window;   // a window of its own
const paneHandlers = {};   // kind -> what the window's message does here

function toWindow(msg) {
  if (floating) chrome.webview.postMessage({ fromPane: msg });
  else parent.postMessage({ fromPane: msg }, APP_ORIGIN);
}

function fromWindow(m) {
  if (m.kind === 'look') return applyPaneLook(m);
  if (m.kind === 'menu') return paneMenu(m);
  if (m.kind === 'closeMenus') return closeMenus();   // a press or a menu elsewhere in the window (menu.js)
  if (paneMenuMessage(m)) return;                      // a menu of this page drawn by the window (menu.js)
  if (m.kind === 'wheel') return wheelHere(m);         // over this pane while it is not active (menu.js)
  paneHandlers[m.kind]?.(m);
}
addEventListener('message', e => { if (e.origin === APP_ORIGIN && e.data?.toPane) fromWindow(e.data.toPane); });
if (floating) chrome.webview.addEventListener('message', e => { if (e.data?.toPane) fromWindow(e.data.toPane); });
// Ctrl+F4 or Alt+F4 in a window of its own: that window closed, its pane with it (panechannel.js closeFloating).
if (floating) addEventListener('keydown', e => {
  if (e.key !== 'F4' || !(e.ctrlKey || e.altKey) || e.shiftKey) return;
  e.preventDefault();
  e.stopPropagation();
  toWindow({ kind: 'closeFloating' });
}, true);

// The window's look: its root's own values (the theme's colours, the fonts) and its marks (data-theme, ...).
function applyPaneLook({ css, data, dates }) {
  if (dates && typeof systemDate !== 'undefined') {   // a page with dates.js: the window's format of the dates
    systemDate = dates.system;
    dateSetting = dates.format;
  }
  const root = document.documentElement;
  root.style.cssText = css ?? '';
  for (const name of Object.keys(root.dataset)) delete root.dataset[name];
  Object.assign(root.dataset, data ?? {});
  document.body?.toggleAttribute('data-floating', floating);
}

// A menu of the window's page drawn here ({ x, y, items: [{ label, checked, enabled, key, id, items } | '-'] }); a
// choice goes back as menuPick.
function paneMenu({ x, y, items }) {
  const own = list => list.map(item => item === '-' ? '-' : {
    label: item.label, checked: item.checked, enabled: item.enabled, key: item.key,
    items: item.items ? own(item.items) : undefined, run: () => toWindow({ kind: 'menuPick', id: item.id }),
  });
  openMenu(x, y, own(items));
}

// In a text field its editing keys stay there: typing, the arrows, Ctrl+C / V / X / Z / Y / A, Ctrl+arrows.
const fieldKey = e => e.target.matches?.('input, textarea, select') && !/^F\d+$/.test(e.key) &&
  (!(e.ctrlKey || e.altKey || e.metaKey) || (e.ctrlKey && !e.altKey && !e.metaKey &&
    /^(a|c|v|x|z|y|arrowleft|arrowright|arrowup|arrowdown|home|end|backspace|delete|insert)$/i.test(e.key)));
addEventListener('keydown', e => {
  if (e.defaultPrevented || ['Control', 'Shift', 'Alt', 'Meta'].includes(e.key) || document.querySelector('.menu') || fieldKey(e)
    || document.querySelector('dialog[open]')) return;
  const { key, code, ctrlKey, shiftKey, altKey, metaKey } = e;
  toWindow({ kind: 'key', key, code, ctrlKey, shiftKey, altKey, metaKey });
  if (ctrlKey || altKey || metaKey || /^F\d+$/.test(key)) e.preventDefault();   // the window's, not the browser's
});

// Alt pressed and let go alone: the window's (its ribbon's key tips, ribbon.js rbAlt).
let altAlone = false;
addEventListener('keydown', e => { altAlone = e.key === 'Alt' && !e.repeat; }, true);
addEventListener('keyup', e => {
  if (e.key !== 'Alt' || !altAlone) return;
  altAlone = false;
  if (document.querySelector('dialog')) return;   // a dialog's window (modal): its own
  e.preventDefault();
  toWindow({ kind: 'ribbonAlt' });
}, true);

// A press anywhere in the pane: its window's pane becomes the active one, as a press in the page does.
addEventListener('pointerdown', () => toWindow({ kind: 'activate' }), true);

// Floating, its right-click (not on a text field): the pane's menu (Dock, Close, ...), as its head's when docked.
addEventListener('contextmenu', e => {
  if (!floating || e.target.matches?.('input, textarea')) return;
  e.preventDefault();
  toWindow({ kind: 'menuAsk', x: e.clientX, y: e.clientY });
});

// Shown in the list: the box at the start of a row of a Manage window's list (filters, colouring, bookmarks, macros;
// projects and profiles draw their own with this title). Checked, the item is in the drop-down lists and the menus;
// off, it is left out of them only (stored as `hidden`), and keeps working where it is used. A click on the box
// changes only the box: it does not choose the row or start a drag. `set` gets whether it is shown now.
const ShownInListTitle = 'Shown in the list: on, the drop-down and the menus list it; off, it is left out of them but keeps working where it is used';
function shownBox(shown, set) {
  const box = Object.assign(document.createElement('input'), { type: 'checkbox', className: 'cs-showbox', checked: shown, title: ShownInListTitle });
  box.draggable = false;
  for (const kind of ['click', 'mousedown', 'dblclick']) box.addEventListener(kind, e => e.stopPropagation());
  box.addEventListener('mousedown', e => e.preventDefault());   // the keyboard stays in the list (its Space, arrows)
  box.addEventListener('change', () => set(box.checked));
  return box;
}

// A double click on a row of a Manage window's list whose item is edited beside it (no Edit form of its own: filters,
// colouring, column sets): the cursor into that item's first field, as an Edit form would open (Bookmarks' double
// click). Called from the row's click after it is drawn again: a press draws the rows anew, so the browser's dblclick,
// which wants one element pressed twice, does not come; the click's count does. `field`: the field or its selector.
function editBeside(e, field) {
  if (e.detail !== 2 || e.button !== 0) return;
  const box = typeof field === 'string' ? document.querySelector(field) : field;
  if (!box || box.disabled) return;
  box.focus();
  box.select?.();
}

// Ready once every script of the page has run (the pane's own comes after this one; deferred scripts run before
// DOMContentLoaded, while the page is already "interactive"): a message before that would find no handler.
if (document.readyState !== 'complete') addEventListener('DOMContentLoaded', () => toWindow({ kind: 'ready' }));
else toWindow({ kind: 'ready' });
