using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using RVTuk.Core.MaterialBrowser;
using RVTuk.UI.MaterialBrowser.ViewModels;
using RVTuk.UI.Shared.Themes;
using RVTuk.Core.Shared.Graphics;
using RVTuk.UI.Shared.Controls;

namespace RVTuk.UI.MaterialBrowser.Views
{
    /// <summary>The small windows the browser opens. Built in code: each is a list and a few buttons.</summary>
    internal static class PickerParts
    {
        public static void Theme(Window w, string title, double width, double height)
        {
            w.Title = title;
            w.Width = width;
            w.Height = height;
            w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.ShowInTaskbar = false;
            w.ResizeMode = ResizeMode.CanResizeWithGrip;
            w.Resources.MergedDictionaries.Add(new DarkThemeDictionary());
            w.SetResourceReference(Control.BackgroundProperty, "Brush.Bg");
            w.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
        }

        /// <summary>The bottom bar every pane shares: a search box left of OK and Cancel.</summary>
        public static DockPanel Footer(TextBox search, Action ok)
        {
            var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var okButton = new Button { Content = "OK", IsDefault = true, MinWidth = 70, Margin = new Thickness(8, 0, 6, 0) };
            okButton.Click += (_, __) => ok();
            var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 70 };
            DockPanel.SetDock(cancel, Dock.Right);
            DockPanel.SetDock(okButton, Dock.Right);
            bar.Children.Add(cancel);
            bar.Children.Add(okButton);
            var label = new TextBlock { Text = "Search", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            bar.Children.Add(label);
            search.ToolTip = "Every word must appear, in any order";
            bar.Children.Add(search);
            return bar;
        }

        public static Border Chip(Rgb? colour) => new Border
        {
            Width = 18, Height = 14, BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray,
            Background = new SolidColorBrush(PatternSwatch.ToWpf(colour)), Margin = new Thickness(6, 0, 0, 0),
        };

        public static bool PickColour(ref Rgb? colour)
        {
            using var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (colour != null) dialog.Color = System.Drawing.Color.FromArgb(colour.R, colour.G, colour.B);
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return false;
            colour = new Rgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
            return true;
        }
    }

    /// <summary>
    /// Cut or surface graphics, as on the mock: the result top left; Foreground and Background,
    /// each with its colour, choose which layer the list below sets; Model and Drafting choose the
    /// list (Model only for a surface's foreground, since Revit takes drafting patterns elsewhere).
    /// </summary>
    public sealed class PatternPickerWindow : Window
    {
        private readonly IReadOnlyList<FillPatternInfo> _patterns;
        private readonly bool _isCut;
        private readonly PatternSwatch _preview = new PatternSwatch { Width = 130, Height = 130 };
        private readonly ToggleButton _fg = new ToggleButton(), _bg = new ToggleButton();
        private readonly ToggleButton _modelButton = new ToggleButton { Content = "Model" };
        private readonly ToggleButton _draftButton = new ToggleButton { Content = "Drafting" };
        private readonly ListBox _list = new ListBox();
        private readonly TextBox _search = new TextBox();
        private bool _background, _model, _filling;

        public PatternPickerWindow(string title, IReadOnlyList<FillPatternInfo> patterns, PatternPair current, bool isCut)
        {
            PickerParts.Theme(this, title, 420, 560);
            _patterns = patterns;
            _isCut = isCut;
            Result = current.Copy();
            var fg = Find(Result.Foreground.PatternId);
            _model = !isCut && fg != null && !fg.IsDrafting && !fg.IsSolid;

            _fg.Click += (_, __) => { _background = false; Refresh(); };
            _bg.Click += (_, __) => { _background = true; _model = false; Refresh(); };
            _modelButton.Click += (_, __) => { _model = true; Refresh(); };
            _draftButton.Click += (_, __) => { _model = false; Refresh(); };
            _list.SelectionChanged += (_, __) => Choose();
            _list.MouseDoubleClick += (_, __) => DialogResult = true;
            _search.TextChanged += (_, __) => Fill();

            var layers = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            foreach (var b in new[] { _fg, _bg })
            {
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.Padding = new Thickness(8, 4, 8, 4);
                b.Margin = new Thickness(0, 0, 0, 6);
                layers.Children.Add(b);
            }
            var kinds = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };
            kinds.Children.Add(_modelButton);
            kinds.Children.Add(_draftButton);

            var top = new DockPanel();
            top.Children.Add(_preview);
            top.Children.Add(layers);
            DockPanel.SetDock(top, Dock.Top);
            DockPanel.SetDock(kinds, Dock.Top);
            var footer = PickerParts.Footer(_search, () => DialogResult = true);
            DockPanel.SetDock(footer, Dock.Bottom);
            _list.Margin = new Thickness(0, 6, 0, 0);

            var root = new DockPanel { Margin = new Thickness(10) };
            root.Children.Add(top);
            root.Children.Add(kinds);
            root.Children.Add(footer);
            root.Children.Add(_list);
            Content = root;
            Refresh();
        }

        public PatternPair Result { get; }

        private PatternSlot Layer => _background ? Result.Background : Result.Foreground;
        private FillPatternInfo? Find(long id) => _patterns.FirstOrDefault(p => p.Id == id);
        private bool ModelAllowed => !_isCut && !_background;

        private void Refresh()
        {
            if (!ModelAllowed) _model = false;
            _fg.IsChecked = !_background;
            _bg.IsChecked = _background;
            _modelButton.IsEnabled = ModelAllowed;
            _modelButton.IsChecked = _model;
            _draftButton.IsChecked = !_model;
            _modelButton.ToolTip = ModelAllowed ? null
                : _isCut ? "A cut takes drafting patterns only" : "A background takes drafting patterns only";
            _fg.Content = LayerButton("Foreground", Result.Foreground, () => Result.Foreground.Colour, c => Result.Foreground.Colour = c);
            _bg.Content = LayerButton("Background", Result.Background, () => Result.Background.Colour, c => Result.Background.Colour = c);
            _preview.Look = Look(Result.Foreground, Result.Background);
            Fill();
        }

        private UIElement LayerButton(string label, PatternSlot slot, Func<Rgb?> get, Action<Rgb?> set)
        {
            var colour = new Button { Content = PickerParts.Chip(get()), Padding = new Thickness(4, 2, 4, 2), ToolTip = label + " colour…" };
            colour.Click += (_, e) =>
            {
                var c = get();
                if (PickerParts.PickColour(ref c)) { set(c); Refresh(); }
                e.Handled = true;
            };
            var name = new TextBlock { Text = Find(slot.PatternId)?.Name ?? "<none>", TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            var head = new TextBlock { Text = label, FontWeight = FontWeights.SemiBold };
            var text = new StackPanel();
            text.Children.Add(head);
            text.Children.Add(name);
            var panel = new DockPanel();
            DockPanel.SetDock(colour, Dock.Right);
            panel.Children.Add(colour);
            panel.Children.Add(text);
            return panel;
        }

        private SwatchLook Look(PatternSlot fg, PatternSlot bg) => new SwatchLook
        {
            Foreground = Find(fg.PatternId), ForegroundColour = fg.Colour,
            Background = Find(bg.PatternId), BackgroundColour = bg.Colour,
        };

        /// <summary>Lists none, then the patterns of the chosen kind that match the search; the current one always.</summary>
        private void Fill()
        {
            _filling = true;
            var slot = Layer;
            var none = new FillPatternInfo();
            var items = new[] { none }.Concat(_patterns
                    .Where(p => p.IsSolid || p.IsDrafting != _model || p.Id == slot.PatternId)
                    .Where(p => MaterialSearch.Matches(p.Name, _search.Text) || p.Id == slot.PatternId)
                    .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
                .Select(p => Item(p, slot.Colour)).ToList();
            _list.ItemsSource = items;
            _list.SelectedItem = items.FirstOrDefault(i => ((FillPatternInfo)i.Tag).Id == slot.PatternId);
            if (_list.SelectedItem != null) _list.ScrollIntoView(_list.SelectedItem);
            _filling = false;
        }

        private static FrameworkElement Item(FillPatternInfo p, Rgb? colour)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Tag = p };
            row.Children.Add(new PatternSwatch
            {
                Width = 48, Height = 30, Margin = new Thickness(0, 2, 8, 2),
                Look = new SwatchLook { Foreground = p, ForegroundColour = colour },
            });
            row.Children.Add(new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        private void Choose()
        {
            if (_filling || !(_list.SelectedItem is FrameworkElement el)) return;
            Layer.PatternId = ((FillPatternInfo)el.Tag).Id;
            Refresh();
        }
    }

    /// <summary>A searchable list of things drawn as they look: line styles, keynotes.</summary>
    public sealed class SearchListWindow : Window
    {
        private readonly IReadOnlyList<(object Key, string Text, Func<UIElement> Visual)> _items;
        private readonly ListBox _list = new ListBox();
        private readonly TextBox _search = new TextBox();

        public SearchListWindow(string title, IReadOnlyList<(object Key, string Text, Func<UIElement> Visual)> items,
            object? selected, double width = 380)
        {
            PickerParts.Theme(this, title, width, 520);
            _items = items;
            Selected = selected;
            _list.MouseDoubleClick += (_, __) => Accept();
            _list.SelectionChanged += (_, __) => { if (_list.SelectedItem is FrameworkElement el) Selected = el.Tag; };
            _search.TextChanged += (_, __) => Fill();
            var footer = PickerParts.Footer(_search, Accept);
            DockPanel.SetDock(footer, Dock.Bottom);
            var root = new DockPanel { Margin = new Thickness(10) };
            root.Children.Add(footer);
            root.Children.Add(_list);
            Content = root;
            Fill();
            Loaded += (_, __) => { _search.Focus(); if (_list.SelectedItem != null) _list.ScrollIntoView(_list.SelectedItem); };
        }

        public object? Selected { get; private set; }

        private void Fill()
        {
            var keep = Selected;
            var shown = _items.Where(i => MaterialSearch.Matches(i.Text, _search.Text))
                .Select(i => { var v = i.Visual(); if (v is FrameworkElement f) f.Tag = i.Key; return v; }).ToList();
            _list.ItemsSource = shown;
            _list.SelectedItem = shown.OfType<FrameworkElement>().FirstOrDefault(f => Equals(f.Tag, keep));
            Selected = keep;
        }

        private void Accept()
        {
            if (Selected != null) DialogResult = true;
        }
    }

    /// <summary>Asks for a name, saying what is wrong with it until it will do.</summary>
    public sealed class NameWindow : Window
    {
        private readonly TextBox _box;

        public NameWindow(string title, string prompt, string initial, Func<string, string?> problem)
        {
            PickerParts.Theme(this, title, 400, 170);
            ResizeMode = ResizeMode.NoResize;
            _box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 4) };
            var error = new TextBlock { TextWrapping = TextWrapping.Wrap };
            error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.UpdateOrange");
            var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 70, Margin = new Thickness(0, 0, 6, 0) };
            ok.Click += (_, __) => DialogResult = true;
            var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 70 };
            void Check()
            {
                var p = problem(_box.Text.Trim());
                error.Text = p ?? "";
                ok.IsEnabled = p == null;
            }
            _box.TextChanged += (_, __) => Check();
            Check();

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            var root = new StackPanel { Margin = new Thickness(10) };
            root.Children.Add(new TextBlock { Text = prompt });
            root.Children.Add(_box);
            root.Children.Add(error);
            root.Children.Add(buttons);
            Content = root;
            Loaded += (_, __) => { _box.Focus(); _box.SelectAll(); };
        }

        public new string Name => _box.Text.Trim();
    }
}
