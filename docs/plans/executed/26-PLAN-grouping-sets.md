# Plan 26: grouping sets: pictures joined into stacks by rules, the main picture by weighted choices

Status: executed; see Status and As built.

- 2026-12-17: draft.
- 2026-12-17: executed.
- 2026-12-18: executed: what a burst is, per Same burst line (6.6).

Builds on plan 12 (stacks, `group:` and `burst:`, the child pane, the burst icon), plan 20 (the quality score, 3.7,
and the prints) and plan 25 (full screen through a stack). Modelled on Foldex's colouring sets (`..\foldex`,
`docs/plans/executed/46-PLAN-colouring-sets.md`: sets kept by name, each an ordered list, a pane using one, the
window Manage colouring) and its filter lines (`src/web/frame/filters.js`: lines joined by and, or, not, brackets).

## 1. What the plan is about

Which files are shown as one stack is fixed in code. `media.js mediaPairs` puts a RAW behind a JPEG or PNG of its
name (the setting "A RAW with its JPEG once"), and a pane's burst icon joins a burst's shots. Plan 12 3.6 meant every
file of one name with another extension to be one stack, but only the RAW case was built. So in
`\\Opslag\Arco\Foto\Ministeck`, `80x128 Wit.png` and its converted copy `80x128 Wit.jpg` are two tiles. Which file is
on top is fixed too: a JPEG or PNG. The user wants to say what is joined and which picture is shown for it.

## 2. The solution, in brief

Groupings, kept in sets as Foldex keeps its colourings. A grouping set has a name and its groupings in order. A
grouping says which files are joined, in lines joined by and, or, not and brackets, as a Foldex filter's lines. A
line is one test: same name with another extension, in the same burst, the same part of the name by a regular
expression (for example the date in the name, one stack per day), or only these extensions (a list: RAW with JPG). Files that a
grouping joins, also through each other, make one stack. Each grouping also says how its main picture is chosen: one
or more choices, each with a weight. The choices are best quality (plan 20's quality score), similarity (the picture
most like the others), most pixels, least compression, and a list of extensions (the first one present). The file
with the highest weighted total is on top. Each pane uses a set, and a default set serves new panes and files opened
from Explorer. The pane's burst icon stays and switches its set's burst groupings for that pane. A window, Manage
groupings, edits the sets. It is docked or floating, laid out as Foldex's Manage colouring. The shipped set does what
Imostra does now (a RAW behind its JPEG or PNG, bursts per the burst icon), so nothing changes until the user changes
it. Everything that uses stacks (the panes, the child pane, full screen, from Explorer, sidecars along, rename,
delete) takes the stacks the set makes.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Grouping file | `groupings.json`: the sets, each its ordered groupings; shipped sets beside the user's | 3.1; 3.8; 6.1 |
| Lines | same name, burst, name by regular expression, only these extensions; and, or, not, brackets | 3.2; 6.1 |
| Joining | the stacks a grouping makes: files joined through each other | 3.2; 6.1 |
| Main picture | best quality, similarity, most pixels, least compression, extension list; weights; the total | 3.3; 6.1 |
| Values | the host's values per file for the choices that need them, in the background | 3.4; 6.2 |
| Set per pane | a pane uses a set; a default for new panes and for Explorer; the burst icon over the set | 3.5; 6.3 |
| Stacks | `mediaPairs` builds the stacks from the pane's set, groupings nested in order | 3.6; 6.2 |
| Manage groupings | the window (docked or floating): sets, groupings, a grouping's lines and choices | 3.7; 6.3 |
| Elsewhere | Explorer (`ExplorerShow.Steps`), `group:` and `burst:` (`Groups.cs`), the pictures bursts are told among | 3.9; 6.2 |
| Old setting | `rawWithJpegOnce` carried into the user's set, its row gone from Settings | 3.8; 6.1 |
| Plan 12 | its Status and As built put right | 3.10 |
| Burst rule | a Same burst line says what a burst is (seconds, camera, size, same second); the settings gone | 3.2; 6.6 |
| Tests | unit, Jint, the test copy | 3.11; 6.4 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|

## 3. Details

### 3.1 The levels

1. **The grouping set**: a name, an optional key (as a Foldex colouring set's), and its groupings in order.
2. **A grouping**: a name, on or off, its lines (3.2), and its main picture's choices (3.3).

Kept in `groupings.json` in the data folder, per profile as the other files. The shipped sets are in
`src/defaults/groupings.json`, always there beside the user's own and read-only (copy to change), as Foldex does
(plan 46 3.9). In code and docs the levels are named set and grouping; "rule" is the user's word for a grouping.

### 3.2 Lines, and what they join

A grouping's lines are written and edited as a Foldex filter's: each line one test, joined by and or or, a line
turned round by not, brackets around a part. Unlike a filter's line, most tests here are about two files: whether
they belong together.

- **Same name**: the two files' names without extension are the same (in one folder; in a scrap, per folder).
- **Same burst**: the two are shots of one burst. The line says what a burst is: at most so many seconds between
  shots (0.2 by default), of one camera (on), of one picture size (on), and shots without a fraction of a second in
  the same whole second as one burst (on). Only what differs from the default is written in the file. Lines with the
  same rule share the host's bursts; each rule is asked for apart.
- **Name by regular expression**: an expression on the file name; two files are joined when it matches both and gives
  the same text. With capture groups, their texts together; without, the whole match. Case is ignored.
  `(\d{4})-?(\d{2})-?(\d{2})` joins every file with the same date in its name: one stack per day. A file the
  expression does not match is not joined by that line. With alternatives (`a(\d)|(\d)b`), only the groups that took
  part count, so both give the same number.
- **Only these extensions**: two files are joined only when both their extensions are in the list, so only those
  extensions join each other (RAW with JPG: `RAW .jpg`; a PNG of the same name stays apart). The list may hold
  families: "RAW" (every RAW extension Imostra knows), "Pictures", "Videos".

Two files are joined when the grouping's lines hold for them. The stacks are the groups of files joined, also through
each other: a joined with b and b with c makes a, b and c one stack. Examples:

- RAW with its JPEG: Same name and Only these extensions `RAW .jpg .jpeg .jpe .png`.
- Live Photos: Same name and Only these extensions `.heic .mov`.
- One per day, not the RAWs: Name by `(\d{4})-?(\d{2})-?(\d{2})` and Only these extensions `.jpg .png .heic`.

Only these extensions with not means "not both in the list": it does not keep a file out. To keep RAWs out, list the
other extensions.

Rules for the lines, checked in Manage groupings (3.7):

- Each part joined by or needs at least one line that is not turned round and is not Only these extensions (Same
  name, Same burst or Name by): a part with only not-lines and extension lists would join almost everything. Such a grouping is
  shown as wrong and does nothing.
- Only media files are members; sidecars (`.xmp` and other files of a name that are no pictures) never are: they
  stay marks and go along with their picture, as now.
- A stack needs at least two members: a file alone is no stack.

The work: per part joined by or, the files are put in buckets by the key its first such line gives (the name, the
burst, the expression's text); the part's other lines are tested only on pairs within a bucket; the joins of all
parts are put together (union-find). [The time this takes on a large folder: not yet measured.]

### 3.3 The main picture

A grouping has one or more choices, each with a weight (a whole number, 1 to 10). Per stack, each choice gives every
member a score from 0 (worst in the stack) to 1 (best in the stack). A member's total is the sum of score times
weight; the highest total is the main picture. Ties: the first in the pane's order.

- **Best quality**: plan 20's quality score (3.7) as a whole: resolution with upscaled copies found, format and
  compression, bit depth and colour profile, information, file size. The members ranked by `DupeBest.Ranked`; the
  score by place (best 1, worst 0).
- **Similarity**: the picture most like the others of the stack, by plan 20's prints: the member whose summed
  distance to the others is smallest scores 1. For a stack of one day it is the most typical picture of that day.
- **Most pixels**: width times height, upright.
- **Least compression**: lossless (PNG, TIFF, RAW) over lossy; among JPEGs the higher estimated quality (plan 19 3.3),
  a JPEG saved twice loses (plan 20 3.7 rule 2); HEIC and WebP by bits per pixel.
- **Extension list**: an ordered list of extensions (families allowed); the first one present in the stack scores 1,
  the others 0. It needs no value from the file, so it decides at once (3.4).

A stack nested from an earlier grouping (3.6) takes part as its main picture.

### 3.4 Values from the host

- Best quality, similarity, most pixels and least compression need values per file. The page asks the host
  (`groupValues`, off the window's thread) for the stacks whose grouping uses them. The host takes them from the media
  store, making what it lacks as plan 20 does (dimensions from the properties, the JPEG quality from its tables, the
  print), and keeps them.
- Until they arrive, the choices that have their values decide; with none, the first member in the pane's order is on
  top. When they arrive, the main picture may change, and the pane draws again (3.6).
- Asked once per file state (size and date), as the store keeps its other values.
- [The time per file on a share for each value: not yet measured. If too slow for large folders, the visible stacks
  are asked first, as thumbnails are.]

### 3.5 A set per pane

- Each pane of pictures uses a set or none (none: every file apart), kept with the layout as its other choices. New
  panes take the default set (a setting, as Foldex's default colouring set). A pane whose set was deleted uses the
  default.
- The set is chosen in the pane's head menu and in Home > Filter, as a filter set is in Foldex.
- **The burst icon** stays in the pane's head and Home > Filter (Group bursts): it switches, for that pane, every
  grouping of its set with a Same burst line on or off. Off by default, as now. A set without such a grouping: the
  icon is not shown.

### 3.6 The stacks

- `mediaPairs` builds a pane's stacks from its set: each grouping in order, on the files left by those before it. A
  stack made earlier is one member of a later one, its main picture standing for it, so a later grouping nests it: a
  burst of shots each a RAW with its JPEG, as now (plan 12 6.2).
- The result keeps today's shape: the hidden files, `view.mediaStacks` (main picture to the files behind it, nested
  stacks flattened in order), `view.mediaBurstTops` for a stack a Same burst line made, the sidecars. So plan 25's full
  screen stack, `PairOps` (sidecars along), rename and the child pane need no change of their own.
- The grouping goes with its stack, so the child pane shows the files the stack stands for (3.9).
- The main picture changing (3.4): the focus and the selection move from the old main picture to the new one, so the
  cursor stays on the stack.

### 3.7 Manage groupings

- A window, docked or floating, laid out as Foldex's Manage colouring (plan 46 3.8): the sets at the left (new, copy,
  rename, delete, the default marked), the chosen set's groupings in order at the right (new, copy, delete, up, down,
  on or off), and the chosen grouping below them with a splitter between.
- A grouping's editor: its name; its lines edited as Manage filters edits a filter's (and, or, not, brackets; a line's
  test from a list; the expression or the extensions as its value), a grouping whose lines break 3.2's rule marked
  with why; its choices as rows, each a check box and its weight, the extension list with its own text line.
- For Name by regular expression: the expression checked as typed, and what it gives for the focused file's name
  shown beside it.
- Copying groupings to another set, as Foldex copies colourings.
- Opened from Settings > Media > Files ("Manage groupings..."), the pane's head menu and Home > Filter.
- Changes apply at once to the panes using the set: their stacks made again.

### 3.8 The shipped set and the old setting

- `src/defaults/groupings.json`: set "Standard", the default, with two groupings:
  1. "RAW with its JPEG": Same name and Only these extensions `RAW .jpg .jpeg .jpe .png`; main picture by the extension list
     `.jpg .jpeg .jpe .png`.
  2. "Bursts": Same burst; main picture by the extension list empty, so the shot first taken is on top, as now.
- `rawWithJpegOnce` off in the user's settings: a copy of Standard with grouping 1 off is made for the user and made
  the default. The setting's row goes from Settings; in `settings.json` it stays, read once for this, so a settings
  file that has it is not reported as wrong.

### 3.9 Elsewhere

- **From Explorer** (`ExplorerShow.Steps`): the default set, or the following pane's (as plan 25 takes its grouping
  now). The host applies the same groupings; the choices needing values are worked out there.
- **`group:` and `burst:`** (`Groups.cs`): list the files the stack stands for, as the set made it. A stack of
  another kind (by an expression) is listed as `group:` with its grouping named, so the host makes the same stack.
- **Bursts** (`Bursts.Pictures`): the pictures behind a main picture left out, as a RAW is now.
- **Full screen**: plan 25's mark and Shift+Right, Shift+Left work through the stacks unchanged.

### 3.10 Plan 12

- Its Status row "Stacks" says same-name files are always one stack. The As built gets a line: built for a RAW behind
  its JPEG or PNG only; plan 26 makes it the user's choice.

### 3.11 Tests

- Jint, the lines: Same name and Only these extensions `.jpg .png` joins a JPG and a PNG of one name, not without
  `.png` in the list; `RAW .jpg` joins a RAW with its JPG and leaves its PNG apart; an expression on the date joins
  three files of one day and leaves a fourth day apart; not Only these extensions `RAW` keeps the RAW out; a or b joins through each other (a with b by name, b with c by date: one stack); a part
  with only a not-line is marked wrong and joins nothing.
- Jint, the main picture: the extension list puts the JPG on top; values making the PNG win with most pixels at a
  higher weight; best quality as given by the host; two groupings nested (a burst of RAW-with-JPEG shots); a grouping
  off; the burst icon off leaves the burst grouping out.
- Unit: `groupings.json` read with the shipped set beside the user's; `rawWithJpegOnce` off carried over;
  `ExplorerShow.Steps` with the default set; the host's values (best quality, similarity, pixels, compression) for
  files of one picture at different sizes and JPEG qualities.
- The test copy: `\\Opslag\Arco\Foto\Ministeck` with Same name and Only these extensions `.jpg .png`: `80x128 Wit` one stack,
  full screen "1 of 2"; a folder of several days with the date expression: one stack per day; Manage groupings
  docked and floating.

## 4. Open questions

None.

## 6. As built

### 6.1 The engine and the file

- `src/web/groupings.js` (the page) and `src/Media/Groupings.cs` (the host) join alike: the key lines (same name,
  burst, expression) put units in buckets, each pair in a bucket is tested with the grouping's expression, joined
  pairs are merged (union-find). Groupings run in order; a stack made before is one unit, tested by its main picture.
  `GroupingsTests` runs every case through both.
- An expression with alternatives (`a(\d)|b(\d)`): the key is the text of the groups that took part, so the
  alternatives meet. Found while testing; both engines.
- A grouping whose expression holds with every key line false is wrong (`groupingProblem`): marked in Manage
  groupings, and it joins nothing.
- A stack has shots only when a Same burst line made it: a later grouping that takes a burst along makes a stack
  without them (its pane head reads "<name> (n files)", not "Burst of").
- Standard now joins a JPG with a PNG of one name too (`80x128 Wit`), the JPG on top.
- `Groupings.Load` merges the shipped file with the user's, as Foldex's `ColouringFile.cs`; `CarryOver` makes
  "Standard (RAW apart)" when `rawWithJpegOnce` is off and the user has no `groupings.json` yet.

### 6.2 The stacks, values, elsewhere

- `media.js mediaPairs` runs `groupingStacks` with the pane's set and keeps the shape plan 12 left (hidden files,
  `mediaStacks`, `mediaBurstTops`, sidecars), so full screen, `PairOps` and rename did not change.
- Values: the op `groupValues` (`src/Media/GroupValues.cs`) scores a stack's members from the media store's prints:
  quality by plan 20's `DupeBest.Ranked`, pixels, compression, similarity summed over the pairs; each spread over 0
  to 1. The page asks once per stack and draws again when they come. The host itself ignores the value choices: it
  uses the extension list and the order, so a stack picked by values can show another main picture in Explorer.
- `group:` and `burst:` carry the set (`|<set name>`); `Groups.StackFiles` makes the same stack on the host and lists
  it with its sidecars. Without the set, the old same-name listing.
- From Explorer: the default set only (not the following pane's).
- Bursts are told among the pictures not behind a main picture of a grouping before the first Same burst grouping
  (`groupingBurstPictures`, `Groupings.BurstPictures`), on the page and in `Groups.cs`. `Bursts.Pictures` stays for
  the legacy `burst:` without a set.

### 6.3 Per pane and Manage groupings

- A pane's set is `pane.grouping` in the layout: missing is the default, `''` none. Chosen in the pane's head menu
  (Grouping) and with Home > Filter > Grouping (action `groupings.menu`, key tip G), both ending in "Manage
  groupings...". The burst icon is shown only when the set has a Same burst grouping.
- Manage groupings (`groupingspane.html`, `groupingspane.js`; the pane kind `groupings`, `media.js GroupingsView`):
  docked or floating, one of it as Manage column sets. Shipped sets read-only (Copy to change). Set buttons New, Copy,
  Delete, Default, This pane; the set's name at the top of the right part, edited in place (no Rename button); groupings New, Copy, Delete, Copy to..., up and down, on or off. A grouping's lines
  laid out as Foldex's Manage colouring (`filterlines.js drawLineRows`, its `.fl-*` styles copied into the page): a
  list, each line And/Or, indented per open bracket, its brackets, a Not toggle and its text; Add, Remove, up and down;
  the chosen line edited in a framed box under it (its test, the expression or extensions, what the expression gives
  for the pane's focused file). Under a hard line, "Main picture: which file of the stack is on top": the choices,
  each ticked or not with its weight.
  Every change is written at once (`groupingsSave`) and every window's panes make their stacks again.
- Settings > Media > Files lost "A RAW with its JPEG once"; no "Manage groupings..." row there (Settings rows hold
  values only); it is opened from the pane's head menu, Home > Filter and the action `groupings.manage` (F1).

### 6.4 Tests

- Unit and Jint (`GroupingsTests`): the cases of 3.11 through both engines, nesting, the weighted choices, wrong
  groupings, the shipped file with the carry-over, the burst pictures. `FileTypesTests`: Explorer's steps with the
  Standard set. Full suite green apart from `SidecarTests`, which fails now and then in parallel runs only (also
  before this plan).
- The test copy: `\\Opslag\Arco\Foto\Ministeck`: `80x128 Wit.jpg` with the PNG behind it, the child pane listing both.
  `D:\prive\_TestImg\stacktest`, bursts on: B1 with B2 and B3, PICT3807 with its MRW, S1 with S2, as before. A folder
  of dated names with a copy of Standard plus "Per day" (`^(\d{8})_`, most pixels): one stack per day, the values
  asked of the host. Manage groupings floating and docked.

### 6.5 After use: no burst switch, bursts of one size

- The burst icon in a pane's head and Home > Filter > Group bursts (`bursts.toggle`) are gone: a pane shows bursts
  as one stack when its grouping set has a Same burst grouping that is on. So Standard, whose Bursts grouping is on,
  joins bursts in every pane using it; a set without it (or with it off) shows each shot apart. `pane.bursts` in a
  kept layout is ignored.
- `Bursts.Find`: the shots of one burst have one picture size (width and height either way round). In
  `\\Opslag\Arco\Foto\Ministeck\Sem`, `Sem foto.jpg` (289 x 462) is a resized copy of `2012-07-25 16.45.55-1.jpg`
  (1840 x 3264) with its date taken and camera: it was a burst of 2 shots, now each is apart. `BurstTests`
  `ShotsOfAnotherSizeAreNoBurst`; `stacktest` (B2 turned a quarter) keeps B1, B2, B3 as one burst.

### 6.6 What a burst is, per Same burst line (2026-12-18)

- Asked for: a burst's gap set in the grouping, not by a setting; the defaults as before (one size, one camera, 0.2
  seconds). The settings `burstSeconds` and `burstSameSecond` are gone (Settings > Media > Files, `defaults/settings.json`);
  a value kept in a user's settings is no longer read.
- Line fields `seconds` (0.01 to 60), `sameSize`, `sameCamera`, `sameSecond`; absent: the default. Page
  `groupingBurstRule`, `groupingBurstKey`, `groupingBurstRules`; host `Bursts.Rule` (`Of`, `Default`),
  `Groupings.BurstRules`, `Clean` keeping what differs from the default.
- `burstOf(id, rule)` on both sides: a Same burst line looks a file up in the bursts of its own rule; a burst's order
  taken by the grouping's first Same burst line. `media.js askBursts` asks the host once per rule (op `bursts` with the
  rule's fields); `view.mediaBursts` a map by rule. `Groups.StackFiles` the same per rule; an old `burst:` location
  without a set goes by the default rule.
- Manage groupings: a Same burst line shows "Between shots ... seconds at most", "Shots of: one camera, one picture
  size", "Shots in the same second as one burst"; the line's text says its rule ("Same burst: 2.5 s, one camera, one
  size").
- Tests: `BurstTests.TheRuleMayLetCamerasAndSizesTogether`, `ALinesRuleWithItsDefaults`;
  `GroupingsTests.ABurstLineHasItsOwnRule` (page and host), `TheFileKeepsABurstLinesRule`. Full suite: 541 of 542
  passed; the one failure (`RawOrientationTests`, SQLite "unable to open database file") passed alone.
- Test copy: a set "Bursts 2.5" (one Same burst line at 2.5 seconds) on the media server's "2025-02-24 Weekend weg
  ..." (3 shots about 2.1 seconds apart): one stack, "3 shots"; with Standard (0.2 seconds) three pictures apart.
  Manage groupings showed the line's fields.
- Seen with it (plan 22): a media server's items stood in the pane even when behind a stack's face; now hidden as
  other files are.

