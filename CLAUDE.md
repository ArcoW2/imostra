# Imostra

- **Foldex is the model.** Imostra's frame (`src/Frame`, `src/web/frame`) is a copy of Foldex (`..\foldex`), listed
  with its sources in `src/Frame/FROM-FOLDEX.txt`. Where Foldex has the same thing (a menu, a window, a dialog, an
  order of items), Imostra does it as Foldex does, unless the user said otherwise. Look at Foldex before building such
  a part, and say where Imostra differs and why. `tools/frame-diff.ps1` lists the frame files that changed in Foldex
  since they were copied, so a fix can be carried over by hand.
- **The frame and Imostra's own code.** Imostra's own code lives in `src/Media` (host) and `src/web` (page, outside
  `frame`). It does not edit frame files where a hook will do. Where a frame file has to change, the change is marked
  `// Imostra:` (or `/* Imostra: */`, `<!-- Imostra: -->`), so a diff against Foldex shows what is Imostra's. Plan
  numbers inside frame files are Foldex's plans; Imostra's plans are in `docs/plans`.
- **Nothing waits on the disk** (plan 01 3.13): no folder listing, file read, decode, shell call or media store access
  on the window's thread. A media pane never waits for the tree.
- **Menus.** Every button or element that opens a menu also closes it on the next click while it is open. This is
  generic (`src/web/frame/menu.js`: the opener of a menu). Only one menu is open in the whole window.
- **Windows.** Every window is a docked pane and/or a floating window, unless the user said otherwise for that
  window. For every window or pane that is made it is stated which it can be: docked, floating or both.
- **Words.** The *selected* items are the ones an action for several items works on (copy, delete, properties); the
  *focused* item is the one the cursor is on: scrolling follows it and actions for one item use it (rename, open,
  full screen). Keep both apart in code, docs and messages.

- **Continue.** When the user says "Continue" at the start of a session, read `docs/SESSION-STATE.md` first: where the
  last session stopped, its branches and its test setup.
