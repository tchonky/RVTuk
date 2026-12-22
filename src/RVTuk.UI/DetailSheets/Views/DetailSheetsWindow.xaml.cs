using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RVTuk.Core.DetailSheets;
using RVTuk.UI.DetailSheets.ViewModels;

namespace RVTuk.UI.DetailSheets.Views
{
    public partial class DetailSheetsWindow : Window
    {
        private readonly DetailSheetsViewModel _vm;
        private bool _drawing;

        /// <param name="selected">The types of what was selected in Revit, or picked: their rows open and are selected.</param>
        public DetailSheetsWindow(DetailSheetsViewModel vm, ICollection<long> selected)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
            // A rebuild while a text is in edit would lose it, or throw in the grid's view. Named, so the
            // windows ⌖ Pick opens one after another on the same view model each let go of it.
            vm.Refreshing += EndEdit;
            vm.CompareChanged += DrawCompare;
            Closed += (_, __) => { vm.Refreshing -= EndEdit; vm.CompareChanged -= DrawCompare; };
            NoteBox.Visibility = string.IsNullOrEmpty(vm.Note) ? Visibility.Collapsed : Visibility.Visible;
            AddButton.Visibility = vm.IsMaintainer ? Visibility.Visible : Visibility.Collapsed;
            foreach (var f in DetailField.All)
            {
                ModelGrid.Columns.Add(FieldColumn(f, true));
                LibraryGrid.Columns.Add(FieldColumn(f, false));
            }
            // A new line in a cell's text, caught on the grid before the cell's own TextBox sees the key.
            ModelGrid.PreviewKeyDown += (_, e) => { if (e.OriginalSource is TextBox box) DialogParts.CtrlEnterNewLine(box, e); };

            // The window ⌖ Pick reopens comes back where the last one was, on its tab and filter.
            if (vm.Bounds is { } b)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = b.Left; Top = b.Top; Width = b.Width; Height = b.Height;
            }
            if (vm.Maximized) WindowState = WindowState.Maximized;
            foreach (var rb in new[] { AllFilter, ErrorsFilter, NoModelFilter, NoSheetFilter }) rb.IsChecked = (string)rb.Tag == vm.Filter;
            Tabs.SelectedIndex = vm.Tab;
            Closing += (_, __) => { vm.Bounds = RestoreBounds; vm.Maximized = WindowState == WindowState.Maximized; };

            Loaded += (_, __) =>
            {
                var rows = vm.Reveal(selected);
                if (rows.Count == 0) return;
                foreach (var r in rows) ModelGrid.SelectedItems.Add(r);
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => ModelGrid.ScrollIntoView(rows[0])));
            };
        }

        /// <summary>One column per field: its Hebrew label over the English, the texts right to left.</summary>
        private static DataGridTextColumn FieldColumn(DetailField f, bool editable)
        {
            var header = new StackPanel();
            header.Children.Add(new TextBlock { Text = f.Hebrew, FlowDirection = FlowDirection.RightToLeft, FontSize = 12 });
            header.Children.Add(new TextBlock { Text = f.English });
            var element = new Style(typeof(TextBlock));
            element.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            element.Setters.Add(new Setter(FlowDirectionProperty, FlowDirection.RightToLeft));
            element.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
            var column = new DataGridTextColumn
            {
                Header = header,
                Width = f.Id == "desc" || f.Id == "details" ? 240 : 150,
                Binding = new Binding("[" + f.Id + "]")
                {
                    Mode = editable ? BindingMode.TwoWay : BindingMode.OneWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus,
                },
                ElementStyle = element,
                IsReadOnly = !editable,
            };
            if (editable)
            {
                var editing = new Style(typeof(TextBox));
                editing.Setters.Add(new Setter(TextBox.TextWrappingProperty, TextWrapping.Wrap));
                editing.Setters.Add(new Setter(TextBox.AcceptsReturnProperty, false));
                editing.Setters.Add(new Setter(FlowDirectionProperty, FlowDirection.RightToLeft));
                column.EditingElementStyle = editing;
            }
            return column;
        }

        private void EndEdit() => ModelGrid.CommitEdit(DataGridEditingUnit.Row, true);

        private void Say(string? error)
        {
            if (error != null) MessageBox.Show(this, error, Title, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>Only the tabs' own change: the lists and grids inside raise SelectionChanged too.</summary>
        private void Tabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_vm == null || e.OriginalSource != Tabs) return;
            EndEdit();
            _vm.Tab = Tabs.SelectedIndex;
            if (_vm.Tab == 1) _vm.RefreshCompare();
            else if (_vm.Tab == 2) _vm.RefreshLibrary();
            else if (_vm.Tab == 3) _vm.RefreshSheets();
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            EndEdit();
            DialogResult = true;
        }

        /// <summary>The window closes so Revit can take the click; the command opens it again after.</summary>
        private void Pick_Click(object sender, RoutedEventArgs e)
        {
            EndEdit();
            _vm.PickRequested = true;
            Close();
        }

        // ── My Model ────────────────────────────────────────────────────────

        private DetailRow? Current => ModelGrid.CurrentItem as DetailRow ?? ModelGrid.SelectedItem as DetailRow;
        private List<DetailRow> Picked => ModelGrid.SelectedItems.OfType<DetailRow>().ToList();
        /// <summary>The items and series selected; a type inside a series stands for its series.</summary>
        private List<DetailKey> PickedKeys => Picked.Select(r => r.Key ?? (r.Type == null ? null : DetailRules.KeyFor(_vm.Project, r.Type)))
            .Where(k => k != null).Select(k => k!).Distinct().ToList();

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
            while (d != null && d is not T) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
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
            var keys = PickedKeys;
            CreateSheetItem.IsEnabled = keys.Count > 0;
            LinkSheetItem.IsEnabled = keys.Count == 1;
        }

        private void Model_Click(object sender, RoutedEventArgs e)
        {
            if (ModelTarget() is { } t) GiveModel(t);
        }

        private void GiveModel(DetailType t)
        {
            var m = ModelDialog.Ask(this, t, _vm);
            if (m == null) return;
            Say(_vm.SheetsLost(() => _vm.SetModel(t, m)));
            _vm.RefreshCompare();
        }

        private void Series_Click(object sender, RoutedEventArgs e)
        {
            var (all, problem) = _vm.SeriesOf(Picked.Where(r => r.Key != null).Select(r => r.Key!).Distinct().ToList());
            if (problem != null) { Say(problem); return; }
            var from = SeriesDialog.Ask(this, all);
            if (from != null) Say(_vm.SheetsLost(() => _vm.MakeSeries(from, all)));
        }

        /// <summary>
        /// Create sheet: for one item or series; several items of one hundred become the series first (Daniel), with the
        /// text chosen as Make series does. Numbered by the code, made on OK. Nothing changes until the last dialog says OK.
        /// </summary>
        private void CreateSheet_Click(object sender, RoutedEventArgs e)
        {
            var keys = PickedKeys;
            if (keys.Count == 0) return;
            if (keys.Count == 1)
            {
                var k = keys[0];
                if ((_vm.SheetProblem(k) ?? _vm.NumberProblem(k.Name, null)) is { } refused) Say(refused);
                else if (SheetDialog.Ask(this, k, _vm) is { } made) _vm.CreateSheet(k, made.Name, made.TitleBlock);
                return;
            }
            var (all, problem) = _vm.SeriesOf(keys);
            if (problem != null) { Say(problem); return; }
            var from = SeriesDialog.Ask(this, all);
            if (from == null) return;
            if (all.Any(k => _vm.SheetOf(k) != null))
            {
                // One of them has a sheet: the series keeps it.
                DetailKey series = null!;
                var lost = _vm.SheetsLost(() => series = _vm.MakeSeries(from, all));
                var kept = _vm.SheetOf(series)!;
                Say($"{series.Name} is one series now, and keeps sheet {kept.Number}{(kept.Number == series.Name ? "" : ", renumbered " + series.Name + " on OK")}."
                    + (lost == null ? "" : "\n\n" + lost));
                return;
            }
            // The series as it will be, for the sheet's dialog; made only once that dialog says OK.
            var next = new DetailKey { AssemblyCode = from.AssemblyCode, Code = DetailRules.SeriesCode(all[0].Code), Values = from.Values };
            if (_vm.NumberProblem(next.Name, null) is { } taken) { Say(taken); return; }
            if (SheetDialog.Ask(this, next, _vm) is { } sheet) _vm.CreateSheet(_vm.MakeSeries(from, all), sheet.Name, sheet.TitleBlock);
        }

        /// <summary>Link to sheet: a sheet of the model that is no item's yet; it takes the item's code on OK.</summary>
        private void LinkSheet_Click(object sender, RoutedEventArgs e)
        {
            var keys = PickedKeys;
            if (keys.Count != 1) { Say("Select one item or series to link a sheet to."); return; }
            var k = keys[0];
            if (_vm.SheetProblem(k) is { } refused) { Say(refused); return; }
            var free = _vm.FreeSheets();
            if (free.Count == 0) { Say("Every sheet of the model is an item's already: create one instead."); return; }
            if (LinkDialog.Ask(this, k, free, _vm) is { } s) _vm.LinkSheet(k, s);
        }

        // ── Sheets ──────────────────────────────────────────────────────────

        private void SheetsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            OpenSheetButton.IsEnabled = SheetsGrid.SelectedItem is SheetRow { Sheet.Id: not 0 };

        /// <summary>OK, then Revit opens the sheet: a sheet made on OK opens from the next window.</summary>
        private void OpenSheet_Click(object sender, RoutedEventArgs e)
        {
            if (SheetsGrid.SelectedItem is not SheetRow { Sheet: { Id: not 0 } s }) return;
            EndEdit();
            _vm.OpenSheet = s.Id;
            DialogResult = true;
        }

        // ── Compare ─────────────────────────────────────────────────────────

        private void CompareList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_drawing && CompareList.SelectedItem is DetailRow r) _vm.CompareOn(r);
        }

        private void TextList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_drawing && TextList.SelectedItem is LibraryRow { Text: { } t }) _vm.CompareWith(t);
        }

        /// <summary>The middle: the chosen item's fields beside the chosen library text's, each with ← when they differ.</summary>
        private void DrawCompare()
        {
            _drawing = true;
            CompareList.SelectedItem = _vm.CompareRows.FirstOrDefault(r =>
                r.Key != null && r.Key == _vm.CompareKey || r.Type != null && r.Type == _vm.CompareType);
            TextList.SelectedItem = _vm.CompareTexts.FirstOrDefault(r => r.Text == _vm.CompareText);
            _drawing = false;

            CompareMiddle.Children.Clear();
            var key = _vm.CompareKey;
            var lib = _vm.CompareText;
            if (_vm.CompareType is { } t)
            {
                CompareMiddle.Children.Add(Line($"{t.AssemblyCode} ?", $"{t.Name} · {t.Placed} placed"));
                CompareMiddle.Children.Add(Muted("No Model, so no text of its own yet. Give it a Model, then copy a library text into it here."));
                var give = new Button { Content = "Give Model…", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(0, 8, 0, 0) };
                give.Click += (_, __) => GiveModel(t);
                CompareMiddle.Children.Add(give);
                return;
            }
            if (key == null) { CompareMiddle.Children.Add(Muted("Choose an item on the left.")); return; }

            var members = DetailRules.Members(_vm.Project, key);
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(bar, Dock.Right);
            int differ = lib == null ? 0 : DetailRules.Differences(key, lib).Count;
            var all = new Button { Content = "← Copy all", Padding = new Thickness(10, 3, 10, 3), IsEnabled = differ > 0, ToolTip = "Every field of the library text into the item, on OK" };
            all.Click += (_, __) => _vm.CopyField(null);
            var send = new Button
            {
                Content = _vm.IsMaintainer ? "+ Add to the library…" : "⇪ Suggest…", Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(6, 0, 0, 0), IsEnabled = key.HasText,
            };
            send.Click += (_, __) => SuggestDialog.Ask(this, _vm, key);
            bar.Children.Add(all);
            bar.Children.Add(send);
            head.Children.Add(bar);
            head.Children.Add(Line(key.Name, key.IsSeries
                ? $"series of {members.Count}: {string.Join(", ", members.Select(m => m.Model))}"
                : string.Join(", ", members.Select(m => m.Name))));
            CompareMiddle.Children.Add(head);

            var grid = new System.Windows.Controls.Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            void Put(UIElement e, int row, int col)
            {
                System.Windows.Controls.Grid.SetRow(e, row);
                System.Windows.Controls.Grid.SetColumn(e, col);
                grid.Children.Add(e);
            }
            grid.RowDefinitions.Add(new RowDefinition());
            Put(Muted(key.IsSeries ? $"Project: the text of all {members.Count} items" : "Project"), 0, 1);
            Put(Muted(lib == null ? $"The office library has no text for {key.AssemblyCode} yet." : "Library: " + lib.Name), 0, 3);
            var diff = new SolidColorBrush(Color.FromRgb(0x4A, 0x3D, 0x22));
            int i = 1;
            foreach (var f in DetailField.All)
            {
                grid.RowDefinitions.Add(new RowDefinition());
                string a = key.Value(f.Id), b = lib?.Value(f.Id) ?? "";
                bool differs = lib != null && a != b;
                var label = new StackPanel { Margin = new Thickness(0, 6, 8, 6) };
                label.Children.Add(new TextBlock { Text = f.Hebrew, FlowDirection = FlowDirection.RightToLeft, HorizontalAlignment = HorizontalAlignment.Left });
                label.Children.Add(Muted(f.English));
                Put(label, i, 0);
                Put(Value(a, differs ? diff : null), i, 1);
                var copy = new Button { Content = "←", Margin = new Thickness(4, 4, 4, 4), IsEnabled = differs, ToolTip = "Copy the library's " + f.English + " into the item" };
                var field = f;
                copy.Click += (_, __) => _vm.CopyField(field);
                Put(copy, i, 2);
                Put(Value(b, differs ? diff : null), i, 3);
                i++;
            }
            CompareMiddle.Children.Add(grid);
        }

        private TextBlock Line(string bold, string muted)
        {
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            t.Inlines.Add(new System.Windows.Documents.Run(bold) { FontWeight = FontWeights.SemiBold });
            t.Inlines.Add(new System.Windows.Documents.Run("   " + muted) { Foreground = (Brush)FindResource("Brush.TextMuted") });
            return t;
        }

        private TextBlock Muted(string text) => new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Brush.TextMuted"), Margin = new Thickness(0, 2, 0, 2),
        };

        private static Border Value(string text, Brush? background) => new Border
        {
            Background = background ?? Brushes.Transparent, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 2, 0, 2),
            Child = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FlowDirection = FlowDirection.RightToLeft, VerticalAlignment = VerticalAlignment.Center },
        };

        // ── Library ─────────────────────────────────────────────────────────

        private LibraryRow? LibrarySelected => LibraryGrid.SelectedItem as LibraryRow;

        private void LibraryGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            ApplyButton.Visibility = LibrarySelected?.Kind == LibraryRowKind.Text ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>The maintainer's menu: Edit and Delete on a text, Add and Decline on a suggestion. Nobody else gets one.</summary>
        private void LibraryGrid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            var kind = _vm.IsMaintainer ? LibrarySelected?.Kind : null;
            EditItem.Visibility = DeleteItem.Visibility = kind == LibraryRowKind.Text ? Visibility.Visible : Visibility.Collapsed;
            AcceptItem.Visibility = DeclineItem.Visibility = kind == LibraryRowKind.Request ? Visibility.Visible : Visibility.Collapsed;
            if (kind != LibraryRowKind.Text && kind != LibraryRowKind.Request) e.Handled = true;
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (LibrarySelected is not { Kind: LibraryRowKind.Text, Text: { } t }) return;
            var keys = _vm.KeysOf(t.AssemblyCode);
            if (keys.Count == 0) { Say($"This model has no {t.AssemblyCode} item yet. Give a type of {t.AssemblyCode} a Model on My Model first."); return; }
            var k = ApplyDialog.Ask(this, t, keys, _vm.Project);
            if (k != null) _vm.ApplyText(t, k);
        }

        private void Add_Click(object sender, RoutedEventArgs e) =>
            TextDialog.Ask(this, "Add a library text", new DetailText(), _vm.TextCodes, "Add", _vm.SaveText);

        private void Suggest_Click(object sender, RoutedEventArgs e) => SuggestDialog.Ask(this, _vm, null);

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if (LibrarySelected is { Kind: LibraryRowKind.Text, Text: { } t })
                TextDialog.Ask(this, "Edit: " + t.Name, t, null, "Save", _vm.SaveText);
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (LibrarySelected is not { Kind: LibraryRowKind.Text, Text: { } t }) return;
            if (MessageBox.Show(this, $"Delete \"{t.Name}\" ({t.AssemblyCode}) from the office library? Everybody stops seeing it at once; projects that copied it keep their text.",
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                Say(_vm.DeleteText(t));
        }

        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            if (LibrarySelected?.Suggestion is { } s)
                TextDialog.Ask(this, $"Add {s.By}'s suggestion", s.Text, null, "Add to the library", t => _vm.Accept(s, t));
        }

        private void Decline_Click(object sender, RoutedEventArgs e)
        {
            if (LibrarySelected?.Suggestion is { } s) ReasonDialog.Ask(this, s, reason => _vm.Decline(s, reason));
        }
    }
}
