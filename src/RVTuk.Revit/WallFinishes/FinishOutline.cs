using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace RVTuk.Revit.WallFinishes
{
    /// <summary>One edge of the walls' exposed outline, with the finish of the face it lies on.</summary>
    public sealed class FinishEdge
    {
        public Curve Edge = null!;
        public ElementId MaterialId = ElementId.InvalidElementId;

        /// <summary>
        /// Part of the loop, so the offset stays closed, but never drawn: a jamb, in the fallback
        /// where the openings could not be removed and the line breaks at each one instead.
        /// </summary>
        public bool Skip;

        /// <summary>On an offset line: whether the open space, not the wall, is to its left as it runs.</summary>
        public bool OpenOnLeft;
    }

    /// <summary>A closed loop of the outline, and the merged section's face it bounds.</summary>
    public sealed class FinishLoop
    {
        /// <summary>A free solid's face, not the document's, so it outlives the rolled-back read.</summary>
        public PlanarFace Face = null!;
        public List<FinishEdge> Edges = new List<FinishEdge>();
    }

    public sealed class FinishOutlineResult
    {
        public List<FinishLoop> Loops = new List<FinishLoop>();
        public int BooleanFailures;
        public int EdgesWithoutMaterial;
        public bool UsedFallback;
    }

    /// <summary>
    /// Reads the exposed outline of the walls and columns a plan view cuts: every one's section at
    /// the cut height, merged into one shape, so a column inside a wall drops out and one standing
    /// free or out of a wall is wrapped, so faces where walls stand against each other — joined or
    /// not — are inside it and drop out. The doors, windows and openings are deleted first in a
    /// transaction that is always rolled back, so the outline runs straight across them.
    /// </summary>
    public static class FinishOutline
    {
        private const double Mm = 1 / 304.8;
        private const double Tolerance = Mm;

        /// <summary>Call outside any open transaction. Leaves the document as it found it.</summary>
        public static FinishOutlineResult Read(Document doc, ViewPlan view)
        {
            var walls = CollectWalls(doc, view);
            var columns = CollectColumns(doc, view);
            if (walls.Count == 0 && columns.Count == 0) return new FinishOutlineResult();

            // What is set aside for the read: doors, windows and openings, never a wall. A wall
            // embedded in another is itself one of the walls being read, and an embedded curtain
            // wall is glazing, which the line must stop at rather than cross.
            var wallIds = new HashSet<ElementId>(walls.Select(w => w.Id));
            var inserts = new HashSet<ElementId>();
            var embedded = new HashSet<ElementId>();
            foreach (var id in walls.SelectMany(w => w.FindInserts(true, false, true, true)))
            {
                if (!(doc.GetElement(id) is Wall)) inserts.Add(id);
                else if (!wallIds.Contains(id)) embedded.Add(id);
            }

            using (var tx = new Transaction(doc, "Wall Finishes — read"))
            {
                try
                {
                    tx.Start();
                    // Deleting the doors and windows breaks every dimension and spot elevation
                    // that references them, across all views, and Revit would show those errors
                    // to the user even though the transaction is only ever rolled back.
                    var options = tx.GetFailureHandlingOptions();
                    options.SetFailuresPreprocessor(new SilentFailures());
                    options.SetClearAfterRollback(true);
                    options.SetForcedModalHandling(false);
                    tx.SetFailureHandlingOptions(options);

                    bool setAside = true;
                    try
                    {
                        if (inserts.Count > 0) doc.Delete(inserts.ToList());
                        doc.Regenerate();
                    }
                    catch (Exception) when (inserts.Count > 0)
                    {
                        // Whatever the deletion threw: read the walls as they are and break the
                        // line at each opening (spec step 2). Only the deletion is caught here,
                        // so a geometry failure in the read is not mistaken for it.
                        setAside = false;
                    }
                    if (setAside) return ReadWalls(doc, view, walls, columns, embedded, null);
                }
                finally
                {
                    if (tx.HasStarted() && !tx.HasEnded()) tx.RollBack();
                }
            }

            var result = ReadWalls(doc, view, walls, columns, embedded, inserts);
            result.UsedFallback = true;
            return result;
        }

        private static List<Wall> CollectWalls(Document doc, ViewPlan view)
        {
            var walls = new Dictionary<ElementId, Wall>();
            foreach (var wall in new FilteredElementCollector(doc, view.Id).OfClass(typeof(Wall)).Cast<Wall>())
            {
                var members = wall.IsStackedWall
                    ? wall.GetStackedWallMemberIds().Select(doc.GetElement).OfType<Wall>()
                    : new[] { wall };
                foreach (var member in members)
                {
                    if (member.WallType.Kind == WallKind.Basic) walls[member.Id] = member;
                }
            }
            return walls.Values.ToList();
        }

        /// <summary>Architectural and structural columns; their faces take their paint, else their own material.</summary>
        private static List<Element> CollectColumns(Document doc, ViewPlan view) =>
            new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(FamilyInstance))
                .WherePasses(new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_Columns, BuiltInCategory.OST_StructuralColumns }))
                .ToElements()
                .ToList();

        /// <param name="embedded">Curtain walls embedded in the walls: the faces they cut get no line.</param>
        /// <param name="inserts">The fallback only: the inserts left in place, whose faces get no line.</param>
        private static FinishOutlineResult ReadWalls(
            Document doc, ViewPlan view, List<Wall> walls, List<Element> columns, HashSet<ElementId> embedded, HashSet<ElementId>? inserts)
        {
            var result = new FinishOutlineResult();
            double z = CutHeight(doc, view);
            // Walls first: a face shared with a column is classified on the wall.
            var elements = walls.Cast<Element>().Concat(columns).ToList();
            var box = ThinBox(elements, z);

            var faces = new List<WallFaces>();
            Solid? merged = null;
            var separate = new List<Solid>();

            foreach (var wall in elements)
            {
                var solids = Solids(wall);
                faces.Add(new WallFaces(wall, solids));

                bool failed = false;
                foreach (var solid in solids)
                {
                    Solid section;
                    try
                    {
                        section = BooleanOperationsUtils.ExecuteBooleanOperation(solid, box, BooleanOperationsType.Intersect);
                    }
                    catch (Exception)
                    {
                        failed = true;
                        continue;
                    }
                    if (section == null || section.Volume <= 0) continue; // not cut: a low wall

                    try
                    {
                        merged = merged == null
                            ? section
                            : BooleanOperationsUtils.ExecuteBooleanOperation(merged, section, BooleanOperationsType.Union);
                    }
                    catch (Exception)
                    {
                        // ponytail: a section the union refuses is drawn from its own outline alone,
                        // so it may still get lines where it touches another wall.
                        failed = true;
                        separate.Add(section);
                    }
                }
                if (failed) result.BooleanFailures++;
            }

            foreach (var solid in separate.Prepend(merged).OfType<Solid>())
            {
                foreach (var face in solid.Faces.OfType<PlanarFace>().Where(f => f.FaceNormal.Z < -0.99))
                {
                    var lift = Transform.CreateTranslation(new XYZ(0, 0, z - face.Origin.Z));
                    foreach (var curveLoop in face.GetEdgesAsCurveLoops())
                    {
                        var loop = new FinishLoop { Face = face };
                        foreach (var curve in curveLoop)
                        {
                            foreach (var piece in SplitAtFaceEnds(curve.CreateTransformed(lift), faces))
                                loop.Edges.Add(Classify(doc, piece, faces, embedded, inserts));
                        }
                        result.EdgesWithoutMaterial += FillFreeEnds(loop);
                        result.Loops.Add(loop);
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// The view's cut height in the model's internal coordinates: the cut plane's level plus
        /// its offset. <c>ProjectElevation</c>, not <c>Elevation</c>, since the latter is measured
        /// from the project's chosen elevation base.
        /// </summary>
        private static double CutHeight(Document doc, ViewPlan view)
        {
            var range = view.GetViewRange();
            var level = doc.GetElement(range.GetLevelId(PlanViewPlane.CutPlane)) as Level ?? view.GenLevel;
            return level.ProjectElevation + range.GetOffset(PlanViewPlane.CutPlane);
        }

        private static Solid ThinBox(List<Element> walls, double z)
        {
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var bb in walls.Select(w => w.get_BoundingBox(null)).Where(b => b != null))
            {
                minX = Math.Min(minX, bb.Min.X); minY = Math.Min(minY, bb.Min.Y);
                maxX = Math.Max(maxX, bb.Max.X); maxY = Math.Max(maxY, bb.Max.Y);
            }
            double pad = 1 / 0.3048, bottom = z - Mm / 2;
            var a = new XYZ(minX - pad, minY - pad, bottom);
            var b = new XYZ(maxX + pad, minY - pad, bottom);
            var c = new XYZ(maxX + pad, maxY + pad, bottom);
            var d = new XYZ(minX - pad, maxY + pad, bottom);
            var rectangle = CurveLoop.Create(new List<Curve>
            {
                Line.CreateBound(a, b), Line.CreateBound(b, c), Line.CreateBound(c, d), Line.CreateBound(d, a),
            });
            return GeometryCreationUtilities.CreateExtrusionGeometry(new[] { rectangle }, XYZ.BasisZ, Mm);
        }

        /// <summary>A family's solids sit in its instance geometry, unless a join made them the element's own.</summary>
        private static List<Solid> Solids(Element element)
        {
            var geometry = element.get_Geometry(new Options { ComputeReferences = true });
            if (geometry == null) return new List<Solid>();
            return geometry.OfType<Solid>()
                .Concat(geometry.OfType<GeometryInstance>().SelectMany(i => i.GetInstanceGeometry().OfType<Solid>()))
                .Where(s => s.Volume > 0)
                .ToList();
        }

        private static FinishEdge Classify(
            Document doc, Curve edge, List<WallFaces> walls, HashSet<ElementId> embedded, HashSet<ElementId>? inserts)
        {
            var mid = edge.Evaluate(0.5, true);
            var result = new FinishEdge { Edge = edge };

            foreach (var candidate in walls.Where(w => w.Near(mid)))
            {
                var hit = candidate.FaceAt(mid, out var exterior);
                if (hit == null) continue;

                ElementId paint;
                if (!(candidate.Element is Wall wall))
                {
                    result.MaterialId = ColumnMaterial(doc, candidate.Element, hit);
                }
                else if (MadeBy(wall, hit.Whole, embedded) || (inserts != null && MadeBy(wall, hit.Whole, inserts)))
                {
                    result.Skip = true;
                }
                else if ((paint = Paint(doc, wall, hit)) != ElementId.InvalidElementId)
                {
                    result.MaterialId = paint;
                }
                else if (exterior != null)
                {
                    result.MaterialId = LayerMaterial(doc, wall, hit.Whole, exterior.Value);
                }
                // A free end (neither side face) with no paint: FillFreeEnds gives it its neighbour's.
                return result;
            }
            return result;
        }

        /// <summary>A column face's paint, else the material the face is made of, else the category's.</summary>
        private static ElementId ColumnMaterial(Document doc, Element column, FacePiece hit)
        {
            try
            {
                if (doc.IsPainted(column.Id, hit.Face)) return doc.GetPaintedMaterial(column.Id, hit.Face);
            }
            catch (Exception)
            {
                // ponytail: a face of the family's instance geometry may not answer for paint
            }
            if (doc.GetElement(hit.Whole.MaterialElementId) is Material) return hit.Whole.MaterialElementId;
            return column.Category?.Material?.Id ?? ElementId.InvalidElementId;
        }

        private static bool MadeBy(Wall wall, Face face, HashSet<ElementId> makers)
        {
            if (makers.Count == 0) return false;
            try
            {
                return wall.GetGeneratingElementIds(face).Any(makers.Contains);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// The paint on the face at this spot. A face cut up with Split Face is painted region by
        /// region, and only its regions answer for their paint.
        /// </summary>
        private static ElementId Paint(Document doc, Wall wall, FacePiece hit)
        {
            try
            {
                return doc.IsPainted(wall.Id, hit.Face)
                    ? doc.GetPaintedMaterial(wall.Id, hit.Face)
                    : ElementId.InvalidElementId;
            }
            catch (Exception) when (!ReferenceEquals(hit.Face, hit.Whole))
            {
                // The region would not answer: the whole face's paint, as before regions were read.
                return doc.IsPainted(wall.Id, hit.Whole)
                    ? doc.GetPaintedMaterial(wall.Id, hit.Whole)
                    : ElementId.InvalidElementId;
            }
        }

        /// <summary>
        /// The union merges coplanar neighbours, so one outline edge can run along two walls, or
        /// two faces of one wall split and painted apart. Splits a straight edge wherever a wall
        /// face ends along it, so each piece is classified on its own face.
        /// </summary>
        private static IEnumerable<Curve> SplitAtFaceEnds(Curve edge, List<WallFaces> walls)
        {
            // ponytail: arcs are not split; an arc run of two finishes takes its midpoint's.
            if (!(edge is Line line)) return new[] { edge };

            var start = line.GetEndPoint(0);
            var end = line.GetEndPoint(1);
            var direction = (end - start).Normalize();
            double length = line.Length;
            var cuts = new List<double>();
            foreach (var wall in walls.Where(w => w.Overlaps(start, end)))
            {
                foreach (var vertex in wall.Vertices)
                {
                    var flat = new XYZ(vertex.X, vertex.Y, start.Z) - start;
                    double along = flat.DotProduct(direction);
                    if (along <= Tolerance || along >= length - Tolerance) continue;
                    if ((flat - direction * along).GetLength() > Tolerance) continue;
                    if (cuts.All(c => Math.Abs(c - along) > Tolerance)) cuts.Add(along);
                }
            }
            if (cuts.Count == 0) return new[] { edge };

            cuts.Sort();
            var pieces = new List<Curve>();
            var from = start;
            foreach (var cut in cuts)
            {
                var to = start + direction * cut;
                pieces.Add(Line.CreateBound(from, to));
                from = to;
            }
            pieces.Add(Line.CreateBound(from, end));
            return pieces;
        }

        private static ElementId LayerMaterial(Document doc, Wall wall, Face face, bool exterior)
        {
            var structure = wall.WallType.GetCompoundStructure();
            var id = ElementId.InvalidElementId;
            if (structure != null && structure.LayerCount > 0)
            {
                // A wall type with different layers at different heights: which layer is outermost
                // depends on the height, and only the face itself knows what it is made of there.
                if (structure.IsVerticallyCompound && doc.GetElement(face.MaterialElementId) is Material)
                    id = face.MaterialElementId;
                else
                    id = structure.GetMaterialId(exterior ? 0 : structure.LayerCount - 1);
            }
            if (id == ElementId.InvalidElementId)
            {
                id = Category.GetCategory(doc, BuiltInCategory.OST_Walls)?.Material?.Id ?? ElementId.InvalidElementId;
            }
            return id;
        }

        /// <summary>
        /// A free end takes the finish of the side the line turns from: the previous drawn edge on
        /// the loop, wrapping round. Returns how many edges are still left without a material.
        /// </summary>
        private static int FillFreeEnds(FinishLoop loop)
        {
            var edges = loop.Edges;
            int missing = 0;
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].Skip || edges[i].MaterialId != ElementId.InvalidElementId) continue;
                for (int back = 1; back < edges.Count; back++)
                {
                    var previous = edges[(i - back + edges.Count) % edges.Count];
                    if (previous.Skip) continue;
                    if (previous.MaterialId != ElementId.InvalidElementId)
                    {
                        edges[i].MaterialId = previous.MaterialId;
                        break;
                    }
                }
                if (edges[i].MaterialId == ElementId.InvalidElementId) missing++;
            }
            return missing;
        }

        /// <summary>
        /// For the read transaction only: nothing it does is kept, so nothing it breaks is shown.
        /// </summary>
        private sealed class SilentFailures : IFailuresPreprocessor
        {
            public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
            {
                if (failures.GetSeverity() >= FailureSeverity.Error) return FailureProcessingResult.ProceedWithRollBack;
                failures.DeleteAllWarnings();
                return FailureProcessingResult.Continue;
            }
        }

        /// <summary>
        /// A face as the material rule sees it: the face itself, or one region of a face that was
        /// cut up with Split Face, and then also the whole face it is a region of.
        /// </summary>
        private sealed class FacePiece
        {
            public readonly Face Face;
            public readonly Face Whole;
            public FacePiece(Face face, Face whole) { Face = face; Whole = whole; }
        }

        /// <summary>A wall's or a column's faces, sorted the way the material rule needs them.</summary>
        private sealed class WallFaces
        {
            public readonly Element Element;
            private readonly BoundingBoxXYZ? _box;
            private readonly List<FacePiece> _exterior;
            private readonly List<FacePiece> _interior;
            private readonly List<FacePiece> _all;

            public WallFaces(Element element, List<Solid> solids)
            {
                Element = element;
                _box = element.get_BoundingBox(null);
                var wall = element as Wall;
                _exterior = wall == null ? new List<FacePiece>() : SideFaces(wall, ShellLayerType.Exterior).SelectMany(Pieces).ToList();
                _interior = wall == null ? new List<FacePiece>() : SideFaces(wall, ShellLayerType.Interior).SelectMany(Pieces).ToList();
                _all = solids.SelectMany(s => s.Faces.Cast<Face>()).SelectMany(Pieces).ToList();
            }

            /// <summary>Every corner of the wall's faces: where a face can end along an outline edge.</summary>
            public IEnumerable<XYZ> Vertices =>
                _all.Concat(_exterior).Concat(_interior)
                    .SelectMany(f => f.Face.EdgeLoops.Cast<EdgeArray>().SelectMany(loop => loop.Cast<Edge>()))
                    .SelectMany(e => { var c = e.AsCurve(); return new[] { c.GetEndPoint(0), c.GetEndPoint(1) }; });

            public bool Overlaps(XYZ a, XYZ b) =>
                _box != null
                && Math.Max(a.X, b.X) >= _box.Min.X - Tolerance && Math.Min(a.X, b.X) <= _box.Max.X + Tolerance
                && Math.Max(a.Y, b.Y) >= _box.Min.Y - Tolerance && Math.Min(a.Y, b.Y) <= _box.Max.Y + Tolerance;

            public bool Near(XYZ p) =>
                _box != null
                && p.X >= _box.Min.X - Tolerance && p.X <= _box.Max.X + Tolerance
                && p.Y >= _box.Min.Y - Tolerance && p.Y <= _box.Max.Y + Tolerance;

            /// <summary>
            /// The face <paramref name="p"/> lies on. <paramref name="exterior"/>: true on the
            /// exterior side, false on the interior side, null for any other face.
            /// </summary>
            public FacePiece? FaceAt(XYZ p, out bool? exterior)
            {
                exterior = true;
                var hit = _exterior.FirstOrDefault(f => On(f.Face, p));
                if (hit != null) return hit;
                exterior = false;
                hit = _interior.FirstOrDefault(f => On(f.Face, p));
                if (hit != null) return hit;
                exterior = null;
                return _all.FirstOrDefault(f => On(f.Face, p) && !(f.Face is PlanarFace pf && Math.Abs(pf.FaceNormal.Z) > 0.99));
            }

            private static bool On(Face face, XYZ p)
            {
                var projection = face.Project(p);
                return projection != null && projection.Distance < Tolerance;
            }

            /// <summary>
            /// The face, or its regions when Split Face cut it up: smallest first, so a spot
            /// inside a region finds the region before whatever stands for the rest of the face.
            /// </summary>
            private static IEnumerable<FacePiece> Pieces(Face face)
            {
                IList<Face>? regions = null;
                try
                {
                    if (face.HasRegions) regions = face.GetRegions();
                }
                catch (Exception)
                {
                    // read as one face
                }
                if (regions == null || regions.Count == 0) return new[] { new FacePiece(face, face) };
                return regions.OrderBy(r => r.Area).Select(r => new FacePiece(r, face)).ToList();
            }

            private static List<Face> SideFaces(Wall wall, ShellLayerType side)
            {
                try
                {
                    return HostObjectUtils.GetSideFaces(wall, side)
                        .Select(r => wall.GetGeometryObjectFromReference(r) as Face)
                        .OfType<Face>()
                        .ToList();
                }
                catch (Exception)
                {
                    return new List<Face>();
                }
            }
        }
    }
}
