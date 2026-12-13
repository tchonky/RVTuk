using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.MaterialBrowser;
using RVTuk.UI.MaterialBrowser.Views;

namespace RVTuk.Revit.MaterialBrowser.Commands
{
    /// <summary>
    /// Material Legend: a tick list of the KK_ materials the model uses, then the "4-TE_1… – <class>"
    /// legends redrawn from them (see <see cref="MaterialLegend"/>), as one undo step.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class MaterialLegendCommand : IExternalCommand
    {
        private const string Title = "RVTuk – Material Legend";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (System.Windows.Application.Current == null)
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };

            var doc = commandData.Application.ActiveUIDocument.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show(Title, "The Material Legend works in a project, not a family.");
                return Result.Cancelled;
            }

            var seed = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>()
                .FirstOrDefault(v => v.ViewType == ViewType.Legend && !v.IsTemplate);
            if (seed == null)
            {
                TaskDialog.Show(Title, "Revit lets an add-in copy a legend but not create one. Make any legend once (View › Legends › Legend), then run this again.");
                return Result.Cancelled;
            }

            try
            {
                var classes = new HashSet<string>(MaterialTabs.All.Select(t => t.Class));
                var (hidden, perLegend, widthMm, squareMm, scale) = MaterialLegendSettings.Read(doc);
                var materials = UsedMaterials(doc)
                    .Select(id => doc.GetElement(id) as Material)
                    .Where(m => m != null && classes.Contains(m.MaterialClass ?? ""))
                    .Select(m => new LegendMaterial
                    {
                        Key = m!.UniqueId,
                        Class = m.MaterialClass,
                        Mark = m.LookupParameter("Mark")?.AsString() ?? "",
                        Name = m.Name,
                        Show = !hidden.Contains(m.UniqueId),
                    })
                    .ToList();

                var window = new MaterialLegendWindow(materials, perLegend, widthMm, squareMm, scale);
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
                if (window.ShowDialog() != true) return Result.Cancelled;

                // A material not used now keeps its tick for when it is used again.
                foreach (var m in materials)
                    if (m.Show) hidden.Remove(m.Key); else hidden.Add(m.Key);

                int drawn;
                using (var tx = new Transaction(doc, "RVTuk — Material Legend"))
                {
                    tx.Start();
                    MaterialLegendSettings.Save(doc, hidden, window.PerLegend, window.WidthMm, window.SquareMm, window.Scale);
                    drawn = MaterialLegend.Draw(doc, seed, materials, window.PerLegend, window.WidthMm, window.SquareMm, window.Scale);
                    tx.Commit();
                }
                TaskDialog.Show(Title, $"{materials.Count(m => m.Show)} materials drawn in {drawn} legend view(s), named \"4-TE_1WP – Walls\" and so on.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show(Title, "Nothing was changed:\n\n" + ex.GetType().Name + ": " + ex.Message);
                return Result.Failed;
            }
        }

        /// <summary>Every material an element of the model shows, painted faces included.</summary>
        private static HashSet<ElementId> UsedMaterials(Document doc)
        {
            var ids = new HashSet<ElementId>();
            foreach (var e in new FilteredElementCollector(doc).WhereElementIsNotElementType())
            {
                if (e.Category == null || e is Material) continue;
                try
                {
                    ids.UnionWith(e.GetMaterialIds(false));
                    ids.UnionWith(e.GetMaterialIds(true));
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException) { }
            }
            return ids;
        }
    }
}
