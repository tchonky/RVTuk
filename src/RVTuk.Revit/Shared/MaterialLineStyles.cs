using System.Collections.Generic;
using Autodesk.Revit.DB;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Core.Shared.Config;
using RVTuk.Core.Shared.Standards;
using RVTuk.Core.WallFinishes;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.Revit.Shared
{
    /// <summary>
    /// Which line style a material is drawn with: the office's choice in the library database
    /// (made in the Material Browser, kept in RVTukStandards.db), else <c>_DP-Mat &lt;material&gt;</c>. Shared by the Material
    /// Browser, which chooses, and Wall Finishes, which draws.
    /// </summary>
    public static class MaterialLineStyles
    {
        /// <summary>The office standards file (<see cref="StandardsDatabase"/>), or null when no library folder is set on this PC.</summary>
        public static string? DatabasePath()
        {
            var config = ConfigManager.LoadConfig();
            return string.IsNullOrWhiteSpace(config.LibraryFolderPath) ? null : StandardsDatabase.Resolve(config.DatabasePath);
        }

        /// <summary>The office's choices by material name; empty when the database is missing or unreadable.</summary>
        public static Dictionary<string, MaterialLineStyle> LoadOffice()
        {
            var path = DatabasePath();
            return path == null
                ? new Dictionary<string, MaterialLineStyle>(System.StringComparer.OrdinalIgnoreCase)
                : MaterialLineStyleStore.ReadAll(path);
        }

        public static string NameFor(Material material, IReadOnlyDictionary<string, MaterialLineStyle> office) =>
            office.TryGetValue(material.Name, out var s) ? s.StyleName : FinishStyleName.For(material.Name);

        /// <summary>
        /// How the material's style should look when a project lacks it: the database's pattern and
        /// colour, else solid in the material's own colour (as Wall Finishes always made it).
        /// </summary>
        public static PatternSlot NewLookFor(Document doc, Material material, IReadOnlyDictionary<string, MaterialLineStyle> office)
        {
            office.TryGetValue(material.Name, out var s);
            var pattern = s?.PatternName == null ? null : LinePatternElement.GetLinePatternElementByName(doc, s.PatternName);
            return new PatternSlot
            {
                PatternId = (pattern?.Id ?? LinePatternElement.GetSolidPatternId()).Value,
                Colour = s?.Colour ?? ToRgb(material.Color),
            };
        }

        /// <summary>The style, made with <paramref name="look"/> when the project lacks it. Call inside a transaction.</summary>
        public static Category Ensure(Document doc, string name, PatternSlot look)
        {
            var lines = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
            if (lines.SubCategories.Contains(name)) return lines.SubCategories.get_Item(name);
            var created = doc.Settings.Categories.NewSubcategory(lines, name);
            if (look.Colour != null) created.LineColor = ToColor(look.Colour);
            created.SetLinePatternId(new ElementId(look.PatternId), GraphicsStyleType.Projection);
            return created;
        }

        public static Rgb? ToRgb(Color c) => c.IsValid ? new Rgb(c.Red, c.Green, c.Blue) : null;
        public static Color ToColor(Rgb c) => new Color(c.R, c.G, c.B);
    }
}
