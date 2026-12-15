# Family Browser: standard parameters — design

Date: 2026-11-29. Status: superseded on 2026-12-13 by the office parameter standard (design.md §5a,
PR #32): a check for everyone, per-category rules, a Standards page instead of a window.

## Why

Daniel wants the office's library families standardized with a few basic parameters
(`_Version`, `_Height`, `_Width`, maybe more), all in the same Properties group inside each
family. Values stay empty for now. Later, a table that fills every family's values at once
would build on this.

## What the library looks like today (index of 2026-11-25, 99 families)

- The parameters already exist as office shared parameters, with one ID each, in
  `Project Files\.Template\Shared Parameters-2025.txt` (304 parameters, group "Basic" among
  others): `_Version` 7622332f-…, `_Height` 6b6c08e2-…, `_Width` 56ae50b6-…, `_Length` ae43277b-….
- They are inconsistent across families:
  - `_Version` is in only 6 families, under Sub-Division (4) or Constraints (2).
  - `_Width` is usually under Dimensions, sometimes under Constraints or Other.
  - `_Height` is a type parameter in 18 families and an instance parameter in 13; `_Width`
    is split the same way.
- File years: 87 families saved in Revit 2024, 11 in 2023, 1 unknown (year 0).

## Goals

- From the Family Browser, the maintainer standardizes a batch of library families in one run.
- For each chosen parameter, every family in the batch ends up with it, in the chosen group.
- A report at the end says, per family, what changed and what was left alone and why.
- The chosen list is kept, so the next run (and the later values table) reuses it.

## Non-goals

- Setting values (they stay empty, or keep what they have).
- Changing families loaded in a project (library files only).
- Linking `_Width`/`_Height` to the family's own size with formulas.
- Removing parameters, or renaming them.

## Anti-goals (a failure even if it "works")

- **Changing an existing parameter's type/instance setting.** Agreed with Daniel: never. A
  family whose types set the height would break.
- **Replacing a parameter** (`FamilyManager.ReplaceParameter`) — never; a clash is reported.
- **Saving a family into a Revit year newer than the library's year** (see the run, step 1).
  The office's Revit 2024 could no longer open it. Upgrading older files *up to* the library's
  year is allowed.
- Leaving the index stale, so the browser shows old groups or the next scan reopens everything.
- Losing a family's custom thumbnail. (It lives in the DB's `CustomThumbnail` table, which
  re-indexing does not touch, so the run needs nothing extra for it; see step 6.)
- Filling the library folder with Revit's backup copies (`Desk.0001.rfa`).

## The rules, in plain words

For each family in the batch and each parameter on the list:

| The family has… | The tool |
|---|---|
| nothing of that name | **adds** it from the office file, as type or instance as the list says, in the chosen group |
| the same shared parameter (same ID), in another group | **moves** it to the chosen group; type/instance stays as it is |
| the same shared parameter, already in the chosen group | leaves it |
| the same shared parameter, but type where the list says instance (or the reverse) | still moves it to the group; **reports** the difference, never changes it |
| a parameter of that name that is not that shared parameter (a family parameter, or another ID) | **leaves it alone** and reports the clash |

A family is saved only if something changed in it.

## Approaches

1. **A Standardize action in the Family Browser, list kept with the library (chosen).**
   The maintainer picks parameters from the office shared parameter file, with a group and
   type/instance for each; the run covers the families the search currently shows.
2. A list built into RVTuk (like the Rishui Zamin parameters). Rejected: the office file
   already holds these parameters and their IDs, and a built-in list would drift from it;
   changing it would need an RVTuk release.
3. A separate ribbon tool. Rejected: Daniel wants it from the Family Browser, where the batch
   is already chosen by the search.

## Design

### Entry point

- A **Standardize…** button in the Family Browser, shown only when the library is writable
  (`IsReadOnlyLibrary == false`, the same rule as Scan). *Placement in the footer next to
  Settings: my call.*
- The batch is **every library family the list currently shows** (search text, chips,
  categories, ⭐). Model-only rows (not in the library) are left out.

### The list (window, first part)

- **Shared parameter file:** a path, browsable, defaulting to
  `<library>\.Template\Shared Parameters-2025.txt` when that exists.
- **Parameters:** add rows by picking from the file's parameters (grouped as in the file, with
  a search box). Each row: name (and its data type, read from the file), **Group** (a drop-down
  of Revit's parameter groups), **Type / Instance** (used only when the parameter is added).
- The list and the file path are saved **in the library database** (`RVTuk.db`), so the
  standard belongs to the library, every maintainer sees the same one, and the later values
  table can use it. *Storage in the DB, as a new table: my call.* Rows store the shared
  parameter's ID, its name (for display), the group's type id, instance yes/no, and order.
- Opening the window again shows the saved list.

### Preview (window, second part, before anything is saved)

Computed from the index alone (it already stores each family's parameters with ID, group,
type/instance and kind), so it is instant:

- How many families would get each parameter added, how many would have one moved, how many
  show a type/instance difference or a clash.
- How many families will be **upgraded** from an older Revit year, and how many **skipped and
  why**: saved for a newer Revit, year unknown, or not yet scanned.
- Then **Run** (with a confirmation: "Save N library families?") or Close.

*Preview from the index: my call.* The run itself re-checks each real file, so a stale index
cannot cause a wrong change, only a preview that differs a little from the result.

### The run

One family at a time on Revit's main thread, through an external event, modelled on
`IndexingExternalEventHandler` (gate, timeout, a progress line, a Cancel button that stops
after the current family). For each family:

1. **Year check.** The run is allowed only in the **library's Revit year**: the year most
   library families are saved in, by the index (today 2024: 87 of 99). From another Revit
   year, Standardize says which year to run it from. Files saved for an **older** year are
   upgraded to it (Daniel, 2026-11-29: the 11 families saved in 2023 may be upgraded);
   files saved for a **newer** year, or of unknown year (year 0), are skipped and reported.
   *Deriving the library's year from the index: Claude's call*. It keeps a run from Revit
   2027 from upgrading every 2024 family, without a setting to maintain.
2. Open it with `Application.OpenDocumentFile`, as the extractor does.
3. In one transaction, apply the rules above:
   - add: `FamilyManager.AddParameter(ExternalDefinition, ForgeTypeId group, bool isInstance)`;
   - move: `InternalDefinition.SetGroupTypeId(ForgeTypeId)` on the existing parameter's
     definition. Both exist in the 2024, 2025, 2026 and 2027 API packages (checked in the
     Nice3point XML docs); whether `SetGroupTypeId` works on a shared parameter in a family
     document is **to be checked in Revit 2024 first**, before building the rest. The plan's
     first task is that check, done by Daniel in Revit. *If it does not work, the work stops
     there and comes back to Daniel*: the only other way to move a parameter (remove and add
     it again) is ruled out, so the tool would shrink to adding parameters only, and whether
     that is still worth building is his call.
   - the shared parameter file is swapped in and restored afterwards, as
     `UsageKeyScheduleBuilder` does with `SharedParametersFilename`.
4. If anything changed, save over the file, then delete the backup copy Revit writes next to
   it (`<name>.0001.rfa`, and so on), only if it was not there before the save.
5. Close the document.
6. **Custom thumbnail: nothing to do.** The browser shows it from the DB's `CustomThumbnail`
   table, which step 7 does not touch. The run does not call `ThumbnailWriter` and does not
   touch `OleSynced`: that writer only fills a legacy stream, and an open backlog item
   ("Decide: keep or delete 'write this thumbnail into the .rfa'") may delete it.
7. **Index:** re-read the family with `FamilyMetadataExtractor` and store it with
   `UpdateFamilyMetadata`, passing the file's new size and date, so the browser shows the new
   groups and the next scan does not reopen it.

A family that fails (locked, unreadable, a transaction error) is rolled back, not saved, and
reported; the run goes on.

### Report

At the end, a list per family: added, moved, left alone (type/instance differs, clash),
skipped (year, failed), with the reason. Copyable as text. *Also written to
`%LOCALAPPDATA%\RVTuk\` as a log: my call.*

### Effects to know

- Every saved family shows **↑ Update** in projects where it was loaded with RVTuk's load
  stamp (its file changed). Correct, and expected. Families loaded before the stamp, with no
  `_Version` value, keep showing **?**.
- On ACC, Desktop Connector uploads each saved file as a new version; ACC keeps the previous
  versions, which is the way back if a run goes wrong.

## Constraints

- Revit 2024–2027 (RVTuk.Revit). The API calls are in RVTuk.Revit; the list, rules and preview
  logic live in RVTuk.Core (testable without Revit); the window in RVTuk.UI, as for the rest
  of the Family Browser.
- Work on the `family-browser` branch.
- Shared parameter file: read through Revit's API (in the run) and parsed as text in Core
  (for the window and preview), since UI and Core cannot call Revit. The text format is
  Revit's tab-separated `*META/*GROUP/*PARAM` file, UTF-16 or UTF-8.

## Decided with Daniel

- Existing parameters never change type/instance (2026-11-29).
- Families saved for an older Revit year (the 11 from 2023) are upgraded (2026-11-29); Revit
  2023 can no longer open them afterwards.

## Smaller calls already made (Claude's)

- The index stores a parameter's group as a display label, the list stores the group's type
  id; the preview maps between them through the group list the Revit side passes in.
- The shared parameter file's path is stored relative to the library folder when it is inside
  it (the Desktop Connector path contains the user's profile), absolute otherwise.
- A family holding the same shared parameter (same ID) under another name: reported, left alone.
- A family already open in this Revit session: skipped and reported.

## Left to the builder

- Exact layout of the window; how the group drop-down gets Revit's group list (the UI cannot
  call Revit, so the Revit side passes it in).
- Table and column names, and the DB migration.
- How the report looks.
