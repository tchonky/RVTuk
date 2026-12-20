using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.AssemblyCodeEditor;
using RVTuk.Core.Shared.Config;
using RVTuk.UI.AssemblyCodeEditor.ViewModels;
using RVTuk.UI.AssemblyCodeEditor.Views;

namespace RVTuk.Revit.AssemblyCodeEditor.Commands
{
    /// <summary>
    /// The Assembly Code Editor: the office assembly code file in the office Template folder on
    /// ACC, as a tree, and the codes this project's types carry that the file lacks. Who may edit is
    /// who may write to that folder (set on ACC). OK writes the file, points the project at it and
    /// reloads it, and re-points or clears the types, as one undo step.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class AssemblyCodeEditorCommand : IExternalCommand
    {
        private const string Title = "RVTuk – Assembly Code Editor";

#if REVIT2026 || REVIT2027
        private const BuiltInParameter CodeParameter = BuiltInParameter.ASSEMBLY_CODE;
#else
        private const BuiltInParameter CodeParameter = BuiltInParameter.UNIFORMAT_CODE;
#endif

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            if (System.Windows.Application.Current == null)
                new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };

            var doc = commandData.Application.ActiveUIDocument.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show(Title, "The Assembly Code Editor works in a project, not a family.");
                return Result.Cancelled;
            }

            var folder = AssemblyCodeFile.Folder;
            if (!Directory.Exists(folder))
            {
                TaskDialog.Show(Title, "The office assembly code folder isn't on this PC:\n\n" + folder +
                    "\n\nInstall Autodesk Desktop Connector, sign in with your office account, wait for the KKarc " +
                    "project to appear, then open the Assembly Code Editor again.");
                return Result.Cancelled;
            }

            var path = Path.Combine(folder, AssemblyCodeFile.FileName);
            bool canWrite = LibraryCache.CanWrite(path);
            string? note = null;
            try
            {
                if (!File.Exists(path))
                {
                    if (!canWrite)
                    {
                        TaskDialog.Show(Title, "There is no assembly code file yet, and you can't write to\n\n" + folder +
                            "\n\nso it can't be made. Ask whoever keeps the codes to open the Assembly Code Editor once.");
                        return Result.Cancelled;
                    }
                    AssemblyCodeFile.CreateEmpty(path);
                    note = $"There was no assembly code file in the Template folder, so an empty {AssemblyCodeFile.FileName} was made there. Start with a heading.";
                }
                var file = AssemblyCodeFile.Read(path);

                var table = AssemblyCodeTable.GetAssemblyCodeTable(doc);
                var projectFile = ProjectCodePath(table);
                bool sameFile = projectFile != null && SamePath(projectFile, path);
                var notes = new List<string>();
                if (!canWrite) notes.Add("Read only: you can't write to the Template folder, so the assembly code file can't be changed here. You can still fix this project's types on Not in the file.");
                if (note != null) notes.Add(note);
                if (!sameFile) notes.Add("This project doesn't use the office assembly codes yet." +
                    (projectFile == null ? "" : " It uses:\n" + projectFile) + "\nPress OK to switch it to the office file.");

                var carriers = Carriers(doc);
                var usage = carriers.GroupBy(c => c.Value).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

                var vm = new AssemblyCodeEditorViewModel(file.Codes, usage, canWrite, notes.Count > 0 ? string.Join("\n", notes) : null);
                var window = new AssemblyCodeEditorWindow(vm);
                new System.Windows.Interop.WindowInteropHelper(window) { Owner = commandData.Application.MainWindowHandle };
                if (window.ShowDialog() != true) return Result.Cancelled;

                var toWrite = vm.FileToWrite;
                var repoint = vm.Repoint;
                if (toWrite != null && canWrite)
                {
                    file.Codes.Clear();
                    file.Codes.AddRange(toWrite);
                    file.Write(path);
                }

                int skipped = 0;
                var results = new KeyBasedTreeEntriesLoadResults();
                using (var tx = new Transaction(doc, "RVTuk — Assembly Code Editor"))
                {
                    tx.Start();
                    // Always loaded, also when nothing changed here: that is how a project gets the
                    // codes somebody else wrote to the office file.
                    var reference = ExternalResourceReference.CreateLocalResource(doc,
                        ExternalResourceTypes.BuiltInExternalResourceTypes.AssemblyCodeTable,
                        ModelPathUtils.ConvertUserVisiblePathToModelPath(path), PathType.Absolute);
                    var status = table.LoadFrom(reference, results);
                    if (status != ExternalResourceLoadStatus.Success && status != ExternalResourceLoadStatus.ResourceAlreadyCurrent)
                    {
                        tx.RollBack();
                        TaskDialog.Show(Title, (toWrite != null && canWrite ? "The office file was saved, but " : "") +
                            "Revit could not load it, so this project was not changed:\n\n" + path + "\n\n" + status + Refused(results));
                        return Result.Failed;
                    }

                    foreach (var c in carriers)
                    {
                        if (!repoint.TryGetValue(c.Value, out var to)) continue;
                        var p = doc.GetElement(c.Id)?.get_Parameter(CodeParameter);
                        if (p == null || p.IsReadOnly || !p.Set(to)) skipped++;
                    }
                    tx.Commit();
                }
                var refused = Refused(results);
                if (refused.Length > 0)
                    TaskDialog.Show(Title, "Revit loaded the office file, but not all of it:" + refused);
                if (skipped > 0)
                    TaskDialog.Show(Title, $"{skipped} types could not be changed (read-only, or owned by somebody else) and keep their old code.");
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show(Title, "The assembly code file or the project could not be changed:\n\n" + ex.GetType().Name + ": " + ex.Message);
                return Result.Failed;
            }
        }

        /// <summary>The file the project's assembly code table reads, or null when it has none.</summary>
        private static string? ProjectCodePath(AssemblyCodeTable table)
        {
            try
            {
                // An assembly code table is an external resource, not a file link: GetExternalFileReference is null for it.
                var reference = table.GetExternalResourceReference(ExternalResourceTypes.BuiltInExternalResourceTypes.AssemblyCodeTable);
                var shown = reference?.InSessionPath;
                return string.IsNullOrWhiteSpace(shown) ? null : shown;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Compares two paths without throwing on a cloud path or one in a format .NET refuses.</summary>
        private static bool SamePath(string a, string b)
        {
            // Revit may show a Desktop Connector file by its cloud path (Autodesk Docs://…).
            if (a.Contains("://"))
                return a.Replace('\\', '/').EndsWith("/" + AssemblyCodeFile.FolderName + "/" + AssemblyCodeFile.FileName, StringComparison.OrdinalIgnoreCase);
            try { a = Path.GetFullPath(a); b = Path.GetFullPath(b); } catch (Exception) { }
            return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>What Revit could not take from the file, one a line, or "".</summary>
        private static string Refused(KeyBasedTreeEntriesLoadResults results)
        {
            var lines = results.GetFileReadErrors().Concat(results.GetFileSyntaxErrors())
                .Concat(results.GetKeyBasedTreeEntryErrors().Select(e => e.GetEntry().Key + ": " + e.ErrorType)).ToList();
            return string.Concat(lines.Take(15).Select(l => "\n• " + l)) + (lines.Count > 15 ? $"\n… and {lines.Count - 15} more" : "");
        }

        /// <summary>Every type carrying an assembly code, with its code.</summary>
        private static List<(ElementId Id, string Value)> Carriers(Document doc) =>
            new FilteredElementCollector(doc)
                .WhereElementIsElementType()
                .Select(e => (e.Id, Value: e.get_Parameter(CodeParameter)?.AsString() ?? ""))
                .Where(c => c.Value.Length > 0)
                .ToList();
    }
}
