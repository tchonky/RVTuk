using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Revit.Shared;
using RVTuk.UI.MaterialBrowser.ViewModels;
using RVTuk.UI.MaterialBrowser.Views;

namespace RVTuk.Revit.MaterialBrowser.Commands
{
    /// <summary>
    /// The Material Browser: the project's KK_ materials by class, their cut and surface patterns,
    /// their parameters, and the line style Wall Finishes draws each with. A modal window like DWG
    /// Export: edits wait for OK, then go in as one transaction; the line style choices also go to
    /// the library database, so every project draws a material the same way.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class MaterialBrowserCommand : IExternalCommand
    {
        private const string Title = "RVTuk – Material Browser";
        private const string ClassField = "Class";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            // Revit never creates a WPF Application; make one we own (never auto-shutdown).
            if (System.Windows.Application.Current == null)
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };

            var doc = commandData.Application.ActiveUIDocument.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show(Title, "The Material Browser works in a project, not a family.");
                return Result.Cancelled;
            }

            try
            {
                var dbPath = MaterialLineStyles.DatabasePath();
                var office = MaterialLineStyles.LoadOffice();
                bool canWriteDb = dbPath != null && LibraryCache.CanWrite(dbPath);

                var fills = new FilteredElementCollector(doc).OfClass(typeof(FillPatternElement))
                    .Cast<FillPatternElement>().Select(ReadFill).ToList();
                var linePatterns = new FilteredElementCollector(doc).OfClass(typeof(LinePatternElement))
                    .Cast<LinePatternElement>()
                    .Select(e => new LinePatternInfo
                    {
                        Id = e.Id.Value,
                        Name = e.Name,
                        Segments = e.GetLinePattern().GetSegments().Select(s => s.Length).ToArray(),
                    })
                    .Append(new LinePatternInfo { Id = LinePatternElement.GetSolidPatternId().Value, Name = "Solid" })
                    .ToList();
                var lineStyles = new List<LineStyleInfo>();
                foreach (Category c in Lines(doc).SubCategories)
                {
                    lineStyles.Add(new LineStyleInfo
                    {
                        Name = c.Name,
                        Look = new PatternSlot
                        {
                            PatternId = c.GetLinePatternId(GraphicsStyleType.Projection).Value,
                            Colour = MaterialLineStyles.ToRgb(c.LineColor),
                        },
                    });
                }

                var classes = new HashSet<string>(MaterialTabs.All.Select(t => t.Class), StringComparer.OrdinalIgnoreCase);
                var materials = new FilteredElementCollector(doc).OfClass(typeof(Material)).Cast<Material>()
                    .Where(m => classes.Contains(m.MaterialClass ?? ""))
                    .Select(m => Read(doc, m, office))
                    .ToList();

                string? note = dbPath == null
                    ? "No family library is set on this PC, so line style choices cannot be kept. Set it in the Family Browser."
                    : canWriteDb ? null
                    : "The library database is read-only for you, so only its maintainer can choose line styles.";

                var vm = new MaterialBrowserViewModel(materials, fills, linePatterns, lineStyles, canWriteDb, note);
                var window = new MaterialBrowserWindow(vm);
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
                if (window.ShowDialog() != true) return Result.Cancelled;

                var changed = vm.Changed.ToList();
                if (changed.Count == 0) return Result.Succeeded;

                var chosen = new List<MaterialLineStyle>();
                using (var tx = new Transaction(doc, "RVTuk — Material Browser"))
                {
                    tx.Start();
                    foreach (var row in changed)
                    {
                        var m = (Material)doc.GetElement(new ElementId(row.Current.Id));
                        if (row.CutChanged)
                        {
                            m.CutForegroundPatternId = new ElementId(row.Current.Cut.PatternId);
                            if (row.Current.Cut.Colour != null) m.CutForegroundPatternColor = MaterialLineStyles.ToColor(row.Current.Cut.Colour);
                        }
                        if (row.SurfaceChanged)
                        {
                            m.SurfaceForegroundPatternId = new ElementId(row.Current.Surface.PatternId);
                            if (row.Current.Surface.Colour != null) m.SurfaceForegroundPatternColor = MaterialLineStyles.ToColor(row.Current.Surface.Colour);
                        }
                        foreach (var f in row.ChangedFields)
                        {
                            if (f.Name == ClassField) m.MaterialClass = f.Value;
                            else m.LookupParameter(f.Name)?.Set(f.Value);
                        }
                        if (row.LineChanged)
                        {
                            var style = MaterialLineStyles.Ensure(doc, row.Current.LineStyleName, row.Current.NewLineLook);
                            var pattern = doc.GetElement(style.GetLinePatternId(GraphicsStyleType.Projection)) as LinePatternElement;
                            chosen.Add(new MaterialLineStyle
                            {
                                MaterialName = m.Name,
                                StyleName = style.Name,
                                PatternName = pattern?.Name,
                                Colour = MaterialLineStyles.ToRgb(style.LineColor),
                            });
                        }
                    }
                    tx.Commit();
                }

                if (chosen.Count > 0 && dbPath != null)
                {
                    try
                    {
                        MaterialLineStyleStore.Save(dbPath, chosen);
                    }
                    catch (Exception ex)
                    {
                        TaskDialog.Show(Title, "The project was updated, but the line style choices could not be saved to the library database:\n\n" + ex.Message);
                    }
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                // A workshared element borrowed by somebody else lands here, and nothing was changed.
                TaskDialog.Show(Title, "Nothing was changed:\n\n" + ex.GetType().Name + ": " + ex.Message);
                return Result.Failed;
            }
        }

        private static Category Lines(Document doc) => doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);

        private static FillPatternInfo ReadFill(FillPatternElement e)
        {
            var p = e.GetFillPattern();
            return new FillPatternInfo
            {
                Id = e.Id.Value,
                Name = e.Name,
                IsDrafting = p.Target == FillPatternTarget.Drafting,
                IsSolid = p.IsSolidFill,
                Grids = p.GetFillGrids().Select(g => new PatternGrid
                {
                    Angle = g.Angle,
                    OriginU = g.Origin.U,
                    OriginV = g.Origin.V,
                    Offset = g.Offset,
                    Shift = g.Shift,
                    Segments = g.GetSegments().ToArray(),
                }).ToList(),
            };
        }

        private static MaterialRecord Read(Document doc, Material m, IReadOnlyDictionary<string, MaterialLineStyle> office)
        {
            var fields = new List<MaterialField> { new MaterialField { Name = ClassField, Value = m.MaterialClass ?? "" } };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ClassField, "Name" };
            foreach (Parameter p in m.Parameters)
            {
                if (p.Definition == null || p.StorageType != StorageType.String || p.IsReadOnly) continue;
                if (!seen.Add(p.Definition.Name)) continue;
                fields.Add(new MaterialField { Name = p.Definition.Name, Value = p.AsString() ?? "" });
            }
            fields.Sort((a, b) => MaterialFieldOrder.Compare(a.Name, b.Name));

            return new MaterialRecord
            {
                Id = m.Id.Value,
                Name = m.Name,
                Class = m.MaterialClass ?? "",
                Cut = new PatternSlot { PatternId = m.CutForegroundPatternId.Value, Colour = MaterialLineStyles.ToRgb(m.CutForegroundPatternColor) },
                Surface = new PatternSlot { PatternId = m.SurfaceForegroundPatternId.Value, Colour = MaterialLineStyles.ToRgb(m.SurfaceForegroundPatternColor) },
                LineStyleName = MaterialLineStyles.NameFor(m, office),
                NewLineLook = MaterialLineStyles.NewLookFor(doc, m, office),
                Fields = fields,
            };
        }
    }
}
