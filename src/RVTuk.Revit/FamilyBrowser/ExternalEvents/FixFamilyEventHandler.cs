using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.FamilyBrowser.Models;
using RVTuk.Core.FamilyBrowser.Standards;
using RVTuk.Core.FamilyBrowser.Util;

namespace RVTuk.Revit.FamilyBrowser.ExternalEvents
{
    /// <summary>
    /// Brings one library family up to the office parameter standard: adds the missing shared
    /// parameters and moves the ones in the wrong group, then saves over the file. Never changes
    /// type/instance, never replaces or removes a parameter, never sets a value. The rules are
    /// Core's (<see cref="ParameterStandard.Check"/>), applied to the real file, not the index.
    /// </summary>
    public class FixFamilyEventHandler : IExternalEventHandler
    {
        private readonly RequestGate _gate = new();
        private FixRequest? _request;

        public FixResult Result { get; private set; } = new FixResult();

        public void Prepare(FixRequest request)
        {
            _request = request;
            Result = new FixResult();
            _gate.Begin();
        }

        public void WaitForCompletion() => _gate.Wait(RequestGate.StartTimeout);

        /// <summary>The label Revit shows for a group; "Other" for the empty one.</summary>
        public static string GroupLabel(ForgeTypeId id)
        {
            string? label = null;
            try { if (!id.Empty()) label = LabelUtils.GetLabelForGroup(id); } catch { }
            return string.IsNullOrEmpty(label) ? ParameterStandard.OtherGroup : label!;
        }

        /// <summary>Moves a shared parameter to another group and says whether it really moved.
        /// Revit silently ignores SetGroupTypeId to Other (the empty id; seen in Revit 2024 on
        /// 2026-12-13), so Other goes through ReplaceParameter twice, to a family parameter and
        /// back, which keeps values, formulas and labels.</summary>
        private static bool MoveGroup(Document doc, FamilyParameter fp, ForgeTypeId target,
            Dictionary<Guid, ExternalDefinition> definitions)
        {
            bool There(FamilyParameter p) => GroupLabel(p.Definition.GetGroupTypeId()) == GroupLabel(target);
            ((InternalDefinition)fp.Definition).SetGroupTypeId(target);
            if (There(fp)) return true;
            if (!fp.IsShared || !definitions.TryGetValue(fp.GUID, out var shared)) return false;
            var fm = doc.FamilyManager;
            using var sub = new SubTransaction(doc);
            sub.Start();
            try
            {
                var temp = fm.ReplaceParameter(fp, "RVTuk move " + Guid.NewGuid().ToString("N").Substring(0, 8), target, fp.IsInstance);
                var back = fm.ReplaceParameter(temp, shared, target, temp.IsInstance);
                if (There(back)) { sub.Commit(); return true; }
            }
            catch (Exception) { /* rolled back below: the family stays as it was */ }
            sub.RollBack();
            return false;
        }

        private static ForgeTypeId GroupId(string typeId) => typeId.Length == 0 ? new ForgeTypeId() : new ForgeTypeId(typeId);

        public void Execute(UIApplication app)
        {
            if (!_gate.TryStart()) return; // withdrawn: the caller already reported "Revit is busy"
            var result = Result;
            try { Fix(app, _request!, result); }
            catch (Exception ex)
            {
                result.Outcome = FixOutcome.Failed;
                result.Lines.Add(ex.Message);
            }
            finally { _gate.Complete(); }
        }

        private static void Skip(FixResult result, FixOutcome outcome, string why)
        {
            result.Outcome = outcome;
            result.Lines.Add(why);
        }

        private static void Fix(UIApplication uiapp, FixRequest request, FixResult result)
        {
            var app = uiapp.Application;
            var path = request.FullPath;

            // Saving from another Revit would upgrade the file past what the office opens.
            if (!int.TryParse(app.VersionNumber, out var running) || running != request.LibraryYear)
            { Skip(result, FixOutcome.Skipped, $"run this from Revit {request.LibraryYear}"); return; }
            foreach (Document open in app.Documents)
                if (string.Equals(open.PathName, path, StringComparison.OrdinalIgnoreCase))
                { Skip(result, FixOutcome.Skipped, "open in this Revit session"); return; }
            if (!File.Exists(path)) { Skip(result, FixOutcome.Failed, "file not found"); return; }
            if (new FileInfo(path).IsReadOnly) { Skip(result, FixOutcome.Failed, "the file is read-only"); return; }

            string? fileYear = null;
            try { fileYear = BasicFileInfo.Extract(path).Format; } catch { }

            // The office's definitions, by GUID. Revit reads shared parameters only from "the"
            // shared parameter file, so it is swapped in and put back (as UsageKeyScheduleBuilder does).
            var definitions = new Dictionary<Guid, ExternalDefinition>();
            var originalFile = app.SharedParametersFilename;
            Document? doc = null;
            try
            {
                app.SharedParametersFilename = request.SharedParameterFile;
                var file = app.OpenSharedParameterFile()
                    ?? throw new IOException("Revit could not read the shared parameter file.");
                foreach (DefinitionGroup g in file.Groups)
                    foreach (Definition d in g.Definitions)
                        if (d is ExternalDefinition e) definitions[e.GUID] = e;

                doc = app.OpenDocumentFile(path);
                if (doc == null || !doc.IsFamilyDocument) { Skip(result, FixOutcome.Failed, "not a family"); return; }
                var fm = doc.FamilyManager;

                var parameters = new List<FamilyParameter>();
                foreach (FamilyParameter fp in fm.Parameters) parameters.Add(fp);
                var models = parameters.Select(fp => new ParameterModel
                {
                    ParameterName = fp.Definition.Name,
                    Guid = fp.IsShared ? fp.GUID.ToString() : null,
                    Kind = fp.IsShared ? "Shared" : "Family",
                    IsInstance = fp.IsInstance,
                    ParamGroup = GroupLabel(fp.Definition.GetGroupTypeId()),
                }).ToList();
                // The browser already chose the rules for this family's category.
                var checks = ParameterStandard.Check(request.Rules, null, models, id => GroupLabel(GroupId(id)));

                bool changed = false;
                using (var t = new Transaction(doc, "RVTuk office parameter standard"))
                {
                    t.Start();
                    foreach (var c in checks)
                    {
                        var name = c.Rule.Name;
                        var target = GroupId(c.Rule.GroupTypeId);
                        switch (c.State)
                        {
                            case RuleState.Missing:
                                if (!Guid.TryParse(c.Rule.Guid, out var guid) || !definitions.TryGetValue(guid, out var def))
                                { result.Lines.Add($"{name} not in the shared parameter file, left alone"); break; }
                                fm.AddParameter(def, target, c.Rule.IsInstance);
                                result.Lines.Add($"added {name}");
                                changed = true;
                                break;
                            case RuleState.WrongGroup:
                                var fp = parameters[models.IndexOf(c.Existing!)];
                                if (MoveGroup(doc, fp, target, definitions))
                                {
                                    result.Lines.Add($"moved {name} from {c.Existing!.ParamGroup} to {GroupLabel(target)}");
                                    changed = true;
                                }
                                else result.Lines.Add($"could not move {name} to {GroupLabel(target)}, left in {c.Existing!.ParamGroup}");
                                if (c.TypeDiffers) result.Lines.Add($"{name} left as {(fp.IsInstance ? "instance" : "type")}");
                                break;
                            case RuleState.TypeDiffers:
                                result.Lines.Add($"{name} left as {(c.Existing!.IsInstance ? "instance" : "type")}");
                                break;
                            case RuleState.NameClash:
                                result.Lines.Add($"{name}: another parameter has this name, left alone");
                                break;
                        }
                    }
                    if (!changed) t.RollBack();
                    else if (t.Commit() != TransactionStatus.Committed)
                    {
                        result.Lines.Clear();
                        Skip(result, FixOutcome.Failed, "Revit rolled the change back; nothing saved");
                        return;
                    }
                }

                if (!changed)
                {
                    result.Outcome = FixOutcome.Unchanged;
                    if (result.Lines.Count == 0) result.Lines.Add("nothing to change");
                    return;
                }

                var backupsBefore = new HashSet<string>(ParameterStandard.Backups(path), StringComparer.OrdinalIgnoreCase);
                try { doc.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true }); }
                catch (Exception) { doc.Save(); } // ponytail: SaveAs onto its own path is unverified in Revit; Save is the fallback
                foreach (var b in ParameterStandard.Backups(path).Where(b => !backupsBefore.Contains(b)))
                    try { File.Delete(b); } catch { /* a leftover backup is harmless */ }

                if (int.TryParse(fileYear, out var y) && y < running) result.Lines.Add($"upgraded from Revit {y}");
                result.Outcome = FixOutcome.Saved;
            }
            finally
            {
                try { doc?.Close(false); } catch { }
                try { app.SharedParametersFilename = originalFile; } catch { }
            }
        }

        public string GetName() => "RVTuk.FixFamilyEventHandler";
    }
}
