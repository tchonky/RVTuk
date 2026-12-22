# Detail Sheets

The model's windows, doors, railings, cabinets and metalwork **items** and the texts their detail
sheets list. Ribbon: Setup panel, "Listing 🦄" (`RegisterDetailSheets`; "Detail Sheets" in its slide-out until 2026-12-22). Revit 2024–2027.
**Not yet checked in Revit.**

Design: the HTML mock in the Claude project (`/mnt/project-files/detail-sheets/mock-v2.html`, settled
2026-12-22) and the spec "Detail Sheets v2" (Claude Docs).

## What an item is

- An **item** is the types of one Assembly Code + Model (type parameters), shown `A-WN 205`. Model is
  two or three digits. Categories: Windows, Doors, Railings, Casework, Specialty Equipment, Generic Models,
  and since 2026-12-22 (Daniel) Fire Alarm Devices, Furniture, Plumbing Equipment, Plumbing Fixtures,
  Structural Framing and Walls: the categories the office binds the texts to.
- A **series** (`A-WN 1XX`) is one text for a whole hundred (a ten for two-digit Models); its items
  differ only in size. An own item inside a series' hundred is an error, and so are two types with one
  Assembly Code + Model.
- An Assembly Code may be used in several categories (Daniel, 2026-12-23: cabinets as Casework and as
  Furniture), each in its own key schedule. A code is still one item whatever its category, so free Models
  count every category's, and a series is one category's: a Model in another category's series' hundred is
  refused, and Make series refuses a hundred that holds another category's items.
- The rules live in `RVTuk.Core/DetailSheets/DetailRules.cs`, with tests.

## Where the texts live

- Description is Revit's own type Description, written on every type of the item.
- Series, Opening, Wing, Frame, Finishing, Color, Hardware, Glazing, Details and Remarks are **instance**
  shared parameters of the office file (group `.KKarc`), driven by **key schedules**: one per category,
  named `KK Details – <category>`, a key row per item or series named like it (`A-WN 1XX`). Its key
  parameter is `KK Detail` (or `KK Detail <category>` if Revit refuses one name for every category).
- Which row a type takes is worked out from its Assembly Code + Model every time; the instance's key is
  only output. Rows of other names are left alone.

## The window

Modal, four tabs. Edits to the model wait for OK; the office library changes at once, OK or Cancel.

- **My Model**: the items by the office assembly code tree (`KK_AssemblyCodes.txt`), every group folded,
  a shade per base category (A blue, E green, M yellow, W brown), filters All / Errors / No Model / No sheet,
  search, and each item's sheet. Double-click a text to edit (Ctrl+Enter or Shift+Enter starts a new line, as in Revit; Daniel,
  2026-12-23; Ctrl and Shift are read from Windows, since WPF's `Keyboard.Modifiers` let a Ctrl+Enter through as Shift+Enter in Revit; the line break is `\r\n`, not yet checked in Revit's tags and schedules); right-click for Give / Change Model (suggested
  free Models or a typed one), Make series, Create sheet and Link to sheet. What was selected in Revit opens selected. **⌖ Pick** closes the window for one click
  on a placed item, then the command opens it again where it was, on the same unsaved edits, with that
  item's row selected (Esc, a view Revit can't pick in, or a type with no Assembly Code bring it back as
  it was). A WPF modal can't hide and come back inside one `ShowDialog`, hence the close and reopen.
- **Compare**: the model's items, and the types with no Model, on the left; the office library's texts for
  the item's Assembly Code on the right, each with how many fields differ; the two side by side in the
  middle. ← copies one field, ← Copy all every field; ⇪ Suggest (+ Add to the library for the maintainer)
  sends the item's text. The chosen item stays listed whatever the search. Nothing stays linked: a copied
  text is the item's own.
- **Library**: the office library's texts by Assembly Code, searchable. **Apply to item…** copies the
  selected text into one of this model's items of its code, each listed with the fields that differ and,
  when Description is one, how many types it rewrites.
- **Sheets**: every detail sheet as OK will leave it: its item, the item's types, how many are placed, and
  what to look at (nothing placed; not linked, its item gone; numbered by hand). **OK and open sheet** applies
  the edits as OK does, then opens the sheet in Revit.

OK (`DetailPlan`) binds the parameters (new ones under Data, Daniel 2026-12-22; ones already bound stay
where they are), makes the schedules and rows, renames (a sole item changing Model keeps its row), deletes
emptied rows, writes Models and Descriptions, points every placed instance at its row, and makes, tags and
renumbers the sheets, as one undo step. Nothing is written on opening (Daniel): the window says how many
instances are out of step.

## Sheets

v1 makes, links and tracks the sheets; the texts' table is drawn on them in v2.

- One item or series, one sheet, **numbered by its code** (`A-WN 1XX`; no prefix for now, Daniel). A sheet
  is an item's by a tag (`DetailSheetStore`: the key row's UniqueId, Extensible Storage on the sheet), so
  renumbering or renaming it in Revit keeps the link, and so does renaming the row.
- **Create sheet** (right-click on My Model): its name starts as the item's Description, without the
  characters Revit refuses in a name; its title block is one of the project's, starting on the newest detail
  sheet's (Daniel chose this on 2026-12-23: no A4/A3 choice, the title block sets the size). Several items of
  one hundred become the series first, with Make series' choice of text, then get its one sheet (Daniel).
- **Link to sheet**: one of the model's sheets that is no item's; it takes the item's code on OK.
- A sheet takes its item's code when it is made or linked, or when the item's code changes here (Change
  Model on a sole item; a series made of items, which keeps the sheet of the row it grows from, else the
  first sheet of the rows that go). Never otherwise: a number changed by hand in Revit stays, shown as
  "numbered by hand" (Fable's advice, 2026-12-23).
- Refused before OK: a second sheet for an item, a sheet for an item inside a series' hundred, and a number
  another sheet will have once OK is done (`DetailPlan.Holder`, so two items can trade codes). A renumber that
  Change Model or Make series plans onto a taken number is shown as such (Sheet column, Sheets tab). Several
  items picked for Create sheet become a series only once the sheet's dialog says OK; a sheet that Make series
  or Change Model leaves with no item is named in a message (Fable's review, 2026-12-23).
- On OK, a sheet Revit refuses (a placeholder has its number) is listed and keeps its number. Renumbering passes
  through a temporary number, `RVTuk tmp <id>`, as the rows' renames now do too (`~` is one of the characters
  Revit refuses in a name); a sheet that can't have its old number back says which it kept.
- In a workshared model, OK first looks at the key rows it renames or deletes, the types it gives a Model and the
  schedules it adds rows to: when a colleague is editing one (by Revit's local copy of who borrowed what), changing
  the rest would part an item from its row, so the window comes back with its edits kept and says who. A text, a
  Description, an instance or a sheet a colleague is editing is listed and left alone, so it no longer undoes the
  whole OK. When Revit undoes it anyway at Commit (a borrow since the last sync, an element changed in the central
  model), the window says nothing was written. A code in two categories (two key rows of one name) is an error.
- A copied sheet carries the tag: on reading, the one numbered as the item wins, else the oldest, and the
  rest show as not linked. A tag whose row is gone (deleted, and made again by the window) takes the item
  numbered as the sheet, and is written again on OK.
- **No sheet** is a filter of its own, not an error, so a project that has not started on sheets is not
  all orange (Fable; the mock counted it with the errors).

## The office library

`DetailLibrary` (Core): table `DetailText` in `RVTukStandards.db` (`StandardsDatabase.Resolve`), one JSON
row a text: an Assembly Code, a name and the eleven fields, never a Model, since Models are each project's
(Daniel). Several texts may share a code; a name is unique within its code. The maintainer (whoever can
write the file, `LibraryCache.CanWrite`) adds, edits and deletes through a dialog, and answers suggestions:
Add, after correcting them, or Decline with a reason. Everybody else suggests: one file a suggestion in
`DB\Requests\Details`, a folder only the maintainer's first open makes (Desktop Connector would not upload a
view-only user's), moved to `Done` once answered, a declined one with the reason written into it. A missing
file or table reads as an empty library, a half-synced request file is skipped.

Not as in the mock: the maintainer edits a text in a dialog, not in the table, and the Library and Compare
lists are flat under their code headings, with no folding.

## Next

- v2: the texts' table drawn on each sheet (A4 portrait full width, A3 landscape half width, read from the
  title block's size), drawings from an office .rvt, curtain walls.
- To check in Revit first: which of the twelve categories take a key schedule (one that doesn't is
  reported on OK and left out), keys on instances inside groups, and that a sheet's tag survives Sync with
  Central and a copy of the sheet. A stacked wall is one item; its own walls are skipped.
