using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.UI;

namespace RVTuk.Revit.RoofHeights
{
    /// <summary>
    /// Roof Heights: the roof's height above its own (flat) bottom, written as a text at points of
    /// its top, in metres with a sign (+0.05). A selected roof with no texts in the active view gets
    /// one at every corner and shape point of its top; the user deletes the ones not needed. Every
    /// press then rewrites every Roof Heights text in the project and never adds any back, so
    /// pressing it with nothing selected is the Update.
    ///
    /// Each text keeps its roof's UniqueId and the point it measures (Extensible Storage), so it
    /// can be dragged away and still measure that point. A point no longer on the roof shows "?";
    /// a roof whose texts are all "?" gets fresh ones when selected again.
    ///
    /// Slopes the same way, in their own schema: a "2.0% →" text in the middle of every sloped face
    /// of the top, its arrow pointing downhill. The API cannot create a Spot Slope (only
    /// NewSpotElevation and NewSpotCoordinate exist), so this is a text that Update rewrites and turns.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class RoofHeightsCommand : IExternalCommand
    {
        private const string Title = "Roof Heights";
        private const double Tol = 0.01 / 0.3048; // 1 cm, in feet

        private static readonly Guid HeightGuid = new Guid("5d0e6f8a-3b7c-4b52-9f4e-2a8c1d7e6b30");
        private static readonly Guid SlopeGuid = new Guid("8b3f2c61-0d4e-4a7f-b6c2-5e9a1f3d7c48");
        private const double MinSlope = 0.0005; // flatter faces get no slope text

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uidoc = commandData.Application.ActiveUIDocument;
            var doc = uidoc.Document;
            var view = doc.ActiveView;

            var roofs = uidoc.Selection.GetElementIds().Select(doc.GetElement).OfType<RoofBase>().ToList();
            if (roofs.Count > 0 && !(view is ViewPlan))
            {
                TaskDialog.Show(Title, "Open a plan view first: the heights are written as texts in the plan.");
                return Result.Cancelled;
            }

            int added, updated;
            using (var tx = new Transaction(doc, Title))
            {
                tx.Start();
                added = roofs.Sum(r => Place(doc, view, r, HeightGuid) + Place(doc, view, r, SlopeGuid));
                doc.Regenerate(); // so the collector in Update sees the new texts
                updated = Update(doc);
                tx.Commit();
            }

            if (roofs.Count == 0)
                TaskDialog.Show(Title, updated == 0
                    ? "Select one or more roofs in a plan, then press Roof Heights to write their heights."
                    : $"{updated} roof height texts updated.");
            else if (added == 0)
                TaskDialog.Show(Title, "The selected roofs already have height texts in this view, so none were added; they were updated. To start a roof over, delete its texts and press again.");
            return Result.Succeeded;
        }

        /// <summary>Heights at every top point, or slopes in the middle of every sloped top face, of a
        /// roof that has none of that kind in this view.</summary>
        private static int Place(Document doc, View view, RoofBase roof, Guid kind)
        {
            var mine = Texts(doc, kind).Where(t => t.OwnerViewId == view.Id && Read(t, kind).roof == roof.UniqueId).ToList();

            // Texts the user deleted stay deleted: a roof that still has texts here gets no new ones,
            // unless they all lost their point ("?") when the outline changed.
            if (mine.Any(t => t.Text.Trim() != "?")) return 0;
            if (mine.Count > 0) doc.Delete(mine.Select(t => t.Id).ToList());

            var typeId = doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
            if (typeId == ElementId.InvalidElementId)
                typeId = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).FirstElementId();

            int added = 0;
            var g = new RoofGeometry(roof);
            var points = kind == HeightGuid ? g.TopPoints : g.SlopedFaceMiddles;
            foreach (var p in points)
            {
                var text = TextNote.Create(doc, view.Id, p, "?", typeId);
                var entity = new Entity(GetSchema(kind));
                entity.Set("RoofUniqueId", roof.UniqueId);
                entity.Set("Point", p, UnitTypeId.Feet);
                text.SetEntity(entity);
                added++;
            }
            return added;
        }

        /// <summary>Rewrites every Roof Heights text in the project; returns how many.</summary>
        private static int Update(Document doc)
        {
            var geometry = new Dictionary<string, RoofGeometry?>();
            RoofGeometry? Geometry(string id)
            {
                if (!geometry.TryGetValue(id, out var g))
                    geometry[id] = g = doc.GetElement(id) is RoofBase r ? new RoofGeometry(r) : null;
                return g;
            }

            int n = 0;
            foreach (var text in Texts(doc, HeightGuid))
            {
                var (roofId, point) = Read(text, HeightGuid);
                var g = Geometry(roofId);
                var top = g?.TopZAt(point);
                SetText(text, top == null ? "?" : ((top.Value - g!.BottomZ) * 0.3048).ToString("+0.00;-0.00", CultureInfo.InvariantCulture));
                n++;
            }
            foreach (var text in Texts(doc, SlopeGuid))
            {
                var (roofId, point) = Read(text, SlopeGuid);
                var normal = Geometry(roofId)?.NormalAt(point);
                if (normal == null) SetText(text, "?");
                else WriteSlope(doc, text, normal);
                n++;
            }
            return n;
        }

        private static void SetText(TextNote text, string value)
        {
            if (text.Text.Trim() != value) text.Text = value;
        }

        /// <summary>"2.0% →" turned so the arrow points downhill, flipped to "← 2.0%" rather than
        /// reading upside down.</summary>
        private static void WriteSlope(Document doc, TextNote text, XYZ n)
        {
            double run = Math.Sqrt(n.X * n.X + n.Y * n.Y);
            var percent = (run / n.Z * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";
            var view = (View)doc.GetElement(text.OwnerViewId);
            if (run < MinSlope * n.Z) { SetText(text, percent); return; }

            // The normal leans downhill: its horizontal part is the way water runs.
            double angle = Math.Atan2(n.DotProduct(view.UpDirection), n.DotProduct(view.RightDirection));
            bool left = Math.Cos(angle) < 0;
            if (left) angle += Math.PI;
            SetText(text, left ? "← " + percent : percent + " →");

            var b = text.BaseDirection;
            double now = Math.Atan2(b.DotProduct(view.UpDirection), b.DotProduct(view.RightDirection));
            double turn = Math.IEEERemainder(angle - now, 2 * Math.PI);
            if (Math.Abs(turn) > 1e-4)
                ElementTransformUtils.RotateElement(doc, text.Id, Line.CreateUnbound(text.Coord, view.ViewDirection), turn);
        }

        private static IEnumerable<TextNote> Texts(Document doc, Guid kind) =>
            Schema.Lookup(kind) == null
                ? Enumerable.Empty<TextNote>()
                : new FilteredElementCollector(doc).OfClass(typeof(TextNote))
                    .WherePasses(new ExtensibleStorageFilter(kind)).Cast<TextNote>().ToList();

        private static (string roof, XYZ point) Read(TextNote text, Guid kind)
        {
            var e = text.GetEntity(GetSchema(kind));
            return (e.Get<string>("RoofUniqueId"), e.Get<XYZ>("Point", UnitTypeId.Feet));
        }

        private static bool NearXY(XYZ a, XYZ b) => Math.Abs(a.X - b.X) < Tol && Math.Abs(a.Y - b.Y) < Tol;

        private static Schema GetSchema(Guid kind)
        {
            var existing = Schema.Lookup(kind);
            if (existing != null) return existing;

            var builder = new SchemaBuilder(kind);
            builder.SetSchemaName(kind == HeightGuid ? "RVTukRoofHeightText" : "RVTukRoofSlopeText");
            builder.SetVendorId("KnafoKlimor");
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField("RoofUniqueId", typeof(string));
            builder.AddSimpleField("Point", typeof(XYZ)).SetSpec(SpecTypeId.Length);
            return builder.Finish();
        }

        /// <summary>A roof's top faces, their corner points, and the Z of its flat bottom.</summary>
        private sealed class RoofGeometry
        {
            private readonly List<Face> _top;
            public readonly List<XYZ> TopPoints = new List<XYZ>();
            public readonly List<XYZ> SlopedFaceMiddles = new List<XYZ>();
            public readonly double BottomZ;

            public RoofGeometry(RoofBase roof)
            {
                // Sloped glazing and odd roofs may have no top faces: then no points, and "?".
                _top = Try(() => Faces(roof, HostObjectUtils.GetTopFaces(roof)));
                foreach (var p in Corners(_top))
                    if (!TopPoints.Any(q => NearXY(q, p) && Math.Abs(q.Z - p.Z) < Tol)) TopPoints.Add(p);

                foreach (var face in _top)
                {
                    var corners = Corners(new[] { face }).ToList();
                    if (corners.Count == 0) continue;
                    // ponytail: the corners' average is inside a triangle or a convex face; an L-shaped face may put it outside.
                    var middle = corners.Aggregate(XYZ.Zero, (a, c) => a + c) / corners.Count;
                    var n = NormalAt(middle);
                    if (n != null && Math.Sqrt(n.X * n.X + n.Y * n.Y) >= MinSlope * n.Z) SlopedFaceMiddles.Add(middle);
                }

                // ponytail: the bottom is flat (Daniel, 2026-12-13), so its lowest corner is its height.
                var bottom = Corners(Try(() => Faces(roof, HostObjectUtils.GetBottomFaces(roof)))).ToList();
                BottomZ = bottom.Count > 0 ? bottom.Min(p => p.Z) : TopPoints.Select(p => p.Z).DefaultIfEmpty().Min();
            }

            /// <summary>The top's height above the point: an exact corner when one is there (a
            /// vertical line through a corner can miss the faces), else where the line meets them.</summary>
            public double? TopZAt(XYZ p)
            {
                var corner = TopPoints.Where(q => NearXY(q, p)).Select(q => (double?)q.Z).Max();
                return corner ?? Hit(p)?.hit.XYZPoint.Z;
            }

            /// <summary>The top's upward normal above the point, or null off the roof.</summary>
            public XYZ? NormalAt(XYZ p)
            {
                var h = Hit(p);
                if (h == null) return null;
                var n = h.Value.face.ComputeNormal(h.Value.hit.UVPoint).Normalize();
                return n.Z < 0 ? n.Negate() : n;
            }

            /// <summary>Where a vertical line through the point meets the top, highest first.</summary>
            private (Face face, IntersectionResult hit)? Hit(XYZ p)
            {
                var line = Line.CreateBound(new XYZ(p.X, p.Y, BottomZ - 100), new XYZ(p.X, p.Y, BottomZ + 1000));
                (Face face, IntersectionResult hit)? best = null;
                foreach (var face in _top)
                {
                    if (face.Intersect(line, out var hits) != SetComparisonResult.Overlap || hits == null) continue;
                    foreach (IntersectionResult hit in hits)
                        if (best == null || hit.XYZPoint.Z > best.Value.hit.XYZPoint.Z) best = (face, hit);
                }
                return best;
            }

            private static List<Face> Try(Func<List<Face>> read)
            {
                try { return read(); }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { return new List<Face>(); }
            }

            private static List<Face> Faces(Element e, IList<Reference> refs) =>
                refs.Select(r => e.GetGeometryObjectFromReference(r)).OfType<Face>().ToList();

            private static IEnumerable<XYZ> Corners(IEnumerable<Face> faces) =>
                from f in faces
                from EdgeArray loop in f.EdgeLoops
                from Edge edge in loop
                from t in new[] { 0.0, 1.0 }
                select edge.Evaluate(t);
        }
    }
}
