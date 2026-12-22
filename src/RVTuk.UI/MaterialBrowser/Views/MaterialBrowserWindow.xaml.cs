using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RVTuk.Core.MaterialBrowser;
using RVTuk.UI.MaterialBrowser.ViewModels;
using RVTuk.Core.Shared.Graphics;
using RVTuk.UI.Shared.Controls;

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
            PreviewKeyDown += EditKeys;
        }

        // While a material is being edited, Enter accepts it (✓) and Esc cancels it (✕), rather than OK or Cancel closing the window (Daniel, 2026-12-15).
        private void EditKeys(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter && e.Key != Key.Escape) return;
            var focused = (Keyboard.FocusedElement as FrameworkElement)?.DataContext;
            var row = (focused as FieldCellViewModel)?.Row ?? focused as MaterialRowViewModel;
            if (row?.IsEditing != true) row = _vm.EditingRow;
            if (row == null) return;
            e.Handled = true;
            if (e.Key == Key.Escape) row.CancelEdit();
            else ShowError(AcceptEdit(row));
        }

        private string? AcceptEdit(MaterialRowViewModel row)
        {
            if (row.HasNameError) return row.NameError;
            var oldName = row.EditedFromName;
            row.AcceptEdit();
            // The library's own material (its maintainer's Edit) is saved to the library at once, as ⇧ Update is.
            return row.Kind == RowKind.Library ? _vm.SaveLibraryEdit(row, oldName) : null;
        }

        private void ShowError(string? error)
        {
            if (error != null) MessageBox.Show(this, error, "Material Browser", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void Row_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is FrameworkElement el && el.DataContext is MaterialRowViewModel row) _vm.Selected = row;
        }

        private void Row_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            // The project's materials: Edit, Duplicate, Delete (Restore once deleted). The library's: Edit and Delete, its maintainer only.
            if (!(sender is FrameworkElement el) || !(el.DataContext is MaterialRowViewModel row) || el.ContextMenu == null
                || row.IsEditing || !(row.CanEdit || row.IsDeleted))
            {
                e.Handled = true;
                return;
            }
            foreach (var item in el.ContextMenu.Items.OfType<MenuItem>())
            {
                bool show;
                switch (item.Tag as string)
                {
                    case "edit": show = row.CanEdit; break;
                    case "duplicate": show = row.IsModel && row.CanEdit; break;
                    case "delete":
                        show = row.CanEdit;
                        item.Header = row.IsModel ? "Delete" : "Delete from the library…";
                        break;
                    default: show = row.IsDeleted; break;
                }
                item.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is MaterialRowViewModel row)) return;
            if (row.IsModel) { _vm.Delete(row); return; }
            if (MessageBox.Show(this, $"Delete {row.Name} from the office library? Everybody stops seeing it, now.",
                    "Material Browser", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            var error = _vm.DeleteFromLibrary(row);
            if (error != null) MessageBox.Show(this, error, "Material Browser", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void Restore_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MaterialRowViewModel row) row.IsDeleted = false;
        }

        private void Edit_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MaterialRowViewModel row) row.BeginEdit();
        }

        private void Action_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement el) || !(el.DataContext is MaterialRowViewModel row)) return;
            _vm.Selected = row;
            string? error = null;
            switch (el.Tag as string)
            {
                case "download": _vm.Download(row); break;
                case "sync": _vm.Sync(row); break;
                case "update":
                case "add": error = _vm.SaveToLibrary(row); break;
                case "suggest": error = _vm.Suggest(row); break;
                case "reqok": error = _vm.Resolve(row, accept: true); break;
                case "reqno": error = _vm.Resolve(row, accept: false); break;
                case "editno": row.CancelEdit(); break;
                case "editok": error = AcceptEdit(row); break;
            }
            ShowError(error);
        }

        private void Swatch_Click(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is FrameworkElement el) || !(el.DataContext is MaterialRowViewModel row) || !row.IsEditing) return;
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

        // Configuration tab: drag a parameter by its grip onto another to take its place,
        // or Alt+Up/Down on its box.
        private void Grip_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is FieldSettingViewModel s)
                DragDrop.DoDragDrop((DependencyObject)sender, s, DragDropEffects.Move);
        }

        private void Field_DragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(typeof(FieldSettingViewModel)) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
        }

        private void Field_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(typeof(FieldSettingViewModel)) is FieldSettingViewModel s
                && ((FrameworkElement)sender).DataContext is FieldSettingViewModel target)
                s.MoveOnto(target);
        }

        private void Field_KeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Keyboard.Modifiers != ModifierKeys.Alt || (key != Key.Up && key != Key.Down)) return;
            if (((FrameworkElement)sender).DataContext is FieldSettingViewModel s) s.MoveBy(key == Key.Up ? -1 : 1);
            e.Handled = true;
        }

        private void Duplicate_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MaterialRowViewModel clicked) _vm.Selected = clicked;
            var source = _vm.Selected;
            if (source == null || !source.IsModel) return;
            if (source == null) return;
            var ask = new NameWindow("Duplicate material", "Name of the copy of " + source.Name + ":",
                _vm.SuggestCopyName(source.Name),
                n => n.Length == 0 ? "Type a name." : _vm.NameTaken(n) ? "A material of that name exists." : null) { Owner = this };
            if (ask.ShowDialog() == true) _vm.Duplicate(ask.Name);
        }
    }
}
