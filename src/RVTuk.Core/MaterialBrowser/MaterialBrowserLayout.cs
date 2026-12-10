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
        public const int Rows = 3;

        /// <summary>
        /// Never shown: the keynote is shown by a keynote tag, not kept per material here (Daniel,
        /// 2026-12-10, replacing the keynote picker).
        /// </summary>
        public static readonly IReadOnlyList<string> Excluded = new[] { "Keynote" };

        /// <summary>Shown when nobody has chosen otherwise, in this order.</summary>
        public static readonly IReadOnlyList<string> DefaultShown = new[]
        {
            Description, "Class", "Comments", "Keywords", "Dimensions", "Finishing", "Color", "Mark", "Manufacturer", "Model",
        };

        /// <summary>
        /// The saved settings, then every parameter they do not name (default ones shown, the rest
        /// hidden, by name), so a parameter added to the project later still reaches the list.
        /// Only parameters the project has, and none <see cref="Excluded"/>.
        /// </summary>
        public static List<MaterialFieldSetting> Merge(IEnumerable<MaterialFieldSetting>? saved, IEnumerable<string> present)
        {
            var have = new HashSet<string>(present.Where(n => !Excluded.Contains(n, StringComparer.OrdinalIgnoreCase)),
                StringComparer.OrdinalIgnoreCase);
            var result = new List<MaterialFieldSetting>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in saved ?? Enumerable.Empty<MaterialFieldSetting>())
                if (have.Contains(s.Name) && seen.Add(s.Name))
                    result.Add(new MaterialFieldSetting { Name = s.Name, Show = s.Show });

            var rest = have.Where(n => !seen.Contains(n)).ToList();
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
        /// rows, filled top to bottom in order, one row each.
        /// </summary>
        public static List<(string Name, int Column, int Row, int RowSpan)> Place(IEnumerable<string> shown) =>
            shown.Where(n => !string.Equals(n, Description, StringComparison.OrdinalIgnoreCase))
                .Select((n, i) => (n, i / Rows, i % Rows, 1)).ToList();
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
