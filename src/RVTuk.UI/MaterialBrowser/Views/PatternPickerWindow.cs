using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using RVTuk.Core.MaterialBrowser;
using RVTuk.UI.Shared.Themes;

namespace RVTuk.UI.MaterialBrowser.Views
{
    /// <summary>
    /// The little window a swatch or line sample opens: choose a pattern and its colour, or a line
    /// style. Built in code: it is a list and three buttons.
    /// </summary>
    public sealed class PatternPickerWindow : Window
    {
        private readonly ListBox _list;
        private readonly Border _chip;

        /// <param name="patterns">(id, name) pairs, in the order to list them.</param>
        /// <param name="withColour">False for the list of line styles, which carry their own colour.</param>
        public PatternPickerWindow(string title, IEnumerable<(long Id, string Name)> patterns, long selectedId,
            Rgb? colour, bool withColour)
        {
            Title = title;
            Width = 320;
            Height = 460;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            Resources.MergedDictionaries.Add(new DarkThemeDictionary());
            SetResourceReference(BackgroundProperty, "Brush.Bg");
            SetResourceReference(ForegroundProperty, "Brush.Text");
            Colour = colour;

            var items = patterns.ToList();
            _list = new ListBox { DisplayMemberPath = "Name", ItemsSource = items.Select(p => new Choice(p.Id, p.Name)).ToList() };
            _list.SelectedItem = ((List<Choice>)_list.ItemsSource).FirstOrDefault(c => c.Id == selectedId);
            _list.MouseDoubleClick += (_, __) => Accept();
            _list.Loaded += (_, __) => { if (_list.SelectedItem != null) _list.ScrollIntoView(_list.SelectedItem); };

            _chip = new Border { Width = 40, Height = 22, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 0) };
            _chip.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
            ShowColour();
            var colourButton = new Button { Content = "Colour…", Padding = new Thickness(10, 2, 10, 2) };
            colourButton.Click += (_, __) => PickColour();

            var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 70, Margin = new Thickness(0, 0, 6, 0) };
            ok.Click += (_, __) => Accept();
            var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 70 };

            var root = new DockPanel { Margin = new Thickness(10) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);
            var colourRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            colourRow.Children.Add(_chip);
            colourRow.Children.Add(colourButton);
            DockPanel.SetDock(colourRow, Dock.Bottom);
            if (withColour) root.Children.Add(colourRow);
            root.Children.Add(_list);
            Content = root;
        }

        public long SelectedId => (_list.SelectedItem as Choice)?.Id ?? -1;
        public Rgb? Colour { get; private set; }

        private void PickColour()
        {
            using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (Colour != null) dialog.Color = System.Drawing.Color.FromArgb(Colour.R, Colour.G, Colour.B);
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            Colour = new Rgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
            ShowColour();
        }

        private void ShowColour() =>
            _chip.Background = new System.Windows.Media.SolidColorBrush(PatternSwatch.ToWpf(Colour));

        private void Accept()
        {
            if (_list.SelectedItem == null) return;
            DialogResult = true;
        }

        internal sealed class Choice
        {
            public Choice(long id, string name) { Id = id; Name = name; }
            public long Id { get; }
            public string Name { get; }
        }
    }
}
