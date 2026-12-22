using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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

        public static void Buttons(Window w, StackPanel body, TextBlock error, string ok, System.Func<string?> check)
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
}
