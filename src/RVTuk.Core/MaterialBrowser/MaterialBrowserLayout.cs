using System;
using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.MaterialBrowser
{
    /// <summary>One parameter's place on the Configuration tab: shown or not, in list order.</summary>
    public sealed class MaterialFieldSetting
    {
        public string Name { get; set; } = "";
        public bool Show { get; set; }
    }

    /// <summary>The parameter columns' rules, as settled with Daniel on the HTML mock (2026-12-10).</summary>
    public static class MaterialFieldLayout
    {
        /// <summary>Always first, on its own line, two columns wide.</summary>
        public const string Description = "Description";
        /// <summary>Three rows tall, text wrapped.</summary>
        public const string Comments = "Comments";
        public const int Rows = 3;

        /// <summary>Shown when nobody has chosen otherwise, in this order.</summary>
        public static readonly IReadOnlyList<string> DefaultShown = new[]
        {
            Description, "Class", Comments, "Keywords", "Keynote", "Mark", "Manufacturer", "Model",
        };

        /// <summary>
        /// The saved settings, then every parameter they do not name (default ones shown, the rest
        /// hidden, by name), so a parameter added to the project later still reaches the list.
        /// A saved name the project no longer has is kept, for the next project that has it.
        /// </summary>
        public static List<MaterialFieldSetting> Merge(IEnumerable<MaterialFieldSetting>? saved, IEnumerable<string> present)
        {
            var result = new List<MaterialFieldSetting>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in saved ?? Enumerable.Empty<MaterialFieldSetting>())
                if (!string.IsNullOrEmpty(s.Name) && seen.Add(s.Name))
                    result.Add(new MaterialFieldSetting { Name = s.Name, Show = s.Show });

            var rest = present.Where(n => !seen.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var d in DefaultShown)
                if (rest.Contains(d, StringComparer.OrdinalIgnoreCase))
                    result.Add(new MaterialFieldSetting { Name = d, Show = true });
            foreach (var n in rest.Where(n => !DefaultShown.Contains(n, StringComparer.OrdinalIgnoreCase))
                         .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                result.Add(new MaterialFieldSetting { Name = n, Show = false });
            return result;
        }

        /// <summary>
        /// Where each shown field goes in the grid under Description: columns of <see cref="Rows"/>
        /// rows, filled top to bottom in order. Comments takes a whole column of its own; the
        /// fields after it fill any gap it left first (CSS's "grid-auto-flow: column dense").
        /// </summary>
        public static List<(string Name, int Column, int Row, int RowSpan)> Place(IEnumerable<string> shown)
        {
            var result = new List<(string, int, int, int)>();
            var taken = new List<bool[]>();
            foreach (var name in shown)
            {
                if (string.Equals(name, Description, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(name, Comments, StringComparison.OrdinalIgnoreCase))
                {
                    int col = taken.FindIndex(c => c.All(t => !t));
                    if (col < 0) { col = taken.Count; taken.Add(new bool[Rows]); }
                    for (int r = 0; r < Rows; r++) taken[col][r] = true;
                    result.Add((name, col, 0, Rows));
                    continue;
                }
                int c2 = taken.FindIndex(c => c.Any(t => !t));
                if (c2 < 0) { c2 = taken.Count; taken.Add(new bool[Rows]); }
                int row = Array.IndexOf(taken[c2], false);
                taken[c2][row] = true;
                result.Add((name, c2, row, 1));
            }
            return result;
        }
    }

    /// <summary>The browsers' search: every word typed must appear somewhere, in any order.</summary>
    public static class MaterialSearch
    {
        public static bool Matches(string text, string? query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            foreach (var word in query!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                if (text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) < 0) return false;
            return true;
        }
    }
}
