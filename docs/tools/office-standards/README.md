# Office Standards

**What it is:** one window to compare, maintain and apply the office's standards in a project that
is under way. Press **Office Standards** in the Setup panel's slide-out, in a project. The design is
the design canvas Daniel approved on 2026-12-21 (https://claude.ai/artifact/WWoo5y5DA7mUdptJ6BLRi3)
and the report beside it in the Claude project (`system-families/reports/System family standards UI.md`).
Materials stay in the Material Browser; both keep the office's types in the same file,
`.DB\RVTukStandards.db` (`StandardsDatabase`).

**This first slice** covers six kinds, listed down the left: **Filled regions** (Annotation),
**Line styles**, **Line patterns**, **Drafting patterns** and **Model patterns** (Graphics), and
**Project parameters** (Project, added on 2026-12-22). Fill
patterns are two kinds because Revit keeps two lists, and one name can be in both. A fill pattern's
grids are written as a .pat file's lines, in millimetres, except that a dash of 0 (a .pat file's dot)
is refused: Revit draws nothing for it, so the maintainer writes a short dash instead.

**Project parameters** are compared by their GUID, data type, group (by the label Revit shows),
instance or type, and categories (in any order). They are the office's list of what a project binds,
separate from the Family Browser's parameter standard, which says what families carry; both take
their shared parameters from the office's shared parameter file in `Template`
(`SharedParameterFile.OfficePath`). **Get** adds the office's from that file, so only a shared one can
be got: Revit's API cannot make a plain project parameter. **Sync** moves the group and adds the
office's categories; it keeps a category the office's is not on and an instance/type binding that
differs, since Revit would lose those values, and says so. Sync goes through `ReInsert` (a group set
on the definition alone is dropped on save), counts the elements holding a value before and after,
and leaves the parameter as it was if any lost theirs; a parameter whose values can vary by group
instance is left for by hand, since `ReInsert` turns that off and Revit then makes the groups' copies
alike. A parameter whose GUID differs from the office's is another parameter of the same name, as is
a plain one whose data type differs: no Sync, only by hand (or Replace, when it comes). The same
shared parameter is never told apart by its data type's label, which each Revit language writes
its own way. "Uses" is whether any element or type holds a value: the first found ends the search.

**The rows.** Each kind lists this project's types beside the office library's, matched by name
(case and outer spaces ignored), each in one of four states, as in the Material Browser:

- **Same**: nothing to do.
- **Differs**: **⟲ Sync** takes the office's values, on OK. *Differs or missing*, at the top of the
  left list, gathers every type that differs or that the office lacks; **⟲ Sync all** marks every
  differing type listed. Nothing in these kinds resizes text or symbols, so Sync all leaves nothing
  out yet; when the annotation kinds come, it must skip text size, font, arrowheads and a spot's base.
- **Only in this project**: **⇪ Suggest** leaves it for the library's maintainer (a file in
  `.Requests\Standards`); the row then shows *Suggested*. The maintainer sees **⇪ Add** instead,
  which adds it at once.
- **Only in the office library**: **⬇ Get** brings it in, on OK. The *Office library* switch hides
  these rows.

Types only in this project that nothing uses, and leftovers of an imported drawing (`IMPORT-…`), are
hidden and left out of the counts until **Show unused** is on. "Uses" is counted roughly: what draws
with a line pattern is every object and line style, with a fill pattern materials and filled region
types, with a line style its lines, with a filled region type its regions. A pattern used only by a
view's overrides or a filter counts as unused.

**OK** applies every Sync and Get as one undo step, patterns first, each in a sub-transaction: one
that Revit refuses is left out with its reason, and the rest go in. In a workshared model a type
another user owns, as far as Revit knew at the last sync, is left out the same way; one borrowed since
makes Revit undo the whole OK, and the window says so. A pattern a type draws with comes along only when the project lacks it; a pattern
the project has with other values is never changed behind its own row's back. **Cancel** changes
nothing in the project.

**The detail** of the selected type: previews (drawn from the pattern definitions; Revit draws none
a plug-in can ask for), every field side by side with the differences in orange, and *Draws with*:
the patterns it needs, and what becomes of each.

**The maintainer** (whoever can write the standards file, `LibraryCache.CanWrite`, as for the
Material Browser) changes the library at once, not on OK:

- **⇪ Add all from this project…** ticks every type only in this project that is listed; untick
  what the office should not have, then add the rest in one go. It is how the library is first filled,
  from the office template (turn on Show unused there: a template's types are mostly unused).
- **⇧ Update the office's from this project** on a differing type.
- **✎ Edit the office's**: its values and its name, with a note that is required. Save builds the
  type in the open project under its name (another, when the project has that name already) and
  rolls that back, so a type or a name Revit refuses is never saved. **Delete from the office library…** is there too, refused while a type draws with it.
- **A new name keeps the old ones** (`FormerNames`): a project still using an old name matches it,
  shows Differs, and Sync renames it. Revit cannot rename a line style, so a renamed office line
  style keeps the project's name. The library's types that drew with a renamed pattern follow it.
- **Requests (n)**: the suggestions waiting, each against the office's current type. **Add** or
  **Update the office's to match** takes it (what it draws with comes along only if the library still
  lacks it); **Decline** needs a reason, kept in the suggestion's file in `Done`.

**Not built yet**, in the order agreed on 2026-12-21: the annotation kinds (arrowheads, text,
dimensions, spot elevations, section and callout tags, viewport types), with **Replace**, which moves
a project duplicate's uses onto the office's type; object styles; then
walls, floors, roofs and ceilings, curtain kinds, stairs, railings, ramps, sweeps and topo. Later: a
Projects tab with each model's counts, a mark for a deliberate difference, and *My suggestions* (the
person who suggested something sees the answer only in the file today). The Line Weights table
cannot be reached through the Revit API (2027 included), so it stays in the office template.

**Not yet checked in Revit.** It compiles for 2024 to 2027; Core's tests pass and so do the
window's logic tests (`tests/RVTuk.UI.Tests/OfficeStandards`). To check first: a fill pattern's
Sync, by the same name and by a former one; a filled region type's Get; Sync in a workshared
model whose standards someone else owns; and a project parameter's Sync that adds a category, which
must keep the values already filled in, and its Get from the office's shared parameter file.

**Entry point:** `src/RVTuk.Revit/OfficeStandards/Commands/OfficeStandardsCommand.cs`; reading and
writing the project is `ProjectStandards.cs` beside it, the kinds and the library
`src/RVTuk.Core/OfficeStandards/`, the window `src/RVTuk.UI/OfficeStandards/`. A new kind made of
parameters is an entry in `StandardKind`, plus its reader and writer in `ProjectStandards`. Behind
`RegisterOfficeStandards` in `Application.cs`.
