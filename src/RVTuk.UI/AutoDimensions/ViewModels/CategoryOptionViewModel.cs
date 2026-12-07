using RVTuk.Core.AutoDimensions;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.AutoDimensions.ViewModels
{
    /// <summary>One row of a tab's category checklist.</summary>
    public class CategoryOptionViewModel : ViewModelBase
    {
        public CategoryOptionViewModel(string name, DimensionCategories category)
        {
            Name = name;
            Category = category;
        }

        public string Name { get; }
        public DimensionCategories Category { get; }

        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set => SetProperty(ref _isChecked, value);
        }
    }
}
