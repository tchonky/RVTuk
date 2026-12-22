# Detail Sheets

The model's windows, doors, railings, cabinets and metalwork **items** and the texts their detail
sheets list. Ribbon: Setup panel, "Listing 🦄" (`RegisterDetailSheets`; "Detail Sheets" in its slide-out until 2026-12-22). Revit 2024–2027.
**Not yet checked in Revit.**

Design: the HTML mock in the Claude project (`/mnt/project-files/detail-sheets/mock-v2.html`, settled
2026-12-22) and the spec "Detail Sheets v2" (Claude Docs).

## What an item is

- An **item** is the types of one Assembly Code + Model (type parameters), shown `A-WN 205`. Model is
  two or three digits. Categories: Windows, Doors, Railings, Casework, Specialty Equipment, Generic Models.
- A **series** (`A-WN 1XX`) is one text for a whole hundred (a ten for two-digit Models); its items
  differ only in size. An own item inside a series' hundred is an error, and so are two types with one
  Assembly Code + Model, and one Assembly Code in two categories.
- The rules live in `RVTuk.Core/DetailSheets/DetailRules.cs`, with tests.

## Where the texts live

- Description is Revit's own type Description, written on every type of the item.
- Series, Opening, Wing, Frame, Finishing, Color, Hardware, Glazing, Details and Remarks are **instance**
  shared parameters of the office file (group `.KKarc`), driven by **key schedules**: one per category,
  named `KK Details – <category>`, a key row per item or series named like it (`A-WN 1XX`). Its key
  parameter is `KK Detail` (or `KK Detail <category>` if Revit refuses one name for all six).
- Which row a type takes is worked out from its Assembly Code + Model every time; the instance's key is
  only output. Rows of other names are left alone.

## The window (PR 1)

Modal. My Model: the items by the office assembly code tree (`KK_AssemblyCodes.txt`), every group folded,
a shade per base category (A blue, E green, M yellow, W brown), filters All / Errors / No Model, search.
Double-click a text to edit; right-click for Give / Change Model (suggested free Models or a typed one)
and Make series. What was selected in Revit opens selected. OK (`DetailPlan`) binds the parameters,
makes the schedules and rows, renames (a sole item changing Model keeps its row), deletes emptied rows,
writes Models and Descriptions, and points every placed instance at its row, as one undo step. Nothing
is written on opening (Daniel): the window says how many instances are out of step.

## Next

- PR 2: Pick (closes the window for a pick, reopens), the office library (in `RVTukStandards.db`,
  maintainer edits, others suggest), Compare, Apply to item.
- PR 3: Sheets (create/link/track, number = the code, A4 portrait or A3 landscape; title blocks open).
- To check in Revit first: whether Railings take a key schedule, keys on instances inside groups.
