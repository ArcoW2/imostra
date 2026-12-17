# Plan 25: Full screen shows a stack, and browses through it

Status: not started; see Status.

- 2026-12-17: draft.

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

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Stack per step | The pane's stack sent with each step to full screen | -- | 3.1 |
| Stacks from Explorer | Full screen from Explorer: a stack one step with the pane's face, bursts one step when the pane groups them, a RAW opened shown on its pair's step | -- | 3.1 |
| Mark | The place in the stack shown on the picture, and in Info | -- | 3.2 |
| Stack keys | Shift+Right, Shift+Left within the stack, no wrap, not out of it | -- | 3.3 |
| Following and Enter | The pane's focus while in a stack; Enter on the face and on a picture behind it | -- | 3.4 |
| Tests | Jint for the stepping; by hand | -- | 3.5 |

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
