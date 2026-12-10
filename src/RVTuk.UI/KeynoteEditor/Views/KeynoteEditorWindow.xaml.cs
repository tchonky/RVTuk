using System.Linq;
using System.Windows;
using System.Windows.Input;
using RVTuk.UI.KeynoteEditor.ViewModels;

namespace RVTuk.UI.KeynoteEditor.Views
{
    public partial class KeynoteEditorWindow : Window
    {
        private readonly KeynoteEditorViewModel _vm;

        public KeynoteEditorWindow(KeynoteEditorViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
        }

        private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            // A rebuild clears the tree for a moment; keep the keynote being edited.
            if (e.NewValue is KeynoteNode n) _vm.Selected = n;
        }

        private void Changes_Click(object sender, MouseButtonEventArgs e)
        {
            var c = _vm.Changes;
            if (c.Count > 0)
                MessageBox.Show(this, string.Join("\n", c.Select(s => "• " + s)), "Changes to write",
                    MessageBoxButton.OK, MessageBoxImage.None);
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            // The key box saves on losing focus: move focus so an edit in it counts.
            (Keyboard.FocusedElement as UIElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            if (_vm.Problem() is { } p)
            {
                MessageBox.Show(this, p, "Keynote Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DialogResult = true;
        }
    }
}
