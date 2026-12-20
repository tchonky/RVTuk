using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using RVTuk.Core.WallFinishes;

namespace RVTuk.Revit.WallFinishes
{
    /// <summary>
    /// Offsets a loop of the outline 10 cm into the open space, so the lines meet cleanly at the
    /// corners without corner code of our own. The offset is not one-to-one with the edges — a
    /// short edge at a concave corner can vanish — so each offset curve finds its edge by
    /// geometry (parallel, 10 cm away), never by its place in the loop.
    ///
    /// Where Revit cannot offset the loop as a whole (a gap or niche narrower than 20 cm), the
    /// loop is offset edge by edge instead, so one niche does not cost the whole outline.
    /// Either way, no line is left nearer than 10 cm to any face of any loop.
    /// </summary>
    public static class FinishOffset
    {
        public const double Distance = 10 / 30.48;
        private const double Tolerance = 1 / 304.8;

        // How far off an edge the open side is tested: far enough to be clear of the edge,
        // near enough to stay out of whatever stands across a narrow gap.
        private const double Probe = 3 * Tolerance;

        /// <param name="allEdges">Every edge of every loop: what a line must keep 10 cm from.</param>
        /// <param name="rough">True when the loop was offset edge by edge, or a line had to be cut short.</param>
        public static List<FinishEdge> Apply(FinishLoop loop, IReadOnlyList<FinishEdge> allEdges, out bool rough)
        {
            var lines = Whole(loop);
            rough = lines == null;
            if (lines == null) lines = EdgeByEdge(loop);

            var result = new List<FinishEdge>();
            foreach (var line in lines)
            {
                if (line.Skip) continue;
                var runs = ClearRuns(line.Edge, allEdges, out bool cut);
                if (cut) rough = true;
                result.AddRange(runs.Select(r => new FinishEdge { Edge = r, MaterialId = line.MaterialId, OpenOnLeft = line.OpenOnLeft }));
            }
            return result;
        }

        /// <summary>
        /// Whether the loop runs round open space (not round walls) whose narrow side is 60 cm or
        /// less: a shaft, whose walls get no lines. False whenever it cannot be told.
        /// </summary>
        public static bool IsShaft(FinishLoop loop)
        {
            try
            {
                var curves = CurveLoop.Create(loop.Edges.Select(e => e.Edge).ToList());
                var first = loop.Edges[0].Edge;
                var tangent = Tangent(first, 0.5);
                bool wallOnLeft = OnFace(loop.Face, Mid(first) + new XYZ(-tangent.Y, tangent.X, 0) * Probe);
                // Counterclockwise with the wall on its left, or clockwise with it on its right: round the walls.
                if (wallOnLeft == curves.IsCounterclockwise(XYZ.BasisZ)) return false;

                var points = loop.Edges.SelectMany(e => e.Edge.Tessellate()).Select(p => (p.X, p.Y)).ToList();
                var directions = loop.Edges.Select(e => e.Edge).OfType<Line>().Select(l => (l.Direction.X, l.Direction.Y));
                return ShaftWidth.IsShaft(ShaftWidth.Narrowest(points, directions));
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Revit's own loop offset, to whichever side is the open one; null if neither works.</summary>
        private static List<FinishEdge>? Whole(FinishLoop loop)
        {
            CurveLoop source;
            try
            {
                source = CurveLoop.Create(loop.Edges.Select(e => e.Edge).ToList());
            }
            catch (Exception)
            {
                return null;
            }

            // Both sides are tried, each judged on its own: an offset into a thin wall throws or
            // collapses, and that must not stop the other side from being tried.
            foreach (double distance in new[] { Distance, -Distance })
            {
                try
                {
                    var curves = CurveLoop.CreateViaOffset(source, distance, XYZ.BasisZ).ToList();
                    if (curves.Count == 0 || CrossesItself(curves)) continue;

                    int open = 0, solid = 0;
                    var matched = new List<FinishEdge>();
                    foreach (var curve in curves)
                    {
                        matched.Add(Match(curve, loop, out bool? onOpenSide));
                        if (onOpenSide == true) open++;
                        else if (onOpenSide == false) solid++;
                    }
                    if (open > 0 && solid == 0) return matched;
                }
                catch (Exception)
                {
                    // this side cannot be offset; the other may
                }
            }
            return null;
        }

        /// <summary>
        /// The edge an offset curve runs along, for its finish. <paramref name="onOpenSide"/>:
        /// whether the curve left that edge away from the wall — tested a few millimetres off the
        /// edge, not at the curve itself, which in a thin wall or a narrow gap is already across
        /// on the far side. Null when no edge matches.
        /// </summary>
        private static FinishEdge Match(Curve curve, FinishLoop loop, out bool? onOpenSide)
        {
            onOpenSide = null;
            // The middle, then just inside each end: the offset of a short edge between a concave
            // and a convex corner is pushed along past the edge's end, middle and all, and only
            // its end at the concave corner still lies squarely off the edge.
            foreach (double at in new[] { 0.5, 0.001, 0.999 })
            {
                var point = curve.Evaluate(at, true);
                var tangent = Tangent(curve, at);
                foreach (var edge in loop.Edges)
                {
                    IntersectionResult? projection;
                    try
                    {
                        projection = edge.Edge.Project(point);
                    }
                    catch (Exception)
                    {
                        continue; // an arc asked about its own centre
                    }
                    if (projection == null || Math.Abs(projection.Distance - Distance) > Tolerance) continue;
                    var along = Tangent(edge.Edge, edge.Edge.ComputeNormalizedParameter(projection.Parameter));
                    if (Math.Abs(tangent.DotProduct(along)) < 0.999) continue;

                    var away = (point - projection.XYZPoint).Normalize();
                    onOpenSide = !OnFace(loop.Face, projection.XYZPoint + away * Probe);
                    return new FinishEdge { Edge = curve, MaterialId = edge.MaterialId, Skip = edge.Skip, OpenOnLeft = IsLeft(tangent, away) };
                }
            }

            // An edge of a few centimetres between a concave and a convex corner (a small jog):
            // its offset lies wholly past the edge's end, so it is measured against the edge's
            // line carried on, no further past either end than the offset can push it.
            var mid = Mid(curve);
            var direction = Tangent(curve, 0.5);
            foreach (var edge in loop.Edges)
            {
                if (!(edge.Edge is Line line) || Math.Abs(direction.DotProduct(line.Direction)) < 0.999) continue;
                var from = mid - line.GetEndPoint(0);
                double along = from.DotProduct(line.Direction);
                if (along < -Distance - Tolerance || along > line.Length + Distance + Tolerance) continue;
                var across = from - line.Direction * along;
                across = new XYZ(across.X, across.Y, 0);
                if (Math.Abs(across.GetLength() - Distance) > Tolerance) continue;

                onOpenSide = !OnFace(loop.Face, Mid(line) + across.Normalize() * Probe);
                return new FinishEdge { Edge = curve, MaterialId = edge.MaterialId, Skip = edge.Skip, OpenOnLeft = IsLeft(direction, across) };
            }
            return new FinishEdge { Edge = curve, Skip = true }; // no edge to take a finish from
        }

        /// <summary>
        /// Each edge moved 10 cm to its open side by itself, straight neighbours trimmed or
        /// extended to meet at their corner. A line its corners leave nothing of is dropped.
        /// </summary>
        private static List<FinishEdge> EdgeByEdge(FinishLoop loop)
        {
            int n = loop.Edges.Count;
            var moved = new Curve?[n];
            var starts = new XYZ?[n];
            var ends = new XYZ?[n];
            for (int i = 0; i < n; i++)
            {
                try
                {
                    moved[i] = MoveOne(loop.Edges[i].Edge, loop.Face);
                }
                catch (Exception)
                {
                    // this edge gets no line
                }
                if (!(moved[i] is Line)) continue;
                starts[i] = moved[i]!.GetEndPoint(0);
                ends[i] = moved[i]!.GetEndPoint(1);
            }

            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                if (next == i || !(moved[i] is Line a) || !(moved[next] is Line b)) continue;
                var corner = Crossing(a, b);
                if (corner == null) continue; // parallel: they already meet end to end
                ends[i] = corner;
                starts[next] = corner;
            }

            var result = new List<FinishEdge>();
            for (int i = 0; i < n; i++)
            {
                var curve = moved[i];
                if (curve is Line line)
                {
                    // Trimmed away to nothing, or turned round: shorter than its corners take.
                    var span = ends[i]! - starts[i]!;
                    if (span.DotProduct(line.Direction) <= 2 * Tolerance) continue;
                    curve = Line.CreateBound(starts[i], ends[i]);
                }
                if (curve == null) continue;
                // From the edge to the line as first moved: trimming slides the middle along.
                bool left = IsLeft(Tangent(moved[i]!, 0.5), Mid(moved[i]!) - Mid(loop.Edges[i].Edge));
                result.Add(new FinishEdge { Edge = curve, MaterialId = loop.Edges[i].MaterialId, Skip = loop.Edges[i].Skip, OpenOnLeft = left });
            }
            return result;
        }

        /// <summary>One edge, 10 cm to the side the face is not on. Null for a curve it cannot move.</summary>
        private static Curve? MoveOne(Curve edge, PlanarFace face)
        {
            var mid = Mid(edge);
            var side = Tangent(edge, 0.5).CrossProduct(XYZ.BasisZ).Normalize();
            if (OnFace(face, mid + side * Probe)) side = -side;

            if (edge is Line)
                return edge.CreateTransformed(Transform.CreateTranslation(side * Distance));

            if (edge is Arc arc && arc.IsBound)
            {
                bool outward = side.DotProduct(mid - arc.Center) > 0;
                double radius = arc.Radius + (outward ? Distance : -Distance);
                if (radius <= 2 * Tolerance) return null;
                double scale = radius / arc.Radius;
                XYZ Scaled(XYZ p) => arc.Center + (p - arc.Center) * scale;
                return Arc.Create(Scaled(arc.GetEndPoint(0)), Scaled(arc.GetEndPoint(1)), Scaled(mid));
            }
            return null;
        }

        /// <summary>
        /// The parts of a line that keep 10 cm from every face. Two walls less than 20 cm apart
        /// are two outlines, each offset well enough by itself, whose lines would land in the
        /// gap between them or inside the other wall. Tested every 5 cm along the line.
        /// </summary>
        private static List<Curve> ClearRuns(Curve curve, IReadOnlyList<FinishEdge> allEdges, out bool cut)
        {
            cut = false;
            var whole = new List<Curve> { curve };
            if (!curve.IsBound) return whole;

            var a = curve.GetEndPoint(0);
            var b = curve.GetEndPoint(1);
            double reach = Distance + (curve is Line ? 0 : curve.Length); // an arc bulges past its ends
            double minX = Math.Min(a.X, b.X) - reach, maxX = Math.Max(a.X, b.X) + reach;
            double minY = Math.Min(a.Y, b.Y) - reach, maxY = Math.Max(a.Y, b.Y) + reach;
            var near = allEdges.Where(e => MayReach(e.Edge, minX, maxX, minY, maxY)).ToList();
            if (near.Count == 0) return whole;

            int steps = Math.Max(2, Math.Min(4000, (int)Math.Ceiling(curve.Length / (Distance / 2))));
            var clear = new bool[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                var point = curve.Evaluate((double)i / steps, true);
                clear[i] = !near.Any(e => Nearer(e.Edge, point));
            }
            if (clear.All(c => c)) return whole;

            cut = true;
            var runs = new List<Curve>();
            double from = curve.GetEndParameter(0), span = curve.GetEndParameter(1) - from;
            for (int i = 0; i <= steps; i++)
            {
                if (!clear[i]) continue;
                int last = i;
                while (last < steps && clear[last + 1]) last++;
                if (last > i)
                {
                    try
                    {
                        var run = curve.Clone();
                        run.MakeBound(from + span * i / steps, from + span * last / steps);
                        runs.Add(run);
                    }
                    catch (Exception)
                    {
                        // too short to be a curve
                    }
                }
                i = last;
            }
            return runs;
        }

        private static bool MayReach(Curve edge, double minX, double maxX, double minY, double maxY)
        {
            var a = edge.GetEndPoint(0);
            var b = edge.GetEndPoint(1);
            double bulge = edge is Line ? 0 : edge.Length;
            return Math.Max(a.X, b.X) + bulge >= minX && Math.Min(a.X, b.X) - bulge <= maxX
                && Math.Max(a.Y, b.Y) + bulge >= minY && Math.Min(a.Y, b.Y) - bulge <= maxY;
        }

        private static bool Nearer(Curve edge, XYZ point)
        {
            try
            {
                return edge.Distance(point) < Distance - Tolerance;
            }
            catch (Exception)
            {
                return false; // Revit found no closest point: not counted as near
            }
        }

        /// <summary>Where two lines, taken as endless and flat, cross. Null when they are parallel.</summary>
        private static XYZ? Crossing(Line a, Line b)
        {
            var p = a.GetEndPoint(0);
            var q = b.GetEndPoint(0);
            var d = a.Direction;
            var e = b.Direction;
            double cross = d.X * e.Y - d.Y * e.X;
            if (Math.Abs(cross) < 1e-6) return null;
            double s = ((q.X - p.X) * e.Y - (q.Y - p.Y) * e.X) / cross;
            return p + d * s;
        }

        /// <summary>Whether the point, dropped onto the face's plane, is inside the face.</summary>
        private static bool OnFace(PlanarFace face, XYZ point)
        {
            var projection = face.Project(point);
            return projection != null && face.IsInside(projection.UVPoint);
        }

        private static bool CrossesItself(List<Curve> curves)
        {
            int n = curves.Count;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue; // neighbours round the loop's seam
                    if (Overlap(curves[i], curves[j])) return true;
                }
            }
            return false;
        }

        // The one-argument Intersect is deprecated in 2026 and gone from the 2027 API; its replacement is not in 2024's.
        private static bool Overlap(Curve a, Curve b) =>
#if REVIT2026 || REVIT2027
            a.Intersect(b, CurveIntersectResultOption.Simple).Result == SetComparisonResult.Overlap;
#else
            a.Intersect(b) == SetComparisonResult.Overlap;
#endif

        private static bool IsLeft(XYZ along, XYZ toward) => along.X * toward.Y - along.Y * toward.X > 0;

        private static XYZ Mid(Curve curve) => curve.Evaluate(0.5, true);

        private static XYZ Tangent(Curve curve, double normalized) =>
            curve.ComputeDerivatives(normalized, true).BasisX.Normalize();
    }
}
