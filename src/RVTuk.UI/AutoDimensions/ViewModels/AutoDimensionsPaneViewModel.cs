using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using RVTuk.Core.AutoDimensions;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.AutoDimensions.ViewModels
{
    /// <summary>
    /// The Auto Dimensions scope pane. Both Revit interactions arrive as delegates that block on
    /// an ExternalEvent ping-pong, so both are invoked from the thread pool and their results
    /// marshalled back through the dispatcher — never called on the WPF UI thread, which is
    /// Revit's main thread and would deadlock waiting for its own event.
    /// </summary>
    public class AutoDimensionsPaneViewModel : ViewModelBase
    {
        private readonly Func<AutoDimensionsScope> _discover;
        private readonly Func<PlanKind, int, IReadOnlyList<long>, long, string> _createDimensions;
        private readonly Dispatcher _dispatcher;
        private string? _projectKey;

        public AutoDimensionsPaneViewModel(
            Func<AutoDimensionsScope> discover,
            Func<PlanKind, int, IReadOnlyList<long>, long, string> createDimensions)
        {
            _discover = discover;
            _createDimensions = createDimensions;
            _dispatcher = Dispatcher.CurrentDispatcher;

            Tabs = new[]
            {
                new PlanTabViewModel(PlanKind.Floor, "Floor plans"),
                new PlanTabViewModel(PlanKind.Ceiling, "Ceiling plans"),
            };
            _selectedTab = Tabs[0];
            RefreshCommand = new RelayCommand(Refresh, () => !IsBusy);
            RunCommand = new RelayCommand(Run, () => !IsBusy && (SelectedTab.NeedsLines || SelectedTab.CanRun));
        }

        public IReadOnlyList<PlanTabViewModel> Tabs { get; }
        public RelayCommand RefreshCommand { get; }

        /// <summary>Create Dimensions for the open tab, or Update while it has no lines to run.</summary>
        public RelayCommand RunCommand { get; }
        public string RunLabel => SelectedTab.NeedsLines ? "Update" : "Create Dimensions";

        private PlanTabViewModel _selectedTab;
        public PlanTabViewModel SelectedTab
        {
            get => _selectedTab;
            set
            {
                if (value == null || value == _selectedTab) return;
                SetProperty(ref _selectedTab, value);
                OnPropertyChanged(nameof(RunLabel));
                if (!IsBusy) StatusMessage = value.Status;
            }
        }

        private string _statusMessage = "Open the pane to read this project's levels.";
        public string StatusMessage
        {
            get => _statusMessage;
            private set => SetProperty(ref _statusMessage, value);
        }

        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                SetProperty(ref _isBusy, value);
                // Changes when a background read ends, not on a click, so WPF would not re-ask.
                CommandManager.InvalidateRequerySuggested();
            }
        }

        /// <summary>Re-reads levels, views and the persisted selection. Returns immediately.</summary>
        public void Refresh()
        {
            if (IsBusy) return;

            IsBusy = true;
            StatusMessage = "Reading levels and views…";

            Task.Run(() =>
            {
                AutoDimensionsScope scope;
                try
                {
                    scope = _discover();
                }
                catch (Exception ex)
                {
                    _dispatcher.Invoke(() =>
                    {
                        StatusMessage = "Could not read the project: " + ex.Message;
                        IsBusy = false;
                    });
                    return;
                }

                _dispatcher.Invoke(() =>
                {
                    Populate(scope);
                    IsBusy = false;
                });
            });
        }

        private void Populate(AutoDimensionsScope scope)
        {
            var sameProject = scope.ProjectKey == _projectKey;
            _projectKey = scope.ProjectKey;

            Tabs[0].Populate(scope.Floor, scope.DimensionTypes, sameProject);
            Tabs[1].Populate(scope.Ceiling, scope.DimensionTypes, sameProject);

            OnPropertyChanged(nameof(RunLabel));
            StatusMessage = SelectedTab.Status;
        }

        private void Run()
        {
            if (SelectedTab.NeedsLines)
            {
                Refresh();
                return;
            }

            var kind = SelectedTab.Kind;
            var mask = SelectedTab.SelectedCategoryMask;
            var viewIds = SelectedTab.CheckedViewIds;
            var dimensionTypeId = SelectedTab.SelectedDimensionType?.Id ?? 0;

            IsBusy = true;
            StatusMessage = "Creating dimensions…";

            Task.Run(() =>
            {
                string summary;
                try
                {
                    summary = _createDimensions(kind, mask, viewIds, dimensionTypeId);
                }
                catch (Exception ex)
                {
                    summary = "Auto Dimensions failed: " + ex.Message;
                }

                _dispatcher.Invoke(() =>
                {
                    StatusMessage = summary;
                    IsBusy = false;
                });
            });
        }
    }
}
