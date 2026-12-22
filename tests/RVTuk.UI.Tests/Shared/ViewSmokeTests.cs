using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RVTuk.Core.DwgExporter;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Core.AssemblyCodeEditor;
using RVTuk.Core.DetailSheets;
using RVTuk.UI.DetailSheets.ViewModels;
using RVTuk.UI.DetailSheets.Views;
using RVTuk.Core.OfficeStandards;
using RVTuk.UI.OfficeStandards.ViewModels;
using RVTuk.UI.OfficeStandards.Views;
using RVTuk.UI.AssemblyCodeEditor.Views;
using RVTuk.UI.AssemblyCodeEditor.ViewModels;
using RVTuk.UI.MaterialBrowser.Views;
using RVTuk.UI.MaterialBrowser.ViewModels;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.FamilyBrowser.Models;
using RVTuk.Core.Shared.Config;
using RVTuk.UI.DwgExporter.ViewModels;
using RVTuk.UI.DwgExporter.Views;
using RVTuk.UI.FamilyBrowser.ViewModels;
using RVTuk.UI.FamilyBrowser.Views;
using RVTuk.UI.RishuiZamin.ViewModels;
using RVTuk.UI.RishuiZamin.Views;
using RVTuk.UI.Shared.Themes;
using Xunit;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.UI.Tests.Shared
{
    // Every view must construct and merge the theme through DarkThemeDictionary, so it keeps
    // working when phase 3 compiles the views into assemblies with other names.
    public class ViewSmokeTests
    {
        [Fact]
        public void EveryView_ConstructsWithTheDarkTheme() => Sta.Run(() =>
        {
            var views = typeof(DarkThemeDictionary).Assembly.GetTypes()
                .Where(t => !t.IsAbstract && (typeof(Window).IsAssignableFrom(t) || typeof(UserControl).IsAssignableFrom(t)))
                .ToList();
            // 10 since the Topo Tools pane gave way to the ribbon edit session; 11 with the Area
            // Calc usage picker; 12 with the Area Calc table; 13 with the Family Browser's
            // request window; 18 with the Material Browser and Keynote Editor windows; 19 with the Material Legend window (the count
            // was not raised when they came, so this failed on master from December 2026); 20 with Office Standards;
            // 21 with the Detail Sheets window.
            Assert.Equal(21, views.Count);

            var folder = Path.Combine(Path.GetTempPath(), "rvtuk_smoke_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var db = Path.Combine(folder, "editor.db");
            long id;
            using (var index = new IndexRepository(db))
                id = index.InsertFamily("Doors/A.rfa", "A.rfa");
            var repo = new BrowserRepository(db);
            var built = new List<FrameworkElement>();
            try
            {
                var special = new Dictionary<Type, Func<FrameworkElement>>
                {
                    [typeof(DwgExportWindow)] = () => new DwgExportWindow(new DwgExportViewModel(
                        new PdfSetupItem[0], new string[0], new SheetSetItem[0], "", new ModelSetupInventory[0], "",
                        null!, null!, null!)),
                    [typeof(RishuiZaminWindow)] = () => new RishuiZaminWindow(new RishuiZaminViewModel(null!, null!, null!)),
                    [typeof(ImageCropWindow)] = () => new ImageCropWindow(
                        BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4)),
                    [typeof(FamilyBrowserWindow)] = () => new FamilyBrowserWindow(
                        new AppConfig { LibraryFolderPath = Path.Combine(folder, "Families") }, null!, null!, null!, null!, null!, null!, null!, null!),
                    [typeof(MaterialBrowserWindow)] = () => new MaterialBrowserWindow(new MaterialBrowserViewModel(
                        new MaterialRecord[0], new FillPatternInfo[0], new LinePatternInfo[0], new LineStyleInfo[0], null, false, null)),
                    [typeof(MaterialLegendWindow)] = () => new MaterialLegendWindow(new LegendMaterial[0], new LegendSettings()),
                    [typeof(PatternPickerWindow)] = () => new PatternPickerWindow("t", new FillPatternInfo[0], new PatternPair(), false),
                    [typeof(SearchListWindow)] = () => new SearchListWindow("t", new (object, string, Func<UIElement>)[0], null),
                    [typeof(NameWindow)] = () => new NameWindow("t", "p", "", _ => null),
                    [typeof(AssemblyCodeEditorWindow)] = () => new AssemblyCodeEditorWindow(new AssemblyCodeEditorViewModel(
                        new AssemblyCode[0], new Dictionary<string, int>(), false, null)),
                    [typeof(DetailSheetsWindow)] = () => new DetailSheetsWindow(new DetailSheetsViewModel(
                        new DetailProject(), new Dictionary<string, (string, string)>(), null), new long[0]),
                    [typeof(RequestWindow)] = () => new RequestWindow(new RequestDialogInput { IsFix = true, FamilyName = "A" }),
                    // One project-only line pattern, so a row and the detail are drawn too.
                    [typeof(OfficeStandardsWindow)] = () => new OfficeStandardsWindow(new OfficeStandardsViewModel("t",
                        new Dictionary<string, List<ProjectType>>
                        {
                            [StandardKind.LinePatternKey] = new List<ProjectType>
                            {
                                new ProjectType
                                {
                                    Id = 1, Uses = 1,
                                    Type = new StandardType
                                    {
                                        Kind = StandardKind.LinePatternKey, Name = "Dash",
                                        Fields = { new StandardField { Name = "Segments", Value = "Dash 3, Space 1.5" } },
                                    },
                                },
                            },
                        },
                        new StandardsLibrary(null, null, false, "u"), null)),
                    [typeof(InstructionsEditorWindow)] = () => new InstructionsEditorWindow(
                        new FamilyBrowserItemViewModel(new FamilyBrowserItem { Id = id, FileName = "A.rfa" }),
                        Path.Combine(folder, "A.rfa"), repo),
                };

                var failures = new List<string>();
                foreach (var type in views)
                {
                    FrameworkElement view;
                    try
                    {
                        if (special.TryGetValue(type, out var make)) view = make();
                        else if (type.GetConstructor(Type.EmptyTypes) != null) view = (FrameworkElement)Activator.CreateInstance(type)!;
                        else { failures.Add($"{type.Name}: no way to construct it"); continue; }
                    }
                    catch (Exception ex)
                    {
                        failures.Add($"{type.Name}: construction threw {ex.GetBaseException().GetType().Name}: {ex.GetBaseException().Message}");
                        continue;
                    }
                    built.Add(view);
                    if (!view.Resources.MergedDictionaries.OfType<DarkThemeDictionary>().Any())
                        failures.Add($"{type.Name}: does not merge DarkThemeDictionary");
                    else if (((SolidColorBrush)view.FindResource("Brush.Bg")).Color != Color.FromRgb(0x2B, 0x2B, 0x2B))
                        failures.Add($"{type.Name}: Brush.Bg is not the dark theme's");
                }
                Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
            }
            finally
            {
                // Never Show() or Close() a view: closing an unshown InstructionsEditorWindow
                // asks about unsaved changes in a message box, and the test hangs.
                foreach (var fb in built.OfType<FamilyBrowserWindow>()) fb.ViewModel?.Dispose();
                repo.Dispose();
                try { Directory.Delete(folder, true); } catch { /* best effort */ }
            }
        });
    }
}
