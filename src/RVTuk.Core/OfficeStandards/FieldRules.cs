using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.Core.OfficeStandards
{
    /// <summary>How each kind of field's text is checked, compared and read.</summary>
    public static class FieldRules
    {
        /// <summary>A line style drawn solid: Revit's own pattern, not a type.</summary>
        public const string SolidLine = "Solid";
        /// <summary>Revit's own solid fill, whatever the project calls it.</summary>
        public const string SolidFill = "Solid fill";
        /// <summary>After a model fill pattern's name, where a field names one.</summary>
        public const string ModelSuffix = " [model]";

        /// <summary>Why <paramref name="value"/> is refused, or null when it is fine. A pattern's name is checked by the library, which knows its patterns.</summary>
        public static string? Check(FieldSpec f, string value)
        {
            var v = (value ?? "").Trim();
            switch (f.Kind)
            {
                case FieldKind.Pen:
                    return int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var pen) && pen >= 1 && pen <= 16
                        ? null : f.Name + " must be a pen number from 1 to 16.";
                case FieldKind.Colour:
                    return ParseColour(v) != null ? null : f.Name + " must be a colour written #RRGGBB, such as #000000 for black.";
                case FieldKind.YesNo:
                    return v == "Yes" || v == "No" ? null : f.Name + " must be Yes or No.";
                case FieldKind.Choice:
                    return f.Choices.Contains(v) ? null : f.Name + " must be one of: " + string.Join(", ", f.Choices) + ".";
                case FieldKind.Segments:
                    return PatternText.TryParseSegments(v, out _, out var e1) ? null : f.Name + ": " + e1;
                case FieldKind.Grids:
                    return PatternText.TryParseGrids(v, out _, out var e2) ? null : f.Name + ": " + e2;
                case FieldKind.DraftingPattern:
                    return v.EndsWith(ModelSuffix, StringComparison.OrdinalIgnoreCase) ? f.Name + " must be a drafting pattern: Revit takes no model pattern there." : null;
                case FieldKind.Categories:
                    return Categories(v).Count > 0 ? null : f.Name + " needs at least one category, one a line.";
                default:
                    return null;
            }
        }

        /// <summary>The text two values are compared by: the same value always gives the same text.</summary>
        public static string Normalize(FieldSpec f, string value)
        {
            var v = (value ?? "").Trim();
            switch (f.Kind)
            {
                case FieldKind.Pen:
                    return int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var pen) ? pen.ToString(CultureInfo.InvariantCulture) : v;
                case FieldKind.Colour:
                    return v.ToUpperInvariant();
                case FieldKind.LinePattern:
                case FieldKind.FillPattern:
                case FieldKind.DraftingPattern:
                    // Revit's names, matched as the types are: case and outer spaces ignored.
                    return v.ToUpperInvariant();
                case FieldKind.Segments:
                    return PatternText.TryParseSegments(v, out var s, out _) ? PatternText.FormatSegments(s) : v;
                case FieldKind.Grids:
                    return PatternText.TryParseGrids(v, out var g, out _) ? PatternText.FormatGrids(g) : v;
                case FieldKind.Fixed:
                    return v.ToUpperInvariant();
                case FieldKind.Categories:
                    return string.Join("\n", Categories(v).Select(c => c.ToUpperInvariant()).OrderBy(c => c, StringComparer.Ordinal));
                default:
                    return v;
            }
        }

        /// <summary>A Categories field's names: one a line, each once, case ignored.</summary>
        public static List<string> Categories(string value) =>
            (value ?? "").Split('\n').Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>The type a pattern field names, as (kind, name); null for none and for Revit's own solid patterns.</summary>
        public static (string Kind, string Name)? Reference(FieldSpec f, string value)
        {
            var v = (value ?? "").Trim();
            if (v.Length == 0) return null;
            if (f.Kind == FieldKind.LinePattern)
                return string.Equals(v, SolidLine, StringComparison.OrdinalIgnoreCase) ? null : (StandardKind.LinePatternKey, v);
            if (!IsFillPattern(f.Kind) || string.Equals(v, SolidFill, StringComparison.OrdinalIgnoreCase)) return null;
            return v.EndsWith(ModelSuffix, StringComparison.OrdinalIgnoreCase)
                ? (StandardKind.ModelPatternKey, v.Substring(0, v.Length - ModelSuffix.Length).Trim())
                : (StandardKind.DraftingPatternKey, v);
        }

        public static bool IsFillPattern(FieldKind kind) => kind == FieldKind.FillPattern || kind == FieldKind.DraftingPattern;

        /// <summary>How a field names a fill pattern.</summary>
        public static string FillPatternField(string name, bool model) => model ? name + ModelSuffix : name;

        public static string FormatColour(byte r, byte g, byte b) => "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");

        /// <summary>#RRGGBB as a colour, or null.</summary>
        public static Rgb? ParseColour(string text)
        {
            var v = (text ?? "").Trim();
            if (v.Length != 7 || v[0] != '#'
                || !int.TryParse(v.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var c))
                return null;
            return new Rgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
        }
    }
}
