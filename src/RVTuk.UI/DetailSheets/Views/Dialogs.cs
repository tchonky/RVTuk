using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using RVTuk.Core.DetailSheets;
using RVTuk.UI.DetailSheets.ViewModels;
using RVTuk.UI.Shared.Themes;

namespace RVTuk.UI.DetailSheets.Views
{
    internal static class DialogParts
    {
        public static (Window Window, StackPanel Body, TextBlock Error) Make(Window owner, string title, string text)
        {
            var w = new Window
            {
                Title = title, Owner = owner, Width = 460, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
            };
            w.Resources.MergedDictionaries.Add(new DarkThemeDictionary());
            w.SetResourceReference(Control.BackgroundProperty, "Brush.Bg");
            w.SetResourceReference(Control.ForegroundProperty, "Brush.Text");
            var body = new StackPanel { Margin = new Thickness(14) };
            body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
            var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            error.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Warning");
            w.Content = body;
            return (w, body, error);
        }

        /// <summary>A muted label over its control.</summary>
        public static UIElement Labelled(string label, UIElement control)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var text = new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 3) };
            text.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
            panel.Children.Add(text);
            panel.Children.Add(control);
            return panel;
        }

        /// <summary>Text that wraps; Enter presses the dialog's button. A field's box takes Ctrl+Enter or Shift+Enter too (<see cref="CtrlEnterNewLine"/>).</summary>
        public static TextBox Box(string text, bool rightToLeft) => new TextBox
        {
            Text = text, TextWrapping = TextWrapping.Wrap, AcceptsReturn = false,
            FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        };

        /// <summary>
        /// A text field's PreviewKeyDown: Ctrl+Enter starts a new line, as in Revit (Daniel, 2026-12-23), and so does
        /// Shift+Enter, while Enter alone still ends the edit or presses OK. The new line is Windows' own, \r\n.
        /// </summary>
        public static void CtrlEnterNewLine(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (key != Key.Enter || sender is not TextBox box || !Held(VkControl) && !Held(VkShift)) return;
            int at = box.SelectionStart;
            box.SelectedText = "\r\n";
            box.Select(at + 2, 0);
            e.Handled = true;
        }

        // Ctrl or Shift, either side, as Windows had them when the key went down, not WPF's Keyboard.Modifiers, which asks
        // for the left and the right key apart. In Revit a Ctrl+Enter got past the Ctrl-only test of 0530a3c and moved the
        // grid up a row, which is the grid's Shift+Enter (Daniel, 2026-12-23); why WPF saw it so is not known.
        private const int VkShift = 0x10, VkControl = 0x11;
        private static bool Held(int key) => (GetKeyState(key) & 0x8000) != 0;
        [DllImport("user32.dll")] private static extern short GetKeyState(int key);

        public static void Buttons(Window w, StackPanel body, TextBlock error, string ok, Func<string?> check)
        {
            body.Children.Add(error);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var okButton = new Button { Content = ok, IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 6, 0) };
            okButton.Click += (_, __) =>
            {
                var problem = check();
                if (problem != null) error.Text = problem;
                else w.DialogResult = true;
            };
            bar.Children.Add(okButton);
            bar.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 });
            body.Children.Add(bar);
        }
    }

    /// <summary>Give or Change Model: the free Models the rules suggest, or one typed in; a Model that is taken is refused.</summary>
    internal static class ModelDialog
    {
        public static string? Ask(Window owner, DetailType t, DetailSheetsViewModel vm)
        {
            bool change = DetailRules.IsModel(t.Model);
            var (w, body, error) = DialogParts.Make(owner, (change ? "Change Model: " : "Give a Model: ") + t.Name,
                $"{t.AssemblyCode} {(change ? t.Model : "?")} · {t.Name} · {t.Placed} placed. A Model inside a series' hundred joins that series: the same text.");
            var options = new List<(RadioButton Button, string Model)>();
            foreach (var f in vm.FreeModels(t))
            {
                var rb = new RadioButton { GroupName = "m", Margin = new Thickness(0, 3, 0, 3), IsChecked = options.Count == 0 };
                rb.Content = new TextBlock { Text = $"{f.Model}   {f.Note}" };
                options.Add((rb, f.Model));
                body.Children.Add(rb);
            }
            var other = new RadioButton { GroupName = "m", Content = "Another:", IsChecked = options.Count == 0, VerticalAlignment = VerticalAlignment.Center };
            var typed = new TextBox { Width = 60, MaxLength = 3, Margin = new Thickness(8, 0, 0, 0) };
            typed.GotFocus += (_, __) => other.IsChecked = true;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            row.Children.Add(other);
            row.Children.Add(typed);
            body.Children.Add(row);

            string Chosen() => other.IsChecked == true ? typed.Text.Trim() : options.First(o => o.Button.IsChecked == true).Model;
            DialogParts.Buttons(w, body, error, change ? "Change Model" : "Give Model", () => vm.ModelProblem(t, Chosen()));
            return w.ShowDialog() == true ? Chosen() : null;
        }
    }

    /// <summary>Make series: the whole hundred becomes one row; when their texts differ, which one it keeps.</summary>
    internal static class SeriesDialog
    {
        public static DetailKey? Ask(Window owner, IReadOnlyList<DetailKey> all)
        {
            var first = all[0];
            var name = first.AssemblyCode + " " + DetailRules.SeriesCode(first.Code);
            bool same = all.All(k => DetailField.All.All(f => k.Value(f.Id) == first.Value(f.Id)));
            var (w, body, error) = DialogParts.Make(owner, "Make series " + name,
                $"{name} becomes one key row and one text for every item from {first.Code[0]}{new string('0', first.Code.Length - 2)}1 to {first.Code[0]}{new string('9', first.Code.Length - 1)}: "
                + string.Join(", ", all.Select(k => k.Code)) + "." + (same ? " Their texts are the same." : " Their texts differ: which one does the series keep?"));
            var options = new List<(RadioButton Button, DetailKey Key)>();
            if (!same)
                foreach (var k in all)
                {
                    var rb = new RadioButton { GroupName = "k", Margin = new Thickness(0, 3, 0, 3), IsChecked = options.Count == 0 };
                    rb.Content = new TextBlock { Text = $"{k.Name}   {k.Value("desc")}", TextTrimming = TextTrimming.CharacterEllipsis };
                    options.Add((rb, k));
                    body.Children.Add(rb);
                }
            DialogParts.Buttons(w, body, error, "Make series", () => null);
            return w.ShowDialog() != true ? null : same ? first : options.First(o => o.Button.IsChecked == true).Key;
        }
    }

    /// <summary>Create sheet: its name, the item's Description to start with, and its title block (Daniel, 2026-12-23).</summary>
    internal static class SheetDialog
    {
        public static (string Name, long TitleBlock)? Ask(Window owner, DetailKey k, DetailSheetsViewModel vm)
        {
            var (w, body, error) = DialogParts.Make(owner, "Create sheet " + k.Name,
                $"Its number is the item's code, {k.Name}. It is made on OK, with the rest; its texts' table comes in a later version.");
            var start = DetailSheetsViewModel.NameFor(k);
            var name = DialogParts.Box(start, start.Any(c => c >= '\u0590' && c <= '\u05FF'));
            body.Children.Add(DialogParts.Labelled("Name", name));
            var blocks = vm.Project.TitleBlocks;
            var block = new ComboBox { ItemsSource = blocks.Select(b => b.Name).ToList(), IsEnabled = blocks.Count > 0 };
            block.SelectedIndex = blocks.Count == 0 ? -1 : Math.Max(0, blocks.FindIndex(b => b.Id == vm.TitleBlockToStart));
            body.Children.Add(DialogParts.Labelled(blocks.Count == 0 ? "Title block: none is loaded in the project, so the sheet has none" : "Title block", block));
            DialogParts.Buttons(w, body, error, "Create sheet", () => DetailRules.NameProblem(name.Text));
            return w.ShowDialog() == true ? (name.Text.Trim(), blocks.Count == 0 ? 0 : blocks[block.SelectedIndex].Id) : null;
        }
    }

    /// <summary>Link to sheet: the model's sheets that are no item's, by number; the chosen one takes the item's code on OK.</summary>
    internal static class LinkDialog
    {
        public static DetailSheet? Ask(Window owner, DetailKey k, IReadOnlyList<DetailSheet> free, DetailSheetsViewModel vm)
        {
            var (w, body, error) = DialogParts.Make(owner, "Link to sheet: " + k.Name,
                $"The sheet you choose becomes {k.Name}'s, and is renumbered {k.Name} on OK. RVTuk finds it by a tag after that, whatever it is numbered.");
            var list = new ListBox { Height = 300, ItemsSource = free.Select(s => s.Number + "   " + s.Name).ToList() };
            list.SelectedIndex = Math.Max(0, free.ToList().FindIndex(s => s.Number == k.Name));
            list.Loaded += (_, __) => list.ScrollIntoView(list.SelectedItem);
            body.Children.Add(list);
            DetailSheet Chosen() => free[Math.Max(0, list.SelectedIndex)];
            DialogParts.Buttons(w, body, error, "Link", () => vm.NumberProblem(k.Name, Chosen()));
            return w.ShowDialog() == true ? Chosen() : null;
        }
    }

    /// <summary>
    /// A library text's name and fields: the maintainer's Add and Edit, and a suggestion before it is added.
    /// <paramref name="save"/> saves at once and says why it could not; the dialog stays open on a refusal.
    /// </summary>
    internal static class TextDialog
    {
        /// <param name="codes">The codes a new text can take; null keeps the text's own.</param>
        public static void Ask(Window owner, string title, DetailText text, IReadOnlyList<string>? codes, string ok, Func<DetailText, string?> save)
        {
            var (w, body, error) = DialogParts.Make(owner, title, codes == null
                ? text.AssemblyCode + ". Saved in the office library at once."
                : "A text of the office library is for an Assembly Code and has no Model: each project gives its own Models.");
            w.Width = 620;
            ComboBox? code = null;
            if (codes != null)
            {
                code = new ComboBox { IsEditable = true, ItemsSource = codes, Text = text.AssemblyCode };
                body.Children.Add(DialogParts.Labelled("Assembly Code", code));
            }
            var name = DialogParts.Box(text.Name, true);
            body.Children.Add(DialogParts.Labelled("Name", name));

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var boxes = new Dictionary<string, TextBox>();
            foreach (var f in DetailField.All)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new TextBlock { Text = f.Hebrew + "  " + f.English, VerticalAlignment = VerticalAlignment.Center };
                var box = boxes[f.Id] = DialogParts.Box(text.Value(f.Id), true);
                box.Margin = new Thickness(0, 2, 0, 2);
                box.PreviewKeyDown += DialogParts.CtrlEnterNewLine;
                Grid.SetRow(label, grid.RowDefinitions.Count - 1);
                Grid.SetRow(box, grid.RowDefinitions.Count - 1);
                Grid.SetColumn(box, 1);
                grid.Children.Add(label);
                grid.Children.Add(box);
            }
            body.Children.Add(grid);

            DialogParts.Buttons(w, body, error, ok, () =>
            {
                var t = text.Copy();
                if (code != null) t.AssemblyCode = code.Text;
                t.Name = name.Text;
                foreach (var f in DetailField.All) t.Set(f.Id, boxes[f.Id].Text);
                return save(t);
            });
            w.ShowDialog();
        }
    }

    /// <summary>One of this model's texts into the office library: the maintainer's Add, everybody else's Suggest.</summary>
    internal static class SuggestDialog
    {
        public static void Ask(Window owner, DetailSheetsViewModel vm, DetailKey? chosen)
        {
            var keys = vm.KeysWithText;
            if (keys.Count == 0)
            {
                MessageBox.Show(owner, "No item of this model has any text yet.", owner.Title, MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var (w, body, error) = DialogParts.Make(owner, vm.IsMaintainer ? "Add a project text to the library" : "Suggest a project text",
                vm.IsMaintainer ? "It goes into the office library at once, under its Assembly Code, without its Model."
                    : "It reaches the library's maintainer as a file in DB\\Requests\\Details, to add or decline.");
            var pick = new ComboBox { ItemsSource = keys.Select(k => k.Name + " – " + k.Value("desc")).ToList() };
            var name = DialogParts.Box("", true);
            pick.SelectionChanged += (_, __) => name.Text = pick.SelectedIndex < 0 ? "" : DetailRules.OneLine(keys[pick.SelectedIndex].Value("desc"));
            pick.SelectedIndex = Math.Max(0, chosen == null ? 0 : keys.IndexOf(chosen));
            body.Children.Add(DialogParts.Labelled("Project text", pick));
            body.Children.Add(DialogParts.Labelled("Its name in the library", name));
            DialogParts.Buttons(w, body, error, vm.IsMaintainer ? "Add" : "⇪ Suggest", () => vm.SendText(keys[pick.SelectedIndex], name.Text));
            w.ShowDialog();
        }
    }

    /// <summary>Library › Apply to item: which of this model's items of the text's code takes every field of it.</summary>
    internal static class ApplyDialog
    {
        public static DetailKey? Ask(Window owner, DetailText text, IReadOnlyList<DetailKey> keys, DetailProject project)
        {
            var (w, body, error) = DialogParts.Make(owner, "Apply to item: " + text.Name,
                $"Every field of \"{text.Name}\" replaces the item's text{(keys.Any(k => k.IsSeries) ? ", for every item of a series" : "")}. It applies on OK, with the rest.");
            var options = new List<(RadioButton Button, DetailKey Key)>();
            foreach (var k in keys)
            {
                var differ = DetailRules.Differences(k, text);
                var members = DetailRules.Members(project, k);
                var note = differ.Count == 0 ? "already the same" : differ.Count + (differ.Count > 1 ? " fields differ" : " field differs");
                // Description is the types' own: say how many types it rewrites.
                if (differ.Any(f => f.Id == "desc")) note += $", the Description of {members.Count} type{(members.Count > 1 ? "s" : "")}";
                var rb = new RadioButton
                {
                    GroupName = "k", Margin = new Thickness(0, 3, 0, 3), IsEnabled = differ.Count > 0,
                    IsChecked = differ.Count > 0 && options.All(o => o.Button.IsChecked != true),
                    Content = new TextBlock { Text = $"{k.Name}   {note} · {string.Join(", ", members.Select(t => t.Name))}", TextTrimming = TextTrimming.CharacterEllipsis },
                };
                options.Add((rb, k));
                body.Children.Add(rb);
            }
            DialogParts.Buttons(w, body, error, "Apply", () => options.Any(o => o.Button.IsChecked == true) ? null : "Every item already has this text.");
            return w.ShowDialog() == true ? options.First(o => o.Button.IsChecked == true).Key : null;
        }
    }

    /// <summary>The maintainer's Decline: the reason is written into the request, which moves to Done.</summary>
    internal static class ReasonDialog
    {
        public static void Ask(Window owner, DetailSuggestion s, Func<string, string?> decline)
        {
            var (w, body, error) = DialogParts.Make(owner, "Decline: " + s.Text.Name,
                $"{s.Text.AssemblyCode} · from {s.From} · {s.By}. The reason is kept with the request, in DB\\Requests\\Details\\Done.");
            var reason = DialogParts.Box("", false);
            body.Children.Add(DialogParts.Labelled("Why", reason));
            DialogParts.Buttons(w, body, error, "Decline", () => decline(reason.Text));
            w.ShowDialog();
        }
    }
}
