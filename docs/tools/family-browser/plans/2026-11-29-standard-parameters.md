# Standard Parameters Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A maintainer-only **Standardize…** action in the Family Browser that adds the office's shared parameters to the families the search shows and moves existing ones into the chosen group, saving each changed `.rfa` and re-indexing it.

**Architecture:** The rules (what to do per family and parameter), the library-year rule, the preview, the shared-parameter-file reader, the backup-file finder and the report live in `RVTuk.Core` and are unit-tested. `RVTuk.UI` gets a `StandardizeWindow` + view model that talks to Revit only through a `StandardizeHost` of plain delegates. `RVTuk.Revit` gets one external-event handler that opens, changes, saves and closes one family per call, applying the same Core rules to the real file.

**Tech Stack:** C#, Revit API 2024–2027 (Nice3point packages), WPF, Microsoft.Data.Sqlite, xunit.

**Spec:** `docs/tools/family-browser/specs/2026-11-29-standard-parameters-design.md`

## Global Constraints

- Branch `family-browser`, in `D:\Coding\RVTuk`, no worktrees. Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Never change an existing parameter's type/instance; never call `FamilyManager.ReplaceParameter`; never remove a parameter.
- Save only in the library's Revit year: files saved for an older year are upgraded to it, newer or unknown (0) are skipped and reported.
- Values are not set.
- Revit API calls only in `RVTuk.Revit`, on Revit's main thread through an `ExternalEvent`; Core has no Revit or WPF types; UI has no Revit types.
- Namespace = root namespace + folder path. New Core code goes in `src/RVTuk.Core/FamilyBrowser/Standardize/` (namespace `RVTuk.Core.FamilyBrowser.Standardize`).
- `.\build\Test-All.ps1` passes before every commit that touches code.

## Review Focus

1. **The shared parameter file is missing, moved or unreadable**: the window says so in one line and Run is disabled. Test in Task 5.
2. **A family is open in this Revit session, read-only on disk, or fails mid-change**: that family is reported (skipped/failed, with the reason), nothing of it is saved, the run continues with the next. Tests in Tasks 2 (`StandardizeOutcome`) and 5 (run loop continues).
3. **A parameter on the list is no longer in the shared parameter file**: left alone in every family with "not in the shared parameter file", the rest of the list still applies. Test in Task 1.
4. **Standardize opened from a Revit year other than the library's year, or on a batch with no library families**: Run disabled with the reason ("Run this from Revit 2024", "No library families in the list"). Test in Task 5.
5. **Family names mixing Hebrew and Latin** in the report: each line is `<file name> — <actions>` with the name first, the report box is `FlowDirection="LeftToRight"`, so names don't reorder the actions. Test in Task 3 with a Hebrew+Latin file name.

---

### Task 0: Revit check of every Revit-only assumption (Daniel, in Revit 2024)

Throwaway, **never committed**. **Execution stops after this task until Daniel reports the result.** It decides whether the rest goes ahead (spec, "The run", step 3) and how Task 4 saves.

**Files:**
- Modify (temporarily): `src/RVTuk.Revit/Application.cs` — one extra button "Probe Std" on the RVTuk panel.
- Create (temporarily): `src/RVTuk.Revit/FamilyBrowser/Commands/ProbeStandardizeCommand.cs`

- [ ] **Step 1:** Write `ProbeStandardizeCommand : IExternalCommand` (`[Transaction(TransactionMode.Manual)]`). It asks for an `.rfa` (OpenFileDialog) and, writing every step's result into one text, then shows it in a TaskDialog and copies it to the clipboard:
  1. the folder's file list before; `BasicFileInfo.Extract(path).Format`;
  2. `app.Application.OpenDocumentFile(path)` (the family is not open on screen);
  3. each shared parameter's name, GUID, `GetGroupTypeId().TypeId` and `IsInstance` (shows whether TypeIds carry a `-x.y.z` version part);
  4. in one transaction: `((InternalDefinition)fp.Definition).SetGroupTypeId(GroupTypeId.IdentityData)` on the first shared parameter; and, with `SharedParametersFilename` swapped to `<library>\.Template\Shared Parameters-2025.txt` (restored after), `AddParameter(<_Version definition>, GroupTypeId.IdentityData, false)` if `_Version` is missing (else add `_Length` if missing);
  5. `doc.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true })`; if that throws, the message, then try `doc.Save()`; `doc.Close(false)`;
  6. the folder's file list after (which backup files appeared).
- [ ] **Step 2:** Build `dotnet build RVTuk.sln -c Release2024`, then ask Daniel to deploy `.\Deploy.ps1 2024` (elevated) from `family-browser`.
- [ ] **Step 3:** Daniel copies one **2024** and one **2023** library family to a scratch folder, runs Probe Std on each, pastes the two texts back, and opens both copies in the Family Editor: the moved parameter is under Identity Data, the added one exists, type/instance unchanged.
- [ ] **Step 4:** Revert both files (`git checkout -- src/RVTuk.Revit/Application.cs`, delete the probe). Then:
  - **Group move failed:** stop and report to Daniel (the tool would shrink to adding only; his call).
  - **TypeIds carry a version part** (e.g. `…group:dimensions-1.0.0`): in Task 1 compare group ids without the trailing `-<digits>.<digits>.<digits>` (`StandardizePlanner.SameGroup(string?, string?)`) and add the test `Group_DiffersOnlyByVersion_IsAlreadyFine`; otherwise a list edited from another Revit year would re-save every family on every run.
  - **`SaveAs` failed on the upgraded 2023 copy but `Save()` worked:** Task 4 step 7 uses `Save()` for upgraded files.
  - Record the texts' findings in Task 4's commit message body.

---

### Task 1: Core rules — what to do per family and parameter

**Files:**
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/StandardParameter.cs`
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/StandardizePlanner.cs`
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/LibraryYear.cs`
- Test: `tests/RVTuk.Core.Tests/FamilyBrowser/Standardize/StandardizePlannerTests.cs`, `.../LibraryYearTests.cs`

**Interfaces — Produces:**
```csharp
public sealed class StandardParameter {            // one row of the saved list
    public string Guid { get; set; } = "";          // "D" format, lower case
    public string Name { get; set; } = "";
    public string DataType { get; set; } = "";      // from the file, display only
    public string GroupTypeId { get; set; } = "";   // ForgeTypeId.TypeId, e.g. "autodesk.parameter.group:identityData-1.0.0"
    public bool IsInstance { get; set; }            // used only when the parameter is added
}
public sealed record ExistingParameter(string Name, string? Guid, string? GroupTypeId, bool IsInstance);
public enum ParameterAction { Add, Move, AlreadyFine, LeftAlone }
public sealed record ParameterStep(StandardParameter Standard, ParameterAction Action, string? Note);
public static class StandardizePlanner {
    // availableGuids: GUIDs present in the shared parameter file (null = don't check).
    public static IReadOnlyList<ParameterStep> Plan(IReadOnlyList<StandardParameter> list,
        IReadOnlyList<ExistingParameter> existing, ISet<string>? availableGuids);
}
public enum YearDecision { Save, Upgrade, SkipNewer, SkipUnknown }
public static class LibraryYear {
    public static int From(IEnumerable<int> fileYears);   // most common non-zero year; tie → lower; none → 0
    public static YearDecision Decide(int fileYear, int libraryYear);
}
```

- [ ] **Step 1: Write the failing tests** (`StandardizePlannerTests`), one fact each, GUIDs compared case-insensitively:
  - `Missing_IsAdded`: list `_Version` (type), existing empty → `Add`, note null.
  - `SameGuid_OtherGroup_IsMoved`: existing `_Version`, same GUID, group `…subDivision…` → `Move`.
  - `SameGuid_SameGroup_IsAlreadyFine` → `AlreadyFine`.
  - `SameGuid_InstanceWhereListSaysType_StillMoved_WithNote`: → `Move`, note `"instance here, the list says type; left as it is"`; same group → `AlreadyFine` with that note.
  - `SameName_NotShared_IsLeftAlone`: existing `_Width` Guid null → `LeftAlone`, note `"a family parameter of that name exists"`.
  - `SameName_OtherGuid_IsLeftAlone`: → `LeftAlone`, note `"another shared parameter of that name exists"`.
  - `SameGuid_OtherName_IsLeftAlone`: → `LeftAlone`, note `"present as \"Width_old\""`.
  - `NotInSharedFile_IsLeftAlone`: availableGuids lacks it → `LeftAlone`, note `"not in the shared parameter file"`; other list rows still planned (Review Focus 3).
  - `Steps_FollowListOrder`.
  - `LibraryYearTests`: `From([2024×87, 2023×11, 0])` = 2024; `From([2023,2024])` = 2023; `From([0])` = 0; `Decide(2024,2024)` = Save; `Decide(2023,2024)` = Upgrade; `Decide(2025,2024)` = SkipNewer; `Decide(0,2024)` = SkipUnknown.
- [ ] **Step 2: Run** `dotnet test tests\RVTuk.Core.Tests\RVTuk.Core.Tests.csproj -c Release2025 --filter FullyQualifiedName~Standardize` → FAIL (types not defined).
- [ ] **Step 3: Implement.** Planner order per list row: not in file → LeftAlone; find existing by GUID → name differs → LeftAlone, else Move/AlreadyFine by group (+ type/instance note); else find by name (ordinal ignore-case) → LeftAlone with the clash note; else Add.
- [ ] **Step 4: Run** the same filter → PASS.
- [ ] **Step 5: Commit** `feat(family-browser): rules for standardizing a family's parameters`.

---

### Task 2: Core — shared parameter file, backups, saved list in the DB

**Files:**
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/SharedParameterFile.cs`
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/RevitBackups.cs`
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/StandardizeResult.cs`
- Modify: `src/RVTuk.Core/FamilyBrowser/Database/IndexRepository.cs` (`SchemaTables`: two tables)
- Modify: `src/RVTuk.Core/FamilyBrowser/Database/BrowserRepository.cs` (list read/write, parameters for all families)
- Test: `tests/RVTuk.Core.Tests/FamilyBrowser/Standardize/SharedParameterFileTests.cs`, `RevitBackupsTests.cs`, `tests/RVTuk.Core.Tests/FamilyBrowser/StandardParametersRepositoryTests.cs`

**Interfaces — Produces:**
```csharp
public sealed record SharedParameterDefinition(string Guid, string Name, string DataType, string GroupName);
public static class SharedParameterFile {
    // Revit's tab-separated *META/*GROUP/*PARAM text, UTF-16 or UTF-8 (detect BOM). Columns
    // located by the *PARAM header line, not by position. Throws IOException with a plain message
    // when the file is missing or has no *PARAM header.
    public static IReadOnlyList<SharedParameterDefinition> Read(string path);
}
public static class RevitBackups {
    // "<stem>.NNNN.rfa" next to rfaPath (NNNN = 4 digits).
    public static IReadOnlyList<string> Find(string rfaPath);
}
public enum StandardizeOutcome { Saved, Unchanged, Skipped, Failed }
public sealed class StandardizeRequest {
    public string FullPath { get; set; } = "";
    public string SharedParameterFile { get; set; } = "";   // absolute
    public IReadOnlyList<StandardParameter> Parameters { get; set; } = Array.Empty<StandardParameter>();
    public int LibraryYear { get; set; }
}
public sealed class StandardizeResult {
    public StandardizeOutcome Outcome { get; set; }
    public string? Reason { get; set; }                     // for Skipped/Failed
    public bool Upgraded { get; set; }
    public IReadOnlyList<ParameterStep> Steps { get; set; } = Array.Empty<ParameterStep>();
}
// BrowserRepository
public IReadOnlyList<StandardParameter> GetStandardParameters();   // empty when the table is missing
public string? GetSharedParameterFile();                          // stored value, as saved
public void SaveStandardList(string? sharedParameterFile, IReadOnlyList<StandardParameter> list); // one write transaction, replaces all rows
public Dictionary<long, List<ParameterModel>> GetAllParameters();
public HashSet<long> GetFamilyIdsWithParametersExtracted();
```
New tables (append to `SchemaTables`):
`StandardParameters (Id INTEGER PRIMARY KEY, Guid TEXT NOT NULL UNIQUE, Name TEXT NOT NULL, DataType TEXT, GroupTypeId TEXT NOT NULL, IsInstance INTEGER NOT NULL, SortOrder INTEGER NOT NULL)`;
`LibrarySettings (Key TEXT PRIMARY KEY, Value TEXT)`, key `"SharedParameterFile"`. The `Id` column keeps `SchemaIsCurrent` working.

- [ ] **Step 1: Write the failing tests:**
  - `SharedParameterFileTests`: a fixture written in the test (UTF-16 LE with BOM, and UTF-8) holding `*META`, `*GROUP`/`GROUP 1 Basic`, `*PARAM` header and the four office rows (`_Version 7622332f-db4d-4d5e-9b93-db8831cf9532 TEXT`, `_Length ae43277b-…`, `_Width 56ae50b6-0d0c-4017-9bcc-ed4ec4276971 LENGTH`, `_Height 6b6c08e2-f403-4d55-9a17-15477ced1c76 LENGTH`, group 1) → 4 definitions, GroupName `"Basic"`, DataType `"TEXT"`/`"LENGTH"`; a missing file → `IOException`; a file without `*PARAM` → `IOException`.
  - `RevitBackupsTests`: temp folder with `Desk.rfa`, `Desk.0001.rfa`, `Desk.0012.rfa`, `Desk.1.rfa`, `Desk 2.0001.rfa` → `Find("…\\Desk.rfa")` returns exactly the two `Desk.NNNN.rfa`.
  - `StandardParametersRepositoryTests` (temp DB, as `BrowserRepositorySchemaTests` does): save two rows + a file path, read back in order with every field; save again with one row replaces; a DB created before the new tables (only the old schema) → `GetStandardParameters()` empty, no throw; `GetAllParameters` groups rows by family id.
- [ ] **Step 2: Run** `dotnet test tests\RVTuk.Core.Tests\RVTuk.Core.Tests.csproj -c Release2025 --filter "FullyQualifiedName~Standardize|FullyQualifiedName~StandardParameters"` → FAIL.
- [ ] **Step 3: Implement** the reader, `RevitBackups.Find` (regex `^<escaped stem>\.\d{4}\.rfa$`, ignore case), the result types, the two tables and the repository methods (reads guard with `ColumnExists(_connection, "StandardParameters", "Id")`).
- [ ] **Step 4: Run** the filter → PASS; then `.\build\Test-All.ps1` → all pass.
- [ ] **Step 5: Commit** `feat(family-browser): read the shared parameter file and keep the standard list in the library DB`.

---

### Task 3: Core — preview and report

**Files:**
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/StandardizePreview.cs`
- Create: `src/RVTuk.Core/FamilyBrowser/Standardize/StandardizeReport.cs`
- Test: `tests/RVTuk.Core.Tests/FamilyBrowser/Standardize/StandardizePreviewTests.cs`, `StandardizeReportTests.cs`

**Interfaces — Consumes:** Task 1 (`StandardizePlanner`, `LibraryYear`), Task 2 (`StandardizeResult`).
**Produces:**
```csharp
public sealed record PreviewFamily(long Id, string FileName, int RevitYear, bool ParametersExtracted,
    IReadOnlyList<ParameterModel> Parameters);
public sealed class PreviewCounts {
    public int Families, ToAdd, ToMove, LeftAlone, TypeDiffers, Upgrade, SkipNewer, SkipUnknown, NotScanned;
    public int FamiliesToOpen;   // families not skipped
}
public static class StandardizePreview {
    // labelToGroupTypeId maps the index's group labels ("Dimensions") to GroupTypeId strings;
    // an unknown label maps to null (counts as "another group").
    public static PreviewCounts Build(IReadOnlyList<PreviewFamily> families, IReadOnlyList<StandardParameter> list,
        IReadOnlyDictionary<string, string> labelToGroupTypeId, ISet<string>? availableGuids, int libraryYear);
    public static string Describe(PreviewCounts c);   // plain lines, see test
}
public static class StandardizeReport {
    public static string Format(IReadOnlyList<(string FileName, StandardizeResult Result)> results);
}
```

- [ ] **Step 1: Write the failing tests:**
  - Preview over 4 families (2024 with `_Version` under Sub-Division; 2023 without `_Version`; 2025; one with `ParametersExtracted=false`), list `_Version`→Identity Data: `ToMove=1, ToAdd=1, Upgrade=1, SkipNewer=1, NotScanned=1, FamiliesToOpen=3` (a not-scanned family is still opened; its counts are unknown).
  - `Describe` contains `"1 family upgraded from an older Revit"` and `"1 skipped: saved for a newer Revit"` (singular/plural handled).
  - Report: results for `"דלת Door 90.rfa"` (Saved, Add `_Version`, Move `_Width`) and `"Desk.rfa"` (Skipped, reason `"open in this Revit session"`) → lines exactly
    `דלת Door 90.rfa — added _Version; moved _Width` and `Desk.rfa — skipped: open in this Revit session`, then a summary line `Saved 1, unchanged 0, skipped 1, failed 0.` LeftAlone steps render as `left _Width alone (<note>)`; type/instance notes render after the action in parentheses.
- [ ] **Step 2: Run** the Standardize filter → FAIL.
- [ ] **Step 3: Implement.** Preview existing parameters: `new ExistingParameter(p.ParameterName, p.Guid, label→typeId, p.IsInstance)` from each family's `ParameterModel`s; skip rules from `LibraryYear.Decide`.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat(family-browser): standardize preview and report`.

---

### Task 4: Revit — the handler that standardizes one family

**Files:**
- Create: `src/RVTuk.Revit/FamilyBrowser/ExternalEvents/StandardizeFamilyEventHandler.cs`
- Modify: `src/RVTuk.Revit/Application.cs` (create handler + `ExternalEvent` next to `EditProjectFamilyHandler`, lines ~48 and ~145)

**Interfaces — Consumes:** Task 1 planner, Task 2 `StandardizeRequest`/`StandardizeResult`/`RevitBackups`. **Produces:** `public static StandardizeFamilyEventHandler StandardizeHandler`, `public static ExternalEvent StandardizeEvent` on `Application`; handler `Prepare(StandardizeRequest)`, `WaitForCompletion()`, `StandardizeResult Result`.

- [ ] **Step 1: Implement** with the `RequestGate` pattern of `OpenFamilyEditorEventHandler`. `Execute`, in order, each failure ending as `Skipped`/`Failed` with a reason:
  1. Already open in this session (`app.Application.Documents`, `PathName` equal ignore-case) → Skipped `"open in this Revit session"`.
  2. File year `BasicFileInfo.Extract(path).Format` (int.TryParse, else 0) → `LibraryYear.Decide`; SkipNewer/SkipUnknown → Skipped (`"saved for Revit 2025"`, `"Revit year unknown"`); Upgrade sets `Result.Upgraded`.
  3. Read-only file attribute → Failed `"the file is read-only"`.
  4. Swap `app.Application.SharedParametersFilename` to the request's file, `OpenSharedParameterFile()`, collect `ExternalDefinition`s by GUID across groups; restore the original filename in `finally` (as `UsageKeyScheduleBuilder` does).
  5. `OpenDocumentFile`; snapshot `FamilyManager.Parameters` to `ExistingParameter(def.Name, fp.IsShared ? fp.GUID.ToString() : null, def.GetGroupTypeId().TypeId, fp.IsInstance)`; plan with `availableGuids` = collected GUIDs.
  6. If any Add/Move: one `Transaction("RVTuk Standardize")`: Add → `fm.AddParameter(extDef, new ForgeTypeId(s.GroupTypeId), s.IsInstance)`; Move → `((InternalDefinition)fp.Definition).SetGroupTypeId(new ForgeTypeId(s.GroupTypeId))`. Any exception → roll back, Failed with the message, not saved.
  7. Backups before = `RevitBackups.Find(path)`; `doc.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true })`; delete backups not in the before set.
  8. `doc.Close(false)` in `finally`. Outcome Saved, or Unchanged when nothing to do.
- [ ] **Step 2: Build** `dotnet build RVTuk.sln -c Release2024`, `-c Release2025`, `-c Release2027` → 0 errors.
- [ ] **Step 3: Commit** `feat(family-browser): Revit handler that standardizes one family` (body: Task 0's Revit result).

---

### Task 5: UI — Standardize window, view model, button

**Files:**
- Create: `src/RVTuk.UI/FamilyBrowser/ViewModels/StandardizeHost.cs`
- Create: `src/RVTuk.UI/FamilyBrowser/ViewModels/StandardizeViewModel.cs`
- Create: `src/RVTuk.UI/FamilyBrowser/Views/StandardizeWindow.xaml` (+ `.xaml.cs`)
- Modify: `src/RVTuk.UI/FamilyBrowser/ViewModels/FamilyBrowserViewModel.cs` (`StandardizeCommand`, `Standardize` host property)
- Modify: `src/RVTuk.UI/FamilyBrowser/Views/FamilyBrowserWindow.xaml` (footer button, column before Requests) and `.xaml.cs` (`Standardize` property passed to the VM)
- Test: `tests/RVTuk.UI.Tests/FamilyBrowser/StandardizeViewModelTests.cs`

**Interfaces — Consumes:** Tasks 1–3; the existing `rescanFamily` delegate `Func<long, string, (bool Success, string? Error)>`.
**Produces:**
```csharp
public sealed record ParameterGroupOption(string TypeId, string Label);
public sealed class StandardizeHost {
    public int RunningYear { get; init; }
    public Func<IReadOnlyList<ParameterGroupOption>> GetParameterGroups { get; init; } = null!;
    public Func<StandardizeRequest, StandardizeResult> StandardizeFamily { get; init; } = null!;
}
// libraryYear: LibraryYear.From over ALL library families (not just the batch), computed by the browser.
public StandardizeViewModel(BrowserRepository repo, string libraryRoot, IReadOnlyList<FamilyBrowserItem> batch,
    int libraryYear, StandardizeHost host, Func<long, string, (bool Success, string? Error)> rescanFamily,
    Dispatcher dispatcher);
// The preview's labelToGroupTypeId is built from host.GetParameterGroups() (Label → TypeId).
// Properties: SharedParameterFile (string, saved relative to libraryRoot when inside it, via PathUtil.GetRelativePath),
// FileError (string?), AvailableParameters, Rows (ObservableCollection<StandardRowViewModel>: Name, DataType,
// Group (ParameterGroupOption), IsInstance), Groups, PreviewText, RunBlockedReason (string?), ReportText, IsRunning.
// Commands: BrowseFileCommand, AddParameterCommand(SharedParameterDefinition), RemoveRowCommand, SaveListCommand,
// RunCommand, CancelCommand, CopyReportCommand. SaveIfChanged() is called by the window's Closing.
```
Window: file path + Browse; the rows grid (Name, Data type, Group drop-down, Type/Instance drop-down, ✕); "Add parameter…" opens a searchable list of the file's parameters (grouped by `GroupName`), hiding ones already on the list; the preview text; Run / Close; after a run, the report in a read-only `TextBox` with `FlowDirection="LeftToRight"` and Copy. Defaults: file = `<library>\.Template\Shared Parameters-2025.txt` when no saved value and it exists; a new row starts as Type, in `Identity Data` for TEXT, `Dimensions` for LENGTH, else `Other` (Claude's call, editable). Changing the list refreshes the preview; the list is saved (`SaveStandardList`, one write of the shared DB) only when Run is pressed or the window closes with changes, so each drop-down change doesn't rewrite the DB and make Desktop Connector upload it again. No `SaveListCommand`.

Run (background thread, like `LoadFamiliesSequentially`): confirmation `"Save up to N library families? Each changed family is saved over its library file."`; for each batch family not skipped by year: progress `"Standardizing n of N — <name>"`, `host.StandardizeFamily(request)`; on `Saved` call `rescanFamily(id, fullPath)` (a rescan error is added to that family's report line); Cancel stops after the current family; at the end `StandardizeReport.Format`, written to the window and appended to `%LOCALAPPDATA%\RVTuk\standardize.log`, then the browser re-reads its list (`SyncCommand`).

Browser: `StandardizeCommand` enabled when `CanEdit && Standardize != null`; the batch = `FilteredItems.Where(i => !i.IsModelOnly).Select(i => i.Model)`; libraryYear = `LibraryYear.From` over `_allItems` (the browser's full list, **not** `FilteredItems`: a search showing only 2023 families must not make 2023 the library's year), non-model-only, `Model.RevitYear`. Footer button with the Tabler `adjustments` icon (add its path to `TablerIcons.PathData`), tooltip `"Standardize parameters of the families shown"`.

- [ ] **Step 1: Write the failing tests** (`StandardizeViewModelTests`, temp library + DB as in `SearchPopupWindowTests`, a fake host recording calls):
  - `LoadsTheSavedList_AndFile`.
  - `MissingFile_ShowsFileError_AndBlocksRun` (Review Focus 1): `FileError` = `"Shared parameter file not found: <path>"`, `RunCommand.CanExecute` false.
  - `OtherRevitYear_BlocksRun` (Review Focus 4): host year 2025, libraryYear 2024 → `RunBlockedReason` = `"Run this from Revit 2024, the library's Revit year."`.
  - `NoLibraryFamilies_BlocksRun`: empty batch → `"No library families in the list."`.
  - `Run_CallsHostPerFamily_SkipsNewer_RescansSaved`: 3 families (2024, 2023, 2025), host returns Saved/Unchanged → host called twice (not for 2025), `rescanFamily` called once with the saved one's id and full path.
  - `Run_FailedFamily_DoesNotStopTheRun` (Review Focus 2): host throws `RevitBusyException` for the first → second still called, report line `"<name> — failed: Revit is busy …"`.
  - `SavingRelativePath`: a file inside the library is stored as `.Template\Shared Parameters-2025.txt`.
  - `ListIsSavedOnRun_NotOnEachChange`: change a row's group → DB unchanged; Run → DB holds the new group.
- [ ] **Step 2: Run** `dotnet test tests\RVTuk.UI.Tests\RVTuk.UI.Tests.csproj -c Release2025 --filter FullyQualifiedName~Standardize` → FAIL.
- [ ] **Step 3: Implement** host, view model, window, the browser command and button.
- [ ] **Step 4: Run** the filter → PASS; `.\build\Test-All.ps1` → all pass.
- [ ] **Step 5: Commit** `feat(family-browser): Standardize window`.

---

### Task 6: Wire it in Revit, docs, check in Revit

**Files:**
- Modify: `src/RVTuk.Revit/FamilyBrowser/Commands/BrowseLibraryCommand.cs` (build the host, set `window.Standardize` before `Show()`)
- Modify: `docs/tools/family-browser/help.md`, `design.md` (footer/toolbar section), `backlog.md` (Done entry), `README.md` (entry points)

- [ ] **Step 1: Implement** the host in `BrowseLibraryCommand`: `RunningYear = int.Parse(app.Application.VersionNumber)`; `GetParameterGroups` returns `ParameterUtils.GetAllBuiltInGroups()` mapped to `(id.TypeId, LabelUtils.GetLabelForGroup(id))`, sorted by label (main-thread call through a small external-event round trip, or computed once here, since the command already runs on Revit's main thread: compute once, Claude's call); `StandardizeFamily` = `StandardizeHandler.Prepare` → `Raise(StandardizeEvent)` → `WaitForCompletion` → `Result`, under `lock (Application.IndexingGate)` so it never overlaps a scan or rescan.
- [ ] **Step 2: Docs.** help.md: a short "Standardize parameters" section (maintainer only; adds and moves, never changes type/instance or values; only from the library's Revit year; 2023 families are upgraded; the report). design.md and README: the new button. backlog.md: Done entry dated with the day of the commit.
- [ ] **Step 3: Build and test:** `dotnet build RVTuk.sln -c Release2024|2025|2027`, `.\build\Test-All.ps1` → all pass.
- [ ] **Step 4: Commit** `feat(family-browser): Standardize from the Family Browser` and ask Daniel to deploy `.\Deploy.ps1 2024` from `family-browser`.
- [ ] **Step 5: Daniel checks in Revit 2024**, on a search showing a few families (start with a copy of the library or 2–3 families):
  - preview counts look right for `_Version` → Identity Data, `_Width`/`_Height` → Dimensions;
  - after Run, Family Types shows the parameters in the chosen groups; type/instance unchanged;
  - no `.0001.rfa` left next to the files;
  - a 2023 family opens in 2024 after the run and is listed as upgraded;
  - the browser shows the new groups without a full scan; ⟳ in a project shows ↑ Update for a saved family loaded with RVTuk;
  - a family open in Revit is reported as skipped.
