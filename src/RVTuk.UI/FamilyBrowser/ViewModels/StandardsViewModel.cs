using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Input;
using RVTuk.Core.FamilyBrowser.Standards;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.FamilyBrowser.ViewModels
{
    /// <summary>A Revit parameter group: its ForgeTypeId.TypeId ("" for Other) and the label Revit shows.</summary>
    public sealed class ParameterGroupOption
    {
        public string TypeId { get; }
        public string Label { get; }
        public ParameterGroupOption(string typeId, string label) { TypeId = typeId; Label = label; }
        public override string ToString() => Label;
    }

    /// <summary>What only Revit can give the browser for the parameter standard (no Revit types).</summary>
    public sealed class StandardsHost
    {
        /// <summary>The running Revit's year: a fix runs only in the library's year.</summary>
        public int RevitYear { get; set; }
        /// <summary>Revit's parameter groups, Other included, sorted by label.</summary>
        public IReadOnlyList<ParameterGroupOption> Groups { get; set; } = Array.Empty<ParameterGroupOption>();
        /// <summary>Fixes one library family (called from a background thread).</summary>
        public Func<FixRequest, FixResult> FixFamily { get; set; } = _ => new FixResult { Outcome = FixOutcome.Failed };
    }

    /// <summary>One category in a rule's Applies to list.</summary>
    public sealed class CategoryChoice : ViewModelBase
    {
        private bool _isChecked;
        public string Name { get; }
        public bool IsChecked { get => _isChecked; set => SetProperty(ref _isChecked, value); }
        public CategoryChoice(string name, bool isChecked) { Name = name; _isChecked = isChecked; }
        public override string ToString() => Name;
    }

    /// <summary>One row of the Standards page.</summary>
    public sealed class RuleRowViewModel : ViewModelBase
    {
        private readonly StandardsViewModel _owner;
        private ParameterGroupOption _group;
        private int _kindIndex;

        public ParameterRule Rule { get; }
        public string Name => Rule.Name;
        public string DataType => Rule.DataType;
        public ObservableCollection<CategoryChoice> Categories { get; } = new();

        public ParameterGroupOption Group
        {
            get => _group;
            set
            {
                if (value == null || value.TypeId == _group.TypeId) return;
                SetProperty(ref _group, value);
                Rule.GroupTypeId = value.TypeId;
                _owner.Changed();
            }
        }

        /// <summary>0 = type, 1 = instance (the ComboBox's index).</summary>
        public int KindIndex
        {
            get => _kindIndex;
            set
            {
                if (value == _kindIndex) return;
                SetProperty(ref _kindIndex, value);
                Rule.IsInstance = value == 1;
                _owner.Changed();
            }
        }

        public string CategoriesText => Rule.Categories.Count == 0 ? "All categories" : string.Join(", ", Rule.Categories);

        public RuleRowViewModel(StandardsViewModel owner, ParameterRule rule, IReadOnlyList<string> allCategories)
        {
            _owner = owner;
            Rule = rule;
            _group = owner.GroupOf(rule.GroupTypeId);
            _kindIndex = rule.IsInstance ? 1 : 0;
            foreach (var c in allCategories.Union(rule.Categories, StringComparer.OrdinalIgnoreCase))
            {
                var choice = new CategoryChoice(c, rule.Categories.Contains(c, StringComparer.OrdinalIgnoreCase));
                choice.PropertyChanged += (_, __) =>
                {
                    Rule.Categories = Categories.Where(x => x.IsChecked).Select(x => x.Name).ToList();
                    OnPropertyChanged(nameof(CategoriesText));
                    _owner.Changed();
                };
                Categories.Add(choice);
            }
        }
    }

    /// <summary>
    /// The Standards page: the office's parameter standard, edited by the library's maintainer
    /// and kept in the library database. Changes are saved with Save, or before a fix runs, so
    /// each drop-down change doesn't make Desktop Connector upload the database again.
    /// </summary>
    public sealed class StandardsViewModel : ViewModelBase
    {
        private readonly string _databasePath;
        private readonly IReadOnlyList<ParameterGroupOption> _groups;
        private readonly IReadOnlyList<string> _categories;
        private readonly Action _onChanged;
        private bool _isDirty;
        private string? _error;
        private SharedParameterDefinition? _toAdd;
        private string _summary = "";

        public ObservableCollection<RuleRowViewModel> Rules { get; } = new();
        public IReadOnlyList<ParameterGroupOption> Groups => _groups;
        public string SharedParameterFile { get; }
        /// <summary>The file's parameters not on the standard yet.</summary>
        public ObservableCollection<SharedParameterDefinition> Available { get; } = new();
        private List<SharedParameterDefinition> _file = new();

        public SharedParameterDefinition? ToAdd { get => _toAdd; set => SetProperty(ref _toAdd, value); }
        public string? Error { get => _error; private set { SetProperty(ref _error, value); OnPropertyChanged(nameof(HasError)); } }
        public bool HasError => _error != null;
        public bool IsDirty { get => _isDirty; private set => SetProperty(ref _isDirty, value); }
        /// <summary>Counts over the families the list shows, set by the browser.</summary>
        public string Summary { get => _summary; set => SetProperty(ref _summary, value); }

        public ICommand AddCommand { get; }
        public ICommand RemoveCommand { get; }
        public ICommand SaveCommand { get; }

        public StandardsViewModel(string databasePath, string libraryFolder, IReadOnlyList<ParameterGroupOption> groups,
            IReadOnlyList<string> categories, Action onChanged)
        {
            _databasePath = databasePath;
            _groups = groups;
            _categories = categories;
            _onChanged = onChanged;
            SharedParameterFile = Path.Combine(libraryFolder, Core.FamilyBrowser.Standards.SharedParameterFile.OfficeRelativePath);
            try { _file = Core.FamilyBrowser.Standards.SharedParameterFile.Read(SharedParameterFile); }
            catch (IOException ex) { Error = ex.Message; }

            foreach (var rule in ParameterStandardStore.ReadAll(databasePath))
                Rules.Add(new RuleRowViewModel(this, rule, categories));
            RefreshAvailable();

            AddCommand = new RelayCommand(Add, () => ToAdd != null);
            RemoveCommand = new RelayCommand<RuleRowViewModel>(r => { if (r != null && Rules.Remove(r)) { RefreshAvailable(); Changed(); } });
            SaveCommand = new RelayCommand(() => Save(), () => IsDirty);
        }

        public IReadOnlyList<ParameterRule> CurrentRules => Rules.Select(r => r.Rule).ToList();

        internal ParameterGroupOption GroupOf(string typeId) =>
            _groups.FirstOrDefault(g => g.TypeId == typeId) ?? new ParameterGroupOption(typeId, typeId.Length == 0 ? ParameterStandard.OtherGroup : typeId);

        internal void Changed()
        {
            IsDirty = true;
            _onChanged();
        }

        private void Add()
        {
            var d = ToAdd;
            if (d == null) return;
            // A new rule starts as a type parameter in Other, for every category: the maintainer then picks.
            var rule = new ParameterRule { Guid = d.Guid, Name = d.Name, DataType = d.DataType, GroupTypeId = "" };
            Rules.Add(new RuleRowViewModel(this, rule, _categories));
            ToAdd = null;
            RefreshAvailable();
            Changed();
        }

        private void RefreshAvailable()
        {
            Available.Clear();
            foreach (var d in _file.Where(d => Rules.All(r => !string.Equals(r.Rule.Guid, d.Guid, StringComparison.OrdinalIgnoreCase)))
                                   .OrderBy(d => d.GroupName).ThenBy(d => d.Name))
                Available.Add(d);
        }

        /// <summary>Writes the standard to the library database. Returns the error, or null.</summary>
        public string? Save()
        {
            if (!IsDirty) return null;
            try
            {
                ParameterStandardStore.Save(_databasePath, CurrentRules);
                IsDirty = false;
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}
