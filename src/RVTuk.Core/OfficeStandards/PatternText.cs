using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.Core.OfficeStandards
{
    /// <summary>A line pattern's part, as Revit's LinePatternSegmentType.</summary>
    public enum SegmentMark { Dash, Space, Dot }

    /// <summary>
    /// Line and fill patterns as text, in millimetres, so the library keeps them readable and two
    /// can be compared as text: a line pattern as Revit's Line Patterns dialog lists it
    /// ("Dash 3, Space 1.5, Dot, Space 1.5"), a fill pattern's grids as the lines of a .pat file
    /// ("45, 0, 0, 0, 1.5, 3, -1.5": angle, origin x and y, shift, offset, then dashes, gaps
    /// negative). Lengths are on paper for drafting patterns, in the model for model ones.
    /// </summary>
    public static class PatternText
    {
        private const double MmPerFoot = 304.8;

        public static string FormatSegments(IEnumerable<(SegmentMark Mark, double Feet)> segments) =>
            string.Join(", ", segments.Select(s => s.Mark == SegmentMark.Dot ? "Dot" : s.Mark + " " + Mm(s.Feet)));

        /// <summary>A dash or a dot, then a space, over and over: what Revit accepts. Lengths in feet; a dot's 0.</summary>
        public static bool TryParseSegments(string text, out List<(SegmentMark Mark, double Feet)> segments, out string? error)
        {
            segments = new List<(SegmentMark, double)>();
            error = null;
            var parts = (text ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            foreach (var p in parts)
            {
                var words = p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool mark = segments.Count % 2 == 0;
                if (words.Length == 1 && string.Equals(words[0], "Dot", StringComparison.OrdinalIgnoreCase))
                {
                    if (!mark) { error = "a dot must follow a space, not another dash or dot."; return false; }
                    segments.Add((SegmentMark.Dot, 0));
                    continue;
                }
                if (words.Length != 2 || !TryNumber(words[1], out var mm) || mm <= 0)
                {
                    error = "\"" + p + "\" is not Dash, Space or Dot with a length in mm, such as Dash 3.";
                    return false;
                }
                if (string.Equals(words[0], "Dash", StringComparison.OrdinalIgnoreCase) && mark)
                    segments.Add((SegmentMark.Dash, mm / MmPerFoot));
                else if (string.Equals(words[0], "Space", StringComparison.OrdinalIgnoreCase) && !mark)
                    segments.Add((SegmentMark.Space, mm / MmPerFoot));
                else
                {
                    error = mark ? "a pattern must start with a dash or a dot, and each space must follow one."
                                 : "a dash or a dot must be followed by a space.";
                    return false;
                }
            }
            if (segments.Count == 0 || segments.Count % 2 != 0)
            {
                error = segments.Count == 0 ? "a line pattern needs at least a dash or a dot and a space." : "a line pattern must end with a space.";
                return false;
            }
            return true;
        }

        /// <summary>For drawing a sample: lengths in feet, alternating mark and gap, a dot 0.</summary>
        public static double[] SegmentFeet(string text) =>
            TryParseSegments(text, out var s, out _) ? s.Select(x => x.Feet).ToArray() : new double[0];

        public static string FormatGrids(IEnumerable<PatternGrid> grids) => string.Join("\n", grids.Select(FormatGrid));

        private static string FormatGrid(PatternGrid g)
        {
            var parts = new List<string> { Number(g.Angle * 180 / Math.PI), Mm(g.OriginU), Mm(g.OriginV), Mm(g.Shift), Mm(g.Offset) };
            for (int i = 0; i < g.Segments.Length; i++)
                parts.Add(Mm(i % 2 == 0 ? g.Segments[i] : -g.Segments[i]));
            return string.Join(", ", parts);
        }

        /// <summary>One grid a line; each at least angle, origin x and y, shift and offset; dashes in pairs. In feet and radians, as Revit's FillGrid.</summary>
        public static bool TryParseGrids(string text, out List<PatternGrid> grids, out string? error)
        {
            grids = new List<PatternGrid>();
            error = null;
            var lines = (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            if (lines.Count == 0)
            {
                error = "a fill pattern needs at least one grid line: angle, x, y, shift, offset.";
                return false;
            }
            foreach (var line in lines)
            {
                var numbers = new List<double>();
                foreach (var p in line.Split(','))
                {
                    if (!TryNumber(p.Trim(), out var n))
                    {
                        error = "\"" + line + "\" holds something that is not a number.";
                        return false;
                    }
                    numbers.Add(n);
                }
                if (numbers.Count < 5 || (numbers.Count - 5) % 2 != 0)
                {
                    error = "\"" + line + "\" needs angle, x, y, shift and offset, then dashes and gaps in pairs.";
                    return false;
                }
                if (numbers[4] == 0)
                {
                    error = "\"" + line + "\" has an offset of 0: its lines would lie on one another.";
                    return false;
                }
                // Revit keeps every length positive, dash then gap; a .pat file writes gaps negative.
                var segments = numbers.Skip(5).Select(x => Math.Abs(x) / MmPerFoot).ToArray();
                if (segments.Where((x, i) => i % 2 == 0).Any(x => x == 0))
                {
                    // A .pat file's dot: Revit draws nothing for it.
                    error = "\"" + line + "\" has a dash of 0, a dot, which Revit does not draw: write a short dash, such as 0.1.";
                    return false;
                }
                grids.Add(new PatternGrid
                {
                    Angle = numbers[0] * Math.PI / 180,
                    OriginU = numbers[1] / MmPerFoot,
                    OriginV = numbers[2] / MmPerFoot,
                    Shift = numbers[3] / MmPerFoot,
                    Offset = numbers[4] / MmPerFoot,
                    Segments = segments,
                });
            }
            return true;
        }

        private static string Mm(double feet) => Number(feet * MmPerFoot);

        // ponytail: four decimals, so a value read from Revit and the same value typed in compare equal.
        private static string Number(double v)
        {
            var r = Math.Round(v, 4);
            if (r == 0) r = 0; // no "-0"
            return r.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static bool TryNumber(string s, out double v) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
