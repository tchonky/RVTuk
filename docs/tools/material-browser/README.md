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

The last tab, **Configuration**, chooses which parameters show and in what order (drag a row by its ⠿ grip, or Alt+↑/↓ on its box). It is kept per PC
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

Designed on the mock on 2026-12-10. The master materials live in the library database itself
(`RVTuk.db`, table `MaterialLibrary`, one JSON row per material, by name), Daniel's choice over a
library model: so a library material carries its class, cut and surface patterns and colours, and
its text parameters, **not** its render appearance, physical or thermal data. A pattern is kept by
name with its grids; a project that lacks it gets it made from them when a material using it is
saved (`MaterialLibrary` in Core, `Pattern` in the command).

- **While searching**, the library's materials that the project lacks are listed too, highlighted
  green, read-only, with **⬇**: the material is made in the project on OK.
- A project material that **differs** from the library's of the same name (class, patterns,
  colours, or a parameter both have) shows **⟲ Sync**: it takes the library's version, on OK.
  The maintainer also gets **⇧ Update**, which puts the project's version in the library at once.
- A project material the library **lacks** shows **⇪ Suggest this material** (orange): a new file
  in the library's `.Requests\Materials` folder, the same folder rules as the Family Browser's
  requests (everyone may add files, only the maintainer changes them; the maintainer's browser makes
  the folder). The maintainer gets **⇪ Add to library** instead, at once.
- The maintainer (whoever can write `RVTuk.db`) has a **Requests** tab after Other: each suggestion
  with **✕** (put aside, to `Done\`) and **✓** (into the library, then to `Done\`).

The buttons show their symbol only; the words are in the tooltip. Library actions happen at once and
are not undone by Cancel; everything that changes the project waits for OK. Materials match the
library by name, so a renamed one is a new material to the library.

**Line styles live in the library database.** The choice is kept by material name in the Family
Browser's `RVTuk.db` (table `MaterialLineStyle`, with the style's line pattern name and colour), so
every project draws a material the same way. Only whoever can write that database (its
maintainer) can choose; everybody else sees the choice and a note saying so. Wall Finishes reads
the table on every run: a material with an entry is drawn on that style, made with the stored
pattern and colour when the project lacks it; a material without one on `_DP-Mat <material>` as
before. Without a library folder on the PC, both fall back to `_DP-Mat <material>`.

**Not handled:** line weight, renaming, a
workshared material borrowed by somebody else (OK then changes nothing and says why).

**Status:** built, Revit 2024–2027, **not yet checked in Revit**. Behind `RegisterMaterialBrowser` in
`src/RVTuk.Revit/Application.cs`, on (in the installer for other computers too, since 2026-12-10).

**Entry point:** `src/RVTuk.Revit/MaterialBrowser/Commands/MaterialBrowserCommand.cs`.
