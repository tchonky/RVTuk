using System.Windows;
using RVTuk.UI.OfficeStandards.ViewModels;

namespace RVTuk.UI.OfficeStandards.Views
{
    public partial class OfficeStandardsWindow : Window
    {
        public OfficeStandardsWindow(OfficeStandardsViewModel vm)
        {
            InitializeComponent();
            DataContext = vm;
            vm.ShowMessage = m => MessageBox.Show(this, m, "Office Standards", MessageBoxButton.OK, MessageBoxImage.Warning);
            vm.Confirm = m => MessageBox.Show(this, m, "Office Standards", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
