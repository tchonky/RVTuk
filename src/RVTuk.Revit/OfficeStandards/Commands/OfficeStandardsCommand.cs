using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.OfficeStandards;
using RVTuk.Core.Shared.Config;
using RVTuk.Revit.Shared;
using RVTuk.UI.OfficeStandards.ViewModels;
using RVTuk.UI.OfficeStandards.Views;

namespace RVTuk.Revit.OfficeStandards.Commands
{
    /// <summary>
    /// Office Standards: the project's line patterns, fill patterns, line styles and filled region
    /// types beside the office library's, in the office standards file. A modal window like the
    /// Material Browser: Sync and Get wait for OK, then go in as one transaction; the library's
    /// maintainer changes the library at once.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class OfficeStandardsCommand : IExternalCommand
    {
        private const string Title = "RVTuk – Office Standards";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            // Revit never creates a WPF Application; make one we own (never auto-shutdown).
            if (System.Windows.Application.Current == null)
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };

            var doc = commandData.Application.ActiveUIDocument.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show(Title, "Office Standards works in a project, not a family.");
                return Result.Cancelled;
            }

            try
            {
                var dbPath = MaterialLineStyles.DatabasePath();
                var root = ConfigManager.LoadConfig().LibraryFolderPath;
                var library = new StandardsLibrary(dbPath, string.IsNullOrWhiteSpace(root) ? null : root,
                    dbPath != null && LibraryCache.CanWrite(dbPath), Environment.UserName);
                var project = new ProjectStandards(doc);
                var vm = new OfficeStandardsViewModel(doc.Title, project.ReadAll(), library, t => project.Try(t, library));
                var window = new OfficeStandardsWindow(vm);
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
                if (window.ShowDialog() != true) return Result.Cancelled;

                var pending = vm.Pending;
                if (pending.Count == 0) return Result.Succeeded;
                using (var tx = new Transaction(doc, "RVTuk — Office Standards"))
                {
                    tx.Start();
                    var skipped = project.Apply(pending, library);
                    if (tx.Commit() != TransactionStatus.Committed)
                    {
                        TaskDialog.Show(Title, "Revit undid it all, so nothing was changed. In a shared model somebody may be "
                                               + "editing one of these types: sync with central and try again.");
                        return Result.Cancelled;
                    }
                    if (skipped.Count > 0)
                        TaskDialog.Show(Title, (skipped.Count == pending.Count ? "Nothing went in:" : "The rest went in. These were left out:")
                                               + "\n\n" + string.Join("\n", skipped));
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show(Title, "Nothing was changed:\n\n" + ex.GetType().Name + ": " + ex.Message);
                return Result.Failed;
            }
        }
    }
}
