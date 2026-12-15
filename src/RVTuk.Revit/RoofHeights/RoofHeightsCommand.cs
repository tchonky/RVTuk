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
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class RoofHeightsCommand : IExternalCommand
    {
        private const string Title = "Roof Heights";
        private const double Tol = 0.01 / 0.3048; // 1 cm, in feet

        private static readonly Guid SchemaGuid = new Guid("5d0e6f8a-3b7c-4b52-9f4e-2a8c1d7e6b30");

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
                added = roofs.Sum(r => Place(doc, view, r));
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

        /// <summary>A text at every top point of <paramref name="roof"/> that has none in this view.</summary>
        private static int Place(Document doc, View view, RoofBase roof)
        {
            var mine = Texts(doc).Where(t => t.OwnerViewId == view.Id && Read(t).roof == roof.UniqueId).ToList();

            // Texts the user deleted stay deleted: a roof that still has texts here gets no new ones,
            // unless they all lost their point ("?") when the outline changed.
            if (mine.Any(t => t.Text.Trim() != "?")) return 0;
            if (mine.Count > 0) doc.Delete(mine.Select(t => t.Id).ToList());

            var typeId = doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
            if (typeId == ElementId.InvalidElementId)
                typeId = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).FirstElementId();

            int added = 0;
            var g = new RoofGeometry(roof);
            foreach (var p in g.TopPoints)
            {
                var text = TextNote.Create(doc, view.Id, p, "?", Inside(g, view, p, typeId));
                var entity = new Entity(GetSchema());
                entity.Set("RoofUniqueId", roof.UniqueId);
                entity.Set("Point", p, UnitTypeId.Feet);
                text.SetEntity(entity);
                added++;
            }
            return added;
        }

        /// <summary>Aligns the text so it hangs over the roof from its corner: the first of below-right,
        /// above-right, below-left, above-left whose 5 cm probe lands on the roof (Daniel, 2026-12-15).</summary>
        private static TextNoteOptions Inside(RoofGeometry g, View view, XYZ p, ElementId typeId)
        {
            const double d = 0.05 / 0.3048;
            XYZ r = view.RightDirection * d, u = view.UpDirection * d;
            var options = new TextNoteOptions(typeId)
            {
                HorizontalAlignment = HorizontalTextAlignment.Left,
                VerticalAlignment = VerticalTextAlignment.Top,
            };
            foreach (var (dx, dy) in new[] { (1, -1), (1, 1), (-1, -1), (-1, 1) })
            {
                if (g.TopZAt(p + r * dx + u * dy) == null) continue;
                options.HorizontalAlignment = dx > 0 ? HorizontalTextAlignment.Left : HorizontalTextAlignment.Right;
                options.VerticalAlignment = dy < 0 ? VerticalTextAlignment.Top : VerticalTextAlignment.Bottom;
                break;
            }
            return options;
        }

        /// <summary>Rewrites every Roof Heights text in the project; returns how many.</summary>
        private static int Update(Document doc)
        {
            var geometry = new Dictionary<string, RoofGeometry?>();
            int n = 0;
            foreach (var text in Texts(doc))
            {
                var (roofId, point) = Read(text);
                if (!geometry.TryGetValue(roofId, out var g))
                    geometry[roofId] = g = doc.GetElement(roofId) is RoofBase r ? new RoofGeometry(r) : null;

                var top = g?.TopZAt(point);
                var value = top == null ? "?" : ((top.Value - g!.BottomZ) * 0.3048).ToString("+0.00;-0.00", CultureInfo.InvariantCulture);
                if (text.Text.Trim() != value) text.Text = value;
                n++;
            }
            return n;
        }

        private static IEnumerable<TextNote> Texts(Document doc) =>
            Schema.Lookup(SchemaGuid) == null
                ? Enumerable.Empty<TextNote>()
                : new FilteredElementCollector(doc).OfClass(typeof(TextNote))
                    .WherePasses(new ExtensibleStorageFilter(SchemaGuid)).Cast<TextNote>().ToList();

        private static (string roof, XYZ point) Read(TextNote text)
        {
            var e = text.GetEntity(GetSchema());
            return (e.Get<string>("RoofUniqueId"), e.Get<XYZ>("Point", UnitTypeId.Feet));
        }

        private static bool NearXY(XYZ a, XYZ b) => Math.Abs(a.X - b.X) < Tol && Math.Abs(a.Y - b.Y) < Tol;

        private static Schema GetSchema()
        {
            var existing = Schema.Lookup(SchemaGuid);
            if (existing != null) return existing;

            var builder = new SchemaBuilder(SchemaGuid);
            builder.SetSchemaName("RVTukRoofHeightText");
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
            public readonly double BottomZ;

            public RoofGeometry(RoofBase roof)
            {
                // Sloped glazing and odd roofs may have no top faces: then no points, and "?".
                _top = Try(() => Faces(roof, HostObjectUtils.GetTopFaces(roof)));
                foreach (var p in Corners(_top))
                    if (!TopPoints.Any(q => NearXY(q, p) && Math.Abs(q.Z - p.Z) < Tol)) TopPoints.Add(p);

                // ponytail: the bottom is flat (Daniel, 2026-12-13), so its lowest corner is its height.
                var bottom = Corners(Try(() => Faces(roof, HostObjectUtils.GetBottomFaces(roof)))).ToList();
                BottomZ = bottom.Count > 0 ? bottom.Min(p => p.Z) : TopPoints.Select(p => p.Z).DefaultIfEmpty().Min();
            }

            /// <summary>The top's height above the point: an exact corner when one is there (a
            /// vertical line through a corner can miss the faces), else where the line meets them.</summary>
            public double? TopZAt(XYZ p)
            {
                var corner = TopPoints.Where(q => NearXY(q, p)).Select(q => (double?)q.Z).Max();
                if (corner != null) return corner;

                var line = Line.CreateBound(new XYZ(p.X, p.Y, BottomZ - 100), new XYZ(p.X, p.Y, BottomZ + 1000));
                double? best = null;
                foreach (var face in _top)
                {
                    if (face.Intersect(line, out var hits) != SetComparisonResult.Overlap || hits == null) continue;
                    foreach (IntersectionResult hit in hits)
                        if (best == null || hit.XYZPoint.Z > best) best = hit.XYZPoint.Z;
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
