using System;
using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.OfficeStandards
{
    public enum RowState
    {
        Same,
        /// <summary>⟲ Sync offered: a field or the name differs.</summary>
        Differs,
        /// <summary>⇪ Suggest offered (⇪ Add for the maintainer).</summary>
        OnlyInProject,
        /// <summary>⬇ Get offered.</summary>
        OnlyInOffice,
    }

    /// <summary>One line of the window: a project's type, the office's, or the two matched.</summary>
    public sealed class StandardRow
    {
        public StandardRow(StandardKind kind, ProjectType? project, StandardType? office, IReadOnlyList<string> differences, bool renamed)
        {
            Kind = kind;
            Project = project;
            Office = office;
            Differences = differences;
            Renamed = renamed;
            State = project == null ? RowState.OnlyInOffice
                : office == null ? RowState.OnlyInProject
                : differences.Count > 0 || (renamed && kind.CanRename) ? RowState.Differs
                : RowState.Same;

            var fixedOnes = kind.Fields.Where(f => f.Kind == FieldKind.Fixed && differences.Contains(f.Name))
                .Select(f => f.Name == "GUID" ? f.Name : f.Name.ToLowerInvariant()).ToList();
            if (fixedOnes.Count > 0)
                Blocked = "Its " + string.Join(" and ", fixedOnes) + (fixedOnes.Count == 1 ? " differs" : " differ") + " from the office's: it is another "
                          + kind.Noun + " with the same name, which Sync cannot turn into the office's.";
            else if (kind == StandardKind.ProjectParameters && State == RowState.OnlyInOffice && office!.Get("GUID").Trim().Length == 0)
                Blocked = "A plain project parameter: Revit's API adds only shared ones, so add it by hand in Revit's Project Parameters.";
            else if (kind == StandardKind.ProjectParameters && State == RowState.Differs)
            {
                // Sync moves the group and adds the office's categories; what would lose values stays.
                var mine = FieldRules.Categories(project!.Type.Get("Categories"));
                var theirs = FieldRules.Categories(office!.Get("Categories"));
                var kept = new List<string>();
                var extra = mine.Where(c => !theirs.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
                if (extra.Count > 0) kept.Add("it on " + string.Join(", ", extra) + ", which the office's is not on");
                if (differences.Contains("Binding"))
                    kept.Add("it " + Article(project.Type.Get("Binding")) + " parameter, where the office's is " + Article(office.Get("Binding")) + " one");
                var leaves = kept.Count == 0 ? null : "Sync keeps " + string.Join(", and keeps ", kept)
                    + ", since Revit would lose values: change that by hand in Revit's Project Parameters if you mean to.";
                bool syncDoes = differences.Contains("Group") || theirs.Any(c => !mine.Contains(c, StringComparer.OrdinalIgnoreCase));
                if (syncDoes) SyncLeaves = leaves;
                else Blocked = leaves;
            }
        }

        private static string Article(string binding) => binding.Trim().ToLowerInvariant() == "instance" ? "an instance" : "a type";

        public StandardKind Kind { get; }
        public ProjectType? Project { get; }
        public StandardType? Office { get; }
        public RowState State { get; }
        /// <summary>The fields whose values differ, in the kind's order.</summary>
        public IReadOnlyList<string> Differences { get; }
        /// <summary>Matched by one of the office type's former names: the office calls it <see cref="Office"/>'s name now.</summary>
        public bool Renamed { get; }
        public string Name => Project?.Type.Name ?? Office!.Name;
        /// <summary>Why neither Sync nor Get can bring the office's type in, or null.</summary>
        public string? Blocked { get; }
        /// <summary>What Sync leaves as this project has it, and why; null when Sync makes it the office's.</summary>
        public string? SyncLeaves { get; }
    }

    /// <summary>Matches a project's types of one kind with the office's, and says how each pair differs.</summary>
    public static class StandardsComparer
    {
        /// <summary>Types are matched by name, outer spaces and case ignored.</summary>
        public static string Key(string name) => (name ?? "").Trim().ToUpperInvariant();

        public static List<StandardRow> Compare(StandardKind kind, IEnumerable<ProjectType> project, IEnumerable<StandardType> office)
        {
            var left = project.ToList();
            var offices = office.ToList();
            var pairs = new List<(StandardType Office, ProjectType Project, bool Renamed)>();

            ProjectType? Take(string name)
            {
                var p = left.FirstOrDefault(x => Key(x.Type.Name) == Key(name));
                if (p != null) left.Remove(p);
                return p;
            }

            // By name first, so a former name never takes a type the office still names.
            var unmatched = new List<StandardType>();
            foreach (var o in offices)
            {
                var p = Take(o.Name);
                if (p != null) pairs.Add((o, p, false));
                else unmatched.Add(o);
            }
            var rows = new List<StandardRow>();
            foreach (var o in unmatched)
            {
                var p = o.FormerNames.Select(Take).FirstOrDefault(x => x != null);
                if (p != null) pairs.Add((o, p, true));
                else rows.Add(new StandardRow(kind, null, o, new string[0], false));
            }
            rows.AddRange(pairs.Select(x => new StandardRow(kind, x.Project, x.Office, Differences(kind, x.Project.Type, x.Office), x.Renamed)));
            rows.AddRange(left.Select(p => new StandardRow(kind, p, null, new string[0], false)));
            return rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static List<string> Differences(StandardKind kind, StandardType a, StandardType b) =>
            kind.Fields.Where(f => FieldRules.Normalize(f, a.Get(f.Name)) != FieldRules.Normalize(f, b.Get(f.Name))
                                   && !(f.Name == "Data type" && SameShared(a, b)))
                .Select(f => f.Name).ToList();

        // One shared parameter, by its GUID: its data type is the same, whatever label each Revit gave it.
        private static bool SameShared(StandardType a, StandardType b)
        {
            var g = a.Get("GUID").Trim();
            return g.Length > 0 && string.Equals(g, b.Get("GUID").Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
