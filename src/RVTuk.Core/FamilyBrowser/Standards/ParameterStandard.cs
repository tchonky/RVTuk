using System;
using System.Collections.Generic;
using System.Linq;
using RVTuk.Core.FamilyBrowser.Models;

namespace RVTuk.Core.FamilyBrowser.Standards
{
    /// <summary>
    /// One row of the office's parameter standard: a shared parameter from the office file, the
    /// group it belongs in, whether it is added as type or instance, and the categories it covers.
    /// </summary>
    public sealed class ParameterRule
    {
        /// <summary>The shared parameter's GUID, "D" format.</summary>
        public string Guid { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>From the shared parameter file, for display only.</summary>
        public string DataType { get; set; } = "";
        /// <summary>The group's ForgeTypeId.TypeId; empty for Revit's "Other".</summary>
        public string GroupTypeId { get; set; } = "";
        /// <summary>Used only when the parameter is added; an existing one keeps its own.</summary>
        public bool IsInstance { get; set; }
        /// <summary>Category names; empty = every category.</summary>
        public List<string> Categories { get; set; } = new List<string>();

        /// <summary>A copy that later edits on the Standards page cannot reach; <paramref name="withCategories"/> false clears them.</summary>
        public ParameterRule Clone(bool withCategories = true) => new ParameterRule
        {
            Guid = Guid, Name = Name, DataType = DataType, GroupTypeId = GroupTypeId, IsInstance = IsInstance,
            Categories = withCategories ? new List<string>(Categories) : new List<string>(),
        };

        public bool AppliesTo(string? category) =>
            Categories.Count == 0 || Categories.Any(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase));
    }

    public enum RuleState { Ok, Missing, WrongGroup, TypeDiffers, NameClash }

    /// <summary>
    /// How one family meets one rule. <see cref="TypeDiffers"/> can also be true on a
    /// <see cref="RuleState.WrongGroup"/>: the fix moves it and leaves type/instance as it is.
    /// </summary>
    public sealed class RuleResult
    {
        public ParameterRule Rule { get; }
        public RuleState State { get; }
        /// <summary>The family's parameter the rule matched by GUID, or by name on a clash; null when missing.</summary>
        public ParameterModel? Existing { get; }
        public bool TypeDiffers { get; }

        public RuleResult(ParameterRule rule, RuleState state, ParameterModel? existing, bool typeDiffers)
        { Rule = rule; State = state; Existing = existing; TypeDiffers = typeDiffers; }

        public bool IsProblem => State != RuleState.Ok || NeedsFormula;

        /// <summary>The version parameter without a formula: Fix locks it with one holding its value,
        /// "1.0" when it has none (Daniel, 2026-12-15).</summary>
        public bool NeedsFormula => Util.FamilyVersionCheck.IsVersionName(Rule.Name) && string.IsNullOrWhiteSpace(Existing?.Formula);
        /// <summary>The fix adds, moves, replaces a family parameter of its name, or makes an
        /// instance parameter with a formula a type one; the rest is only reported.</summary>
        public bool IsFixable => State == RuleState.Missing || State == RuleState.WrongGroup
            || (State == RuleState.NameClash && Existing!.Kind != "Shared")
            || CanMakeType || NeedsFormula;

        /// <summary>Fixable, counting type/instance switches when the maintainer forces them.</summary>
        public bool IsFixableWith(bool force) => IsFixable || (force && NeedsForce);

        /// <summary>Only Force fixes it: a type/instance switch that may lose values, or another
        /// shared parameter of the same name, whose GUID projects may schedule or tag by.</summary>
        public bool NeedsForce => (TypeDiffers && !CanMakeType) || (State == RuleState.NameClash && !IsFixable);

        /// <summary>Instance where the standard says type, but a formula drives it, so every
        /// instance holds the same value and making it a type parameter loses nothing (Daniel, 2026-12-14).</summary>
        public bool CanMakeType => TypeDiffers && Existing!.IsInstance && !Rule.IsInstance
            && (!string.IsNullOrWhiteSpace(Existing.Formula) || NeedsFormula);

        /// <summary>One plain line, as the browser and the report show it.</summary>
        public string Describe(string groupLabel)
        {
            string kind(bool inst) => inst ? "instance" : "type";
            var typeNote = CanMakeType
                ? " It is an instance parameter with a formula; Fix makes it a type parameter, keeping the formula."
                : TypeDiffers
                ? $" It is {(Existing!.IsInstance ? "an instance" : "a type")} parameter; the standard says {kind(Rule.IsInstance)}. Reported; Force fix switches it."
                : "";
            var formulaNote = NeedsFormula ? " No formula: Fix locks it with one holding its value (\"1.0\" when empty)." : "";
            return (State switch
            {
                RuleState.Missing    => $"Missing. Fix adds it to {groupLabel} as a {kind(Rule.IsInstance)} parameter.",
                RuleState.WrongGroup => $"In {ParameterStandard.GroupOf(Existing!)}. Fix moves it to {groupLabel}.{typeNote}",
                RuleState.TypeDiffers => typeNote.TrimStart(),
                RuleState.NameClash  => Existing!.Kind == "Shared"
                    ? "Another shared parameter (another GUID) has this name. Left alone; Force fix replaces it with the office's."
                    : $"A family parameter has this name. Fix replaces it with the office's shared one in {groupLabel}, keeping its values and formulas.",
                _ => NeedsFormula ? "" : $"In {groupLabel}, as a {kind(Existing!.IsInstance)} parameter.",
            } + formulaNote).Trim();
        }
    }

    public static class ParameterStandard
    {
        /// <summary>Revit's label for the empty group. The index stores null when Revit gave no label.</summary>
        public const string OtherGroup = "Other";

        public static string GroupOf(ParameterModel p) =>
            string.IsNullOrEmpty(p.ParamGroup) ? OtherGroup : p.ParamGroup!;

        /// <summary>
        /// Checks one family's parameters against the rules that cover its category. Groups are
        /// compared by label: <paramref name="groupLabel"/> turns a rule's GroupTypeId into the label
        /// Revit shows (the index keeps labels, in the scanning Revit's language).
        /// </summary>
        public static List<RuleResult> Check(IEnumerable<ParameterRule> rules, string? category,
            IReadOnlyList<ParameterModel> parameters, Func<string, string> groupLabel)
        {
            var results = new List<RuleResult>();
            foreach (var rule in rules)
            {
                if (!rule.AppliesTo(category)) continue;
                var byGuid = parameters.FirstOrDefault(p => string.Equals(p.Guid, rule.Guid, StringComparison.OrdinalIgnoreCase));
                if (byGuid == null)
                {
                    var byName = parameters.FirstOrDefault(p => string.Equals(p.ParameterName, rule.Name, StringComparison.OrdinalIgnoreCase));
                    results.Add(byName == null
                        ? new RuleResult(rule, RuleState.Missing, null, false)
                        : new RuleResult(rule, RuleState.NameClash, byName, false));
                    continue;
                }
                var typeDiffers = byGuid.IsInstance != rule.IsInstance;
                var sameGroup = string.Equals(GroupOf(byGuid), groupLabel(rule.GroupTypeId), StringComparison.OrdinalIgnoreCase);
                var state = !sameGroup ? RuleState.WrongGroup : typeDiffers ? RuleState.TypeDiffers : RuleState.Ok;
                results.Add(new RuleResult(rule, state, byGuid, typeDiffers));
            }
            return results;
        }

        /// <summary>The library's Revit year: the most common non-zero year (a tie takes the lower); 0 when none.</summary>
        public static int LibraryYear(IEnumerable<int> fileYears) =>
            fileYears.Where(y => y > 0).GroupBy(y => y)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                .Select(g => g.Key).FirstOrDefault();

        /// <summary>Null when the family may be saved (upgraded if older); otherwise why it is skipped.</summary>
        public static string? SkipReason(int fileYear, int libraryYear) =>
            fileYear <= 0 ? "Revit year unknown"
            : fileYear > libraryYear ? $"saved in Revit {fileYear}, newer than the library's {libraryYear}"
            : null;

        /// <summary>Revit's backup copies of a family, "&lt;name&gt;.NNNN.rfa" beside it.</summary>
        public static List<string> Backups(string rfaPath)
        {
            var dir = System.IO.Path.GetDirectoryName(rfaPath);
            if (string.IsNullOrEmpty(dir) || !System.IO.Directory.Exists(dir)) return new List<string>();
            var stem = System.Text.RegularExpressions.Regex.Escape(System.IO.Path.GetFileNameWithoutExtension(rfaPath));
            var pattern = new System.Text.RegularExpressions.Regex("^" + stem + @"\.\d{4}\.rfa$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return System.IO.Directory.GetFiles(dir, "*.rfa")
                .Where(f => pattern.IsMatch(System.IO.Path.GetFileName(f))).ToList();
        }
    }
}

namespace RVTuk.Core.FamilyBrowser.Standards
{
    /// <summary>What the browser asks Revit to do to one library family.</summary>
    public sealed class FixRequest
    {
        public string FullPath { get; set; } = "";
        /// <summary>Absolute path of the office shared parameter file.</summary>
        public string SharedParameterFile { get; set; } = "";
        /// <summary>The rules that cover this family's category, with their categories cleared (already applied).</summary>
        public IReadOnlyList<ParameterRule> Rules { get; set; } = Array.Empty<ParameterRule>();
        public int LibraryYear { get; set; }
        /// <summary>Reopen the saved file to confirm the changes: a batch asks it of its first saved
        /// family only (Daniel, 2026-12-14), as a guard against Revit not keeping a change.</summary>
        public bool Verify { get; set; }
        /// <summary>Switch type/instance to the standard's even without a formula (Daniel, 2026-12-15);
        /// the maintainer has been warned it may lose values.</summary>
        public bool Force { get; set; }
    }

    public enum FixOutcome { Saved, Unchanged, Skipped, Failed }

    public sealed class FixResult
    {
        public FixOutcome Outcome { get; set; }
        /// <summary>What was done or left alone, or why it was skipped or failed.</summary>
        public List<string> Lines { get; set; } = new List<string>();
        /// <summary>Saved, but reopening it showed a change was not kept.</summary>
        public bool NotKept { get; set; }
    }
}
