# Plan 26: grouping sets: pictures joined into stacks by rules, the main picture by weighted choices

Status: not started; see Status.

- 2026-12-17: draft.

Builds on plan 12 (stacks, `group:` and `burst:`, the child pane), plan 20 (the quality score, 3.7, and the prints)
and plan 25 (full screen through a stack). Modelled on Foldex's colouring sets (`..\foldex`,
`docs/plans/executed/46-PLAN-colouring-sets.md`: sets kept by name, each an ordered list, a pane using one, the
window Manage colouring).

## 1. What the plan is about

Which files are shown as one stack is fixed in code. `media.js mediaPairs` puts a RAW behind a JPEG or PNG of its
name (the setting "A RAW with its JPEG once"), and a pane's burst icon joins a burst's shots. Plan 12 3.6 meant every
file of one name with another extension to be one stack, but only the RAW case was built. So in
`\\Opslag\Arco\Foto\Ministeck`, `80x128 Wit.png` and its converted copy `80x128 Wit.jpg` are two tiles. Which file is
on top is fixed too: a JPEG or PNG. The user wants to say what is joined and which picture is shown for it.

## 2. The solution, in brief

Groupings, kept in sets as Foldex keeps its colourings. A grouping set has a name and its groupings in order. A
grouping is a rule: its kind (same name with another extension, or a burst) and the extensions it joins (for
example RAWs with `.jpg .png`, or `.heic .mov` for Live Photos). Each grouping also says how its main picture is
chosen: one or more choices, each with a weight. The choices are similarity, most pixels, least compression, and a
list of extensions (the first one present). The file with the highest weighted total is on top. Each pane uses a set,
and a default set serves new panes and files opened from Explorer. A window, Manage groupings, edits the sets. It is
docked or floating, laid out as Foldex's Manage colouring. The shipped set does what Imostra does now (a RAW behind
its JPEG or PNG, bursts per the pane's burst icon), so nothing changes until the user changes it. Everything that
uses stacks (the panes, the child pane, full screen, from Explorer, sidecars along, rename, delete) takes the stacks
the set makes.

## Status

### Built

| Part | What | Reference |
|---|---|---|

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| Grouping file | `groupings.json`: the sets, each its ordered groupings; shipped sets beside the user's | -- | 3.1; 3.8 |
| Kinds | same name with another extension; burst; the extensions joined | -- | 3.2 |
| Main picture | the choices with their weights; the weighted total | open question 1 | 3.3 |
| Values | the host's values per file for the choices that need them, in the background | -- | 3.4 |
| Set per pane | a pane uses a set; a default for new panes and for Explorer; the burst icon | open question 2 | 3.5 |
| Stacks | `mediaPairs` builds the stacks from the pane's set, groupings nested in order | -- | 3.6 |
| Manage groupings | the window (docked or floating): sets, groupings, a grouping's kind, extensions, choices | -- | 3.7 |
| Elsewhere | Explorer (`ExplorerShow.Steps`), `group:` and `burst:` (`Groups.cs`), `Bursts.Pictures` | -- | 3.9 |
| Old setting | `rawWithJpegOnce` carried into the shipped set and removed | -- | 3.8 |
| Plan 12 | its Status and As built put right | -- | 3.10 |
| Tests | unit, Jint, the test copy | -- | 3.11 |

## 3. Details

### 3.1 The levels

1. **The grouping set**: a name, an optional key (as a Foldex colouring set's), and its groupings in order.
2. **A grouping**: a name, on or off, its kind and extensions (3.2), and its main picture's choices (3.3).

Kept in `groupings.json` in the data folder, per profile as the other files. The shipped sets are in
`src/defaults/groupings.json`, always there beside the user's own and read-only (copy to change), as Foldex does
(plan 46 3.9). In code and docs the levels are named set and grouping; "rule" is the user's word for a grouping.

### 3.2 Kinds and extensions

- **Same name, another extension**: files in one folder (in a scrap: per folder) whose names without extension are
  the same. Its extensions: the list of extensions the grouping joins; a file of another extension stays apart. One
  of them may be a family: "RAW" (every RAW extension Imostra knows), "Pictures", "Videos". Empty: every picture and
  video. Sidecars (`.xmp` and other files of the name that are no pictures) are never members: they stay marks and go
  along, as now.
- **Burst**: shots of one camera each within the setting's time of the one before (plan 12 3.2). Its extensions
  limit which shots take part (empty: every picture).
- A stack needs at least two members: a file alone is no stack.

### 3.3 The main picture

A grouping has one or more choices, each with a weight (a whole number, 1 to 10). Per stack each choice gives every
member a score from 0 (worst in the stack) to 1 (best in the stack). Its total is the sum of score times weight. The
member with the highest total is the main picture. Ties: the first in the pane's order.

- **Extension list**: an ordered list of extensions; the first one present in the stack scores 1, the others 0. Of the
  choices it alone needs no value from the file, so it decides at once (3.4).
- **Most pixels**: width times height, upright. A copy detected as upscaled counts as the one it was made from (plan
  20 3.7 rule 1).
- **Least compression**: lossless (PNG, TIFF, RAW) over lossy; among JPEGs the higher estimated quality (plan 19 3.3)
  wins, a JPEG saved twice loses (plan 20 3.7 rule 2); HEIC and WebP by bits per pixel.
- **Similarity**: open question 1.

The shipped choice for "RAW with its JPEG": the extension list `.jpg .jpeg .jpe .png`, weight 1, so a RAW is never on
top unless the user adds a choice that lets it win.

### 3.4 Values from the host

- Most pixels, least compression and similarity need values per file. The page asks the host (`groupValues`, off the
  window's thread) for the stacks whose grouping uses them. The host takes them from the media store, making what it
  lacks as plan 20 does (dimensions from the properties; the JPEG quality from its tables; the print for similarity),
  and keeps them.
- Until they arrive, the choices that have their values decide; with none (only value choices), the first member in
  the pane's order is on top. When they arrive the main picture may change; the pane draws again (3.6).
- Asked once per file state (size and date), as the store keeps its other values.
- [The time per file on a share for each value: not yet measured. If too slow for large folders, the visible stacks
  are asked first, as thumbnails are.]

### 3.5 A set per pane

- Each pane of pictures uses a set or none (none: every file apart), kept with the layout as its other choices. New
  panes take the default set (a setting, as Foldex's default colouring set). A deleted set: the pane uses the default.
- The set is chosen in the pane's head menu and in Home > Filter, as a filter set is in Foldex.
- The burst icon in the pane's head: open question 2.

### 3.6 The stacks

- `mediaPairs` builds a pane's stacks from its set: each grouping in order, on the files left by those before it. A
  stack made earlier counts as one member, its main picture standing for it, so a later grouping nests it: a burst
  of shots each a RAW with its JPEG, as now (plan 12 6.2).
- The result keeps today's shape: the hidden files, `view.mediaStacks` (main picture to the files behind it, nested
  stacks flattened in order), `view.mediaBurstTops` for a burst grouping, the sidecars. So plan 25's full screen
  stack, `PairOps` (sidecars along), rename and the child pane need no change of their own.
- A grouping's name goes with the stack (`view.mediaStackKind`), so the child pane's location says what it shows:
  `group:` for a same-name grouping, `burst:` for a burst.
- The main picture changing (3.4): the focus and the selection move from the old main picture to the new one, so the
  cursor stays on the stack.

### 3.7 Manage groupings

- A window, docked or floating, laid out as Foldex's Manage colouring (plan 46 3.8): the sets at the left (new, copy,
  rename, delete, the default marked), the chosen set's groupings in order at the right (new, copy, delete, up, down,
  on or off), and the chosen grouping below them with a splitter between.
- A grouping's editor: name; kind (a list); extensions (a text line, space separated, with the families offered); the
  choices as rows, each a check box, its weight, and for the extension list its own text line.
- Copying groupings to another set, as Foldex copies colourings.
- Opened from Settings > Media > Files ("Manage groupings..."), the pane's head menu and Home > Filter.
- Changes apply at once to the panes using the set (their stacks made again).

### 3.8 The shipped set and the old setting

- `src/defaults/groupings.json`: set "Standard", the default, with two groupings:
  1. "RAW with its JPEG": same name, extensions `RAW .jpg .jpeg .jpe .png`, main picture by the extension list
     `.jpg .jpeg .jpe .png`.
  2. "Bursts": burst, every picture, main picture by the extension list empty (the shot first taken on top, as now).
- `rawWithJpegOnce` off in the user's settings: the user's own copy of Standard is made with grouping 1 off and made
  the default; the setting is then removed from Settings and `settings.json`.

### 3.9 Elsewhere

- **From Explorer** (`ExplorerShow.Steps`): the default set, or the following pane's (as plan 25 takes its grouping
  now). The host applies the same groupings; the choices needing values are worked out there, as it has them.
- **`group:` and `burst:`** (`Groups.cs`): list the files the stack stands for, as the set made it.
- **Bursts** (`Bursts.Pictures`): the pictures behind a main picture left out, as a RAW is now.
- **Full screen**: plan 25's mark and Shift+Right, Shift+Left work through the stacks unchanged.

### 3.10 Plan 12

- Its Status row "Stacks" says same-name files are always one stack. The As built gets a line: built for a RAW behind
  its JPEG or PNG only; plan 26 makes it the user's choice.

### 3.11 Tests

- Jint: `mediaPairs` with a set: a JPG and a PNG of one name joined by a grouping with both extensions; not joined
  without; the extension list puts the JPG on top; values making the PNG win with most pixels at a higher weight;
  two groupings nested (a burst of RAW-with-JPEG shots); a grouping off.
- Unit: `groupings.json` read with the shipped set beside the user's; `rawWithJpegOnce` off carried over;
  `ExplorerShow.Steps` with the default set; the host's values for two files of one picture at different sizes and
  JPEG qualities.
- The test copy: `\\Opslag\Arco\Foto\Ministeck` with a grouping `.jpg .png`: `80x128 Wit` one stack, full screen
  "1 of 2"; Manage groupings docked and floating.

## 4. Open questions

1. What does "similarity" mean as a choice for the main picture? (a) The picture most like the others of the stack
   (the most typical, by plan 20's prints), or (b) plan 20's quality score as a whole (resolution, format and
   compression, bit depth, information, size), or (c) something else?
2. The burst icon in a pane's head: does it stay (switching that pane's burst groupings on and off, over its set), or
   does the set alone decide, with the icon gone? Recommended: it stays.
