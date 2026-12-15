using System.Linq;
using System.Windows;
using System.Windows.Input;
using RVTuk.UI.AssemblyCodeEditor.ViewModels;

namespace RVTuk.UI.AssemblyCodeEditor.Views
{
    public partial class AssemblyCodeEditorWindow : Window
    {
        private readonly AssemblyCodeEditorViewModel _vm;

        public AssemblyCodeEditorWindow(AssemblyCodeEditorViewModel vm)
        {
            InitializeComponent();
            _vm = vm;
            DataContext = vm;
        }

        private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            // A rebuild clears the tree for a moment; keep the code being edited.
            if (e.NewValue is CodeNode n) _vm.Selected = n;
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
                MessageBox.Show(this, p, "Assembly Code Editor", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DialogResult = true;
        }
    }
}
