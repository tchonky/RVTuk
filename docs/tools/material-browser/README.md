# Material Browser

**What it is:** the office's materials at a glance. Press **Material Browser** on the RVTuk panel
in a project. Four tabs list the materials whose **Class** is `KK_Walls`, `KK_Floors`,
`KK_Ceilings` or `KK_General` (the list is `MaterialTabs.All` in
`src/RVTuk.Core/MaterialBrowser/MaterialRecord.cs`). A fifth tab, **Other**, lists every other
material, so it can be given its class here; it moves to its tab the next time the browser opens.

Each row shows, left to right:

- **Cut** and **Face**: the cut and surface foreground patterns, drawn from the pattern's own
  definition (a square shows about 15 mm of paper for a drafting pattern, 900 mm of model for a
  model one). Click one to choose another pattern and a colour. Cut lists drafting patterns only,
  as Revit does.
- The **name**, and under it a sample of the **line style Wall Finishes draws the material with**.
  Click it to choose another of the project's line styles.
- **Class** and every editable text parameter of the material, shared ones included: Description,
  Class, Comments, Keywords, Keynote, Mark, Manufacturer, Model first, the rest by name, four to a
  column.

Nothing changes until **OK**, which applies every edit as one undo step. **Cancel** drops them.
The name cannot be edited here: renaming a material would lose its line style choice.

**Line styles live in the library database.** The choice is kept by material name in the Family
Browser's `RVTuk.db` (table `MaterialLineStyle`, with the style's line pattern name and colour), so
every project draws a material the same way. Only whoever can write that database (its
maintainer) can choose; everybody else sees the choice and a note saying so. Wall Finishes reads
the table on every run: a material with an entry is drawn on that style, made with the stored
pattern and colour when the project lacks it; a material without one on `_DP-Mat <material>` as
before. Without a library folder on the PC, both fall back to `_DP-Mat <material>`.

**Not handled:** background patterns, line weight, renaming, a
workshared material borrowed by somebody else (OK then changes nothing and says why).

**Status:** built, Revit 2024–2027, **not yet checked in Revit**. Behind `RegisterMaterialBrowser` in
`src/RVTuk.Revit/Application.cs`, hidden in the installer for other computers.

**Entry point:** `src/RVTuk.Revit/MaterialBrowser/Commands/MaterialBrowserCommand.cs`.
