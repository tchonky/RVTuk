using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RVTuk.Core.MaterialBrowser;

namespace RVTuk.UI.MaterialBrowser.Views
{
    /// <summary>
    /// What the material legend shows: a tick per material used in the model, by class (Ctrl or Shift
    /// selects several, then Tick, Untick or Space switch them together), each class's title, and the
    /// legends' sizes. Ticks go to the materials passed in and the rest to the settings, both only on Update.
    /// </summary>
    public sealed class MaterialLegendWindow : Window
    {
        private readonly ListBox list = new ListBox { SelectionMode = SelectionMode.Extended };
        private readonly Dictionary<ListBoxItem, (LegendMaterial Material, CheckBox Box)> rows = new Dictionary<ListBoxItem, (LegendMaterial, CheckBox)>();

        public MaterialLegendWindow(IReadOnlyList<LegendMaterial> materials, LegendSettings settings)
        {
            PickerParts.Theme(this, "RVTuk – Material Legend", 520, 720);

            var numbers = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            var perLegend = Number(numbers, "Blocks per legend", settings.PerLegend);
            var width = Number(numbers, "Block width (mm)", settings.WidthMm);
            var square = Number(numbers, "Square (mm)", settings.SquareMm);
            var scale = Number(numbers, "Scale 1:", settings.Scale);

            var titles = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            titles.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titles.ColumnDefinitions.Add(new ColumnDefinition());
            var titleBoxes = new List<TextBox>();
            for (int i = 0; i < MaterialTabs.All.Count; i++)
            {
                titles.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new TextBlock { Text = "Title – " + MaterialTabs.All[i].Title, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 8, 2) };
                var box = new TextBox { Text = settings.Titles[i], FlowDirection = FlowDirection.RightToLeft, Margin = new Thickness(0, 2, 0, 2) };
                Grid.SetRow(label, i);
                Grid.SetRow(box, i);
                Grid.SetColumn(box, 1);
                titles.Children.Add(label);
                titles.Children.Add(box);
                titleBoxes.Add(box);
            }

            foreach (var (title, cls) in MaterialTabs.All)
            {
                var mine = materials.Where(m => m.Class == cls)
                    .OrderBy(m => m.Mark, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
                if (mine.Count == 0) continue;
                list.Items.Add(new ListBoxItem
                {
                    Content = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold },
                    IsEnabled = false, Focusable = false, Margin = new Thickness(0, 6, 0, 0),
                });
                foreach (var m in mine)
                {
                    var box = new CheckBox { IsChecked = m.Show, Focusable = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 6, 0) };
                    box.Click += (_, __) => m.Show = box.IsChecked == true;
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    row.Children.Add(box);
                    row.Children.Add(new TextBlock { Text = m.Mark.Length > 0 ? m.Mark + " - " + m.Name : m.Name });
                    var item = new ListBoxItem { Content = row };
                    rows[item] = (m, box);
                    // A click on the box of a selected row sets every selected row to that box's new state, and keeps the selection.
                    box.PreviewMouseLeftButtonDown += (_, e) =>
                    {
                        if (!item.IsSelected || list.SelectedItems.Count < 2) return;
                        SetSelected(box.IsChecked != true);
                        e.Handled = true;
                    };
                    list.Items.Add(item);
                }
            }
            if (rows.Count == 0)
                list.Items.Add(new ListBoxItem { Content = "No material of a KK_ class is used in this model.", IsEnabled = false });
            // Space switches the selected rows together: all ticked if the first was not, else all unticked.
            // Preview: the ListBox takes Space for selection before KeyDown would see it.
            list.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Space) return;
                var selected = Selected().ToList();
                if (selected.Count > 0) SetSelected(selected[0].Box.IsChecked != true);
                e.Handled = true;
            };

            var selection = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var tick = new Button { Content = "Tick selected", MinWidth = 100, Margin = new Thickness(0, 0, 6, 0) };
            tick.Click += (_, __) => SetSelected(true);
            var untick = new Button { Content = "Untick selected", MinWidth = 100 };
            untick.Click += (_, __) => SetSelected(false);
            selection.Children.Add(tick);
            selection.Children.Add(untick);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var update = new Button { Content = "Update legends", IsDefault = true, MinWidth = 110, Margin = new Thickness(0, 0, 6, 0) };
            update.Click += (_, __) =>
            {
                settings.PerLegend = Read(perLegend, settings.PerLegend, 1, 100);
                settings.WidthMm = Read(width, settings.WidthMm, 60, 400);
                settings.SquareMm = Read(square, settings.SquareMm, 5, 80);
                settings.Scale = Read(scale, settings.Scale, 1, 500);
                settings.Titles = titleBoxes.Select(b => b.Text.Trim()).ToList();
                DialogResult = true;
            };
            buttons.Children.Add(update);
            buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 70 });

            var top = new StackPanel();
            top.Children.Add(numbers);
            top.Children.Add(titles);
            var bottom = new StackPanel();
            bottom.Children.Add(selection);
            bottom.Children.Add(buttons);

            var root = new DockPanel { Margin = new Thickness(12) };
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(top);
            root.Children.Add(bottom);
            root.Children.Add(list);
            Content = root;
        }

        private IEnumerable<(LegendMaterial Material, CheckBox Box)> Selected() =>
            list.SelectedItems.OfType<ListBoxItem>().Where(rows.ContainsKey).Select(i => rows[i]);

        private void SetSelected(bool show)
        {
            foreach (var (m, box) in Selected())
            {
                m.Show = show;
                box.IsChecked = show;
            }
        }

        private static TextBox Number(Panel into, string label, int value)
        {
            into.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            var box = new TextBox { Text = value.ToString(), Width = 50, Margin = new Thickness(0, 0, 16, 4) };
            into.Children.Add(box);
            return box;
        }

        private static int Read(TextBox box, int fallback, int min, int max) =>
            int.TryParse(box.Text, out var v) ? Math.Max(min, Math.Min(max, v)) : fallback;
    }
}
