using System;
using System.Collections.Generic;
using System.Linq;
using RVTuk.Core.Shared;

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
        /// <summary>Each class's legend name starts with the office's sheet code for it (Daniel, 2026-12-13).</summary>
        public static readonly IReadOnlyDictionary<string, string> Codes = new Dictionary<string, string>
        {
            ["KK_Walls"] = "4-TE_1WP",
            ["KK_Floors"] = "4-TE_1FP",
            ["KK_Ceilings"] = "4-TE_1CS",
            ["KK_General"] = "4-TE_1GE",
        };

        /// <summary>True for a legend this tool draws, which every run wipes.</summary>
        public static bool IsOurs(string viewName) => Codes.Values.Any(c => viewName.StartsWith(c + " – "));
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

        public static List<(string ViewName, string Class, List<LegendMaterial> Materials)> Legends(IEnumerable<LegendMaterial> materials, int perLegend)
        {
            perLegend = Math.Max(1, perLegend);
            var all = materials.Where(m => m.Show).ToList();
            var legends = new List<(string, string, List<LegendMaterial>)>();
            foreach (var (title, cls) in MaterialTabs.All)
            {
                var mine = all.Where(m => m.Class == cls)
                    .OrderBy(m => m.Mark, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                for (int i = 0; i * perLegend < mine.Count; i++)
                    legends.Add((Codes[cls] + " – " + title + (i == 0 ? "" : " " + (i + 1)), cls, mine.Skip(i * perLegend).Take(perLegend).ToList()));
            }
            return legends;
        }
    }

    /// <summary>
    /// The legend's settings, kept in the project as one JSON text so a new setting never needs a new
    /// storage schema. Read and written alike on every framework (no dictionaries: the two JSON writers differ there).
    /// </summary>
    public sealed class LegendSettings
    {
        /// <summary>UniqueIds of the materials left out; new materials start ticked.</summary>
        public List<string> Hidden { get; set; } = new List<string>();
        public int PerLegend { get; set; } = 8;
        public int WidthMm { get; set; } = 120;
        public int SquareMm { get; set; } = 22;
        /// <summary>The legend views' scale, 1:Scale. Sizes above are on the sheet.</summary>
        public int Scale { get; set; } = 1;
        /// <summary>The title on top of every legend of a class, in <see cref="MaterialTabs.All"/> order; empty for none.</summary>
        public List<string> Titles { get; set; } = DefaultTitles();

        private static List<string> DefaultTitles() => new List<string> { "מקרא גמר קירות", "מקרא גמר רצפות", "מקרא גמר תקרות", "מקרא גמר כללי" };

        public string TitleOf(string cls)
        {
            int i = MaterialTabs.All.Select(t => t.Class).ToList().IndexOf(cls);
            return i >= 0 && i < Titles.Count ? Titles[i] ?? "" : "";
        }

        public string ToJson() => Json.Write(this);

        /// <summary>Unreadable text gives the defaults; a missing value (net48's reader skips initialisers) takes its default.</summary>
        public static LegendSettings FromJson(string? json)
        {
            LegendSettings? s = null;
            try { if (!string.IsNullOrEmpty(json)) s = Json.Read<LegendSettings>(json!); }
            catch (Exception) { }
            s ??= new LegendSettings();
            var d = new LegendSettings();
            s.Hidden ??= d.Hidden;
            s.Titles ??= d.Titles;
            while (s.Titles.Count < MaterialTabs.All.Count) s.Titles.Add("");
            if (s.PerLegend <= 0) s.PerLegend = d.PerLegend;
            if (s.WidthMm <= 0) s.WidthMm = d.WidthMm;
            if (s.SquareMm <= 0) s.SquareMm = d.SquareMm;
            if (s.Scale <= 0) s.Scale = d.Scale;
            return s;
        }
    }
}
