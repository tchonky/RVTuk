using System;
using System.Collections.Generic;

namespace RVTuk.Core.Shared.Graphics
{
    /// <summary>
    /// Turns a fill pattern's grids into the line segments that show it inside a square, for the
    /// browser's swatches. Revit draws no preview a plug-in can ask for, so the swatch is drawn
    /// from the pattern's own definition.
    /// </summary>
    public static class PatternGeometry
    {
        // ponytail: a pattern too dense for a swatch is cut off here rather than drawn as grey.
        private const int MaxLinesPerGrid = 400;
        private const int MaxDashesPerLine = 400;

        /// <summary>
        /// The segments (x1, y1, x2, y2) of <paramref name="grids"/> inside the square [0, size]²,
        /// all in the grids' units (feet), y up.
        /// </summary>
        public static List<(double X1, double Y1, double X2, double Y2)> Lines(
            IEnumerable<PatternGrid> grids, double size)
        {
            var result = new List<(double, double, double, double)>();
            var corners = new[] { (0.0, 0.0), (size, 0.0), (0.0, size), (size, size) };

            foreach (var g in grids)
            {
                if (g.Offset == 0) continue;
                // A negative offset (as .pat files allow) is the same lines counted the other way.
                double offset = Math.Abs(g.Offset), shift = g.Offset < 0 ? -g.Shift : g.Shift;
                double dx = Math.Cos(g.Angle), dy = Math.Sin(g.Angle); // along the lines
                double nx = -dy, ny = dx;                               // across them

                double vMin = double.MaxValue, vMax = double.MinValue;
                foreach (var (cx, cy) in corners)
                {
                    double v = (cx - g.OriginU) * nx + (cy - g.OriginV) * ny;
                    vMin = Math.Min(vMin, v);
                    vMax = Math.Max(vMax, v);
                }
                long kFrom = (long)Math.Floor(vMin / offset), kTo = (long)Math.Ceiling(vMax / offset);
                if (kTo - kFrom > MaxLinesPerGrid) kTo = kFrom + MaxLinesPerGrid;

                double period = 0;
                foreach (var s in g.Segments) period += Math.Abs(s);

                for (long k = kFrom; k <= kTo; k++)
                {
                    double bx = g.OriginU + k * (shift * dx + offset * nx);
                    double by = g.OriginV + k * (shift * dy + offset * ny);

                    double uMin = double.MaxValue, uMax = double.MinValue;
                    foreach (var (cx, cy) in corners)
                    {
                        double u = (cx - bx) * dx + (cy - by) * dy;
                        uMin = Math.Min(uMin, u);
                        uMax = Math.Max(uMax, u);
                    }

                    if (period <= 0 || (uMax - uMin) / period > MaxDashesPerLine)
                    {
                        AddClipped(result, bx + uMin * dx, by + uMin * dy, bx + uMax * dx, by + uMax * dy, size);
                        continue;
                    }

                    for (double t = Math.Floor(uMin / period) * period; t < uMax; )
                    {
                        for (int i = 0; i < g.Segments.Length; i++)
                        {
                            double len = Math.Abs(g.Segments[i]);
                            if (i % 2 == 0)
                                AddClipped(result, bx + t * dx, by + t * dy, bx + (t + len) * dx, by + (t + len) * dy, size);
                            t += len;
                        }
                    }
                }
            }
            return result;
        }

        /// <summary>Liang–Barsky: adds the part of the segment inside [0, size]², if any. A dot (zero length) inside is kept.</summary>
        private static void AddClipped(List<(double, double, double, double)> into,
            double x1, double y1, double x2, double y2, double size)
        {
            double t0 = 0, t1 = 1, ddx = x2 - x1, ddy = y2 - y1;
            if (!Clip(-ddx, x1, ref t0, ref t1) || !Clip(ddx, size - x1, ref t0, ref t1) ||
                !Clip(-ddy, y1, ref t0, ref t1) || !Clip(ddy, size - y1, ref t0, ref t1))
                return;
            into.Add((x1 + t0 * ddx, y1 + t0 * ddy, x1 + t1 * ddx, y1 + t1 * ddy));
        }

        private static bool Clip(double p, double q, ref double t0, ref double t1)
        {
            if (p == 0) return q >= 0;
            double r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
    }
}
