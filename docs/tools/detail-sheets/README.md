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
  Assembly Code + Model, and one Assembly Code in two categories.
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

Modal, three tabs. Edits to the model wait for OK; the office library changes at once, OK or Cancel.

- **My Model**: the items by the office assembly code tree (`KK_AssemblyCodes.txt`), every group folded,
  a shade per base category (A blue, E green, M yellow, W brown), filters All / Errors / No Model, search.
  Double-click a text to edit; right-click for Give / Change Model (suggested free Models or a typed one)
  and Make series. What was selected in Revit opens selected. **⌖ Pick** closes the window for one click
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

OK (`DetailPlan`) binds the parameters (new ones under Data, Daniel 2026-12-22; ones already bound stay
where they are), makes the schedules and rows, renames (a sole item changing Model keeps its row), deletes
emptied rows, writes Models and Descriptions, and points every placed instance at its row, as one undo step.
Nothing is written on opening (Daniel): the window says how many instances are out of step.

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

- PR 3: Sheets (create/link/track, number = the code, A4 portrait or A3 landscape; title blocks open).
- To check in Revit first: which of the twelve categories take a key schedule (one that doesn't is
  reported on OK and left out), keys on instances inside groups. A stacked wall is one item; its own
  walls are skipped.
