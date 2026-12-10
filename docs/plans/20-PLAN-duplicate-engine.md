# Plan 20: What counts as a duplicate: one engine that compares, groups and names the best of a group

Status: partly executed; see Status.

- 2026-12-04: draft.
- 2026-12-10: partly executed: the engine (levels, fingerprints, comparing, grouping, the similarity level, the best
  of a group, a folder's shots and level kept per folder), the test set's script, truth table and report, the
  distances set from it, Settings > Media > Duplicates.

Built after plan 19 (Imostra's own codecs, 3.11 there), so every fingerprint is decoded the same on every PC, and
before the plans that use it: plan 02 (compare by picture, 3.8), plan 03 (the duplicates window, grouped panes), plan
17 (the Group pane showing a duplicate group) and plan 18 (the folder without duplicates); plan 19's Of a group (plan
19 3.9) takes its groups once it is built. Builds on plan 01 (the media store, 3.7), plan 12 (a shot's files, bursts),
plan 14 (a RAW's .xmp sidecar, `src/Media/Sidecar.cs`) and `src/Media/SubSec.cs` (the fraction of a second of a date
taken).

## 1. What the plan is about

Several plans act on duplicates: plan 02 marks them across two panes, plan 03 removes them, plan 17 shows a group,
plan 18 folds each group into one item. What counts as a duplicate sat inside plan 03 among the window's details,
with its distances never set, and plan 18 restated parts of it. There is no one place that says when two pictures are
the same, which sameness makes a duplicate and which only a relative, and what the best of a group is, with which
name and which information. Nor can any of it be tested before a window exists to show it.

## 2. The solution, in brief

One engine in `src/Media`, without a window, built and tested before the plans that use it. It receives files and
says which are duplicates or how similar they are, never what happens to them. Same bytes, Same pixels, Same picture
(also turned or mirrored) and Same shot (a RAW and a JPEG of one shot) make a duplicate; Similar (a burst, an edit, a
grey copy) only a relative. It groups the files without chaining, and on request names the best of a group, of
duplicates or of relatives (the best of a burst): its content, its name, and for duplicates the information merged
from every copy, the date taken being the oldest real one. Which of a shot's files remain, and where its RAW lives,
is a choice per folder with a default from the settings. How alike pictures must be to group is one similarity
level, 100% completely equal down to 0% barely alike, which the engine converts into the range of each measure: a
default in the settings, changed per folder (and its subfolders) or for the session from a slider with a number on
the Home ribbon, with checks that only narrow it (a similar name, taken close together, the same camera). It never
changes what a duplicate is. A test set from a folder structure of real duplicates and
copies made by a script, with a table of what each pair and group must give, tests the engine and sets its distances.

## Status

### Built

| Part | What | Reference |
|---|---|---|
| Levels and rules | the levels, which make a duplicate, the rules every answer keeps (`DupeLevels.cs`) | 3.1; 3.2; 6.1 |
| Fingerprints | byte hash, pixel hash, perceptual hashes in eight turns, aspect, colour, kept in the media store (`DupePrints.cs`) | 3.3; 6.2 |
| Comparing | the level of two pictures, with the distances and the turn measured (`DupeCompare.cs`) | 3.4; 6.3 |
| Grouping | the files received into groups without chaining, at a similarity level; ignored pairs (`DupeGroups.cs`) | 3.5; 6.4 |
| Similarity level | the percentage of a pair; the percentage converted into the range of each measure; the narrowing checks (`DupeScale`, `DupeChecks`) | 3.14; 6.3 |
| Level per folder | the settings' default, per folder and its subfolders, per session, kept in the media store (`DupeFolders.cs`); Settings > Media > Duplicates | 3.15; 6.5 |
| A folder's shots | the layouts, what remains, per folder and inherited, the default from the settings by looking; Same shot (`DupeShots.cs`) | 3.10; 6.5 |
| Content | the quality score; an upscaled copy found; a shot's files as the folder says (`DupeBest.cs`) | 3.7; 6.6 |
| Name | the name score, series names first; the patterns in `defaults\dupenames.json` (`DupeNames.cs`) | 3.8; 6.6 |
| Information merged | per field, from which copy; the date taken's rule (`DupeBest.cs`) | 3.9; 6.6 |
| The best of a group | content, name, information and where each came from; a caller's own choice (`DupeBest.cs`) | 3.6; 6.6 |
| Test set: copies | the copies made by `tools\dupe-set`, the truth table (`tests\Imostra.Tests\dupeset\truth.tsv`), the report | 3.12; 6.7 |
| Tests | unit (`DupeEngineTests`, `DupeStoreTests`), the truth table (`DupeSetTests`), the distances measured | 3.13; 6.7 |

### Not yet built

| Part | What | Waits for | Reference |
|---|---|---|---|
| The Home ribbon's level | the button with the active pane's level, its drop-down (slider, number, checks, Keep for this folder, Back to default), live regrouping | a pane that groups (plan 03 3.15, plan 17, plan 18) | 3.15 |
| A folder's shots: its menu | the layout and what remains set from the folder's menu | -- | 3.10 |
| Test set: your folders | your folder structure with real duplicates, its rows in the truth table; the distances checked again on it | your folder structure | 3.12 |
| Double compression | a JPEG saved more than once loses (rule 2 of the quality score) | -- | 3.7 |

## 3. Details

### 3.1 The levels

Every pair of pictures has one level, the strictest that holds:

| Level | Means | Makes |
|---|---|---|
| Same bytes | identical files | a duplicate |
| Same pixels | the same pixels once upright, also turned or mirrored; the information, the container or a lossless re-save differ | a duplicate |
| Same picture | the same picture at another size, compression or lossy format, also turned or mirrored; the same aspect ratio | a duplicate |
| Same shot | a RAW and a JPEG (or PNG, HEIC) of one shot, in one folder or where the folder's layout puts its RAWs (3.10); or a JPEG developed from the RAW later | a duplicate |
| Similar | close enough for the similarity level (3.14), but another shot of a burst, an edit, a crop, a grey or recoloured copy | a relative only |
| -- | not related | nothing |

- **A duplicate** is one picture in several files; **a relative** (Similar) may be another picture. The engine says
  which is which, with the measures behind it, and stops there: what happens to either (folded into an item, a
  stack, a mark, kept, removed) is decided by the plan that asked (3.11).
- **Same shot** stands beside the order of 3.2, not in it: a RAW and its JPEG differ in pixels (the JPEG is
  developed), so they are told by the shot, not by the hashes. A RAW and a JPEG are one shot when they have the same
  name in one folder, or in the places the folder's layout says (3.10). A JPEG developed from a RAW later, under
  another name, is Same shot when its date taken (with the fraction of a second) and camera match the RAW's and its
  hashes are within a fixed distance of its own [not yet calculated; from the test set], whatever the level.
- A shot's files are grouped together at every similarity level, as plan 12 stacks them.
- A group's level is its loosest pair. A group holds duplicates only, or relatives only: a picture Similar to a group
  of duplicates is not in that group.

### 3.2 Rules every answer keeps

- **Both ways**: the level of A and B is the level of B and A.
- **The same every time**: the same files and the same engine version give the same level, on every PC: fingerprints
  are decoded by plan 19's codecs only (3.3).
- **In order**: Same bytes is also Same pixels, Same pixels also Same picture, Same picture also Similar.
- **Orientation first**: every picture is turned upright before its hashes are taken, by its EXIF orientation or,
  for a RAW, its sidecar's (plan 14).
- **Turned and mirrored copies are duplicates**: a copy turned by 90, 180 or 270 degrees, or mirrored, or both (the
  eight ways a picture can lie), against the other once both are upright, is Same pixels when its pixels then match
  and Same picture when its hashes do. The comparison reports the turn it found.
- **Aspect ratio**: Same picture needs the same aspect ratio within a margin [not yet calculated; from the test set],
  taken after the turn found (a turned copy has its sides swapped); a crop is Similar at most.
- **Colour**: the perceptual hashes are taken of a grey version, so a grey copy of a colour picture looks the same to
  them. A colour fingerprint (3.3) tells them apart: a grey or recoloured copy is Similar, an edit someone made.
- **A shot's files** (a RAW with its JPEG): Same shot (3.1). Against other pictures the shot is compared by its JPEG
  (its pixels are the ones shown), so a chat-app copy of the JPEG lands in the shot's group as Same picture.
- **Sidecars** (`.xmp`, `.aae`) belong to their picture and are never compared themselves.
- **Bursts**: pictures of one burst (plan 12) are Similar at most, unless their hashes reach Same picture. [Whether
  bursts reach Same picture in practice: not yet checked; the test set decides.]
- **Ignored pairs**: pictures the user marked as not duplicates of each other (plan 03 3.9) are never grouped
  together, whatever their level; the level itself is still reported, so a window can show why they look alike.

### 3.3 Fingerprints

- **Byte hash**: xxHash3 128 of the whole file, read only for files of a size that occurs more than once. Plan 01's
  fingerprint (size plus first and last 64 KB) narrows it first.
- **Pixel hash**: the same hash over the decoded pixels, upright, at full size, in one pixel form: 8 bits per channel
  stay 8, 16 stay 16 (a 16-bit and an 8-bit copy are Same picture at most), an alpha channel that is opaque everywhere
  dropped, the values as stored (no colour profile applied). Read only where needed: two pictures whose dimensions
  match, straight or with the sides swapped, and whose byte hashes differ. For a swapped or mirrored pair the pixels
  are hashed in the turn the perceptual hashes found.
- **Perceptual hashes**: of a small grey version, upright: a DCT hash (pHash, 64 bits) and a gradient hash (dHash, 64
  bits), each kept for the picture as it is and for its seven other turns and mirrors, so a pair is compared on the
  closest of the eight. The index (3.5) holds the picture as it is; a search looks with all eight. The distances for
  Same picture: at most 8 (DCT) and 10 (gradient) of 64 bits, set between what the test set's copies measured (6.7).
  They are part of the engine's version, not a
  setting: a changed distance changes what the truth table must give. How far Similar reaches is the similarity
  level's (3.14).
- **Colour fingerprint**: the mean colour of each cell of a small grid, turned with the picture, so a grey or
  recoloured copy is told from the original where the grey hashes cannot.
- **Aspect ratio and dimensions**, upright.
- **Decoding**: through plan 19's one place that picks the codec (plan 19 3.11), which gives fingerprints to
  Magick.NET for every format, so a fingerprint is the same on every PC. A PNG made from a JPEG by another program's
  decoder can differ slightly from Magick.NET's decoding of that JPEG; that makes Same picture of what would be Same
  pixels, which is still a duplicate.
- **Kept** in the media store per file, with the engine's version: computed once, again when the file changes or the
  version changes. The store's thumbnails are not used, so a thumbnail size never changes a fingerprint.
- Read and decoded off the window's thread, in parallel with a limit, network folders one at a time (the folder
  cache's network guard, plan 01). [Time for a large library, first and repeated: not yet calculated.]

### 3.4 Comparing two pictures

- `Compare(a, b)` gives the level, the pair's similarity in percent (3.14) and the measures behind it: byte hash
  equal, pixel hash equal, the turn found, the two perceptual distances, the aspect difference, the colour distance,
  and for Same shot how the shot was found
  (the name, the layout, the date and camera). A window shows them as the reason for a mark or a group.
- In order, stopping at the first that holds: same size and byte hash; a shot (3.1); in the closest turn, matching
  dimensions and pixel hash; aspect within the margin, both perceptual distances within Same picture's, colour within
  its distance; Similar when the pair's percentage is at least the lowest level offered (3.14), so a caller can
  group at any level without comparing again.
- A picture that cannot be decoded has a byte hash only: it can be Same bytes, nothing else.

### 3.5 Grouping

- `Group(files, level, checks)` makes the groups of the files the caller gives, at a similarity level and with the
  narrowing checks of 3.14, (a folder, two panes, a folder with its subfolders,
  a burst, the places a folder's layout names): the engine never chooses the scope.
- **Same bytes / Same pixels**: equal hashes, exact groups.
- **Same picture / Similar**: candidates through an index of the perceptual hash (a BK-tree, or the hash split in
  parts so a close pair shares one part exactly), searched with all eight turns, not by comparing every pair; how far
  it searches is the range the level converts into.
- **Only what the level allows**: a pair groups when its percentage is at least the level. A level above where Same
  picture or Same pixels sits groups only the stricter pairs (100%: Same bytes only); a level below Same picture's
  adds relatives. A shot's files group at every level (3.1).
- **No chaining**: A close to B and B close to C does not put A and C together unless A and C are close too. A group
  is built around its best picture (3.7): each other picture must be close to it. A picture close to two groups goes
  to the closest, and the group carries the other as a possible one, so a window can show it.
- Ignored pairs (3.2) are kept apart.

### 3.6 The best of a group

- When a caller asks, the engine names the best of a group, of duplicates or of relatives (the best shot of a burst,
  a caller giving the burst's files):
  - the **content**: the file or files that give the pixels (3.7);
  - the **name**: the file whose name it takes, or a typed name (3.8); always part of the answer;
  - the **information**: for duplicates, merged from every copy (3.9), each field with the copy it came from; for
    relatives, the best file's own, as they are other shots and their dates and places are their own.
- The extension is the content's own (`name.png` when a `.png` gives the content and a `.jpg` the name).
- **A group with a shot**: the content is the shot's files the folder's choice wants (3.10): both, the RAW, or the
  JPEG. The RAW still gives its information to the merge when only the JPEG is wanted.
- The caller may set the content or the name by hand (plan 03's drag and Main picture, plan 18's "Use this
  content" and "Use this name"); the engine answers again with that choice, and the information follows (3.9). Reset
  goes back to the scores' choices.
- The answer is a description only: nothing is copied, removed, renamed or written by asking for it.

### 3.7 Content: the quality score

- A score per picture within its group only: the files are compared with each other, not with a fixed scale.
- Rules, in order of weight, each kept as a reason that a window shows:
  1. **Resolution**: more pixels (upright) beats fewer. A picture detected as upscaled (a larger one whose detail
     matches a smaller one in the group) does not win on resolution. Told by the detail the larger has beyond the
     smaller's size (what it loses when made that size and bigger again) as a share of the detail the smaller has
     over the same step down from its own size: upscaled at 0.46 or less, between what the test set measured (6.7).
  2. **Format and compression**: lossless (PNG, TIFF, RAW) over lossy at the same resolution; for JPEG the quality
     estimated from its quantization tables (plan 19 3.3), higher wins; a JPEG saved more than once (double
     quantization) loses. HEIC and WebP: by bits per pixel, [their quality estimate: not yet checked].
  3. **Bit depth and colour**: 16 bits over 8, an embedded colour profile over none.
  4. **Information**: a copy with its original date taken, camera and GPS over a stripped one. Only a tie breaker for
     duplicates: the merged information (3.9) gives the best what any copy has.
  5. **File size** at equal everything else: larger wins, the last tie breaker only.
- For relatives (a burst) the same rules pick the best shot. [Whether sharpness or closed eyes should count for a
  burst: not yet checked; the first build uses the rules above.]
- Equal scores (Same bytes): the file with the best name (3.8) gives the content, so nothing needs renaming.
- The weights are fixed in the first build; settings only if the test set shows a need.

### 3.8 Name: the name score

- The content and the name are chosen apart: the best can take the name of another file in the group.
- **Series names first**: a name that is part of a series wins over a name that stands alone. A series: files in the
  same folder sharing a stem with a running number (`Holiday 001.jpg`, `Holiday 002.jpg`, ...), told from the files
  the engine received. The number runs: two numbers more than 10 apart start a new series, so `rot90.jpg` and
  `rot180.jpg` are no series. So `Holiday 014.jpg` beside its series names the best, over a better copy named
  `beach.jpg` or `IMG_1234.jpg`. Between two series names the longer series wins. [Whether that holds on real folders: not yet
  checked; the test set decides.]
- Then, worse names: copy marks (`(1)`, `- Copy`, `kopie`, `copy of`, `_1` after an otherwise equal name); generated
  names (camera and phone patterns as `IMG_`, `DSC_`, `PXL_`, `WhatsApp Image ...`, hashes, GUIDs, long digit runs,
  `image`, `download`, `untitled`). Better names: words, a description, a date in a readable form someone typed.
- [The patterns, for series and names: a first set in the build, in a settings file of its own so it can grow.]

### 3.9 Information merged

For duplicates, the best gets the information of all its copies, not only the content's. Per field:

- **Date taken**: the oldest real date taken among the copies. Not real, and skipped when any copy has a real one:
  - from 2000-01-01 00:00:00 to 2000-01-07 23:59:59 (a camera's clock after a reset);
  - anything before 1980-01-01 00:00:00.
  When no copy has a real date, the oldest of the others. When no copy has a date taken at all, none: the files' own
  dates are never taken for it. The fraction of a second (`SubSec.cs`) and the time zone offset go with the date
  chosen, from the same copy.
- **Camera, lens, exposure**: from the copy that gives the date taken (the camera's original, most likely); when it
  has none, the content's.
- **GPS**: from the content when it has it; else from the copy that gives the date taken; else from the best copy
  (3.7) that has it.
- **Keywords**: all of them, each once.
- **Rating**: the highest.
- **Title, description, comment**: the content's own; when it has none, from the best copy that has one.
- **Never merged**: orientation, dimensions, colour profile, bit depth: the content's own, as they describe its
  pixels.

### 3.10 A folder's shots

Not the engine's choice, but its input, and shared by every caller, so defined here once:

- **The layout**: where a folder's RAWs are beside its JPEGs:
  - **mixed**: in the same folder, a RAW beside its JPEG under the same name (plan 12's shot);
  - **a subfolder**: the RAWs in a subfolder of the JPEG folder, by a name in the settings (`.RAW`, `RAW`, ...);
  - **a parallel tree**: the RAWs in the same path under another base folder (`D:\Photos\2026\Trip` with
    `E:\Raw\2026\Trip`).
- **What remains** of a shot: both (each where its layout puts it), the RAW, or the JPEG (a folder to present).
- **Per folder**, a choice kept in the media store and inherited by its subfolders, set from the folder's menu and
  shown in the dialogs of plans 03 and 18. Without a choice of its own, the default from the settings: a layout
  found by looking (a subfolder by one of the settings' names, a base folder pair in the settings), else mixed; and
  what remains, both.
- A caller passes the files of the places the layout names to the engine (`Group`), and the layout with them, so a
  RAW in `.RAW` or in the parallel tree makes Same shot with its JPEG (3.1).

### 3.11 Not the engine's

What happens to duplicates and relatives is decided by the plan that asked:

- Folding, marking, stacking: plan 02 (marks), plan 03 3.15 and plan 17 (stacks, the Group pane), plan 18 (one item).
- Keeping and removing, and whether relatives are ever removed: plan 03.
- Where an item lands, a series together: plan 18 3.2.
- Writing the merged information into a file (the kept file in plan 03, the written copy in plan 18): the callers,
  through the writers that exist (plan 11 `InfoEdit.cs`, plan 14 `Sidecar.cs`).

The engine lives in `src/Media`: a few classes of its own for the fingerprints, `Compare`, `Group`, the best of a
group with its scores and merge, and a folder's shots. No window, no page code, no file written. Everything that reads
a file runs off the window's thread (plan 01 3.13); the calls take a cancellation, so a caller's Stop stops them.

### 3.12 The test set

- **Your folder structure** with real duplicates and near misses, as they came about: chat-app and mail copies,
  bursts, RAW with JPEG in the three layouts, JPEGs developed later, series. Provided later; copied to a folder
  outside the repo, never changed by the tests.
- **Copies made by a script** (`tools/`) from originals into a folder outside the repo (pictures are large; the
  folder is given to the tests by a setting, the tests needing it skipped when it is not there). From each original:
  re-saved at other JPEG qualities; scaled down; scaled up; converted to PNG, TIFF, HEIC and WebP; the information
  stripped; the information changed (another date taken, keywords added); turned by the flag; turned in the pixels
  by 90, 180 and 270 degrees and mirrored, without a flag; a 16-bit copy; a grey copy; cropped; colour-edited;
  renamed with copy marks and chat-app names; a copy with a reset date (2000-01-03) beside one with the real date;
  a series around one copy.
- **The truth table**, kept in the repo beside the tests (the set's files named by path within it):
  - pairs: file A, file B, the level they must give (and the turn, for a turned copy);
  - groups: the files, the content and name the best must take, and its merged date taken and other fields;
  - a few groups at set levels and checks (a burst one group at the default, split at a stricter level).
- The script is run again to rebuild its copies; the truth table is written by hand and changes only on purpose.

### 3.13 Tests

- **Unit, without the test set** (small pictures made in the test, in `tests/Imostra.Tests`):
  - the date rule at its edges: 1979-12-31 23:59:59 not real, 1980-01-01 00:00:00 real; 2000-01-01 00:00:00 and
    2000-01-07 23:59:59 not real, 2000-01-08 00:00:00 real; a reset date beside a real later one gives the real one;
    only reset dates gives the oldest of them; no date gives none;
  - every other field's merge rule (3.9), that orientation never merges, and that relatives are not merged;
  - the rules of 3.2: both ways, the same every time, in order, over every pair of the made pictures;
  - each of the eight turns and mirrors of a picture found as Same pixels with its turn; a turned and scaled copy as
    Same picture; a grey copy as Similar;
  - no chaining, with a built chain A~B~C where A and C are not close; ignored pairs kept apart;
  - the quality score's rules one by one; the name score on a list of names, a series name over a better single name;
  - the best of a burst, with its name;
  - a folder's shots: a RAW found as Same shot in the same folder, in a `.RAW` subfolder and in a parallel tree; the
    choice inherited by a subfolder; the default from the settings; the content as the choice says (both, the RAW,
    the JPEG), the RAW's information merged when only the JPEG is wanted;
  - asking for the best writes nothing (the files' sizes and dates the same after);
  - fixed fingerprints of fixed pictures, so a change in decoding fails here and not silently.
- **The similarity level**:
  - 100% groups Same bytes only; each fixed level groups at its place on the scale and above;
  - looser never drops a pair: every pair grouped at a level is grouped at every lower level (on pairs, as groups
    without chaining may form differently);
  - a narrowing check never adds a pair; a pair without a date or camera fails the check that needs it;
  - a pair's percentage from `Compare` and the conversion of a level agree: a pair at p% groups at p% and not above;
  - a shot's files grouped at every level;
  - the level per folder inherited by a subfolder, a subfolder's own level kept, the session's level gone after a
    restart, the settings' default where nothing is set.
- **The truth table**: every pair compared and every group answered; the test fails with the list of rows that gave
  something else, not at the first.
- **The distances measured**: a report (not a test) of the perceptual and colour distances per expected level over
  the test set. The distances of 3.3, the places of the fixed levels on the scale and the conversion of a percentage
  into ranges (3.14) are set from it with a margin between the levels, with a first default level to start with; it
  is run again after any change to the hashes, the distances, the conversion or the decoders.

### 3.14 The similarity level

- **One scale for a pair**: from 100% (completely equal: Same bytes) down to 0% (barely alike). The fixed levels have
  fixed places on it: Same bytes at 100%, Same pixels at 99%, Same picture from 98% down to its edge at 90%. Below
  Same picture's edge lies Similar. Each hash distance is scaled so its Same picture limit lands on the edge and half
  the bits (two pictures not related) on 0%; the pair's percentage is the lower of the two. A colour or shape beyond
  Same picture's limit keeps a pair just under the edge (89%): an edit or a crop, Similar at most.
- **The engine converts the percentage into a range**: a level given by a caller becomes, per measure, the range a
  pair must fall in: the largest pHash and dHash distances, the largest colour distance, the aspect margin. The
  conversion is the engine's, part of its version, set from the test set's report (3.13); a caller only ever gives a
  percentage, and `Compare` gives a pair's percentage back from its measures by the same conversion.
- **The duplicates stay what they are**: the level decides what is grouped, not what is a duplicate. A pair grouped
  at a low level is still reported as Similar, and the callers act on the level of 3.1 (plan 03 never proposes a
  relative for removal; plan 18 never folds one).
- **The lowest level offered and the default**: the lowest level is 35%, between the test set's Similar copies and
  its unrelated pictures (6.7); a pair below it is not related. The default, 85% in the settings' defaults, is a first
  value to start with, not measured, changed after use on real folders. Below some level the index returns very many
  candidates; [where that is: not yet calculated].
- **Narrowing checks**, each off by default, each only ever taking pairs out, never adding one:
  - **Similar name**: the same stem once copy marks and counters are left out (3.8's patterns);
  - **Taken close together**: the dates taken (with the fraction of a second) within a number of seconds given
    beside the check, so "a burst" is a precise request;
  - **Same camera**: make and model equal.
  A pair without a date taken or a camera fails the check that needs it.

### 3.15 Where the level is set

Not the engine's, but its input, shared by every caller (as a folder's shots, 3.10), so defined here once:

- **The settings**: the default level (Settings > Duplicates, a `range` row as the settings window has, 0 to 100 %)
  and the narrowing checks' defaults.
- **Per folder**: a level and checks kept in the media store for a folder, inherited by its subfolders until one has
  its own.
- **Per session**: a level changed on the ribbon holds for the active pane's folder until Imostra closes, unless kept
  for the folder.
- **The Home ribbon**: a button showing the active pane's level ("Similarity 85%"), its drop-down holding a slider
  from 0 to 100, a number box beside it (typed, or up and down by the arrows), the narrowing checks, Keep for this
  folder (and its subfolders), and Back to default. The button follows the active pane; a pane that groups nothing
  greys it. The drop-down opens and closes as every menu does (`menu.js`, the opener closes it). The ribbon has
  buttons only; the drop-down is Imostra's own panel, the frame changes it needs marked `// Imostra:`.
- **Live**: a pane that groups (a grouped pane, plan 03 3.15; `unique:`, plan 18; the Group pane, plan 17) groups
  again when the level or a check changes, in the background, from the comparisons kept (3.4), so sliding opens no
  files. Plan 03's scan dialog and plan 02's compare start from the level of their folder.

## 4. Open questions

None.

## 6. As built

### 6.1 Levels and rules

- `DupeLevel` (Same bytes, Same pixels, Same picture, Same shot, Similar, None); a group's level its loosest pair.
- The eight ways a picture lies are `Lie` (mirrored, then turned clockwise, as Magick.NET's Flop then Rotate). A
  pair's turn is the turn of the second file that matches the first. `Turn` was taken: the existing `Turn.cs` turns
  files.
- **Both ways** by construction: `Compare` puts the pair in one order (by path) before measuring, and gives the turn
  the other way round when asked the other way. Tested over every pair of made pictures.

### 6.2 Fingerprints

- One read per file: the bytes read once, hashed (xxHash3 128, `System.IO.Hashing`) and decoded from memory. So the
  byte hash is taken for every picture fingerprinted, not only for sizes that occur twice.
- A RAW is fingerprinted from its embedded preview, turned by its sidecar's orientation or its own, its size the
  RAW's; developed only when it has no preview. Developing every RAW would cost far more than its preview, and the
  preview is the camera's JPEG of the shot, which is what a RAW is compared by.
- The pixel hash is taken only when a pair needs it; the upright one is kept with the fingerprint, a turned one is
  not kept.
- With the fingerprint, what the quality score needs: the type, lossless or not, a JPEG's quality (Magick.NET's
  estimate from its quantization tables), a colour profile, and the time zone offset of the date taken (Windows'
  properties do not give it).
- Kept in the media store in a table `prints` (a blob with the engine's version first), dropped with the file's
  other data when it changes; in memory too. Read in parallel through the reading pools (one per drive or share),
  decoded at most one per core.

### 6.3 Comparing and the scale

- `DupeCompare.Compare` in the order of 3.4. Same shot is found before the hashes are measured, so a shot is a shot
  even when its pictures differ.
- Distances, measured on the test set and set between its levels (6.7): DCT hash 8, gradient hash 10 (Same picture
  measured at most 2 and 0, unrelated pictures at least 22 and 21); colour 3 (Same picture at most 0.9, grey and
  recoloured copies at least 7.3); lowest level 35% (Similar copies at least 37.5%, unrelated at most 30%).
- Not measured yet, first values in the code until the test set has such pictures: the aspect margin (0.02; no copy
  in the set changes the shape slightly), the distances for a JPEG developed later from a RAW (16 and 18; no such
  pair in the set), the default level (85%).

### 6.4 Grouping

- A shot's files are one unit, compared by its best picture that is not a RAW. Units close to each other by a byte
  hash, or by the DCT hash through a BK-tree searched with all eight turns within the level's range, are measured.
- No chaining: units in order of the quality score; one not close to a centre before it becomes a centre; every
  other goes to the closest centre and is a possible one of the others it is close to. A centre without members
  makes no group (and so carries no possible ones).
- Duplicate groups first; relatives among the duplicate groups' best pictures and the units left.

### 6.5 Per folder

- `DupeFolders`: a folder's level and checks, and its shots, kept in the central media store (table `folders`), each
  inherited by subfolders. A session level also holds for the folder's subfolders. A folder's shots without a choice
  of its own: a subfolder by one of the settings' names (`rawSubfolders`), a parallel tree by a base pair of the
  settings (`rawBases`, `pictures>raws`, `|` between pairs), else mixed.
- Settings > Media > Duplicates: the default level, the three checks, what remains of a shot. The subfolder names
  and base pairs are in the settings file only: the settings window has no text row.

### 6.6 The best of a group

- The quality score's rules in order, each giving the reason shown. An upscaled copy found by the ratio of 3.7 is
  ranked at the size of the copy it was made from. HEIC, WebP and other lossy pictures without a JPEG quality are
  compared by bits per pixel. A JPEG saved more than once is not told yet (Status: Double compression).
- Information merged per 3.9; the time zone offset as `Imostra.OffsetTaken`, from the copy that gives the date.
- The name patterns in `defaults\dupenames.json`: copy marks, copy marks only beside the name without them (`_1`),
  generated names.

### 6.7 The test set and tests

- `tools\dupe-set make <originals> <set>`: per original JPEG a folder with its copies (re-saved, scaled down and up,
  PNG, TIFF, WebP, stripped, changed, turned by the flag and in the pixels, mirrored, 16-bit, grey, cropped,
  recoloured, a chat copy, a reset date, a series around a copy). No HEIC copy: Magick.NET cannot write HEIC.
  `report <set> <truth.tsv>`: every row checked, the distances per expected level, the upscale ratios. It uses a
  media store of its own, never the user's.
- The truth table: `tests\Imostra.Tests\dupeset\truth.tsv`; `{o}` stands for each original's folder.
- Measured on 2026-12-10 on a set from six JPEGs of `D:\prive\_TestImg` (the top folder and `turntest`), by
  `dupe-set report`: Same picture DCT 0 - 2, gradient 0 - 0, colour 0.0 - 0.9; Similar colour 7.3 - 43.7, 37.5 - 89%;
  unrelated DCT 22 - 36, gradient 21 - 40, 0 - 30%; upscale ratio of the 2x copies 0.22 - 0.41, of genuine larger
  pictures 0.52 - 0.96. Every row as the truth table says.
- The report found what was then changed: the colour limit (12 let grey copies of pale old photos be Same picture),
  the running number of a series (`q95`, `q75`, `q50` were a series), the upscale check (an absolute measure
  flagged soft genuine pictures), a 70% crop (beyond what perceptual hashes see; the set's crop is 90%).
- `DupeEngineTests` (made pictures and made-up fingerprints: every rule of 3.13 without the test set),
  `DupeStoreTests` (kept fingerprints, level and shots per folder), `DupeSetTests` (the truth table; the set's folder
  in `IMOSTRA_DUPESET`, nothing checked without it).
