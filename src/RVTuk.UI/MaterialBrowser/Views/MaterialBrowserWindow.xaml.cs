using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using RVTuk.Core.MaterialBrowser;
using RVTuk.UI.MaterialBrowser.ViewModels;

namespace RVTuk.UI.MaterialBrowser.Views
{
    public partial class MaterialBrowserWindow : Window
    {
        private readonly MaterialBrowserViewModel _vm;

        public MaterialBrowserWindow(MaterialBrowserViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
        }

        private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void Swatch_Click(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is FrameworkElement el) || !(el.DataContext is MaterialRowViewModel row)) return;
            switch (el.Tag as string)
            {
                case "cut":
                    // Revit takes only drafting patterns for a cut.
                    if (Pick("Cut pattern — " + row.Name, Patterns(p => p.IsDrafting), row.Current.Cut, out var cut))
                        row.SetCut(cut.PatternId, cut.Colour);
                    break;
                case "face":
                    if (Pick("Surface pattern — " + row.Name, Patterns(p => true), row.Current.Surface, out var face))
                        row.SetSurface(face.PatternId, face.Colour);
                    break;
                case "line":
                    if (!_vm.CanChooseLineStyles)
                    {
                        MessageBox.Show(this, _vm.Note ?? "The library database cannot be written here.",
                            "Material Browser", MessageBoxButton.OK, MessageBoxImage.Information);
                        break;
                    }
                    var names = _vm.LineStyles.Select(s => s.Name).ToList();
                    if (!names.Contains(row.Current.LineStyleName, StringComparer.OrdinalIgnoreCase))
                        names.Add(row.Current.LineStyleName);
                    names.Sort(StringComparer.CurrentCultureIgnoreCase);
                    var picker = new PatternPickerWindow("Line style — " + row.Name,
                        names.Select((n, i) => ((long)i, n)), names.FindIndex(n => n == row.Current.LineStyleName),
                        null, withColour: false) { Owner = this };
                    if (picker.ShowDialog() == true && picker.SelectedId >= 0)
                        row.SetLineStyle(names[(int)picker.SelectedId]);
                    break;
            }
        }

        private IEnumerable<(long, string)> Patterns(Func<FillPatternInfo, bool> which) =>
            new[] { (-1L, "<none>") }.Concat(_vm.FillPatterns.Where(which)
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => (p.Id, p.Name)));

        private bool Pick(string title, IEnumerable<(long, string)> patterns, PatternSlot slot, out PatternSlot picked)
        {
            var picker = new PatternPickerWindow(title, patterns, slot.PatternId, slot.Colour, withColour: true) { Owner = this };
            bool ok = picker.ShowDialog() == true;
            picked = ok ? new PatternSlot { PatternId = picker.SelectedId, Colour = picker.Colour } : slot;
            return ok;
        }
    }
}
