using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using RVTuk.Core.DetailSheets;
using RVTuk.UI.DetailSheets.ViewModels;

namespace RVTuk.UI.DetailSheets.Views
{
    public partial class DetailSheetsWindow : Window
    {
        private readonly DetailSheetsViewModel _vm;

        /// <param name="selected">The types of what was selected in Revit: their rows open and are selected.</param>
        public DetailSheetsWindow(DetailSheetsViewModel vm, ICollection<long> selected)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
            // A rebuild while a text is in edit would lose it, or throw in the grid's view.
            vm.Refreshing += () => Grid.CommitEdit(DataGridEditingUnit.Row, true);
            NoteBox.Visibility = string.IsNullOrEmpty(vm.Note) ? Visibility.Collapsed : Visibility.Visible;

            // One column per field: its Hebrew label over the English, the texts right to left.
            foreach (var f in DetailField.All)
            {
                var header = new StackPanel();
                header.Children.Add(new TextBlock { Text = f.Hebrew, FlowDirection = FlowDirection.RightToLeft, FontSize = 12 });
                header.Children.Add(new TextBlock { Text = f.English });
                var element = new Style(typeof(TextBlock));
                element.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                element.Setters.Add(new Setter(TextBlock.FlowDirectionProperty, FlowDirection.RightToLeft));
                element.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
                var editing = new Style(typeof(TextBox));
                editing.Setters.Add(new Setter(TextBox.TextWrappingProperty, TextWrapping.Wrap));
                editing.Setters.Add(new Setter(TextBox.AcceptsReturnProperty, false));
                editing.Setters.Add(new Setter(FlowDirectionProperty, FlowDirection.RightToLeft));
                Grid.Columns.Add(new DataGridTextColumn
                {
                    Header = header,
                    Width = f.Id == "desc" || f.Id == "details" ? 240 : 150,
                    Binding = new Binding("[" + f.Id + "]") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus },
                    ElementStyle = element,
                    EditingElementStyle = editing,
                });
            }

            Loaded += (_, __) =>
            {
                var rows = vm.Reveal(selected);
                if (rows.Count == 0) return;
                foreach (var r in rows) Grid.SelectedItems.Add(r);
                Grid.ScrollIntoView(rows[0]);
            };
        }

        private DetailRow? Current => Grid.CurrentItem as DetailRow ?? Grid.SelectedItem as DetailRow;
        private List<DetailRow> Picked => Grid.SelectedItems.OfType<DetailRow>().ToList();

        private void Filter_Checked(object sender, RoutedEventArgs e)
        {
            if (_vm != null && sender is RadioButton { Tag: string f }) _vm.Filter = f;
        }

        /// <summary>Only an item or series row takes text; the rest are read-only.</summary>
        private void Grid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        {
            if (e.Row.Item is not DetailRow { IsEditable: true }) e.Cancel = true;
        }

        /// <summary>A click on a heading, or on a series' arrow, folds or unfolds it.</summary>
        private void Grid_MouseUp(object sender, MouseButtonEventArgs e)
        {
            var cell = FindParent<DataGridCell>(e.OriginalSource as DependencyObject);
            if (cell == null || cell.Column.DisplayIndex != 0 || cell.DataContext is not DetailRow r || r.Fold.Length == 0) return;
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            // A series folds by its arrow alone, so a click that selects it doesn't also fold it.
            if (r.Kind == DetailRowKind.Key && (e.OriginalSource as TextBlock)?.Text != r.Fold) return;
            _vm.Toggle(r);
            e.Handled = true;
        }

        private static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
        {
            while (d != null && d is not T) d = d is System.Windows.Media.Visual || d is System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        private DetailType? ModelTarget()
        {
            var r = Current;
            if (r?.Type != null) return r.Type;
            if (r?.Key is { IsSeries: false } k && DetailRules.Members(_vm.Project, k) is { Count: 1 } m) return m[0];
            return null;
        }

        private void Grid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var t = ModelTarget();
            ModelItem.Header = t != null && DetailRules.IsModel(t.Model) ? "Change Model…" : "Give Model…";
            ModelItem.IsEnabled = t != null;
            SeriesItem.IsEnabled = Picked.Any(r => r.Key != null);
        }

        private void Model_Click(object sender, RoutedEventArgs e)
        {
            if (ModelTarget() is not { } t) return;
            var m = ModelDialog.Ask(this, t, _vm);
            if (m != null) _vm.SetModel(t, m);
        }

        private void Series_Click(object sender, RoutedEventArgs e)
        {
            var (all, problem) = _vm.SeriesOf(Picked.Where(r => r.Key != null).Select(r => r.Key!).Distinct().ToList());
            if (problem != null) { MessageBox.Show(this, problem, Title, MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var from = SeriesDialog.Ask(this, all);
            if (from != null) _vm.MakeSeries(from, all);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            Grid.CommitEdit(DataGridEditingUnit.Row, true);
            DialogResult = true;
        }
    }
}
