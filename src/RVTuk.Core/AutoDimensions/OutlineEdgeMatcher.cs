using System;
using System.Collections.Generic;
using RVTuk.Core.Shared.Geometry;

namespace RVTuk.Core.AutoDimensions
{
    /// <summary>
    /// Finds the model edge that stands for a line of a ceiling's drawn outline. A light fixture
    /// cuts edges into the ceiling that no outline line asks for, and may break an outline edge in
    /// pieces; any piece marks the same position.
    /// </summary>
    public static class OutlineEdgeMatcher
    {
        /// <summary>Feet, about 1 mm.</summary>
        private const double Tolerance = 0.003;

        /// <summary>The edge on the same infinite line whose middle is nearest the outline line's, or -1.</summary>
        public static int Find(WallCandidate outline, IReadOnlyList<WallCandidate> edges)
        {
            var dx = outline.End.X - outline.Start.X;
            var dy = outline.End.Y - outline.Start.Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length < Tolerance) return -1;

            double Off(XyPoint p) =>
                Math.Abs((p.X - outline.Start.X) * dy - (p.Y - outline.Start.Y) * dx) / length;

            var best = -1;
            var bestDistance = double.MaxValue;
            for (var i = 0; i < edges.Count; i++)
            {
                var (start, end) = edges[i];

                // A vertical or tiny edge is a point in plan: it has no direction to agree with.
                if (Math.Abs(end.X - start.X) + Math.Abs(end.Y - start.Y) < Tolerance) continue;
                if (Off(start) > Tolerance || Off(end) > Tolerance) continue;

                var mx = (start.X + end.X - outline.Start.X - outline.End.X) / 2;
                var my = (start.Y + end.Y - outline.Start.Y - outline.End.Y) / 2;
                var distance = mx * mx + my * my;
                if (distance >= bestDistance) continue;
                best = i;
                bestDistance = distance;
            }
            return best;
        }
    }
}
