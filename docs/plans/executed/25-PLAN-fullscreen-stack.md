# Plan 25: Full screen shows a stack, and browses through it

Status: executed; see Status.

- 2026-12-17: draft.
- 2026-12-17: executed.

Builds on the stacks (`docs/plans/executed/12-PLAN-accompanying-images.md` 3.6: a picture's other formats and its RAW
behind it, bursts as one stack; `media.js` `mediaPairs`, `view.mediaStacks`), full screen (`src/web/fullscreen.js`,
`src/Media/FullScreenForm.cs`) and full screen from Explorer (`docs/plans/executed/23-PLAN-open-from-explorer.md` 3.9, where a
stack is one step here too; taken over from plan 23).

## 1. What the plan is about

Full screen steps through a folder as its pane shows it: a stack (a picture with its other formats and RAW, a burst)
is one step, its face shown. Nothing in full screen says the picture shown stands for more, and the pictures behind
it cannot be seen there: the user leaves full screen, opens the stack (its child pane or group pane) and comes back.

## 2. The solution, in brief

Full screen gets each step's stack with it. A step that is a stack shows a mark with its place in it ("1 of 3", a
burst's "shot 1 of 5"). Shift+Right and Shift+Left move through the stack only: from the face to the pictures behind
it and back, stopping at its ends (no wrap from the last to the first or back, no step out of the stack). Right and
Left (and the other step keys) go on to the next or previous step as now, from wherever in the stack the user is.
Enter on the face: back to the pane full screen started from (from Explorer: the target window's images pane), its
focus on the stack. Enter on a picture behind the face: that focus too, and the stack's group shown with its focus on
that picture.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Stack per step | The pane's stack sent with each step to full screen | 3.1; 6 |
| Stacks from Explorer | A RAW behind its JPEG in that step's stack (opened, shown there); a following pane's stacks and bursts | 3.1; 6 |
| Mark | The place in the stack shown on the picture; Info names the picture shown | 3.2; 6 |
| Stack keys | Shift+Right, Shift+Left within the stack, no wrap, not out of it | 3.3 |
| Following and Enter | The pane's focus on the stack; Enter on a picture behind the face shows its group with the focus on it | 3.4; 6 |
| Tests | Jint for the stepping and finding; unit for the Explorer steps; by hand | 3.5; 6 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The stack of a step

From a pane (`media.js` `execute`, `op: 'fullScreen'`): each item gets `stack`, the ids `view.mediaStacks` has for it
(its other pictures, a burst's other shots with theirs), each with its kind and `changed`, in that order; the face is
the item itself, the top. Sidecars (`mediaSidecars`) are no pictures: not in it. A stack follows the pane's grouping
as it is when full screen opens (the RAW behind its JPEG with `rawWithJpegOnce`, bursts only when the pane groups
them).

From Explorer (plan 23 3.9, `src/Media/ExplorerShow.cs`): the host lists the folder and makes each file a step. Here
its steps are grouped as the target window's pane would group the folder, so the user travels through it as if that
pane showed it behind full screen: where Imostra groups, a stack is one step with the face the pane shows (a group of
own extensions only: its file of an own extension), a RAW behind its JPEG not a step of its own, bursts one step when
the pane groups them; each step with its `stack` as above. The file opened as the RAW of a pair: its pair's step, with
the RAW shown in it (its place in the stack).

### 3.2 The mark

A small mark in a corner of the picture, as the panes draw a stack (`media.css` stack mark): "1 of 3" for a picture's
stack, "shot 2 of 5" for a burst; shown while the step is a stack, hidden with the rest of full screen's controls
when they hide. Info (I) adds the line with the file's name, as it does for the item shown.

### 3.3 The keys

- Shift+Right: the next picture of the stack (from the face to the first behind it); at the last: nothing.
- Shift+Left: the previous one; at the face: nothing.
- Right, Left, PageDown, PageUp, Home, End, Ctrl+arrows: the next or previous step of the folder as now, whichever
  picture of the stack is shown; the step arrived at shows its face.

Free in full screen now: Shift+Left and Shift+Right are bound nowhere (`src/defaults/keys.json` has only
Alt+Shift+Left/Right, for the panes); zoomed in, the arrows pan (`fullscreenzoom.js`), Shift with them is not used
there either. A video's line (`videoline.js`) has its own keys, Shift+arrows not among its defaults.

### 3.4 Following, close, Enter

The pane's focus follows the step (the face), as now; moving within the stack does not move it.

Enter (and a double click) closes full screen:

- On the face: as now, back to the pane full screen started from, its focus on the stack. From Explorer
  (plan 23 3.11): the target window's images pane, its focus on the stack; not a group pane.
- On a picture behind the face: the images pane as above, its focus on the stack, and the stack's group shown with the
  focus on that picture: the Group pane (plan 17) when that window has one, else the pane's child pane of individual
  files (plan 12) when it has one, else a Group pane opened (as Ctrl+G opens it). A burst: its group of shots
  (`burst:`), the focus on the shot shown.
- Escape: as now (from Explorer: nothing shown, plan 23 3.11); with following on, the followed pane's focus stays on
  the stack.

### 3.5 Tests

- Jint: a list with a stack of three and a single picture: Shift+Right twice, a third time stays; Shift+Left back to
  the face, once more stays; Right from the middle of the stack to the next step's face; Left back shows that stack's
  face.
- By hand: a JPEG with its RAW and TIFF, a burst grouped and not grouped, a single picture (no mark), from a pane and
  from Explorer.

## 4. Open questions

None.

## 5. Not used

## 6. As built

Built 2026-12-17 on branch `build/plan-25`.

- **Page.** `media.js` `screenItem`: each item full screen gets carries `stack` (the pane's `mediaStacks`, media files
  only) and `burst` (a burst's top). `fullscreen.js`: `sub`, the place in the step's stack; `show(i, s)`; read ahead
  also the stack's neighbours; the host's `list` and `show` find a picture behind a face (`locate`). `locate` and
  `stackStep` are in `fullscreenzoom.js`, plain functions for the Jint tests.
- **Host.** `FullScreenForm.Addresses` gives the pictures behind a face their addresses; `close` passes `face` and
  `how` on to the pane (`fullScreenClosed`).
- **From Explorer.** `ExplorerShow.Steps` builds steps with stacks as a pane groups by default: a RAW beside a JPEG or
  PNG (`rawWithJpegOnce`) is behind each of its group's steps; opened, full screen shows it in the JPEG's step. Bursts
  as one step come only from a following pane (its `explorerOrder` now sends its steps with their stacks; the host
  takes that grouping, in Explorer's order when that was found): without one no pane says whether it groups bursts,
  and a pane does not by default.
- **Mark.** Top left, always shown on a stack (not hidden with the other controls: full screen has no controls that
  hide as one); on the map hidden. Info's line names the picture shown, as for any item.
- **Enter.** `showStackMember` (in the window's page; a pane's own page asks it there): the Group pane when open and not
  pinned, else the pane's child list pane, else a Group pane opened; its location `group:` or `burst:` with the face,
  its focus on the picture.
- **Tests.** Jint: `stackStep` at both ends and without a stack, `locate` of a face and of a picture behind one
  (`FullScreenZoomTests.cs`). Unit: `TheStepsFollowTheGroupsNotTheList` with the RAW in its JPEG's stack, opened or
  not, and without `rawWithJpegOnce`. Full suite: 505 passed, `BurstTests` and `SidecarTests` failing once in the
  parallel run and passing alone (twice each). By hand, debug build over CDP (`D:\prive\_TestImg\stacktest`):
  from a pane, the JPEG with its MRW "1 of 2", Shift+Right to the MRW, again stays, Shift+Left back, again stays;
  Enter on the MRW: the pane's focus on the JPEG, a Group pane opened on its group with the focus on the MRW; `--show`
  of the MRW: full screen in the JPEG's step at "2 of 2", Enter the same; Enter on a face from Explorer: no Group pane;
  bursts grouped: B1 "shot 1 of 3", Shift+Right "shot 2 of 3", Enter: Group pane at `burst:` B1, focus on B2. Not by
  hand: bursts from Explorer through a following pane.
