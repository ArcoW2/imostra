# Plan 31: Deleting in full screen

Status: not started; see Status.

- 2026-12-22: draft.

Builds on plan 08 (full screen), plan 12 (a RAW along with its JPEG: copy, cut and delete of a picture take its stack
and sidecars, `src/web/media.js` PairOps), plan 25 (stacks in full screen: Shift+Left/Right within a stack) and the
frame's Delete (`src/web/frame/actions.js` `deleteItems`, Foldex plan 06 3.5: Del to the Recycle Bin after a
question, Shift+Del permanently). Full screen is a floating window of its own (not docked).

## 1. What the plan is about

In full screen Delete does nothing: to delete the picture or video shown, the user has to leave full screen, find it
in the pane and delete it there, and then open full screen again at the next one. Deleting while looking through
pictures (the blurred one, the duplicate shot) is exactly where it is wanted. The pane's Delete also always asks,
which is one question too many for some users.

## 2. The solution, in brief

Del in full screen deletes the file shown through the Imostra window it came from, as the pane's Delete does (Del,
Alt+Del to the Recycle Bin, Shift+Del permanently), then shows the next file, or the previous one when it was the
last; with nothing left, full screen closes and the Imostra window shows. A new setting says whether deleting to the
Recycle Bin asks first, in the pane and in full screen alike (permanent deleting always asks). On a stack's face, in full screen and in the
pane alike, a second setting `deleteStack` says what goes: `frontOnly` (the default), `ask` or `wholeStack`; while browsing inside
a stack (Shift+Left/Right) it is always the picture shown alone. A question in full screen shows in full screen
itself, since the Imostra window is behind it, and is answered by keys: Y yes, N no, Esc cancels (a no too); Enter
does not answer it.

## Status

### Built

| Part | What | Reference |
|---|---|---|
### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Keys | Del, Alt+Del, Shift+Del, Alt+Shift+Del in full screen, by keys.json | -- | 3.1 |
| Through the window | full screen asks its Imostra window to delete; from Explorer the host deletes alone | -- | 3.2 |
| Next | the next file shown (the previous at the end); none left: full screen closed, the window shown | Through the window | 3.3 |
| Ask setting | `deleteAsk`: ask before the Recycle Bin or not, in the pane and full screen | -- | 3.4 |
| Stack setting | `deleteStack`: `frontOnly`, `ask` or `wholeStack`, in full screen and the pane; inside a stack always the picture shown | -- | 3.5 |
| Question in full screen | the question shown over the picture; Y yes, N no, Esc cancels; Enter nothing | -- | 3.4 |
| Playing file | a video or sound let go of (its stream, the transcoded session) before it is deleted | -- | 3.6 |
| Tests | the next or previous after a delete, closing when none, the stack choices | all | 3.7 |

## 3. Details

### 3.1 Keys

Full screen reads keys.json already (the video keys, plan 21 3.6). Del (`item.delete`), Alt+Del
(`item.deleteDisk`) and Shift+Del, Alt+Shift+Del (`item.deletePermanent`) work in full screen as in a pane, so a key
the user moved moves in both. On the map (plan 09) Delete does nothing.

### 3.2 Through the Imostra window

Full screen sends the host the file shown and how (`fullScreenDelete`: id, permanent, stack or not). With an owner
window, the host tells that window's page, which deletes it as its own Delete does (`fileOp` delete or
deletePermanent, confirmed), so the pane updates and its focus moves as after a delete in the pane. From Explorer
(plan 23, no Imostra window) the host starts the same file operation itself. The file operation runs as the pane's
(Windows' own, off the window thread); its errors show as the pane's do, and full screen shows them as a note.

### 3.3 What shows next

Full screen takes the file out of its own list once the delete is done (not before: a failed or cancelled delete
leaves everything as it was): in a stack the stack shows its next picture (or the previous); else the next item, or
the previous when it was the last. No item left: full screen closes as with Escape and the Imostra window is shown
and active.

### 3.4 Asking

- A new setting `deleteAsk` (Files): ask before moving to the Recycle Bin, on by default, as now. Off: Del in a pane
  and in full screen deletes at once. Deleting permanently always asks.
- In full screen the question shows in full screen (as its notes do, with Yes and No buttons); the pane's window
  cannot ask, it is behind full screen. Keys: Y yes, N no, Esc cancels (as no). Enter does not answer it, so a key
  meant for the picture never deletes it; other keys do nothing while it shows.
- The pane's question is the frame's (`deleteItems`): the setting there is an Imostra change, marked `// Imostra:`.

### 3.5 Stacks

- A new setting `deleteStack` (Media), what Delete takes on a stack's face (its front picture):
  - `frontOnly` (the default): the front picture alone; the stack's next picture becomes its front.
  - `ask`: a question, "Delete the front picture only, or the whole stack?", F front only, W whole stack, Esc cancels.
    It is the confirmation too: with `deleteAsk` on no second question follows.
  - `wholeStack`: every file of the stack (its RAW, its burst's other shots, their sidecars), as the pane's Delete
    does (plan 12 3.7).
- Browsing inside the stack (a picture behind the face shown, Shift+Left/Right): always the picture shown alone,
  whatever the setting; that is cleaning up a stack.
- The file's own sidecar (its `.xmp`) goes with it in every case: it describes only that file.
- The pane's Delete follows `deleteStack` too (media.js PairOps: a `fileOp` delete takes the rest of a stack only
  with `wholeStack`, or with W answered). Several items selected, some of them stacks: one question for all of them.
  In a group's pane (plan 12 3.5) every file stands alone already: always the file. Copy, cut and dragging out still
  take the whole stack.

### 3.6 A file playing

A video or sound playing is stopped and its source dropped before the delete is asked, and the host lets go of the
file (the transcoded session of plan 28, `Transcoded.Release`; a disc's virtual stream), so Windows can delete it.

### 3.7 Tests

- A page test: after a delete of item i of n, item i shows (i-1 when i was the last); of the only item, close.
- In a stack: the face with `frontOnly` deletes the face alone, with `wholeStack` every file of the stack; a picture
  behind the face deletes that one alone, also with `wholeStack`.
- The question: Y deletes, N and Esc leave the file, Enter does nothing.
- Host: `fullScreenDelete` from Explorer runs the file operation; a transcoded session of the file is released.

## 4. Open questions

None.

## 5. (not used)
