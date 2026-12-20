using System;
using System.Collections.Generic;

namespace RVTuk.Core.WallFinishes
{
    /// <summary>
    /// A space enclosed by walls whose narrow side is 60 cm or less is a shaft, and none of its
    /// walls gets a finish line (Daniel, 2026-12-20): a 50 × 200 cm shaft counts, however long.
    /// </summary>
    public static class ShaftWidth
    {
        public const double MaxShaft = 60 / 30.48;

        /// <summary>
        /// The narrowest width of the points, measured across each direction given (the outline's
        /// straight edges) and the two axes: a rectangle's short side, whatever way it is turned.
        /// </summary>
        public static double Narrowest(IReadOnlyList<(double X, double Y)> points, IEnumerable<(double X, double Y)> directions)
        {
            double narrowest = double.MaxValue;
            foreach (var (dx, dy) in Concat(directions))
            {
                double length = Math.Sqrt(dx * dx + dy * dy);
                if (length < 1e-9) continue;
                double nx = -dy / length, ny = dx / length, min = double.MaxValue, max = double.MinValue;
                foreach (var (x, y) in points)
                {
                    double across = x * nx + y * ny;
                    min = Math.Min(min, across);
                    max = Math.Max(max, across);
                }
                narrowest = Math.Min(narrowest, max - min);
            }
            return narrowest;
        }

        public static bool IsShaft(double narrowest) => narrowest <= MaxShaft + 1 / 304.8;

        private static IEnumerable<(double X, double Y)> Concat(IEnumerable<(double X, double Y)> directions)
        {
            foreach (var d in directions) yield return d;
            yield return (1, 0);
            yield return (0, 1);
        }
    }
}
