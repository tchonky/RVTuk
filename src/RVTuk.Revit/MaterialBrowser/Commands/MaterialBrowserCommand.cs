using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Core.Shared.Config;
using RVTuk.Core.WallFinishes;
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

                // Every material: those of no KK_ class go on the Other tab, to be given one.
                var materials = new FilteredElementCollector(doc).OfClass(typeof(Material)).Cast<Material>()
                    .Select(m => Read(doc, m, office))
                    .ToList();

                string? note = dbPath == null
                    ? "No family library is set on this PC, so line style choices cannot be kept. Set it in the Family Browser."
                    : canWriteDb ? null
                    : "The library database is read-only for you, so only its maintainer can choose line styles.";

                var config = ConfigManager.LoadConfig();
                // The office library (the .DB alone, Daniel 2026-12-10). Patterns the project lacks join `fills` with made-up ids.
                var library = new MaterialLibrary(dbPath, string.IsNullOrWhiteSpace(config.LibraryFolderPath) ? null : config.LibraryFolderPath,
                    canWriteDb, fills, Environment.UserName);
                foreach (var r in library.Entries.Concat(library.Suggestions.Select(x => x.Record)))
                {
                    office.TryGetValue(r.Name, out var style);
                    r.LineStyleName = style?.StyleName ?? FinishStyleName.For(r.Name);
                    var pattern = style?.PatternName == null ? null : LinePatternElement.GetLinePatternElementByName(doc, style.PatternName);
                    r.NewLineLook = new PatternSlot { PatternId = (pattern?.Id ?? LinePatternElement.GetSolidPatternId()).Value, Colour = style?.Colour };
                }
                var vm = new MaterialBrowserViewModel(materials, fills, linePatterns, lineStyles, Keynotes(doc),
                    config.MaterialBrowserFields, canWriteDb, note, library);
                var window = new MaterialBrowserWindow(vm);
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
                bool ok = window.ShowDialog() == true;
                // The Configuration tab is a preference of this PC, kept whether or not the edits are.
                config = ConfigManager.LoadConfig();
                config.MaterialBrowserFields = vm.FieldSettingsToSave.ToList();
                ConfigManager.SaveConfig(config);
                if (!ok) return Result.Cancelled;

                var changed = vm.Changed.ToList();
                if (changed.Count == 0) return Result.Succeeded;

                // A library pattern the project lacks (a made-up id below -1) is made from its grids when first used.
                var made = new Dictionary<long, ElementId>();
                ElementId Pattern(long id)
                {
                    if (id >= -1) return new ElementId(id);
                    if (made.TryGetValue(id, out var done)) return done;
                    var info = fills.First(f => f.Id == id);
                    var fp = new FillPattern(info.Name, info.IsDrafting ? FillPatternTarget.Drafting : FillPatternTarget.Model,
                        info.IsDrafting ? FillPatternHostOrientation.ToView : FillPatternHostOrientation.ToHost);
                    fp.SetFillGrids(info.Grids.Select(g =>
                    {
                        var grid = new FillGrid { Angle = g.Angle, Origin = new UV(g.OriginU, g.OriginV), Offset = g.Offset, Shift = g.Shift };
                        grid.SetSegments(g.Segments);
                        return grid;
                    }).ToList());
                    return made[id] = FillPatternElement.Create(doc, fp).Id;
                }

                var chosen = new List<MaterialLineStyle>();
                using (var tx = new Transaction(doc, "RVTuk — Material Browser"))
                {
                    tx.Start();
                    foreach (var row in changed)
                    {
                        // A duplicate is made from the material it copies, a download from nothing, then given what was edited on it.
                        var m = !row.IsNew ? (Material)doc.GetElement(new ElementId(row.Current.Id))
                            : row.FromLibrary ? (Material)doc.GetElement(Material.Create(doc, row.Current.Name))
                            : ((Material)doc.GetElement(new ElementId(row.SourceId))).Duplicate(row.Current.Name);
                        var c = row.Current;
                        var o = row.Original;
                        if (!row.IsNew && row.NameChanged) m.Name = c.Name;
                        if (!c.Cut.Foreground.SameAs(o.Cut.Foreground))
                        {
                            m.CutForegroundPatternId = Pattern(c.Cut.Foreground.PatternId);
                            if (c.Cut.Foreground.Colour != null) m.CutForegroundPatternColor = MaterialLineStyles.ToColor(c.Cut.Foreground.Colour);
                        }
                        if (!c.Cut.Background.SameAs(o.Cut.Background))
                        {
                            m.CutBackgroundPatternId = Pattern(c.Cut.Background.PatternId);
                            if (c.Cut.Background.Colour != null) m.CutBackgroundPatternColor = MaterialLineStyles.ToColor(c.Cut.Background.Colour);
                        }
                        if (!c.Surface.Foreground.SameAs(o.Surface.Foreground))
                        {
                            m.SurfaceForegroundPatternId = Pattern(c.Surface.Foreground.PatternId);
                            if (c.Surface.Foreground.Colour != null) m.SurfaceForegroundPatternColor = MaterialLineStyles.ToColor(c.Surface.Foreground.Colour);
                        }
                        if (!c.Surface.Background.SameAs(o.Surface.Background))
                        {
                            m.SurfaceBackgroundPatternId = Pattern(c.Surface.Background.PatternId);
                            if (c.Surface.Background.Colour != null) m.SurfaceBackgroundPatternColor = MaterialLineStyles.ToColor(c.Surface.Background.Colour);
                        }
                        foreach (var f in row.ChangedFields)
                        {
                            if (f.Name == ClassField) m.MaterialClass = f.Value;
                            else m.LookupParameter(f.Name)?.Set(f.Value);
                        }
                        // Only KK_Walls materials get a finish line (Daniel, 2026-12-10).
                        if (row.ShowsLine && (row.LineChanged || row.IsNew || row.NameChanged))
                        {
                            var style = MaterialLineStyles.Ensure(doc, c.LineStyleName, c.NewLineLook);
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

                if (chosen.Count > 0 && dbPath != null && canWriteDb)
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

        /// <summary>The project's keynote file as a tree, depth first; empty when none is loaded or it cannot be read.</summary>
        private static List<KeynoteInfo> Keynotes(Document doc)
        {
            var result = new List<KeynoteInfo>();
            try
            {
                var entries = KeynoteTable.GetKeynoteTable(doc)?.GetKeyBasedTreeEntries();
                if (entries == null) return result;
                var children = entries.OfType<KeynoteEntry>()
                    .GroupBy(e => e.ParentKey ?? "")
                    .ToDictionary(g => g.Key, g => g.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase).ToList());
                var keys = new HashSet<string>(children.Values.SelectMany(l => l).Select(e => e.Key));
                void Walk(string parent, int depth)
                {
                    if (!children.TryGetValue(parent, out var list)) return;
                    foreach (var e in list)
                    {
                        result.Add(new KeynoteInfo { Key = e.Key, Text = e.KeynoteText ?? "", Depth = depth });
                        if (depth < 20) Walk(e.Key, depth + 1);
                    }
                }
                // Roots: entries whose parent is not itself an entry.
                foreach (var parent in children.Keys.Where(p => !keys.Contains(p)).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                    Walk(parent, 0);
            }
            catch (Exception)
            {
                // ponytail: an unreadable keynote file just means an empty list; the field can still be typed.
            }
            return result;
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

            return new MaterialRecord
            {
                Id = m.Id.Value,
                Name = m.Name,
                Class = m.MaterialClass ?? "",
                Cut = new PatternPair
                {
                    Foreground = new PatternSlot { PatternId = m.CutForegroundPatternId.Value, Colour = MaterialLineStyles.ToRgb(m.CutForegroundPatternColor) },
                    Background = new PatternSlot { PatternId = m.CutBackgroundPatternId.Value, Colour = MaterialLineStyles.ToRgb(m.CutBackgroundPatternColor) },
                },
                Surface = new PatternPair
                {
                    Foreground = new PatternSlot { PatternId = m.SurfaceForegroundPatternId.Value, Colour = MaterialLineStyles.ToRgb(m.SurfaceForegroundPatternColor) },
                    Background = new PatternSlot { PatternId = m.SurfaceBackgroundPatternId.Value, Colour = MaterialLineStyles.ToRgb(m.SurfaceBackgroundPatternColor) },
                },
                LineStyleName = MaterialLineStyles.NameFor(m, office),
                NewLineLook = MaterialLineStyles.NewLookFor(doc, m, office),
                Fields = fields,
            };
        }
    }
}
