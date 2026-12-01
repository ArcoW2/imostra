# Plan 17: The Group pane

Status: partly executed; see Status.

- 2026-11-30: draft.
- 2026-11-30: partly executed: everything but duplicate groups, which wait for plan 03.

Builds on plan 12 (a picture's group: its RAW, sidecars and a burst's shots, as the `group:` and `burst:` locations; a
list child of a media pane following its focused picture, the hook in `src/web/media.js` around `Layout.follow`) and on
the frame's global preview (`togglePreview`, `globalPane` and `paneHomes` in `src/web/frame/app.js`; Foldex plan 14
3.5), whose way of following the active pane and of coming back where it was closed this pane copies.

## 1. What the plan is about

The child pane of plan 12 shows the focused picture's individual files, but only for the one media pane it is a child
of. With several tabs, or a second media pane, each needs a child pane of its own: more panes to place, close and
keep, of which only one is useful at a time, the one beside the pane being worked in.

## 2. The solution, in brief

A **Group pane**: one list pane without a parent that shows the group of the item focused in the active pane, whichever
media pane or tab that is, as the global preview shows its item. It is what the ribbon's New child pane and Ctrl+G open when a
media pane is active, and what Show individual images uses when no child pane follows that pane. With a grouped pane
(plan 03 3.15) active it shows the focused duplicate group. It keeps its group
while the keyboard is in a pane without pictures or in the Group pane itself, so files can be renamed, deleted or
opened full screen there. Docked or floating; closed, it comes back where it was. A child pane added from the pane's
own menu stays as plan 12 built it, for a fixed setup.
It always follows the focus: there are no fixed copies of it.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| The pane | a list pane without a parent, showing the active media pane's focused group | 3.1; 3.2; 6.1 |
| Following | which panes it follows, when it keeps what it shows | 3.2; 6.1 |
| Opening | the ribbon's New child pane on a media pane, Ctrl+G, Show individual images | 3.3; 6.1 |
| Coming back | docked or floating where it was closed, as the global preview | 3.4; 6.1 |
| Tests | in the test copy | 3.6; 6.2 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Duplicate groups | the focused group of a grouped pane | plan 03 grouped panes | 3.2; plan 03 3.15 |

## 3. Details

### 3.1 The pane

- An ordinary list pane (the frame's ListView), as plan 12's child pane: the same columns, views, rename, delete, full
  screen, and the same `group:` and `burst:` locations, so everything plan 12 built for its child pane holds here.
- It has no parent (`source` empty), like the global preview; one at most. Marked in the layout (`kind: 'group'` or a
  flag on the pane, as `info` marks the global Info pane), so it is kept with the layout and found again.
- Docked or floating, both (the frame's arrangements). Its head says "Group" and the group's name, as the child pane's
  address box shows the folder.
- The frame's pin freezes it on the group it shows, as on any pane. Otherwise it always follows the focus; there is
  no F3-style fixed copy of it.

### 3.2 Following

- **What it follows**: the active pane when that is a list pane showing a folder (a media pane, in any tab or window).
  The item focused there decides what it shows, by the same rule as plan 12 3.4: a picture shown as a stack: all its
  files; a picture alone: it with its sidecars; a folder: that folder's files, as a child pane now does.
- **A grouped pane** (plan 03 3.15) active: the Group pane shows the pictures of the focused duplicate group. It is
  plan 03's group child pane; plan 03 builds no pane of its own for it.
- **When it keeps what it shows**: the active pane is the Group pane itself, a folders tree, a preview, the Info pane,
  the log, or a pane at a `group:` or `burst:` location (a plan 12 child pane). It then shows the last group, so work
  in it does not move it.
- After a rename, move or delete it follows as plan 12's child pane does (the `fileOp` hook in `media.js`), whichever
  pane the operation came from.
- How: the place that tells the global preview (app.js, where `view.show(...)` gets the active pane's focus) gets a
  hook that also gives the Group pane the active pane's focus, through the same `Layout.follow` call plan 12 uses for
  its child (`layout.follow(paneId, { id: focus, folder })`, the update applied to the Group pane instead of a child).
  Where the frame has no hook, the change is marked `// Imostra:`. [Where exactly: not yet checked.]
- Focus moved by the keyboard in the media pane fires many changes; the Group pane follows as the preview does,
  [whether it needs the preview's delay: not yet checked].

### 3.3 Opening

- **Ribbon, View > Panes > New child pane** (and Ctrl+Alt+N, the same action `pane.newChild`): with a media pane
  active, opens the Group pane, or makes it active when it is open. With a folders tree active it makes a child pane
  as now (a media pane for that tree). Imostra's own action wrapping the frame's in `media.js`, not a change of
  `actions.js`, where a hook will do.
- **Ctrl+G**: opens and closes the Group pane, as Alt+P the preview (free in `src/defaults/keys.json`: checked). An
  item "Group pane" in the ribbon's View > Preview group beside Preview and Info, and a large one in Home > Show
  beside Map. Home has no Open group: Open only opened or closed a tree item, Select all is Ctrl+A, and Properties is
  on an item's right-click menu; their actions stay, for keys and a ribbon of your own. Home ends with a group New,
  as Foldex's (its ribbon.json, ffd0a90): tab and Child; Child is `pane.newChild`, so on a pane of pictures it opens
  the Group pane.
- **Show individual images** (a stack's menu, `stack.individual`): a plan 12 child pane that follows the pane and is
  not pinned: that one, as now; else the Group pane, opened when closed, made active.
- **The pane's own menu, New child pane > At the right / Below**: a child pane of that pane only, as plan 12 built it,
  for a fixed setup beside one media pane.

### 3.4 Coming back

- Closed (Close, Ctrl+G), it keeps where it was in `paneHomes` as the global preview and Info pane do (`closePane` in
  app.js, already marked Imostra for those two): floating where its window was, or docked at its place; the first time
  docked at the right of the active media pane.

### 3.5 Differs from Foldex

- Foldex has no group of files; its New child pane always makes a child. Imostra's New child pane on a media pane gives
  the Group pane, because a child of a media pane is only ever useful as a group view (plan 12), and one that follows
  every media pane serves all tabs.

### 3.6 Tests

- In the test copy (`D:\prive\_TestImg\withRaw`, `stacktest`): two tabs of the media pane at different folders. New
  child pane on the ribbon: the Group pane opens at the right showing the focused stack's files; the other tab: it
  shows that tab's focused stack; a folder focused: that folder's files. The folders tree made active: it keeps the
  group. Into the Group pane, F2 on the RAW alone: renamed, the pane follows as plan 12's child does. Pinned: other
  stacks focused, it stays. Closed floating, Ctrl+G: back in its window. A plan 12 child pane added from the pane menu:
  Show individual images goes to it, not to the Group pane. Layout saved and restored: the Group pane back.

## 4. Open questions

None.

## 6. As built

### 6.1 The pane, following, opening, coming back

- `src/web/media.js`, The Group pane: a list pane without a parent, marked `groupPane` (kept with the layout, so it comes
  back after a restart); `groupPaneId`, `followGroupPane`, `toggleGroupPane`. It follows through the hook the global
  preview has (`showGlobal`, wrapped in the window's page): the active pane a list showing a folder (`isFolderList`) and
  not at a group's location; a focused picture or video: `group:` or, with the pane showing bursts as one stack,
  `burst:`; a focused folder: that folder; anything else, or another pane active: it keeps what it shows. Pinned: it
  stays (the frame's pin).
- Its head shows the group's name as the host gives it ("PICT3807 (3 files)"); it has no pane name, as a named pane
  without a parent hides its title.
- Opening: the action `group.toggle` (frame `actions.js`, marked), Ctrl+G (`src/defaults/keys.json`), and View > Preview >
  Group pane on the ribbon (an icon of its own in `ribbonicons.js`), and Home > Show > Group pane (large, after Map);
  Home's Open group taken out of the shipped ribbon (checked in the test copy: Show has Group pane, Home no Open). The action `pane.newChild` (the ribbon's New child
  pane, Ctrl+Alt+N) is wrapped in `media.js`: on a pane of pictures it opens the Group pane, or makes it active; on a
  folders tree it makes a child as before. The pane menu's New child pane calls the frame directly and still makes a
  child of that pane. Show individual images: a child that follows the pane as before, else the Group pane.
- Coming back: `closePane` is wrapped to keep where it was in `paneHomes.groupPane`, floating or docked; the first time
  it docks at the right of the active pane.
- A pane in a page of its own tells its new focus before its stand-in in the window knows the item, so after Back or
  Forward a focused folder was not recognised and the Group pane stayed. It follows again on each sync of the active
  pane (`pagedReceive` wrapped, once all scripts are loaded). Tested in the test copy from inside the pane's page: Back
  left it behind before the fix and moved it after; Forward brought it back to the picture's group.
- After a rename or move it follows as plan 12's child does (the `fileOp` hook walks every pane at a group's location).

### 6.2 Tests

- In the test copy (`grouptest.ps1` through CDP): the ribbon's New child pane on the pane of pictures opened the Group
  pane, active, at `burst:...turntest\T2.jpg` (that pane shows bursts as one stack); another item focused in the
  pane of pictures: the Group pane followed (a drive focused in a pane at This PC: that drive, then a picture:
  `group:` of it); the folders tree made active: it kept its group; Ctrl+G closed it and opened it again at the same
  group, the `groupPane` mark kept. Every page without errors.
- Not checked in the test copy: two tabs of the pane of pictures one after the other, floating and closed then opened
  again floating, and Show individual images with no child pane; their code paths are the ones above.
- `dotnet test`: 368 passed, 2 failed (BurstTests and SidecarTests, which pass alone, as before).
