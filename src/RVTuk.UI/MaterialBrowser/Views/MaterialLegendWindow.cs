using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using RVTuk.Core.MaterialBrowser;

namespace RVTuk.UI.MaterialBrowser.Views
{
    /// <summary>
    /// What the material legend shows: a tick per material used in the model, by class, and the size
    /// of its legends. Ticks are written back to the materials passed in; read them only after OK.
    /// </summary>
    public sealed class MaterialLegendWindow : Window
    {
        private readonly TextBox perLegendBox;
        private readonly TextBox widthBox;
        private readonly TextBox squareBox;
        private readonly TextBox scaleBox;

        public int PerLegend { get; private set; }
        public int WidthMm { get; private set; }
        public int SquareMm { get; private set; }
        /// <summary>The legend view's scale, 1:Scale. Sizes above are on the sheet; patterns drawn to real size show more of themselves at a larger scale.</summary>
        public int Scale { get; private set; }

        public MaterialLegendWindow(IReadOnlyList<LegendMaterial> materials, int perLegend, int widthMm, int squareMm, int scale)
        {
            PickerParts.Theme(this, "RVTuk – Material Legend", 440, 620);
            PerLegend = perLegend;
            WidthMm = widthMm;
            SquareMm = squareMm;
            Scale = scale;

            var settings = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            perLegendBox = Number(settings, "Blocks per legend", perLegend);
            widthBox = Number(settings, "Block width (mm)", widthMm);
            squareBox = Number(settings, "Square (mm)", squareMm);
            scaleBox = Number(settings, "Scale 1:", scale);

            var list = new StackPanel();
            foreach (var (title, cls) in MaterialTabs.All)
            {
                var mine = materials.Where(m => m.Class == cls)
                    .OrderBy(m => m.Mark, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
                if (mine.Count == 0) continue;
                list.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
                foreach (var m in mine)
                {
                    var box = new CheckBox { Content = m.Mark.Length > 0 ? m.Mark + "   " + m.Name : m.Name, IsChecked = m.Show, Margin = new Thickness(10, 2, 0, 2) };
                    box.Click += (_, __) => m.Show = box.IsChecked == true;
                    list.Children.Add(box);
                }
            }
            if (list.Children.Count == 0)
                list.Children.Add(new TextBlock { Text = "No material of a KK_ class is used in this model.", TextWrapping = TextWrapping.Wrap });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            var update = new Button { Content = "Update legends", IsDefault = true, MinWidth = 110, Margin = new Thickness(0, 0, 6, 0) };
            update.Click += (_, __) =>
            {
                PerLegend = Read(perLegendBox, PerLegend, 1, 100);
                WidthMm = Read(widthBox, WidthMm, 60, 400);
                SquareMm = Read(squareBox, SquareMm, 5, 80);
                Scale = Read(scaleBox, Scale, 1, 500);
                DialogResult = true;
            };
            buttons.Children.Add(update);
            buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 70 });

            var root = new DockPanel { Margin = new Thickness(12) };
            DockPanel.SetDock(settings, Dock.Top);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(settings);
            root.Children.Add(buttons);
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = root;
        }

        private static TextBox Number(Panel into, string label, int value)
        {
            into.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            var box = new TextBox { Text = value.ToString(), Width = 50, Margin = new Thickness(0, 0, 16, 0) };
            into.Children.Add(box);
            return box;
        }

        private static int Read(TextBox box, int fallback, int min, int max) =>
            int.TryParse(box.Text, out var v) ? Math.Max(min, Math.Min(max, v)) : fallback;
    }
}
