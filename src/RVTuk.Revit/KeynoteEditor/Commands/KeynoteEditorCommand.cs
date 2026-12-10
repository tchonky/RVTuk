using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.KeynoteEditor;
using RVTuk.Core.Shared.Config;
using RVTuk.UI.KeynoteEditor.ViewModels;
using RVTuk.UI.KeynoteEditor.Views;

namespace RVTuk.Revit.KeynoteEditor.Commands
{
    /// <summary>
    /// The Keynote Editor: the office keynote file in the library's .Template folder on ACC, as a
    /// tree, and the keys this project's elements carry that the file lacks. Who may edit is who may
    /// write to that folder (set on ACC). OK writes the file, points the project at it and reloads
    /// it, and re-points or clears the elements, as one undo step.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class KeynoteEditorCommand : IExternalCommand
    {
        private const string Title = "RVTuk – Keynote Editor";

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (System.Windows.Application.Current == null)
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };

            var doc = commandData.Application.ActiveUIDocument.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show(Title, "The Keynote Editor works in a project, not a family.");
                return Result.Cancelled;
            }

            var folder = KeynoteFile.FolderFor(ConfigManager.LoadConfig().LibraryFolderPath)
                         ?? KeynoteFile.FolderFor(AppConfig.DefaultLibraryFolderPath)!;
            if (!Directory.Exists(folder))
            {
                TaskDialog.Show(Title, "The office keynote folder isn't on this PC:\n\n" + folder +
                    "\n\nInstall Autodesk Desktop Connector, sign in with your office account, wait for the KKarc " +
                    "project to appear, then open the Keynote Editor again.");
                return Result.Cancelled;
            }

            var path = Path.Combine(folder, KeynoteFile.FileName);
            bool canWrite = LibraryCache.CanWrite(path);
            string? note = null;
            try
            {
                if (!File.Exists(path))
                {
                    if (!canWrite)
                    {
                        TaskDialog.Show(Title, "There is no keynote file yet, and you can't write to\n\n" + folder +
                            "\n\nso it can't be made. Ask whoever keeps the keynotes to open the Keynote Editor once.");
                        return Result.Cancelled;
                    }
                    KeynoteFile.CreateEmpty(path);
                    note = $"There was no keynote file in .Template, so an empty {KeynoteFile.FileName} was made there. Start with a heading.";
                }
                var file = KeynoteFile.Read(path);

                var table = KeynoteTable.GetKeynoteTable(doc);
                var projectFile = ProjectKeynotePath(table);
                bool sameFile = projectFile != null && SamePath(projectFile, path);
                var notes = new List<string>();
                if (!canWrite) notes.Add("Read only: you can't write to the .Template folder, so the keynote file can't be changed here. You can still fix this project's elements on Not in the file.");
                if (note != null) notes.Add(note);
                if (!sameFile) notes.Add(projectFile == null
                    ? "This project has no keynote file set (Manage → Additional Settings → Keynoting). OK sets it to the office file."
                    : "This project's keynote file (Manage → Additional Settings → Keynoting) is\n" + projectFile +
                      (FileExists(projectFile) ? "" : "\nwhich doesn't exist") + ".\nOK sets it to the office file.");

                var carriers = Carriers(doc);
                var usage = carriers.GroupBy(c => c.Value).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

                var vm = new KeynoteEditorViewModel(file.Keynotes, usage, canWrite, notes.Count > 0 ? string.Join("\n", notes) : null);
                var window = new KeynoteEditorWindow(vm);
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
                if (window.ShowDialog() != true) return Result.Cancelled;

                var toWrite = vm.FileToWrite;
                var repoint = vm.Repoint;
                if (toWrite != null && canWrite)
                {
                    file.Keynotes.Clear();
                    file.Keynotes.AddRange(toWrite);
                    file.Write(path);
                }
                if (toWrite == null && repoint.Count == 0 && sameFile) return Result.Succeeded;

                int skipped = 0;
                using (var tx = new Transaction(doc, "RVTuk — Keynote Editor"))
                {
                    tx.Start();
                    // Point the project at the office file; loading it reloads it too.
                    var reference = ExternalResourceReference.CreateLocalResource(doc,
                        ExternalResourceTypes.BuiltInExternalResourceTypes.KeynoteTable,
                        ModelPathUtils.ConvertUserVisiblePathToModelPath(path), PathType.Absolute);
                    table.LoadFrom(reference, new KeyBasedTreeEntriesLoadResults());

                    foreach (var c in carriers)
                    {
                        if (!repoint.TryGetValue(c.Value, out var to)) continue;
                        var p = doc.GetElement(c.Id)?.get_Parameter(BuiltInParameter.KEYNOTE_PARAM);
                        if (p == null || p.IsReadOnly || !p.Set(to)) skipped++;
                    }
                    tx.Commit();
                }
                if (skipped > 0)
                    TaskDialog.Show(Title, $"{skipped} elements could not be changed (read-only, in a group, or owned by somebody else) and keep their old keynote.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show(Title, "The keynote file or the project could not be changed:\n\n" + ex.GetType().Name + ": " + ex.Message);
                return Result.Failed;
            }
        }

        /// <summary>The file the project's keynote table reads, or null when it has none.</summary>
        private static string? ProjectKeynotePath(KeynoteTable table)
        {
            try
            {
                // A keynote table is an external resource, not a file link: GetExternalFileReference is null for it.
                var reference = table.GetExternalResourceReference(ExternalResourceTypes.BuiltInExternalResourceTypes.KeynoteTable);
                var shown = reference?.InSessionPath;
                return string.IsNullOrWhiteSpace(shown) ? null : shown;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Compares two paths without throwing on a cloud path or one in a format .NET refuses.</summary>
        private static bool SamePath(string a, string b)
        {
            try { a = Path.GetFullPath(a); b = Path.GetFullPath(b); } catch (Exception) { }
            return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        private static bool FileExists(string path)
        {
            try { return File.Exists(path); } catch (Exception) { return false; }
        }

        /// <summary>Every element, type and material carrying a keynote, with its key.</summary>
        private static List<(ElementId Id, string Value)> Carriers(Document doc)
        {
            var rule = ParameterFilterRuleFactory.CreateHasValueParameterRule(new ElementId(BuiltInParameter.KEYNOTE_PARAM));
            return new FilteredElementCollector(doc)
                .WherePasses(new LogicalOrFilter(new ElementIsElementTypeFilter(false), new ElementIsElementTypeFilter(true)))
                .WherePasses(new ElementParameterFilter(rule))
                .Select(e => (e.Id, Value: e.get_Parameter(BuiltInParameter.KEYNOTE_PARAM)?.AsString() ?? ""))
                .Where(c => c.Value.Length > 0)
                .ToList();
        }
    }
}
