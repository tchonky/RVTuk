# Material Browser

**What it is:** the office's materials at a glance. Press **Material Browser** on the RVTuk panel
in a project. Four tabs list the materials whose **Class** is `KK_Walls`, `KK_Floors`,
`KK_Ceilings` or `KK_General` (the list is `MaterialTabs.All` in
`src/RVTuk.Core/MaterialBrowser/MaterialRecord.cs`). A fifth tab, **Other**, lists every other
material, so it can be given its class here; it moves to its tab the next time the browser opens.

The layout was settled with Daniel on an HTML mock (2026-12-10). Each row shows, left to right:

- **Cut** and **Face**: the cut and surface graphics, background then foreground, drawn from the
  patterns' own definitions (a square shows about 15 mm of paper for a drafting pattern, 900 mm of
  model for a model one). Click one to open the picker: the result top left, **Foreground** and
  **Background** buttons (each with its colour; click the chip to change it) choose which layer the
  list sets, and **Model**/**Drafting** choose the list. Model is greyed out for a cut and for a
  background, which take drafting patterns only.
- The **Mark** in bold, the **name** centred under it, and, for `KK_Walls` materials only, a
  sample of the **line style Wall Finishes draws the material with**. Click it for a list of the
  project's line styles drawn as they look.
- The parameters: **Description** on top, two columns wide, then the others in columns of three
  rows, filled top to bottom, one row each. Edited fields are outlined in orange. **Keynote** is
  never listed (Daniel, 2026-12-10): a material's keynote is shown by a keynote tag instead.
  Until then Comments took three rows and Keynote had a picker.

The last tab, **Configuration**, at the right end of the tab row, chooses which parameters show and in what order (drag a row by its ⠿ grip, or Alt+↑/↓ on its box). It is kept per PC
in the RVTuk config (`MaterialBrowserFields`), whether or not OK is pressed. Until then:
Description, Class, Comments, Keywords | Dimensions, Finishing, Color (the office's shared parameters, shown when the project has them) | Mark, Manufacturer, Model (`MaterialFieldLayout`
in `src/RVTuk.Core/MaterialBrowser/MaterialBrowserLayout.cs`).

Beside OK, a **search box**: every word typed must appear somewhere in the material, in any order,
so `plaster 15` finds the one named Plaster with 15 mm in its description. The pickers have one too.
**Duplicate material…** copies the selected row under a new name (Mark cleared); it is made on OK.

**Rows are read-only.** Right-click one and choose **Edit** to change it, name included: its
fields become boxes, its swatches and line open their pickers, and ✕ and ✓ on the
right cancel or keep that row's edits. **Duplicate…** is on the same menu.

Nothing changes in the project until **OK**, which applies every edit as one undo step. **Cancel**
drops them. A renamed `KK_Walls` material takes its line style choice to its new name.

## The office library

Designed on the mock on 2026-12-10. The master materials live in the library's own database
(`RVTukStandards.db`, the office standards file in `.DB`, beside the families' `RVTuk.db`; table `MaterialLibrary`, one JSON row per material, by name), Daniel's choice over a
library model: so a library material carries its class, cut and surface patterns and colours, and
its text parameters, **not** its render appearance, physical or thermal data. A pattern is kept by
name with its grids; a project that lacks it gets it made from them when a material using it is
saved (`MaterialLibrary` in Core, `Pattern` in the command).

- The library's materials that the project lacks are listed on their tabs too (searched like the
  rest), highlighted green, read-only, with **⬇**: the material is made in the project on OK. The
  **Office library** switch in the tab row, left of Configuration, hides them; kept per PC
  (`MaterialBrowserShowLibrary`, on by default; Daniel, 2026-12-14). Until then they showed only while searching.
- A project material that **differs** from the library's of the same name (class, patterns,
  colours, or a parameter both have) shows **⟲ Sync**: it takes the library's version, on OK.
  What differs is outlined green, parameter boxes and swatches, with the library's value in the
  tooltip (Daniel, 2026-12-15).
- Right-click (a menu with icons): a project material has **Edit**, **Duplicate…** and **Delete**
  (marked, deleted on OK; **Restore** takes it back). A library material has **Edit** (saved to the
  library on ✓, at once) and **Delete from the library…** (asked first, at once), for the library's
  maintainer only (Daniel, 2026-12-15).
  The maintainer also gets **⇧ Update**, which puts the project's version in the library at once.
- A project material the library **lacks** shows **⇪ Suggest this material** (orange): a new file
  in the library's `.Requests\Materials` folder, the same folder rules as the Family Browser's
  requests (everyone may add files, only the maintainer changes them; the maintainer's browser makes
  the folder). The maintainer gets **⇪ Add to library** instead, at once.
- The maintainer (whoever can write the `.DB` folder) has a **Requests** tab after Other: each suggestion
  with **✕** (put aside, to `Done\`) and **✓** (into the library, then to `Done\`).

The buttons show their symbol only; the words are in the tooltip. Library actions happen at once and
are not undone by Cancel; everything that changes the project waits for OK. Materials match the
library by name, so a renamed one is a new material to the library.

**Line styles live in the library database.** The choice is kept by material name in
`RVTukStandards.db` (table `MaterialLineStyle`, with the style's line pattern name and colour), so
every project draws a material the same way. Only whoever can write that database (its
maintainer) can choose; everybody else sees the choice and a note saying so. Wall Finishes reads
the table on every run: a material with an entry is drawn on that style, made with the stored
pattern and colour when the project lacks it; a material without one on `_DP-Mat <material>` as
before. Without a library folder on the PC, both fall back to `_DP-Mat <material>`.

**One standards file, apart from the families (Daniel, 2026-12-20).** It holds the materials, their patterns and line styles, and is to hold the system family types too. Until then both tables sat
in the Family Browser's `RVTuk.db`, so every material edit made Desktop Connector upload, and every
PC fetch again, the whole families file with its thumbnails. `StandardsDatabase.Resolve` (Core) picks
the file: `RVTukStandards.db` once it exists; otherwise, for the maintainer, it first copies both
tables out of `RVTuk.db` into a new one (written whole, then moved into place); for a view-only user
whose copy has not arrived yet, `RVTuk.db` as before. The tables stay in `RVTuk.db`, unchanged, for
add-ins built before the split; once every PC has the new add-in they can be dropped.

**Not handled:** line weight, renaming, a
workshared material borrowed by somebody else (OK then changes nothing and says why).

**Status:** built, Revit 2024–2027, **not yet checked in Revit**. Behind `RegisterMaterialBrowser` in
`src/RVTuk.Revit/Application.cs`, on (in the installer for other computers too, since 2026-12-10).

**Entry point:** `src/RVTuk.Revit/MaterialBrowser/Commands/MaterialBrowserCommand.cs`.

## Material Legend

The **Material Legend** button (Setup panel) lists the KK_ materials the model uses (every element's
materials, painted faces included), by class, each as `Mark - Name` with a tick (Ctrl or Shift selects
several; Tick selected, Untick selected, Space, or a click on one selected row's box switch them together), plus each class's title (drawn
in a box on top of every legend of that class; empty for none), blocks per legend, block width, square
size and scale.
**Update legends** wipes and redraws the legend views `4-TE_1WP – Walls`, `4-TE_1FP – Floors`,
`4-TE_1CS – Ceilings`, `4-TE_1GE – General` (Daniel's sheet codes, 2026-12-13; `4-TE_1WP – Walls 2`… when a class has more blocks than one legend holds; a legend no
longer needed is left empty, never deleted, since it may be on a sheet). Placed legends update on
every sheet at once. Hand edits inside these views are lost on the next update.

Each block, sized in sheet millimetres and drawn at the legend scale chosen (1:1 to start; a larger scale shows more of a pattern drawn to real size, while text stays sheet-sized): a frame of detail lines, a header
`טיפוס גמר:` with the Mark in bold, then a line per non-empty parameter (Description, Model,
Dimensions, Finishing, Color, Comments) as a bold label (`RVTuk Legend Bold`) and a value
(`RVTuk Legend`, wrapped) that all start one offset past the widest label. The text is made first,
measured after a regeneration, then moved into place, so the alignment does not depend on how Revit
anchors right-aligned text. A square sits centred beside the text: for KK_Walls a detail line in the
material's Wall Finishes line style (Daniel, 2026-12-13), otherwise a filled region of type
`RVTuk Legend – <material>`, whose patterns and colours are the material's surface (face) ones (cut ones
when it has no surface pattern; Daniel, 2026-12-13), refreshed on every update. The two text types are made at 2.5 mm the first time
and then left as the office sets them.

Revit lets an add-in copy a legend but not create one, so a project needs one legend (any) first; the
command says so. The ticks (as the materials left out, so new materials start ticked), titles, blocks per
legend (8), block width (120 mm), square size (22 mm) and scale (1:1) are kept in the project on Project
Information as one JSON text (`LegendSettings`, Extensible Storage `RVTukMaterialLegendSettings`), so a
new setting needs no new schema; the first release's ticks are read once.

Every text starts with a Right-to-Left Embedding (U+202B), so Hebrew mixed with Latin and numbers reads in the right order (Daniel, 2026-12-13).

**To check in Revit first:** a model
fill pattern on a filled region type.

**Entry point:** `src/RVTuk.Revit/MaterialBrowser/Commands/MaterialLegendCommand.cs`; drawing in
`MaterialLegend.cs`; the plan (classes, order, split) in `RVTuk.Core/MaterialBrowser/MaterialLegendPlan.cs`.
