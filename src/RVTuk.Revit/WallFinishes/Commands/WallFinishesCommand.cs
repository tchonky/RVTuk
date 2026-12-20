using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Core.WallFinishes;
using RVTuk.Revit.Shared;

namespace RVTuk.Revit.WallFinishes.Commands
{
    /// <summary>
    /// Wall Finishes: in the active floor plan, a detail line 10 cm off every exposed wall and
    /// column face (none inside a shaft, a space 60 cm or less across),
    /// on a line style named after the face's finish, with the material's Mark written beside
    /// its middle when it fits, then the legend view rebuilt. Re-running replaces this view's lines
    /// and their texts. One undo step; runs in the command's API context.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class WallFinishesCommand : IExternalCommand
    {
        private const string Title = "Wall Finishes";

        /// <summary>Between a line and its code: 1 mm on paper.</summary>
        private const double MarkGap = 1 / 304.8;

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var doc = commandData.Application.ActiveUIDocument.Document;

            if (!(doc.ActiveView is ViewPlan view) || view.GenLevel == null)
            {
                TaskDialog.Show(Title, "Open a floor plan first: Wall Finishes draws in a plan view.");
                return Result.Cancelled;
            }

            // A dependent view shares its annotation with its primary, which owns the lines; so
            // the run is the primary's, or two dependents would wipe each other's lines.
            if (doc.GetElement(view.GetPrimaryViewId()) is ViewPlan primary && primary.GenLevel != null)
                view = primary;

            // With no walls left, a run still has the earlier run's lines to take away.
            var outline = FinishOutline.Read(doc, view);
            bool empty = outline.Loops.Count == 0;
            if (empty && outline.BooleanFailures > 0)
            {
                // Walls are cut, but none could be read: not a reason to take the old lines away.
                TaskDialog.Show(Title, "The walls in this view could not be read. Nothing was changed.");
                return Result.Failed;
            }
            if (empty && FinishLineStore.Find(doc, view.Id).Count == 0)
            {
                TaskDialog.Show(Title, "No walls are cut in this view.");
                return Result.Cancelled;
            }

            // Detail lines lie in the view's plane, at its level.
            var flatten = Transform.CreateTranslation(new XYZ(0, 0, view.GenLevel.ProjectElevation));
            int roughLoops = 0, notDrawn = 0, marksFailed = 0;
            var lines = new List<FinishEdge>();
            var allEdges = outline.Loops.SelectMany(l => l.Edges).ToList();
            foreach (var loop in outline.Loops)
            {
                if (FinishOffset.IsShaft(loop)) continue;
                var offset = FinishOffset.Apply(loop, allEdges, out bool rough);
                if (rough) roughLoops++;
                lines.AddRange(offset.Where(e => !e.Skip && e.MaterialId != ElementId.InvalidElementId));
            }

            bool legendFailed = false;
            using (var tx = new Transaction(doc, Title))
            {
                tx.Start();

                // Only the lines an earlier run marked: a line drawn by hand on a finish style
                // stays, and a marked line hidden in the view still goes.
                var old = FinishLineStore.Find(doc, view.Id);
                if (old.Count > 0) doc.Delete(old);

                var mark = FinishLineStore.NewMark();
                var styles = new Dictionary<ElementId, GraphicsStyle?>();
                var office = MaterialLineStyles.LoadOffice();
                var marks = new Dictionary<ElementId, string>();
                TextNoteType? markType = null;
                foreach (var line in lines)
                {
                    // One sliver or one refused style name must not cost the whole run.
                    DetailCurve? drawn = null;
                    Curve? placed = null;
                    try
                    {
                        if (!styles.TryGetValue(line.MaterialId, out var style))
                        {
                            style = styles[line.MaterialId] = StyleFor(doc, line.MaterialId, office);
                        }
                        if (style == null) { notDrawn++; continue; }

                        var curve = line.Edge.CreateTransformed(
                            flatten.Multiply(Transform.CreateTranslation(new XYZ(0, 0, -line.Edge.GetEndPoint(0).Z))));
                        drawn = doc.Create.NewDetailCurve(view, curve);
                        drawn.SetEntity(mark);
                        drawn.LineStyle = style;
                        placed = curve;
                    }
                    catch (Exception)
                    {
                        // A line made but not finished must not stay behind on the wrong style.
                        try { if (drawn != null && drawn.IsValidObject) doc.Delete(drawn.Id); } catch (Exception) { }
                        styles[line.MaterialId] = styles.TryGetValue(line.MaterialId, out var known) ? known : null;
                        notDrawn++;
                    }

                    // The code is extra: a text that fails costs only itself, never its line.
                    if (placed == null) continue;
                    TextNote? note = null;
                    try
                    {
                        if (!marks.TryGetValue(line.MaterialId, out var code))
                            code = marks[line.MaterialId] = MarkOf(doc, line.MaterialId);
                        if (code.Length == 0) continue;
                        markType ??= FinishMarkTextType.EnsureExists(doc);
                        if (markType == null) continue;
                        note = WriteMark(doc, view, placed, line.OpenOnLeft, code, markType);
                        note?.SetEntity(mark);
                    }
                    catch (Exception)
                    {
                        try { if (note != null && note.IsValidObject) doc.Delete(note.Id); } catch (Exception) { }
                        marksFailed++;
                    }
                }

                // The legend must not cost the plan its lines.
                using (var legend = new SubTransaction(doc))
                {
                    try
                    {
                        legend.Start();
                        FinishLegend.Rebuild(doc, office.Values.Select(o => o.StyleName));
                        legend.Commit();
                    }
                    catch (Exception)
                    {
                        legendFailed = true;
                        if (legend.HasStarted() && !legend.HasEnded()) legend.RollBack();
                    }
                }

                if (tx.Commit() != TransactionStatus.Committed)
                {
                    TaskDialog.Show(Title, "Nothing was changed: Revit did not accept the new lines.");
                    return Result.Failed;
                }
            }

            var report = new List<string>();
            if (empty)
                report.Add("No walls are cut in this view; the lines of the earlier run were removed.");
            if (legendFailed)
                report.Add("The legend view \"RVTuk Wall Finishes\" could not be updated.");
            if (outline.UsedFallback)
                report.Add("The doors and windows could not be set aside for the read, so the lines break at each opening.");
            if (notDrawn > 0)
                report.Add($"{notDrawn} line(s) could not be drawn.");
            if (marksFailed > 0)
                report.Add($"The material code could not be written on {marksFailed} line(s).");
            if (outline.BooleanFailures > 0)
                report.Add($"{outline.BooleanFailures} wall(s) or column(s) could not be read or merged with their neighbours: such a wall has no line, or lines of its own where it touches another.");
            if (outline.EdgesWithoutMaterial > 0)
                report.Add($"{outline.EdgesWithoutMaterial} face(s) have no material and got no line.");
            if (roughLoops > 0)
                report.Add($"{roughLoops} outline(s) have a gap or niche narrower than 20 cm, or stand nearer than 20 cm to another wall. No line was drawn where it would come nearer than 10 cm to a wall, and some corners there may not meet.");
            if (report.Count > 0) TaskDialog.Show(Title, string.Join("\n\n", report));

            return Result.Succeeded;
        }

        /// <summary>The material's Mark (Identity tab), trimmed; empty when it has none.</summary>
        private static string MarkOf(Document doc, ElementId materialId)
        {
            if (!(doc.GetElement(materialId) is Material material)) return "";
            var parameter = material.get_Parameter(BuiltInParameter.ALL_MODEL_MARK) ?? material.LookupParameter("Mark");
            return (parameter?.AsString() ?? "").Trim();
        }

        /// <summary>
        /// The code beside the middle of the line, on the side away from the wall, turned along it
        /// and never upside down; null when the line is too short for it at the view's scale.
        /// </summary>
        private static TextNote? WriteMark(Document doc, View view, Curve curve, bool openOnLeft, string code, TextNoteType type)
        {
            double size = type.get_Parameter(BuiltInParameter.TEXT_SIZE)?.AsDouble() ?? 0;
            double widthScale = type.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE)?.AsDouble() ?? 1;
            if (!FinishMarkLabel.Fits(code, curve.Length, size, widthScale, view.Scale)) return null;

            var middle = curve.ComputeDerivatives(0.5, true);
            var tangent = middle.BasisX.Normalize();
            double direction = Math.Atan2(tangent.Y, tangent.X);
            var left = new XYZ(-tangent.Y, tangent.X, 0);
            var anchor = middle.Origin + (openOnLeft ? left : -left) * (MarkGap * view.Scale);
            var options = new TextNoteOptions(type.Id)
            {
                HorizontalAlignment = HorizontalTextAlignment.Center,
                VerticalAlignment = FinishMarkLabel.SitsAbove(direction, openOnLeft)
                    ? VerticalTextAlignment.Bottom : VerticalTextAlignment.Top,
                Rotation = FinishMarkLabel.ReadableAngle(direction),
            };
            return TextNote.Create(doc, view.Id, anchor, code, options);
        }

        /// <summary>The material's style (the library database's choice, else _DP-Mat name), made when missing.</summary>
        private static GraphicsStyle? StyleFor(Document doc, ElementId materialId,
            IReadOnlyDictionary<string, MaterialLineStyle> office)
        {
            if (!(doc.GetElement(materialId) is Material material)) return null;
            return MaterialLineStyles.Ensure(doc, MaterialLineStyles.NameFor(material, office),
                    MaterialLineStyles.NewLookFor(doc, material, office))
                .GetGraphicsStyle(GraphicsStyleType.Projection);
        }
    }
}
