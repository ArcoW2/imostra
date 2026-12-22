# Plan 31: Deleting in full screen

Status: executed; see Status and As built.

- 2026-12-22: draft.
- 2026-12-22: executed.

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
| Keys | Del, Alt+Del, Shift+Del, Alt+Shift+Del in full screen, by keys.json | 3.1; 6.1 |
| Through the window | full screen's `delete` to the host, Windows' file operation over its Imostra window (from Explorer: over full screen) | 3.2; 6.1 |
| Next | the item in the place of the one gone, the previous at the end; a stack's next picture its front; none left: closed | 3.3; 6.1 |
| Ask setting | `deleteAsk` (Contents > Items), in the pane and full screen; permanent always asks | 3.4; 6.2 |
| Stack setting | `deleteStack` (Contents > Items): `frontOnly`, `ask`, `wholeStack`, in full screen and the pane | 3.5; 6.2 |
| Question in full screen | over the picture, with buttons; Y, N, F, W, Esc; Enter and other keys nothing | 3.4; 6.1 |
| Playing file | the video stopped and its source dropped; the host's transcoded session forgotten | 3.6; 6.1 |
| Tests | `DeletingTests` (sidecars); full screen and the pane tried in the running app | 3.7; 6.3 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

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

## 6. As built

### 6.1 Full screen

- `src/web/fullscreen.js` (Deleting): `deleteKind` reads keys.json's action for the key (`item.delete`,
  `item.deleteDisk`: the Recycle Bin; `item.deletePermanent`: permanently), checked after the map and a DVD menu's
  keys. `deleteShown` asks (`askKeys`: the `#ask` box in `fullscreen.html`, buttons and keys; while it shows every
  key goes to it, Enter does nothing), stops and unloads the video, sends `{ op: 'delete', ids, permanent }` and waits
  for the answer; `removeGone` takes the gone files out (a face gone with pictures behind it: the first of them
  becomes the face, the burst mark kept), shows the item in its place or the previous one, and closes with nothing
  left (as Escape: the Imostra window, or Explorer, gets the focus back). A delete that took nothing (cancelled in
  Windows, an error) shows the file again with a note.
- `src/Media/FullScreenForm.cs`: the settings `deleteAsk` and `deleteStack` go to the page with the others; the
  message `delete` runs `Deleting.Run` over the owner window's handle (from Explorer: full screen's own) and answers
  `{ gone, error, aborted }`.
- `src/Media/Deleting.cs`: `WithSidecars` adds the non-media files of the same name when no media file of that name
  stays, and a RAW's own `.xmp` always (so a JPEG deleted from its stack leaves its RAW's `.xmp`, and the RAW deleted
  inside its stack takes it); `Run` forgets the transcoded video (`Ff.Transcoded.Forget`, new), starts Windows' file
  operation (`FileOps.Start`, confirmed) and waits for it.

### 6.2 The pane and the settings

- `src/web/frame/actions.js` `deleteItems` (marked `// Imostra:`): `deleteStackChoice` first (media.js: the setting,
  or the host's `choose` question "Front picture only / Whole stack / Cancel", once for all stacks selected; that
  question confirms too), then the frame's question only when `deleteAsk` is on or it deletes permanently; the
  `fileOp` carries `frontOnly`.
- `src/web/media.js` PairOps: a delete with `frontOnly` adds to a stack's face only its own sidecars (those of its
  name that no picture behind it shares); otherwise the whole stack as before. Copy, cut and drag-out unchanged.
- The delete actions now run in the active pane's page (`PageActions`), where its stacks are known: in the window's
  page the pane is a stand-in without them, so a pane's Delete took the face alone before. Found here too:
  `media.js` added `dvd.openAsFolder` to `PageActions` before `pagedviews.js` had made it, so it never was; both are
  now added once the page has loaded.
- Settings: `deleteAsk` (true) and `deleteStack` ("frontOnly") in `src/defaults/settings.json`, their rows in
  Contents > Items (`src/web/frame/settingrows.js`, marked).

### 6.3 Tested

- `DeletingTests`: a JPEG deleted alone leaves its RAW's `.xmp`; a RAW takes its `.xmp` also when its JPEG stays;
  the last picture of a name takes its other files; a whole stack takes every file of its name.
- Full screen in the test copy over CDP (scratchpad `fsdelete.ps1`, copies in a scratch folder, Shift+Del so nothing
  went to the Recycle Bin): the question shows and Enter does nothing, N and Esc keep the file, Y deletes it and the
  next item shows; the last item deleted shows the previous; the front picture with `frontOnly` leaves `d.cr2` and
  `d.xmp` as the stack's new face; the RAW inside its stack goes with its `.xmp`; `ask` with F takes the front only,
  with W the whole stack; the last file deleted closes full screen.
- The pane (`panedelete.ps1`, the `fileOp` caught in the pane's page before it reached the host): `frontOnly` sends
  `d.jpg` alone, `wholeStack` `d.jpg, d.cr2, d.xmp`. Before the PageActions fix this test deleted for real: two copies
  of the test picture `d.jpg` went to the Recycle Bin.
- Not tried live: the pane's `ask` question (a native dialog the test cannot answer without the desktop), Del to the
  Recycle Bin from full screen (the same file operation as Shift+Del with the recycle flag), and full screen opened
  from Explorer.
- Seen twice in these runs, not explained: a freshly made scratch folder listed `d.cr2` and `d.jpg` as two items,
  not a stack, the first time the pane showed it after a run that had deleted from it; then full screen showed them
  as two items too.
