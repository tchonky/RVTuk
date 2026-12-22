using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using RVTuk.Core.AssemblyCodeEditor;
using RVTuk.Core.DetailSheets;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.Shared.Config;
using RVTuk.Core.Shared.Standards;
using RVTuk.Revit.RishuiZamin;
using RVTuk.Revit.Shared;
using RVTuk.UI.DetailSheets.ViewModels;
using RVTuk.UI.DetailSheets.Views;

namespace RVTuk.Revit.DetailSheets.Commands
{
    /// <summary>
    /// Detail Sheets: the model's items (types of the detail categories by Assembly Code + Model) and their
    /// texts, kept in one key schedule per category, a key row per item or series (A-WN 205, A-WN 1XX), beside
    /// the office library's texts, and a sheet per item numbered by its code. A modal window: OK makes, renames,
    /// fills and deletes the key rows, writes the Models and Descriptions, points every placed instance at its
    /// type's row, and makes, tags and renumbers the sheets, as one undo step. Nothing is written when the window
    /// opens (Daniel, 2026-12-22): the window only says how many instances are out of step. ⌖ Pick closes the
    /// window for one click in the model and opens it again on the same edits.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class DetailSheetsCommand : IExternalCommand
    {
        private const string Title = "RVTuk – Detail Sheets";
        /// <summary>The instance parameter each key schedule makes, to pick the row in Properties.</summary>
        private const string KeyParameter = "KK Detail";

        /// <summary>The categories the office binds the texts to (Daniel, 2026-12-22, the last six added that day).</summary>
        private static readonly BuiltInCategory[] Categories =
        {
            BuiltInCategory.OST_Windows, BuiltInCategory.OST_Doors, BuiltInCategory.OST_StairsRailing,
            BuiltInCategory.OST_Casework, BuiltInCategory.OST_SpecialityEquipment, BuiltInCategory.OST_GenericModel,
            BuiltInCategory.OST_FireAlarmDevices, BuiltInCategory.OST_Furniture, BuiltInCategory.OST_PlumbingEquipment,
            BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Walls,
        };

#if REVIT2026 || REVIT2027
        private const BuiltInParameter CodeParameter = BuiltInParameter.ASSEMBLY_CODE;
#else
        private const BuiltInParameter CodeParameter = BuiltInParameter.UNIFORMAT_CODE;
#endif

        private static string ScheduleName(Category c) => "KK Details – " + c.Name;

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (System.Windows.Application.Current == null)
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };

            var uidoc = commandData.Application.ActiveUIDocument;
            var doc = uidoc.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show(Title, "Detail Sheets works in a project, not a family.");
                return Result.Cancelled;
            }

            try
            {
                var project = Read(doc, out int outOfStep);
                var notes = new List<string>();
                if (outOfStep > 0)
                    notes.Add($"{outOfStep} placed instance{(outOfStep > 1 ? "s don't" : " doesn't")} show their item's texts yet. OK sets them.");
                if (MissingFromOfficeFile() is { } missing) notes.Add(missing);

                var dbPath = MaterialLineStyles.DatabasePath();
                var root = ConfigManager.LoadConfig().LibraryFolderPath;
                var library = new DetailLibrary(dbPath, string.IsNullOrWhiteSpace(root) ? null : root,
                    dbPath != null && LibraryCache.CanWrite(dbPath), Environment.UserName);

                var selected = new HashSet<long>(uidoc.Selection.GetElementIds().Select(doc.GetElement).Where(e => e != null)
                    .Select(e => e is ElementType ? e.Id.Value : e.GetTypeId().Value));
                var vm = new DetailSheetsViewModel(project, ReadCodeTree(), notes.Count == 0 ? null : string.Join("\n", notes), library);
                bool ok;
                while (true)
                {
                    var window = new DetailSheetsWindow(vm, selected);
                    new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
                    ok = window.ShowDialog() == true;
                    if (vm.PickRequested)
                    {
                        vm.PickRequested = false;
                        selected = Pick(uidoc, vm);
                        continue;
                    }
                    // A row or type a colleague is editing would part an item from its row: back to the window, edits kept.
                    if (!ok || Blocked(doc, vm.Plan) is not { Count: > 0 } blocked) break;
                    TaskDialog.Show(Title, "OK would part items from their key rows, since a colleague is editing these. Ask them to "
                        + "sync, then press OK again; your edits are kept:\n\n" + string.Join("\n", blocked.Take(30))
                        + (blocked.Count > 30 ? $"\n… and {blocked.Count - 30} more." : ""));
                    vm.OpenSheet = null;
                }
                if (!ok) return Result.Cancelled;

                var plan = vm.Plan;
                if (plan.ChangesRows || outOfStep > 0)
                {
                    var failed = Apply(doc, plan);
                    if (failed == null)
                    {
                        TaskDialog.Show(Title, "Revit undid the change, so nothing was written. If a colleague is editing one of these elements, "
                            + "or it changed in the central model, Reload Latest and press OK again.");
                        return Result.Cancelled;
                    }
                    if (failed.Count > 0)
                        TaskDialog.Show(Title, "Done, but these could not be changed:\n\n" + string.Join("\n", failed.Take(30))
                            + (failed.Count > 30 ? $"\n… and {failed.Count - 30} more." : ""));
                }
                // "OK and open sheet": once the transaction is closed.
                if (vm.OpenSheet is long open && doc.GetElement(new ElementId(open)) is ViewSheet sheet)
                    try { uidoc.ActiveView = sheet; }
                    catch (Exception ex) { TaskDialog.Show(Title, $"Revit couldn't open sheet {sheet.SheetNumber}: {ex.Message}"); }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show(Title, "Nothing was changed:\n\n" + ex.GetType().Name + ": " + ex.Message);
                return Result.Failed;
            }
        }

        /// <summary>
        /// ⌖ Pick: one click on a placed item, and its type to highlight. Esc, a view that can't be picked in, or
        /// an item whose type has no Assembly Code bring the window back as it was.
        /// </summary>
        private static HashSet<long> Pick(UIDocument uidoc, DetailSheetsViewModel vm)
        {
            Element? e;
            try
            {
                e = uidoc.Document.GetElement(uidoc.Selection.PickObject(ObjectType.Element, new ItemFilter(),
                    "Click a window, door or other item to see it in Detail Sheets. Esc goes back."));
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return new HashSet<long>(); }
            catch (Exception ex)
            {
                TaskDialog.Show(Title, "Revit can't pick in this view: " + ex.Message);
                return new HashSet<long>();
            }
            var typeId = e?.GetTypeId().Value ?? -1;
            if (e == null || vm.Project.Types.All(t => t.Id != typeId))
            {
                TaskDialog.Show(Title, $"{e?.Name} has no Assembly Code, so it is no item here. Give its type one in Revit's type properties.");
                return new HashSet<long>();
            }
            // Shown whatever the window last filtered or searched.
            vm.Search = "";
            vm.Filter = "All";
            vm.Tab = 0;
            return new HashSet<long> { typeId };
        }

        /// <summary>Only the placed items of the detail categories light up under the cursor.</summary>
        private sealed class ItemFilter : ISelectionFilter
        {
            public bool AllowElement(Element e) => IsInstance(e) && e.Category != null && Categories.Any(c => (long)c == e.Category.Id.Value);
            public bool AllowReference(Reference reference, XYZ position) => false;
        }

        // ── Reading ─────────────────────────────────────────────────────────

        private static IEnumerable<Element> Instances(Document doc, BuiltInCategory bic) =>
            new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType().Where(IsInstance);

        /// <summary>A placed item: a family's instance, a railing or a wall; a stacked wall's own walls are parts of it, not items.</summary>
        private static bool IsInstance(Element e) => e is FamilyInstance || e is Railing || e is Wall { IsStackedWallMember: false };

        private static ViewSchedule? Schedule(Document doc, Category c) =>
            new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>()
                .FirstOrDefault(v => v.Definition.IsKeySchedule && v.Definition.CategoryId == c.Id && v.Name == ScheduleName(c));

        private static DetailProject Read(Document doc, out int outOfStep)
        {
            var project = new DetailProject();
            outOfStep = 0;
            foreach (var bic in Categories)
            {
                var cat = Category.GetCategory(doc, bic);
                if (cat == null) continue;
                var placed = Instances(doc, bic).GroupBy(e => e.GetTypeId().Value).ToDictionary(g => g.Key, g => g.Count());
                foreach (var e in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsElementType().OfType<ElementType>())
                {
                    var ac = (e.get_Parameter(CodeParameter)?.AsString() ?? "").Trim();
                    if (ac.Length == 0) continue;
                    project.Types.Add(new DetailType
                    {
                        Id = e.Id.Value,
                        Category = bic.ToString(),
                        Name = e.FamilyName + " : " + e.Name,
                        AssemblyCode = ac,
                        Model = (e.get_Parameter(BuiltInParameter.ALL_MODEL_MODEL)?.AsString() ?? "").Trim(),
                        Description = e.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION)?.AsString() ?? "",
                        Placed = placed.TryGetValue(e.Id.Value, out var n) ? n : 0,
                    });
                }

                var schedule = Schedule(doc, cat);
                if (schedule == null) continue;
                foreach (var row in new FilteredElementCollector(doc, schedule.Id).ToElements())
                {
                    if (DetailKey.ParseName(UsageKeyScheduleBuilder.KeyRowName(row)) is not { } name) continue;
                    var key = new DetailKey { Id = row.Id.Value, Category = bic.ToString(), AssemblyCode = name.AssemblyCode, Code = name.Code };
                    foreach (var f in DetailField.All.Where(f => f.Parameter != null))
                        key.Values[f.Id] = row.LookupParameter(f.Parameter)?.AsString() ?? "";
                    project.Keys.Add(key);
                }
            }

            // The item's Description is its types': the first one that has any.
            foreach (var k in project.Keys)
                k.Values["desc"] = DetailRules.Members(project, k).Select(t => t.Description.Trim()).FirstOrDefault(d => d.Length > 0) ?? "";
            // Items with no row yet (every item before the first OK): OK makes them.
            DetailRules.AddMissingKeys(project);
            ReadSheets(doc, project);

            // Instances whose key row isn't their type's.
            var want = project.Types.Where(t => DetailRules.KeyFor(project, t) != null).ToDictionary(t => t.Id, t => DetailRules.KeyFor(project, t)!.Id);
            // A row OK has still to make (id 0) is never an instance's yet, so its instances count.
            foreach (var bic in Categories)
            {
                var cat = Category.GetCategory(doc, bic);
                var keyName = cat == null ? null : Schedule(doc, cat)?.KeyScheduleParameterName;
                foreach (var i in Instances(doc, bic))
                    if (want.TryGetValue(i.GetTypeId().Value, out var row)
                        && (keyName == null || i.LookupParameter(keyName)?.AsElementId()?.Value != row)) outOfStep++;
            }
            return project;
        }

        /// <summary>
        /// Every sheet but placeholders, the detail sheets by their tag; the project's title blocks, and the one the
        /// newest detail sheet uses, where Create sheet starts.
        /// </summary>
        private static void ReadSheets(Document doc, DetailProject project)
        {
            var blockOf = new Dictionary<long, long>();
            foreach (var b in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType())
                blockOf[b.OwnerViewId.Value] = b.GetTypeId().Value;
            foreach (var vs in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Where(v => !v.IsPlaceholder))
            {
                var uid = DetailSheetStore.Read(vs);
                project.Sheets.Add(new DetailSheet
                {
                    Id = vs.Id.Value, Number = vs.SheetNumber, Name = vs.Name, Tagged = uid != null,
                    Row = uid == null ? 0 : doc.GetElement(uid)?.Id.Value ?? 0,
                });
            }
            project.TitleBlocks = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsElementType()
                .OfType<FamilySymbol>().Select(t => (t.Id.Value, t.FamilyName + " : " + t.Name))
                .OrderBy(t => t.Item2, StringComparer.CurrentCultureIgnoreCase).ToList();
            project.DefaultTitleBlock = project.Sheets.Where(s => s.Tagged).OrderByDescending(s => s.Id)
                .Select(s => blockOf.TryGetValue(s.Id, out var tb) ? tb : 0).FirstOrDefault(tb => tb != 0);
            DetailRules.LinkSheets(project);
        }

        /// <summary>The office assembly code file as code → (description, parent); empty when it isn't on this PC.</summary>
        private static Dictionary<string, (string Text, string Parent)> ReadCodeTree()
        {
            var path = Path.Combine(AssemblyCodeFile.Folder, AssemblyCodeFile.FileName);
            if (!File.Exists(path)) return new Dictionary<string, (string, string)>();
            return AssemblyCodeFile.Read(path).Codes.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => (g.First().Text, g.First().Parent));
        }

        private static string? MissingFromOfficeFile()
        {
            var path = SharedParameterFile.OfficePath;
            if (!File.Exists(path)) return "The office shared parameter file isn't on this PC, so OK can't add the text parameters to a project that lacks them:\n" + path;
            var names = new HashSet<string>(SharedParameterFile.Read(path).Select(d => d.Name), StringComparer.Ordinal);
            var missing = DetailField.All.Where(f => f.Parameter != null && !names.Contains(f.Parameter)).Select(f => f.Parameter).ToList();
            return missing.Count == 0 ? null : "The office shared parameter file lacks " + string.Join(", ", missing) + ".";
        }

        // ── Writing ─────────────────────────────────────────────────────────

        /// <summary>
        /// Why OK can't change this element of a workshared model, or null: a colleague is editing it. Changing it anyway
        /// would fail only at Commit, undoing the whole OK. The status is Revit's local copy, so a borrow made since this
        /// model last synced still undoes it; <see cref="Apply"/> then says nothing was written.
        /// </summary>
        private static string? Locked(Document doc, ElementId id) =>
            doc.IsWorkshared && WorksharingUtils.GetCheckoutStatus(doc, id, out var owner) == CheckoutStatus.OwnedByOtherUser
                ? "being edited by " + owner : null;

        /// <summary>
        /// The rows, types and schedules OK must change together, since an item is its types' Assembly Code + Model and its
        /// row's name, that a colleague is editing: skipping one of them would part an item from its row and its texts.
        /// </summary>
        private static List<string> Blocked(Document doc, DetailPlan plan)
        {
            var blocked = new List<string>();
            if (!doc.IsWorkshared) return blocked;
            var schedules = plan.Create.Select(k => k.Category).Distinct()
                .Select(c => Enum.TryParse<BuiltInCategory>(c, out var bic) ? Category.GetCategory(doc, bic) : null)
                .Where(c => c != null).Select(c => Schedule(doc, c!)).OfType<ViewSchedule>().Select(v => v.Id.Value);
            var ids = plan.Rename.Select(r => r.Id).Concat(plan.Delete).Concat(plan.Models.Select(m => m.Id)).Concat(schedules).Distinct();
            foreach (var id in ids)
                if (Locked(doc, new ElementId(id)) is { } why && doc.GetElement(new ElementId(id)) is { } e)
                    blocked.Add($"{(e is ElementType t ? t.FamilyName + " : " + t.Name : e is ViewSchedule ? e.Name : UsageKeyScheduleBuilder.KeyRowName(e))}: {why}");
            return blocked;
        }

        /// <summary>
        /// What could not be changed; null when Revit undid the whole transaction at Commit. <see cref="Blocked"/> has let
        /// it through, so a text, a Description, an instance or a sheet a colleague is editing is listed and left alone.
        /// </summary>
        private static List<string>? Apply(Document doc, DetailPlan plan)
        {
            var failed = new List<string>();
            using var tx = new Transaction(doc, "RVTuk — Detail Sheets");
            tx.Start();

            // An element a colleague is editing is listed once and left alone.
            var lockedWhy = new Dictionary<long, string?>();
            bool Free(long id, string label)
            {
                if (!lockedWhy.TryGetValue(id, out var why))
                {
                    lockedWhy[id] = why = Locked(doc, new ElementId(id));
                    if (why != null) failed.Add($"{label}: {why}");
                }
                return why == null;
            }
            string RowName(long id) => doc.GetElement(new ElementId(id)) is { } e ? UsageKeyScheduleBuilder.KeyRowName(e) : id.ToString();
            string TypeName(long id) => doc.GetElement(new ElementId(id))?.Name ?? id.ToString();

            var byCategory = Categories.ToDictionary(b => b.ToString(), b => Category.GetCategory(doc, b));
            var used = new HashSet<string>(plan.Keys.Select(k => k.Category).Concat(plan.Create.Select(k => k.Category)));
            if (plan.Create.Count + plan.Write.Count > 0 || used.Count > 0)
            {
                failed.AddRange(BindTexts(doc, Categories.Select(b => byCategory[b.ToString()]).Where(c => c != null).ToList()));
                doc.Regenerate();
            }

            // Every schedule OK touches, each with the text fields, before any row is written. A category Revit
            // gives no key schedule (Railings is unchecked) is reported and left out, not the whole OK.
            var schedules = new Dictionary<string, ViewSchedule>();
            foreach (var bic in Categories)
            {
                var category = bic.ToString();
                var cat = byCategory[category];
                if (cat == null) continue;
                var s = Schedule(doc, cat);
                if (s == null && !used.Contains(category)) continue;
                try { s ??= NewSchedule(doc, cat); }
                catch (InvalidOperationException ex) { failed.Add(ex.Message); continue; }
                schedules[category] = s;
                foreach (var f in DetailField.All.Where(f => f.Parameter != null))
                    if (!UsageKeyScheduleBuilder.TryAddFieldIfMissing(doc, s, f.Parameter, null))
                        failed.Add($"{f.Parameter} can't be shown in {s.Name}, so its texts aren't kept for {cat.Name}.");
            }

            if (plan.Delete.Count > 0) doc.Delete(plan.Delete.Select(id => new ElementId(id)).ToList());
            // Two passes, so a chain of renames (205 → 206 while 206 → 207) never holds one name twice. The passing name
            // keeps to characters Revit takes in any name (~ is not one).
            foreach (var (id, _) in plan.Rename) UsageKeyScheduleBuilder.SetKeyRowName(doc.GetElement(new ElementId(id)), "RVTuk tmp " + id);
            foreach (var (id, name) in plan.Rename) UsageKeyScheduleBuilder.SetKeyRowName(doc.GetElement(new ElementId(id)), name);

            void SetText(Element row, DetailField f, string value, string key)
            {
                var p = row.LookupParameter(f.Parameter);
                if (p != null && !p.IsReadOnly) p.Set(value);
                else if (value.Length > 0) failed.Add($"{key}: {f.English} has nowhere to go");
            }
            foreach (var k in plan.Create)
            {
                if (!schedules.TryGetValue(k.Category, out var s)) continue;
                var before = new HashSet<ElementId>(new FilteredElementCollector(doc, s.Id).ToElementIds());
                var body = s.GetTableData().GetSectionData(SectionType.Body);
                body.InsertRow(body.FirstRowNumber);
                var row = new FilteredElementCollector(doc, s.Id).ToElements().FirstOrDefault(e => !before.Contains(e.Id))
                          ?? throw new InvalidOperationException("Could not make the key row " + k.Name + ".");
                UsageKeyScheduleBuilder.SetKeyRowName(row, k.Name);
                foreach (var f in DetailField.All.Where(f => f.Parameter != null)) SetText(row, f, k.Value(f.Id), k.Name);
            }
            foreach (var (id, field, value) in plan.Write)
            {
                var f = DetailField.All.First(x => x.Id == field);
                if (f.Parameter != null && doc.GetElement(new ElementId(id)) is { } row && Free(id, RowName(id)))
                    SetText(row, f, value, UsageKeyScheduleBuilder.KeyRowName(row));
            }
            foreach (var (id, model) in plan.Models)
                if (doc.GetElement(new ElementId(id))?.get_Parameter(BuiltInParameter.ALL_MODEL_MODEL) is { IsReadOnly: false } p) p.Set(model);
                else failed.Add($"Model of {TypeName(id)}");
            foreach (var (id, text) in plan.Descriptions.Where(d => Free(d.Id, TypeName(d.Id))))
                doc.GetElement(new ElementId(id))?.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION)?.Set(text);

            // Every placed instance to its type's row, found by name now that every row exists, once Revit has
            // put a new schedule's key parameter on the instances.
            doc.Regenerate();
            var rows = new Dictionary<(string, string), ElementId>();
            foreach (var pair in schedules)
                foreach (var row in new FilteredElementCollector(doc, pair.Value.Id).ToElements())
                    rows[(pair.Key, UsageKeyScheduleBuilder.KeyRowName(row))] = row.Id;
            var typesOf = plan.Keys.ToDictionary(k => k.TypeId);
            foreach (var bic in Categories)
            {
                if (!schedules.TryGetValue(bic.ToString(), out var schedule)) continue;
                foreach (var i in Instances(doc, bic))
                {
                    if (!typesOf.TryGetValue(i.GetTypeId().Value, out var k) || !rows.TryGetValue((k.Category, k.Key), out var rowId)) continue;
                    var p = i.LookupParameter(schedule.KeyScheduleParameterName);
                    if (p != null && p.AsElementId() == rowId || !Free(i.Id.Value, $"{i.Name} ({i.Id.Value})")) continue;
                    // ponytail: an instance in a group is listed, not forced.
                    try { if (p == null || p.IsReadOnly || !p.Set(rowId)) failed.Add($"{i.Name} ({i.Id.Value})"); }
                    catch (Exception ex) { failed.Add($"{i.Name} ({i.Id.Value}): {ex.Message}"); }
                }
            }

            ApplySheets(doc, plan, rows, failed, Free);
            return tx.Commit() == TransactionStatus.Committed ? failed : null;
        }

        /// <summary>
        /// The sheets, once every row exists: a renumbered one passes through a temporary number first, as the rows'
        /// renames do, so two sheets can trade numbers; then each is numbered and tagged with its row, and the new ones
        /// made. A sheet Revit refuses (its number taken) or a colleague is editing is listed and left as it was: its old
        /// number goes back once the others have theirs, and a sheet that can't have it back says which number it kept.
        /// </summary>
        private static void ApplySheets(Document doc, DetailPlan plan, Dictionary<(string, string), ElementId> rows, List<string> failed,
            Func<long, string, bool> free)
        {
            var sheets = new List<(DetailSheet Sheet, string Category, string Key, bool Renumber)>();
            foreach (var x in plan.Sheets)
                if (!rows.ContainsKey((x.Category, x.Key))) failed.Add($"Sheet {x.Key}: its item has no key row to link it to");
                else if (x.Sheet.Id == 0 || free(x.Sheet.Id, "Sheet " + x.Sheet.Number)) sheets.Add(x);
            foreach (var x in sheets.Where(x => x.Renumber))
                try { ((ViewSheet)doc.GetElement(new ElementId(x.Sheet.Id))).SheetNumber = "RVTuk tmp " + x.Sheet.Id; }
                catch (Exception) { /* the final number below fails too, and says why */ }

            var restore = new List<(ViewSheet Sheet, string Number)>();
            foreach (var x in sheets)
            {
                ViewSheet? vs = null;
                try
                {
                    if (x.Sheet.Id == 0)
                    {
                        vs = ViewSheet.Create(doc, x.Sheet.TitleBlock == 0 ? ElementId.InvalidElementId : new ElementId(x.Sheet.TitleBlock));
                        vs.SheetNumber = x.Key;
                        try { vs.Name = x.Sheet.Name; }
                        catch (Autodesk.Revit.Exceptions.ArgumentException) { vs.Name = x.Key; }
                    }
                    else
                    {
                        vs = (ViewSheet)doc.GetElement(new ElementId(x.Sheet.Id));
                        if (x.Renumber) vs.SheetNumber = x.Key;
                    }
                    DetailSheetStore.Write(vs, doc.GetElement(rows[(x.Category, x.Key)]));
                }
                catch (Exception ex)
                {
                    failed.Add($"Sheet {x.Key}: {ex.Message}");
                    if (x.Sheet.Id == 0)
                        try { if (vs != null) doc.Delete(vs.Id); }
                        catch (Exception) { /* listed above */ }
                    else if (x.Renumber && vs != null) restore.Add((vs, x.Sheet.Number));
                }
            }
            foreach (var (vs, number) in restore)
                try { vs.SheetNumber = number; }
                catch (Exception) { failed.Add($"Sheet {number}: left numbered \"{vs.SheetNumber}\", since another sheet has {number} now: renumber it by hand"); }
        }

        private static ViewSchedule NewSchedule(Document doc, Category cat)
        {
            if (!ViewSchedule.IsValidCategoryForKeySchedule(cat.Id))
                throw new InvalidOperationException($"Revit has no key schedule for {cat.Name}, so its items can't carry texts.");
            var s = ViewSchedule.CreateKeySchedule(doc, cat.Id);
            s.Name = ScheduleName(cat);
            // One name for every category if Revit takes it, else the category's own.
            try { s.KeyScheduleParameterName = KeyParameter; }
            catch (Autodesk.Revit.Exceptions.ApplicationException) { s.KeyScheduleParameterName = KeyParameter + " " + cat.Name; }
            return s;
        }

        /// <summary>
        /// Binds the text parameters to the detail categories as instance parameters, from the office shared
        /// parameter file, adding a category one lacks. A text bound to the types can't be driven by a key: listed.
        /// </summary>
        private static List<string> BindTexts(Document doc, List<Category> cats)
        {
            var problems = new List<string>();
            var app = doc.Application;
            var bound = new Dictionary<string, (Definition Def, ElementBinding Binding)>(StringComparer.Ordinal);
            var it = doc.ParameterBindings.ForwardIterator();
            while (it.MoveNext())
                if (it.Key is Definition d && it.Current is ElementBinding b) bound[d.Name] = (d, b);

            DefinitionFile? file = null;
            var original = app.SharedParametersFilename;
            try
            {
                foreach (var f in DetailField.All.Where(f => f.Parameter != null))
                {
                    var name = f.Parameter!;
                    if (bound.TryGetValue(name, out var have))
                    {
                        if (have.Binding is TypeBinding) { problems.Add($"{name} is a type parameter in this project, so a key can't drive it."); continue; }
                        var lacking = cats.Where(c => !have.Binding.Categories.Contains(c)).ToList();
                        if (lacking.Count == 0) continue;
                        foreach (var c in lacking) have.Binding.Categories.Insert(c);
                        doc.ParameterBindings.ReInsert(have.Def, have.Binding);
                        continue;
                    }
                    if (file == null)
                    {
                        app.SharedParametersFilename = SharedParameterFile.OfficePath;
                        file = app.OpenSharedParameterFile();
                        if (file == null) { problems.Add("The office shared parameter file couldn't be opened, so the texts weren't added."); return problems; }
                    }
                    var def = file.Groups.SelectMany(g => g.Definitions.Cast<Definition>()).OfType<ExternalDefinition>().FirstOrDefault(x => x.Name == name);
                    if (def == null) { problems.Add($"{name} isn't in the office shared parameter file."); continue; }
                    var set = app.Create.NewCategorySet();
                    foreach (var c in cats) set.Insert(c);
                    // Under Data, not Identity Data (Daniel, 2026-12-22). One already bound stays where it is.
                    doc.ParameterBindings.Insert(def, app.Create.NewInstanceBinding(set), GroupTypeId.Data);
                }
            }
            finally
            {
                try { app.SharedParametersFilename = original; } catch { }
            }
            return problems;
        }
    }
}
