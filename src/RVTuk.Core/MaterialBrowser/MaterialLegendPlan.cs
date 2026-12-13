using System;
using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.MaterialBrowser
{
    /// <summary>One material the legend can show: what its tick list needs.</summary>
    public sealed class LegendMaterial
    {
        /// <summary>The material's UniqueId.</summary>
        public string Key { get; set; } = "";
        public string Class { get; set; } = "";
        public string Mark { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Show { get; set; } = true;
    }

    /// <summary>
    /// The material legend's content: one legend view per class, a block per ticked material, sorted by
    /// Mark, and a class with more blocks than one legend holds continues in "Walls 2", "Walls 3"…
    /// </summary>
    public static class MaterialLegendPlan
    {
        public const string ViewPrefix = "RVTuk Materials – ";
        public const string HeaderLabel = "טיפוס גמר:";

        /// <summary>The block's lines under the header: the material parameter, and its Hebrew label. An empty value leaves its line out.</summary>
        public static readonly IReadOnlyList<(string Parameter, string Label)> Lines = new[]
        {
            ("Description", "תאור:"),
            ("Model", "סוג:"),
            ("Dimensions", "מידות:"),
            ("Finishing", "גמר:"),
            ("Color", "גוון:"),
            ("Comments", "הערות:"),
        };

        public static List<(string ViewName, List<LegendMaterial> Materials)> Legends(IEnumerable<LegendMaterial> materials, int perLegend)
        {
            perLegend = Math.Max(1, perLegend);
            var all = materials.Where(m => m.Show).ToList();
            var legends = new List<(string, List<LegendMaterial>)>();
            foreach (var (title, cls) in MaterialTabs.All)
            {
                var mine = all.Where(m => m.Class == cls)
                    .OrderBy(m => m.Mark, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                for (int i = 0; i * perLegend < mine.Count; i++)
                    legends.Add((ViewPrefix + title + (i == 0 ? "" : " " + (i + 1)), mine.Skip(i * perLegend).Take(perLegend).ToList()));
            }
            return legends;
        }
    }
}
