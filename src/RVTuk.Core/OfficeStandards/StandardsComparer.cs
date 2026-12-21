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
        }

        public StandardKind Kind { get; }
        public ProjectType? Project { get; }
        public StandardType? Office { get; }
        public RowState State { get; }
        /// <summary>The fields whose values differ, in the kind's order.</summary>
        public IReadOnlyList<string> Differences { get; }
        /// <summary>Matched by one of the office type's former names: the office calls it <see cref="Office"/>'s name now.</summary>
        public bool Renamed { get; }
        public string Name => Project?.Type.Name ?? Office!.Name;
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
            kind.Fields.Where(f => FieldRules.Normalize(f, a.Get(f.Name)) != FieldRules.Normalize(f, b.Get(f.Name)))
                .Select(f => f.Name).ToList();
    }
}
