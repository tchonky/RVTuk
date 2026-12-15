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

        /// <summary>Moves a shared parameter to another group and says whether it moved.
        /// SetGroupTypeId is not used: in Revit 2024 (2026-12-13) it ignored Other outright and,
        /// for other groups, changed the group in memory but not in the saved file. The move goes
        /// through FamilyManager.ReplaceParameter instead, to a family parameter and back to the
        /// shared one, which keeps values, formulas and labels.</summary>
        private static bool MoveGroup(Document doc, FamilyParameter fp, ForgeTypeId target,
            Dictionary<Guid, ExternalDefinition> definitions)
        {
            if (!fp.IsShared || !definitions.TryGetValue(fp.GUID, out var shared)) return false;
            var fm = doc.FamilyManager;
            using var sub = new SubTransaction(doc);
            sub.Start();
            try
            {
                var temp = fm.ReplaceParameter(fp, "RVTuk move " + Guid.NewGuid().ToString("N").Substring(0, 8), target, fp.IsInstance);
                var back = fm.ReplaceParameter(temp, shared, target, temp.IsInstance);
                if (GroupLabel(back.Definition.GetGroupTypeId()) == GroupLabel(target)) { sub.Commit(); return true; }
            }
            catch (Exception) { /* rolled back below: the family stays as it was */ }
            sub.RollBack();
            return false;
        }

        /// <summary>Reopens the saved file and lists what is not where the fix put it.</summary>
        private static List<string> ReadBack(Autodesk.Revit.ApplicationServices.Application app, string path, Dictionary<Guid, (string Name, string Group)> expected)
        {
            var wrong = new List<string>();
            Document? doc = null;
            try
            {
                doc = app.OpenDocumentFile(path);
                var found = new Dictionary<Guid, string>();
                foreach (FamilyParameter fp in doc.FamilyManager.Parameters)
                    if (fp.IsShared) found[fp.GUID] = GroupLabel(fp.Definition.GetGroupTypeId());
                foreach (var e in expected)
                    if (!found.TryGetValue(e.Key, out var group)) wrong.Add($"{e.Value.Name} is missing from the saved file");
                    else if (group != e.Value.Group) wrong.Add($"{e.Value.Name} is still in {group} in the saved file");
            }
            catch (Exception ex) { wrong.Add("could not reopen the saved file to check it: " + ex.Message); }
            finally { try { doc?.Close(false); } catch { } }
            return wrong;
        }

        /// <summary>Locks the version parameter with a formula holding its value: the one value its
        /// types share, "1.0" when none has one; left alone when the types differ.</summary>
        private static bool AddVersionFormula(Document doc, RuleResult c, FixResult result)
        {
            var fm = doc.FamilyManager;
            var fp = Guid.TryParse(c.Rule.Guid, out var g) ? fm.get_Parameter(g) : null;
            if (fp == null || !string.IsNullOrWhiteSpace(SafeFormula(fp))) return false;
            var values = new HashSet<string>();
            foreach (FamilyType t in fm.Types)
            {
                var v = fp.StorageType == StorageType.String ? t.AsString(fp) : t.AsValueString(fp);
                if (!string.IsNullOrWhiteSpace(v)) values.Add(v.Trim());
            }
            if (values.Count > 1)
            {
                result.Lines.Add($"{c.Rule.Name} differs between types ({string.Join(", ", values)}), left without a formula");
                return false;
            }
            var value = values.Count == 1 ? values.First() : "1.0";
            var formula = fp.StorageType == StorageType.String ? "\"" + value.Replace("\"", "") + "\"" : value;
            using var sub = new SubTransaction(doc);
            sub.Start();
            try
            {
                fm.SetFormula(fp, formula);
                sub.Commit();
                result.Lines.Add($"locked {c.Rule.Name} with the formula {formula}");
                return true;
            }
            catch (Exception ex)
            {
                sub.RollBack();
                result.Lines.Add($"could not give {c.Rule.Name} a formula: {ex.Message}");
                return false;
            }
        }

        private static string? SafeFormula(FamilyParameter fp) { try { return fp.Formula; } catch { return null; } }

        /// <summary>Makes an instance parameter with a formula a type one (its formula keeps the
        /// value); otherwise reports the type/instance difference. Found by GUID: a move replaced it.</summary>
        private static bool FixType(Document doc, RuleResult c, string name, FixResult result, bool force)
        {
            var fm = doc.FamilyManager;
            var fp = Guid.TryParse(c.Rule.Guid, out var g) ? fm.get_Parameter(g) : null;
            if (fp == null) return false;
            // A formula the fix meant to add may have been refused: then only Force switches it.
            if (!force && !(c.CanMakeType && !string.IsNullOrWhiteSpace(SafeFormula(fp))))
            {
                result.Lines.Add($"{name} left as {(fp.IsInstance ? "instance" : "type")}");
                return false;
            }
            using var sub = new SubTransaction(doc);
            sub.Start();
            try
            {
                var toType = fp.IsInstance;
                if (toType) fm.MakeType(fp); else fm.MakeInstance(fp);
                sub.Commit();
                result.Lines.Add($"made {name} {(toType ? "a type" : "an instance")} parameter{(c.CanMakeType ? "" : " (forced)")}");
                return true;
            }
            catch (Exception ex)
            {
                sub.RollBack();
                result.Lines.Add($"could not switch {name} between type and instance: {ex.Message}");
                return false;
            }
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
                    Formula = SafeFormula(fp),
                }).ToList();
                // The browser already chose the rules for this family's category.
                var checks = ParameterStandard.Check(request.Rules, null, models, id => GroupLabel(GroupId(id)));

                bool changed = false;
                var expected = new Dictionary<Guid, (string Name, string Group)>();
                var typeFixes = new List<RuleResult>();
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
                                expected[guid] = (name, GroupLabel(target));
                                result.Lines.Add($"added {name}");
                                changed = true;
                                break;
                            case RuleState.WrongGroup:
                                var fp = parameters[models.IndexOf(c.Existing!)];
                                if (MoveGroup(doc, fp, target, definitions))
                                {
                                    expected[fp.GUID] = (name, GroupLabel(target));
                                    result.Lines.Add($"moved {name} from {c.Existing!.ParamGroup} to {GroupLabel(target)}");
                                    changed = true;
                                }
                                else result.Lines.Add($"could not move {name} to {GroupLabel(target)}, left in {c.Existing!.ParamGroup}");
                                if (c.TypeDiffers) typeFixes.Add(c);
                                break;
                            case RuleState.TypeDiffers:
                                typeFixes.Add(c);
                                break;
                            case RuleState.NameClash:
                                var clash = parameters[models.IndexOf(c.Existing!)];
                                if (clash.IsShared && !request.Force)
                                { result.Lines.Add($"{name}: another shared parameter has this name, left alone"); break; }
                                if (!Guid.TryParse(c.Rule.Guid, out var clashGuid) || !definitions.TryGetValue(clashGuid, out var office))
                                { result.Lines.Add($"{name} not in the shared parameter file, left alone"); break; }
                                var wasShared = clash.IsShared;
                                using (var sub = new SubTransaction(doc))
                                {
                                    sub.Start();
                                    try
                                    {
                                        // Keeps values, formulas and labels; type/instance stays as it was.
                                        // Another shared one (forced) goes through a family parameter first.
                                        if (wasShared) clash = fm.ReplaceParameter(clash, "RVTuk swap " + Guid.NewGuid().ToString("N").Substring(0, 8), target, clash.IsInstance);
                                        fm.ReplaceParameter(clash, office, target, clash.IsInstance);
                                        sub.Commit();
                                        expected[clashGuid] = (name, GroupLabel(target));
                                        result.Lines.Add($"replaced the {(wasShared ? "other shared" : "family")} parameter {name} with the office's shared one{(wasShared ? " (forced)" : "")}");
                                        changed = true;
                                    }
                                    catch (Exception ex)
                                    {
                                        sub.RollBack();
                                        result.Lines.Add($"could not replace the family parameter {name}: {ex.Message}");
                                    }
                                }
                                break;
                        }
                    }
                    // After the adds and moves: a formula first, so making Version type loses nothing.
                    foreach (var c in checks.Where(c => c.NeedsFormula)) changed |= AddVersionFormula(doc, c, result);
                    foreach (var c in typeFixes) changed |= FixType(doc, c, c.Rule.Name, result, request.Force);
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

                // Trust the file, not the session: close it and look again.
                if (!request.Verify) return;
                doc.Close(false);
                doc = null;
                var wrong = ReadBack(app, path, expected);
                if (wrong.Count > 0)
                {
                    result.Lines.AddRange(wrong);
                    result.Outcome = FixOutcome.Failed;
                    result.NotKept = true;
                }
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
