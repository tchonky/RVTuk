using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using RVTuk.Core.AutoDimensions;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.AutoDimensions.ViewModels
{
    /// <summary>One tab of the pane: the categories, dimension type and views of one plan kind.</summary>
    public class PlanTabViewModel : ViewModelBase
    {
        public PlanTabViewModel(PlanKind kind, string name)
        {
            Kind = kind;
            Name = name;
            foreach (var category in new[]
                     {
                         DimensionCategories.Walls, DimensionCategories.Doors,
                         DimensionCategories.Windows, DimensionCategories.Ceilings,
                     })
            {
                if (CategoryMask.Supported(kind).HasFlag(category))
                    Categories.Add(new CategoryOptionViewModel(category.ToString(), category));
            }
        }

        public PlanKind Kind { get; }
        public string Name { get; }
        public ObservableCollection<CategoryOptionViewModel> Categories { get; } = new();
        public ObservableCollection<LevelNodeViewModel> Levels { get; } = new();
        public ObservableCollection<DimensionTypeInfo> DimensionTypes { get; } = new();

        private DimensionTypeInfo? _selectedDimensionType;

        /// <summary>
        /// The type every dimension the run creates is given. Without it each target view
        /// contributes its own default, so one fan-out could produce several appearances — and
        /// "Show Opening Height", which prints a door's height under its width, is a property of
        /// the type, so choosing the type is the only way to reach it.
        /// </summary>
        public DimensionTypeInfo? SelectedDimensionType
        {
            get => _selectedDimensionType;
            set => SetProperty(ref _selectedDimensionType, value);
        }

        /// <summary>Nothing to run yet: no level here has lines, its own or borrowed.</summary>
        public bool NeedsLines => !Levels.Any(l => l.HasReferenceView);

        public int SelectedCategoryMask => Categories
            .Where(c => c.IsChecked)
            .Aggregate(0, (mask, c) => mask | CategoryMask.ToMask(c.Category));

        public List<long> CheckedViewIds => Levels
            .SelectMany(l => l.Views)
            .Where(v => v.IsChecked)
            .Select(v => v.ViewId)
            .ToList();

        public bool CanRun => SelectedCategoryMask != 0 && CheckedViewIds.Count > 0;

        public string Status
        {
            get
            {
                if (Levels.Count == 0)
                    return $"No {(Kind == PlanKind.Ceiling ? "ceiling plans" : "plan views")} with a level in this project.";

                return NeedsLines
                    ? "No reference view yet. Draw a _DP-Dim Outer or _DP-Dim Inner line in a plan, then press Update."
                    : $"{Levels.Count} level(s); {Levels.Count(l => l.HasNoReferenceView)} without a reference view.";
            }
        }

        /// <summary>
        /// Fills the tab. On a re-read of the same project (<paramref name="keepChoices"/>) what
        /// the user has chosen but not yet run stays; otherwise the tab starts from its last run.
        /// </summary>
        public void Populate(
            PlanTabScope scope, IReadOnlyList<DimensionTypeInfo> dimensionTypes, bool keepChoices)
        {
            // Only levels that already had lines carry the user's own ticks. A level that has just
            // got its first line starts from the defaults, like on first use.
            var before = keepChoices
                ? Levels.Where(l => l.HasReferenceView).ToDictionary(l => l.LevelId)
                : new Dictionary<long, LevelNodeViewModel>();
            var typeId = keepChoices ? SelectedDimensionType?.Id : scope.Selection?.DimensionTypeId;

            if (!keepChoices)
            {
                var categories = scope.Selection == null
                    ? CategoryMask.Supported(Kind)
                    : CategoryMask.FromMask(scope.Selection.CategoryMask, Kind);
                foreach (var option in Categories) option.IsChecked = categories.HasFlag(option.Category);
            }

            DimensionTypes.Clear();
            foreach (var dimensionType in dimensionTypes) DimensionTypes.Add(dimensionType);

            // The wanted type if it still exists, else the first — never nothing, or the run
            // button would sit enabled over a dropdown the user never touched.
            SelectedDimensionType =
                DimensionTypes.FirstOrDefault(t => t.Id == typeId) ?? DimensionTypes.FirstOrDefault();

            var saved = keepChoices || scope.Selection == null
                ? null
                : new HashSet<long>(scope.Selection.CheckedViewIds);

            Levels.Clear();
            foreach (var levelScope in scope.Levels)
            {
                var level = new LevelNodeViewModel(levelScope);
                before.TryGetValue(level.LevelId, out var old);
                if (old != null) level.IsExpanded = old.IsExpanded;

                foreach (var view in level.Views)
                {
                    view.IsChecked =
                        old != null ? old.Views.Any(v => v.ViewId == view.ViewId && v.IsChecked)
                        : saved != null ? saved.Contains(view.ViewId)
                        : view.IsReferenceView;
                }
                Levels.Add(level);
            }
        }
    }
}
