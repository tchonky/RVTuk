using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Revit.Shared;

namespace RVTuk.Revit.MaterialBrowser
{
    /// <summary>
    /// Draws the "4-TE_1WP – Walls"… legend views: per material a frame, its Mark, its parameters as a
    /// bold label and a value aligned at one offset, and a square centred beside them — its cut pattern as
    /// a filled region, or for KK_Walls the line style Wall Finishes draws it with. Legend views, so one
    /// can go on many sheets; the API cannot create one, only duplicate one. Each run wipes what the views
    /// own and draws again; sizes are given in sheet millimetres and the view's scale is chosen too.
    /// </summary>
    public static class MaterialLegend
    {
        private const double Mm = 1 / 304.8;
        private const string WallsClass = "KK_Walls";

        private sealed class Block
        {
            public Material Material = null!;
            public TextNote Head = null!;
            public TextNote? Mark;
            public List<(TextNote Label, TextNote? Value, string Text)> Lines = new List<(TextNote, TextNote?, string)>();
        }

        /// <summary>Call inside a transaction. Returns how many legend views were drawn.</summary>
        public static int Draw(Document doc, View seed, IEnumerable<LegendMaterial> materials, int perLegend, int widthMm, int squareMm, int scale)
        {
            var regular = TextType(doc, "RVTuk Legend", bold: false);
            var bold = TextType(doc, "RVTuk Legend Bold", bold: true);
            var office = MaterialLineStyles.LoadOffice();
            // Sizes are millimetres on the sheet; the view holds them at its scale, while text stays sheet-sized.
            double u = scale * Mm;

            var ours = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => v.ViewType == ViewType.Legend && !v.IsTemplate && MaterialLegendPlan.IsOurs(v.Name))
                .ToDictionary(v => v.Name);
            // A legend no longer needed is left empty, not deleted: it may be on a sheet.
            foreach (var v in ours.Values) Wipe(doc, v);

            var legends = MaterialLegendPlan.Legends(materials, perLegend);
            foreach (var (name, mats) in legends)
            {
                if (!ours.TryGetValue(name, out var view))
                {
                    view = (View)doc.GetElement(seed.Duplicate(ViewDuplicateOption.Duplicate));
                    view.Name = name;
                    Wipe(doc, view);
                }
                view.Scale = scale;
                DrawColumn(doc, view, mats.Select(m => (Material)doc.GetElement(m.Key)).ToList(), widthMm * u, squareMm * u, u, scale, regular, bold, office);
            }
            return legends.Count;
        }

        private static void DrawColumn(Document doc, View view, List<Material> mats, double width, double square, double u, int scale, ElementId regular, ElementId bold,
            IReadOnlyDictionary<string, MaterialLineStyle> office)
        {
            double squareColumn = square + 6 * u, pad = 2 * u, header = 7 * u, lineGap = 0.8 * u, blockGap = 6 * u;
            // Text first, anywhere: its size is known only after a regeneration, then it is moved into place.
            var right = Options(regular, HorizontalTextAlignment.Right);
            var boldRight = Options(bold, HorizontalTextAlignment.Right);
            var blocks = mats.Select(m =>
            {
                var b = new Block { Material = m, Head = TextNote.Create(doc, view.Id, XYZ.Zero, Rtl(MaterialLegendPlan.HeaderLabel), right) };
                var mark = Text(m, "Mark");
                if (mark.Length > 0) b.Mark = TextNote.Create(doc, view.Id, XYZ.Zero, Rtl(mark), Options(bold, HorizontalTextAlignment.Left));
                foreach (var (parameter, label) in MaterialLegendPlan.Lines)
                {
                    var value = Text(m, parameter);
                    if (value.Length > 0) b.Lines.Add((TextNote.Create(doc, view.Id, XYZ.Zero, Rtl(label), boldRight), null, value));
                }
                return b;
            }).ToList();
            doc.Regenerate();

            // Every value starts at one offset: past the widest label.
            double labelWidth = blocks.SelectMany(b => b.Lines).Select(l => Size(l.Label, view).W).DefaultIfEmpty(0).Max();
            double valueRight = width - pad - labelWidth - 1.5 * u;
            // A text note's width is in sheet units, whatever the view's scale.
            double valueWidth = Math.Max((valueRight - squareColumn - pad) / scale, TextNote.GetMinimumAllowedWidth(doc, regular));
            foreach (var b in blocks)
                b.Lines = b.Lines.Select(l => (l.Label, (TextNote?)TextNote.Create(doc, view.Id, XYZ.Zero, valueWidth, Rtl(l.Text), right), l.Text)).ToList();
            doc.Regenerate();

            double top = 0;
            foreach (var b in blocks)
            {
                Place(doc, b.Head, view, width - pad, top - 1.5 * u, alignRight: true);
                if (b.Mark != null) Place(doc, b.Mark, view, squareColumn + 3 * u, top - 1.5 * u, alignRight: false);
                double y = top - header - 1.5 * u;
                foreach (var (label, value, _) in b.Lines)
                {
                    Place(doc, label, view, width - pad, y, alignRight: true);
                    Place(doc, value!, view, valueRight, y, alignRight: true);
                    y -= Math.Max(Size(label, view).H, Size(value!, view).H) + lineGap;
                }
                double bottom = Math.Min(y - pad, top - header - square - 4 * u);

                Rect(doc, view, 0, bottom, width, top);
                Line(doc, view, squareColumn, bottom, squareColumn, top);
                Line(doc, view, squareColumn, top - header, width, top - header);

                double cx = squareColumn / 2, cy = (top + bottom) / 2, h = square / 2;
                if (b.Material.MaterialClass == WallsClass)
                {
                    var style = MaterialLineStyles.Ensure(doc, MaterialLineStyles.NameFor(b.Material, office), MaterialLineStyles.NewLookFor(doc, b.Material, office));
                    Line(doc, view, cx - h * 0.8, cy, cx + h * 0.8, cy).LineStyle = style.GetGraphicsStyle(GraphicsStyleType.Projection);
                }
                else
                {
                    var loop = CurveLoop.Create(new List<Curve>
                    {
                        Autodesk.Revit.DB.Line.CreateBound(new XYZ(cx - h, cy - h, 0), new XYZ(cx + h, cy - h, 0)),
                        Autodesk.Revit.DB.Line.CreateBound(new XYZ(cx + h, cy - h, 0), new XYZ(cx + h, cy + h, 0)),
                        Autodesk.Revit.DB.Line.CreateBound(new XYZ(cx + h, cy + h, 0), new XYZ(cx - h, cy + h, 0)),
                        Autodesk.Revit.DB.Line.CreateBound(new XYZ(cx - h, cy + h, 0), new XYZ(cx - h, cy - h, 0)),
                    });
                    FilledRegion.Create(doc, RegionType(doc, b.Material), view.Id, new List<CurveLoop> { loop });
                }
                Rect(doc, view, cx - h, cy - h, cx + h, cy + h);
                top = bottom - blockGap;
            }
        }

        /// <summary>Moves a regenerated note so its right (or left) edge and its top land on x, y: right whatever Revit takes its position to mean.</summary>
        private static void Place(Document doc, TextNote note, View view, double x, double y, bool alignRight)
        {
            var box = note.get_BoundingBox(view);
            if (box == null) return;
            ElementTransformUtils.MoveElement(doc, note.Id, new XYZ(x - (alignRight ? box.Max.X : box.Min.X), y - box.Max.Y, 0));
        }

        private static (double W, double H) Size(TextNote note, View view)
        {
            var box = note.get_BoundingBox(view);
            return box == null ? (0, 3 * Mm) : (box.Max.X - box.Min.X, box.Max.Y - box.Min.Y);
        }

        private static DetailCurve Line(Document doc, View view, double x1, double y1, double x2, double y2) =>
            doc.Create.NewDetailCurve(view, Autodesk.Revit.DB.Line.CreateBound(new XYZ(x1, y1, 0), new XYZ(x2, y2, 0)));

        private static void Rect(Document doc, View view, double x1, double y1, double x2, double y2)
        {
            Line(doc, view, x1, y1, x2, y1);
            Line(doc, view, x2, y1, x2, y2);
            Line(doc, view, x2, y2, x1, y2);
            Line(doc, view, x1, y2, x1, y1);
        }

        private static void Wipe(Document doc, View view)
        {
            var old = new FilteredElementCollector(doc).OwnedByView(view.Id)
                .WherePasses(new LogicalOrFilter(new List<ElementFilter>
                {
                    new ElementClassFilter(typeof(CurveElement)), new ElementClassFilter(typeof(TextNote)), new ElementClassFilter(typeof(FilledRegion)),
                }))
                .ToElementIds();
            if (old.Count > 0) doc.Delete(old);
        }

        /// <summary>A Right-to-Left Embedding (U+202B) first, so Revit orders Hebrew mixed with Latin and numbers right (Daniel, 2026-12-13).</summary>
        private static string Rtl(string text) => "\u202B" + text;

        private static string Text(Material m, string parameter) => m.LookupParameter(parameter)?.AsString()?.Trim() ?? "";

        private static TextNoteOptions Options(ElementId type, HorizontalTextAlignment align) =>
            new TextNoteOptions(type) { HorizontalAlignment = align, VerticalAlignment = VerticalTextAlignment.Top };

        /// <summary>Made once from the default text type, 2.5 mm, bold or not; after that left as the user set it.</summary>
        private static ElementId TextType(Document doc, string name, bool bold)
        {
            var types = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().ToList();
            var existing = types.FirstOrDefault(t => t.Name == name);
            if (existing != null) return existing.Id;
            var source = doc.GetElement(doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as TextNoteType ?? types.First();
            var made = (TextNoteType)source.Duplicate(name);
            made.get_Parameter(BuiltInParameter.TEXT_SIZE)?.Set(2.5 * Mm);
            made.get_Parameter(BuiltInParameter.TEXT_STYLE_BOLD)?.Set(bold ? 1 : 0);
            made.get_Parameter(BuiltInParameter.TEXT_BACKGROUND)?.Set((int)TextElementBackground.TBGR_TRANSPARENT);
            return made.Id;
        }

        /// <summary>"RVTuk Legend – &lt;material&gt;": the material's cut pattern and colours (its surface pattern when it has no cut one), refreshed every run.</summary>
        private static ElementId RegionType(Document doc, Material m)
        {
            var name = "RVTuk Legend – " + m.Name;
            var types = new FilteredElementCollector(doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().ToList();
            var type = types.FirstOrDefault(t => t.Name == name) ?? (FilledRegionType)types.First().Duplicate(name);
            bool cut = m.CutForegroundPatternId != ElementId.InvalidElementId || m.CutBackgroundPatternId != ElementId.InvalidElementId;
            try
            {
                type.ForegroundPatternId = cut ? m.CutForegroundPatternId : m.SurfaceForegroundPatternId;
                type.BackgroundPatternId = cut ? m.CutBackgroundPatternId : m.SurfaceBackgroundPatternId;
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                // ponytail: a pattern a filled region refuses leaves the square as it was; say so in the README if it ever happens.
            }
            var fg = cut ? m.CutForegroundPatternColor : m.SurfaceForegroundPatternColor;
            var bg = cut ? m.CutBackgroundPatternColor : m.SurfaceBackgroundPatternColor;
            if (fg.IsValid) type.ForegroundPatternColor = fg;
            if (bg.IsValid) type.BackgroundPatternColor = bg;
            return type.Id;
        }
    }

    /// <summary>The legend's settings, kept in the project on its Project Information: the materials left out, blocks per legend, block width.</summary>
    public static class MaterialLegendSettings
    {
        // v2 adds SquareMm and Scale; a schema's fields cannot change, so it has a new id (v1 lived one morning).
        private static readonly Guid SchemaGuid = new Guid("5e8a3c71-2b94-4f06-8d1e-a7c4e9b2f350");

        public static (HashSet<string> Hidden, int PerLegend, int WidthMm, int SquareMm, int Scale) Read(Document doc)
        {
            var schema = Schema.Lookup(SchemaGuid);
            var entity = schema == null ? null : doc.ProjectInformation.GetEntity(schema);
            if (entity == null || !entity.IsValid()) return (new HashSet<string>(), 8, 120, 22, 1);
            return (new HashSet<string>(entity.Get<IList<string>>("Hidden")), entity.Get<int>("PerLegend"), entity.Get<int>("WidthMm"), entity.Get<int>("SquareMm"), entity.Get<int>("Scale"));
        }

        /// <summary>Call inside a transaction.</summary>
        public static void Save(Document doc, IEnumerable<string> hidden, int perLegend, int widthMm, int squareMm, int scale)
        {
            var schema = Schema.Lookup(SchemaGuid) ?? Build();
            var entity = new Entity(schema);
            entity.Set<IList<string>>("Hidden", hidden.ToList());
            entity.Set("PerLegend", perLegend);
            entity.Set("WidthMm", widthMm);
            entity.Set("SquareMm", squareMm);
            entity.Set("Scale", scale);
            doc.ProjectInformation.SetEntity(entity);
        }

        private static Schema Build()
        {
            var builder = new SchemaBuilder(SchemaGuid);
            builder.SetSchemaName("RVTukMaterialLegend2");
            builder.SetVendorId("KnafoKlimor");
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddArrayField("Hidden", typeof(string));
            builder.AddSimpleField("PerLegend", typeof(int));
            builder.AddSimpleField("WidthMm", typeof(int));
            builder.AddSimpleField("SquareMm", typeof(int));
            builder.AddSimpleField("Scale", typeof(int));
            return builder.Finish();
        }
    }
}
