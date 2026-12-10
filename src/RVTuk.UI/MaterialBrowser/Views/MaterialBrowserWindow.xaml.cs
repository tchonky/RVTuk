using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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

        private void Row_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement el && el.DataContext is MaterialRowViewModel row) _vm.Selected = row;
        }

        private void Swatch_Click(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is FrameworkElement el) || !(el.DataContext is MaterialRowViewModel row)) return;
            switch (el.Tag as string)
            {
                case "cut":
                    var cut = new PatternPickerWindow("Cut — " + row.Name, _vm.FillPatterns, row.Current.Cut, isCut: true) { Owner = this };
                    if (cut.ShowDialog() == true) row.SetCut(cut.Result);
                    break;
                case "face":
                    var face = new PatternPickerWindow("Face — " + row.Name, _vm.FillPatterns, row.Current.Surface, isCut: false) { Owner = this };
                    if (face.ShowDialog() == true) row.SetSurface(face.Result);
                    break;
                case "line":
                    PickLine(row);
                    break;
            }
        }

        private void PickLine(MaterialRowViewModel row)
        {
            if (!_vm.CanChooseLineStyles)
            {
                MessageBox.Show(this, _vm.Note ?? "The library database cannot be written here.",
                    "Material Browser", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var items = _vm.LineStyles
                .Select(s => ((object)s.Name, s.Name, (Func<UIElement>)(() => LineItem(s.Name, _vm.LinePatternOf(s), s.Look.Colour))))
                .ToList();
            if (!_vm.LineStyles.Any(s => string.Equals(s.Name, row.Current.LineStyleName, StringComparison.OrdinalIgnoreCase)))
                items.Add((row.Current.LineStyleName, row.Current.LineStyleName,
                    () => LineItem(row.Current.LineStyleName + "  (made on OK)", row.LinePattern, row.LineColour)));
            items.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Item2, b.Item2));
            var picker = new SearchListWindow("Finish line — " + row.Name, items, row.Current.LineStyleName) { Owner = this };
            if (picker.ShowDialog() == true && picker.Selected is string name) row.SetLineStyle(name);
        }

        private static UIElement LineItem(string name, LinePatternInfo? pattern, Rgb? colour)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(new LineSample { Width = 90, Height = 14, Pattern = pattern, Colour = colour, Margin = new Thickness(0, 3, 8, 3) });
            panel.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            return panel;
        }

        private void Keynote_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement el) || !(el.DataContext is FieldCellViewModel cell)) return;
            if (_vm.Keynotes.Count == 0)
            {
                MessageBox.Show(this, "This project has no keynote file loaded.", "Material Browser",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var items = _vm.Keynotes.Select(k => ((object)k.Key, k.Key + " " + k.Text, (Func<UIElement>)(() => new TextBlock
            {
                Text = k.Key + "   " + k.Text,
                Margin = new Thickness(k.Depth * 16, 1, 0, 1),
                FontWeight = k.Depth == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
            }))).ToList();
            var picker = new SearchListWindow("Keynote — " + cell.Row.Name, items, cell.Value, width: 560) { Owner = this };
            if (picker.ShowDialog() == true && picker.Selected is string key) cell.Value = key;
        }

        private void Duplicate_Click(object sender, RoutedEventArgs e)
        {
            var source = _vm.Selected;
            if (source == null) return;
            var ask = new NameWindow("Duplicate material", "Name of the copy of " + source.Name + ":",
                _vm.SuggestCopyName(source.Name),
                n => n.Length == 0 ? "Type a name." : _vm.NameTaken(n) ? "A material of that name exists." : null) { Owner = this };
            if (ask.ShowDialog() == true) _vm.Duplicate(ask.Name);
        }
    }
}
