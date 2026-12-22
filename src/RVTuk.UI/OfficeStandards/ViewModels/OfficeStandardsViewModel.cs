using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using RVTuk.Core.OfficeStandards;
using RVTuk.Core.Shared.Graphics;
using RVTuk.UI.Shared.Controls;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.OfficeStandards.ViewModels
{
    public enum RowAction { None, Sync, Get }

    /// <summary>What a preview draws: a swatch, or a line sample.</summary>
    public sealed class Preview
    {
        public SwatchLook? Swatch { get; set; }
        public LinePatternInfo? Line { get; set; }
        public Rgb? LineColour { get; set; }
        public bool IsLine => Line != null;
        public bool IsSwatch => Swatch != null;
    }

    /// <summary>A line of the left list: Differs or missing, a group's heading, or a kind.</summary>
    public sealed class NavItem : ViewModelBase
    {
        private string _attention = "", _total = "";

        public NavItem(string label, StandardKind? kind, bool isHeading)
        {
            Label = label;
            Kind = kind;
            IsHeading = isHeading;
        }

        public string Label { get; }
        /// <summary>Null for Differs or missing, and for a heading.</summary>
        public StandardKind? Kind { get; }
        public bool IsHeading { get; }
        public bool IsAttention => Kind == null && !IsHeading;
        public string Attention { get => _attention; set => SetProperty(ref _attention, value); }
        public string Total { get => _total; set => SetProperty(ref _total, value); }
    }

    /// <summary>One field of the detail: one side's value beside the office's, which the maintainer edits.</summary>
    public sealed class FieldRow : ViewModelBase
    {
        private readonly Action<string>? _changed;
        private string _office;

        public FieldRow(FieldSpec spec, string left, string office, bool differs, IReadOnlyList<string>? choices, Action<string>? changed)
        {
            Spec = spec;
            Left = left;
            _office = office;
            Differs = differs;
            Choices = choices;
            _changed = changed;
        }

        public FieldSpec Spec { get; }
        public string Name => Spec.Name;
        /// <summary>This project's value, or the suggested one.</summary>
        public string Left { get; }
        public string Office
        {
            get => _office;
            set
            {
                SetProperty(ref _office, value ?? "");
                _changed?.Invoke(_office);
            }
        }
        public bool Differs { get; }
        public bool IsEditing => _changed != null;
        public IReadOnlyList<string>? Choices { get; }
        public bool HasChoices => IsEditing && Choices != null;
        public bool HasBox => IsEditing && Choices == null;
        public bool ShowsText => !IsEditing;
        public bool IsMultiline => Spec.Kind == FieldKind.Grids || Spec.Kind == FieldKind.Categories;
    }

    /// <summary>A pattern a type draws with, and what becomes of it.</summary>
    public sealed class NeedRow
    {
        public NeedRow(string name, string kind, string status)
        {
            Name = name;
            Kind = kind;
            Status = status;
        }

        public string Name { get; }
        public string Kind { get; }
        public string Status { get; }
    }

    /// <summary>One line of the list: a project's type, the office's, or the two matched.</summary>
    public sealed class RowViewModel : ViewModelBase
    {
        private readonly OfficeStandardsViewModel _owner;
        private RowAction _action;
        private bool _ticked;
        private string _sub = "";

        public RowViewModel(OfficeStandardsViewModel owner, StandardRow row, string? suggestedOn)
        {
            _owner = owner;
            Row = row;
            SuggestedOn = suggestedOn;
            Act = new RelayCommand(() => owner.Act(this));
        }

        public StandardRow Row { get; }
        public StandardKind Kind => Row.Kind;
        public RowState State => Row.State;
        public string Name => Row.Name;
        /// <summary>Keeps a row's Sync, Get, tick and selection across a rebuild.</summary>
        public string Key => Kind.Key + "|" + StandardsComparer.Key(Name);
        /// <summary>When this user suggested it, while the maintainer has not answered.</summary>
        public string? SuggestedOn { get; }
        public Preview? Mini { get; set; }
        public string Sub { get => _sub; set => SetProperty(ref _sub, value); }
        public bool IsFromOffice => State == RowState.OnlyInOffice;
        public bool IsHidden { get; set; }

        public RowAction Action
        {
            get => _action;
            set
            {
                if (_action == value) return;
                _action = value;
                OnPropertyChanged(nameof(Action));
                OnPropertyChanged(nameof(ButtonText));
                OnPropertyChanged(nameof(IsOn));
                _owner.ActionsChanged();
            }
        }

        public bool IsTicked
        {
            get => _ticked;
            set
            {
                SetProperty(ref _ticked, value);
                _owner.TicksChanged();
            }
        }
        public bool CanTick => State == RowState.OnlyInProject;
        public bool ShowsTick => CanTick && _owner.IsPicking;
        internal void PickingChanged() => OnPropertyChanged(nameof(ShowsTick));

        public string Chip => SuggestedOn != null ? "Suggested" : "";
        public bool HasChip => SuggestedOn != null;
        public bool IsOn => _action != RowAction.None;
        public bool HasButton => ((State == RowState.Differs || State == RowState.OnlyInOffice) && Row.Blocked == null)
                                 || (State == RowState.OnlyInProject && (_owner.IsMaintainer || SuggestedOn == null));
        public string ButtonText =>
            State == RowState.Differs ? (IsOn ? "✓ Sync" : "⟲ Sync")
            : State == RowState.OnlyInOffice ? (IsOn ? "✓ Get" : "⬇ Get")
            : _owner.IsMaintainer ? "⇪ Add" : "⇪ Suggest";
        public string ButtonTip =>
            State == RowState.Differs ? "Sync: take the office's " + Kind.Noun + ", on OK"
            : State == RowState.OnlyInOffice ? "Get: bring the office's " + Kind.Noun + " into this project, on OK"
            : _owner.IsMaintainer ? "Add it to the office library, now"
            : "Suggest it for the office library: its maintainer decides";
        public ICommand Act { get; }
    }

    /// <summary>The selected row, in full: previews, fields, what it draws with, and what can be done.</summary>
    public sealed class DetailViewModel : ViewModelBase
    {
        private readonly OfficeStandardsViewModel _owner;
        private StandardType? _draft;
        private string _editName = "", _editNote = "";

        public DetailViewModel(OfficeStandardsViewModel owner, RowViewModel row)
        {
            _owner = owner;
            Row = row;
            Fields = owner.FieldsOf(row.Kind, row.Row.Project?.Type, row.Row.Office, row.Row.Differences, null);
            Needs = owner.NeedsOf(row);
            Sync = new RelayCommand(() => Row.Action = Row.Action == RowAction.Sync ? RowAction.None : RowAction.Sync);
            Get = new RelayCommand(() => Row.Action = Row.Action == RowAction.Get ? RowAction.None : RowAction.Get);
            Update = new RelayCommand(() => owner.Update(Row));
            Add = new RelayCommand(() => owner.Add(Row));
            Suggest = new RelayCommand(() => owner.Suggest(Row));
            Edit = new RelayCommand(BeginEdit);
            Save = new RelayCommand(() => owner.SaveEdit(this));
            Cancel = new RelayCommand(() => owner.CancelEdit());
            Delete = new RelayCommand(() => owner.DeleteOffice(Row));
        }

        public RowViewModel Row { get; }
        private StandardRow R => Row.Row;
        private bool Maint => _owner.IsMaintainer;

        public string Title => Row.Name;
        public string Meta
        {
            get
            {
                var parts = new List<string> { char.ToUpperInvariant(Row.Kind.Noun[0]) + Row.Kind.Noun.Substring(1) };
                if (R.Project != null) parts.Add(Row.Kind.Uses(R.Project.Uses));
                if (R.Office != null && R.Office.FormerNames.Count > 0) parts.Add("the office called it " + string.Join(", ", R.Office.FormerNames) + " before");
                return string.Join(" · ", parts);
            }
        }

        public string Sentence
        {
            get
            {
                var o = R.Office;
                string saved = o == null ? "" : OfficeStandardsViewModel.Saved(o);
                string text;
                switch (R.State)
                {
                    case RowState.Same: text = "Same as the office library" + (saved.Length > 0 ? " (" + saved + ")." : "."); break;
                    case RowState.Differs:
                        text = R.Differences.Count > 0 ? "Differs from the office library." : "Its values are the office's.";
                        if (o!.Note.Length > 0) text += " The office's last change" + (saved.Length > 0 ? ", " + saved : "") + ": " + o.Note;
                        if ((R.Blocked ?? R.SyncLeaves) != null) text += " " + (R.Blocked ?? R.SyncLeaves);
                        break;
                    case RowState.OnlyInProject: text = "Only in this project: the office library has no " + Row.Kind.Noun + " of this name."; break;
                    default:
                        text = "In the office library" + (saved.Length > 0 ? " (" + saved + ")" : "") + ", not in this project yet.";
                        if (R.Blocked != null) text += " " + R.Blocked;
                        break;
                }
                if (R.Renamed)
                    text += " The office calls it " + o!.Name + " now" + (Row.Kind.CanRename ? "; Sync renames it." : "; Revit cannot rename a line style, so it keeps this name.");
                if (Row.SuggestedOn != null) text += " You suggested it on " + Row.SuggestedOn + "; it waits for the library's maintainer.";
                return text;
            }
        }

        public string ProjectLabel => R.State == RowState.Same ? "This project, same as the office library" : "This project";
        public Preview? ProjectPreview => R.Project == null ? null : _owner.Look(R.Project.Type, true);
        public bool HasProjectPreview => ProjectPreview != null;
        public string OfficeLabel => IsEditing ? "Office library, as edited" : "Office library" + (R.Office == null ? "" : ", " + OfficeStandardsViewModel.Saved(R.Office));
        public Preview? OfficePreview => IsEditing ? _owner.Look(_draft, false) : R.Office == null ? null : _owner.Look(R.Office, false);
        public bool HasOfficePreview => OfficePreview != null && (IsEditing || R.State != RowState.Same);

        public List<FieldRow> Fields { get; private set; }
        public List<NeedRow> Needs { get; }
        public bool HasNeeds => Needs.Count > 0;

        public bool ShowsSync => R.State == RowState.Differs && R.Blocked == null && !IsEditing;
        public string SyncText => Row.Action == RowAction.Sync ? "✓ Syncs on OK" : "⟲ Sync to the office's";
        public bool ShowsGet => R.State == RowState.OnlyInOffice && R.Blocked == null && !IsEditing;
        public string GetText => Row.Action == RowAction.Get ? "✓ Comes in on OK" : "⬇ Get";
        public bool ShowsUpdate => Maint && R.State == RowState.Differs && !IsEditing;
        public bool ShowsAdd => Maint && R.State == RowState.OnlyInProject;
        public bool ShowsSuggest => !Maint && Row.SuggestedOn == null && (R.State == RowState.OnlyInProject || R.State == RowState.Differs);
        public string SuggestText => R.State == RowState.Differs ? "⇪ Suggest this change" : "⇪ Suggest for the office";
        public bool ShowsEdit => Maint && R.Office != null && !IsEditing;

        public bool IsEditing => _draft != null;
        public bool NotEditing => _draft == null;
        public string EditName { get => _editName; set => SetProperty(ref _editName, value ?? ""); }
        public string EditNote { get => _editNote; set => SetProperty(ref _editNote, value ?? ""); }
        /// <summary>The office's type as edited so far.</summary>
        internal StandardType? Draft => _draft;

        public ICommand Sync { get; }
        public ICommand Get { get; }
        public ICommand Update { get; }
        public ICommand Add { get; }
        public ICommand Suggest { get; }
        public ICommand Edit { get; }
        public ICommand Save { get; }
        public ICommand Cancel { get; }
        public ICommand Delete { get; }

        private void BeginEdit()
        {
            _draft = R.Office!.Copy();
            EditName = _draft.Name;
            EditNote = "";
            Fields = _owner.FieldsOf(Row.Kind, R.Project?.Type, _draft, R.Differences, () => OnPropertyChanged(nameof(OfficePreview)));
            Refresh();
        }

        /// <summary>Every binding read again: the row's action changed, or editing began.</summary>
        internal void Refresh() => OnPropertyChanged(string.Empty);
    }

    /// <summary>A suggestion waiting for the maintainer, and the answers to it.</summary>
    public sealed class SuggestionViewModel : ViewModelBase
    {
        private string _reason = "";

        public SuggestionViewModel(OfficeStandardsViewModel owner, StandardSuggestion suggestion)
        {
            Suggestion = suggestion;
            Kind = StandardKind.Find(suggestion.Type.Kind)!;
            Office = owner.OfficeType(Kind.Key, suggestion.Type.Name);
            var t = suggestion.Type;
            Fields = owner.FieldsOf(Kind, t, Office, Office == null ? new string[0] : StandardsComparer.Differences(Kind, t, Office), null);
            Needs = suggestion.Types.Skip(1).Select(n => new NeedRow(n.Name, StandardKind.Find(n.Kind)!.Noun,
                owner.OfficeType(n.Kind, n.Name) == null ? "Comes along: the office lacks it" : "The office's own is kept")).ToList();
            Suggested = owner.Look(t, true);
            OfficePreview = Office == null ? null : owner.Look(Office, false);
            Accept = new RelayCommand(() => owner.Accept(this));
            Decline = new RelayCommand(() => owner.Decline(this));
        }

        public StandardSuggestion Suggestion { get; }
        public StandardKind Kind { get; }
        public StandardType? Office { get; }
        public string Name => Suggestion.Type.Name;
        public string Sub => Kind.Noun + " · " + Suggestion.Type.By + " · " + OfficeStandardsViewModel.Date(Suggestion.Type.SavedUtc);
        public string Meta => (Office == null ? "New " : "A change to the office's ") + Kind.Noun + ", suggested by "
                              + Suggestion.Type.By + " on " + OfficeStandardsViewModel.Date(Suggestion.Type.SavedUtc) + ".";
        public string Why => Suggestion.Type.Note;
        public bool HasWhy => Why.Length > 0;
        public Preview? Suggested { get; }
        public Preview? OfficePreview { get; }
        public bool HasOffice => Office != null;
        public List<FieldRow> Fields { get; }
        public List<NeedRow> Needs { get; }
        public bool HasNeeds => Needs.Count > 0;
        public string AcceptText => Office == null ? "⇪ Add to the office library" : "⇧ Update the office's to match";
        public string Reason { get => _reason; set => SetProperty(ref _reason, value ?? ""); }
        public ICommand Accept { get; }
        public ICommand Decline { get; }
    }

    /// <summary>
    /// Office Standards: the project's types of each kind beside the office library's. Sync and
    /// Get wait for OK (<see cref="Pending"/>), which applies them as one undo step; the library's
    /// maintainer adds, updates, edits and answers suggestions at once, as in the Material Browser.
    /// </summary>
    public sealed class OfficeStandardsViewModel : ViewModelBase
    {
        private static readonly Rgb Black = new Rgb(0, 0, 0);
        private readonly string _projectTitle;
        private readonly Dictionary<string, List<ProjectType>> _project;
        private readonly StandardsLibrary _library;
        private readonly Func<StandardType, string?>? _tryInRevit;
        private List<RowViewModel> _all = new List<RowViewModel>();
        private NavItem? _nav;
        private RowViewModel? _selected;
        private DetailViewModel? _detail;
        private SuggestionViewModel? _request;
        private string _query = "", _status = "";
        private bool _showOffice = true, _showUnused, _picking;

        /// <param name="project">The project's types by kind (<see cref="StandardKind.Key"/>).</param>
        /// <param name="tryInRevit">The maintainer's Save: makes the type in the project and rolls it back, saying why Revit refuses it, or null.</param>
        public OfficeStandardsViewModel(string projectTitle, Dictionary<string, List<ProjectType>> project,
            StandardsLibrary library, Func<StandardType, string?>? tryInRevit)
        {
            _projectTitle = projectTitle;
            _project = project;
            _library = library;
            _tryInRevit = tryInRevit;
            Nav = new List<NavItem> { new NavItem("Differs or missing", null, false) };
            foreach (var g in StandardKind.All.GroupBy(k => k.Group))
            {
                Nav.Add(new NavItem(g.Key, null, true));
                Nav.AddRange(g.Select(k => new NavItem(k.Label, k, false)));
            }
            _nav = Nav[0];
            var types = project.Values.SelectMany(l => l).Select(p => p.Type).ToList();
            _projectFills = Fills(types);
            _projectLines = Lines(types);
            SyncAll = new RelayCommand(DoSyncAll);
            AddAll = new RelayCommand(() => SetPicking(true));
            AddTicked = new RelayCommand(DoAddTicked);
            CancelPicking = new RelayCommand(() => SetPicking(false));
            Rebuild();
        }

        /// <summary>Set by the window: an error or a refusal, shown and acknowledged.</summary>
        public Action<string>? ShowMessage { get; set; }
        /// <summary>Set by the window: a yes or no before something the maintainer cannot undo here.</summary>
        public Func<string, bool>? Confirm { get; set; }

        public bool IsMaintainer => _library.IsAdmin;
        public string LibraryLine => !_library.IsAvailable ? "No office library is set on this PC: choose it in the Family Browser's settings."
            : IsMaintainer ? "Office library: you maintain it" : "Office library: read-only, synced by Desktop Connector";

        public List<NavItem> Nav { get; }
        public NavItem? SelectedNav
        {
            get => _nav;
            set
            {
                // A heading only names its group.
                if (value == null || value.IsHeading || value == _nav) return;
                _nav = value;
                OnPropertyChanged();
                Query = "";
                Refresh();
            }
        }

        public string Query
        {
            get => _query;
            set
            {
                if (_query == (value ?? "")) return;
                _query = value ?? "";
                OnPropertyChanged();
                Refresh();
            }
        }

        public bool ShowOffice
        {
            get => _showOffice;
            set { SetProperty(ref _showOffice, value); Refresh(); }
        }

        /// <summary>Off: the types only this project has that nothing uses, and imported leftovers, are left out of the lists and counts.</summary>
        public bool ShowUnused
        {
            get => _showUnused;
            set { SetProperty(ref _showUnused, value); Refresh(); }
        }

        public IReadOnlyList<RowViewModel> Rows { get; private set; } = new RowViewModel[0];
        public RowViewModel? Selected
        {
            get => _selected;
            set
            {
                if (value == _selected) return;
                _selected = value;
                OnPropertyChanged();
                Detail = value == null ? null : new DetailViewModel(this, value);
            }
        }

        public DetailViewModel? Detail
        {
            get => _detail;
            private set { _detail = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasDetail)); }
        }
        public bool HasDetail => _detail != null;

        public string ListTitle => _query.Length > 0 ? "Search" : _nav?.Label ?? "";
        public string ListCount => Rows.Count.ToString(CultureInfo.InvariantCulture);
        public bool IsEmpty => Rows.Count == 0;
        public string EmptyText => _query.Length > 0 ? "No type matches \"" + _query + "\"."
            : _nav?.Kind == null ? "Every type here matches the office library." : "No " + _nav.Kind.Label.ToLowerInvariant() + " here.";
        public string HiddenText { get; private set; } = "";
        public bool HasHidden => HiddenText.Length > 0;

        // ── The list's own buttons ──────────────────────────────────────────

        private List<RowViewModel> VisibleDiffering => Rows.Where(r => r.State == RowState.Differs && r.Row.Blocked == null).ToList();
        public bool ShowsSyncAll => !_picking && VisibleDiffering.Count > 1;
        public string SyncAllText
        {
            get
            {
                var d = VisibleDiffering;
                return (d.All(r => r.Action == RowAction.Sync) ? "✓ Sync all (" : "⟲ Sync all (") + d.Count + ")";
            }
        }
        public ICommand SyncAll { get; }

        public bool IsPicking => _picking;
        public bool ShowsAddAll => IsMaintainer && !_picking && Rows.Any(r => r.CanTick);
        public string AddTickedText => "⇪ Add the " + _all.Count(r => r.IsTicked && r.CanTick) + " ticked to the office library";
        public string PickingText => "Tick what the office library should have. "
            + (_showUnused ? "" : "Types nothing in this project uses are hidden: Show unused lists them, for the office template. ")
            + "What they draw with comes along.";
        public ICommand AddAll { get; }
        public ICommand AddTicked { get; }
        public ICommand CancelPicking { get; }

        // ── Requests: the maintainer's ─────────────────────────────────────

        public List<SuggestionViewModel> Requests { get; private set; } = new List<SuggestionViewModel>();
        public string RequestsHeader => "Requests (" + Requests.Count + ")";
        public bool HasNoRequests => Requests.Count == 0;
        public SuggestionViewModel? SelectedRequest
        {
            get => _request;
            set
            {
                SetProperty(ref _request, value);
                OnPropertyChanged(nameof(HasRequest));
            }
        }
        public bool HasRequest => _request != null;

        // ── OK ─────────────────────────────────────────────────────────────

        public List<PendingChange> Pending => _all.Where(r => r.Action != RowAction.None)
            .Select(r => new PendingChange(r.Kind, r.Row.Office!, r.Action == RowAction.Sync ? r.Row.Project : null)).ToList();

        public string PlanText
        {
            get
            {
                int syncs = _all.Count(r => r.Action == RowAction.Sync), gets = _all.Count(r => r.Action == RowAction.Get);
                if (syncs + gets == 0) return "Sync and Get wait here. OK does them all as one undo step; Cancel changes nothing.";
                var what = string.Join(" and ", new[] { syncs > 0 ? "sync " + syncs : "", gets > 0 ? "get " + gets : "" }.Where(x => x.Length > 0));
                return "OK will " + what + ", as one undo step. A pattern they draw with that this project lacks comes along.";
            }
        }

        public string Status { get => _status; private set => SetProperty(ref _status, value); }

        internal void ActionsChanged()
        {
            OnPropertyChanged(nameof(PlanText));
            OnPropertyChanged(nameof(SyncAllText));
            Status = "";
            _detail?.Refresh();
        }

        internal void TicksChanged() => OnPropertyChanged(nameof(AddTickedText));

        // ── Building the rows ──────────────────────────────────────────────

        private void Rebuild()
        {
            var actions = _all.Where(r => r.Action != RowAction.None).ToDictionary(r => r.Key, r => r.Action);
            var ticked = new HashSet<string>(_all.Where(r => r.IsTicked).Select(r => r.Key));
            var selected = _selected?.Key;
            // Read before the list changes: the list box clears its selection when its items do.
            var request = _request?.Suggestion.Id;
            var mine = new Dictionary<string, string>();
            foreach (var s in _library.Suggestions.Where(s => string.Equals(s.Type.By, _library.User, StringComparison.OrdinalIgnoreCase)))
                mine[s.Type.Kind + "|" + StandardsComparer.Key(s.Type.Name)] = Date(s.Type.SavedUtc);

            _officeFills = Fills(_library.Types);
            _officeLines = Lines(_library.Types);
            _all = StandardKind.All.SelectMany(k => StandardsComparer.Compare(k,
                    _project.TryGetValue(k.Key, out var p) ? p : new List<ProjectType>(), _library.Of(k.Key)))
                .Select(row =>
                {
                    mine.TryGetValue(row.Kind.Key + "|" + StandardsComparer.Key(row.Office?.Name ?? row.Name), out var on);
                    var r = new RowViewModel(this, row, on) { Mini = Look(row.Project?.Type ?? row.Office, row.Project != null) };
                    r.IsHidden = row.State == RowState.OnlyInProject
                                 && (row.Project!.Uses == 0 || row.Name.StartsWith("IMPORT-", StringComparison.OrdinalIgnoreCase));
                    return r;
                })
                .ToList();
            foreach (var r in _all)
                if (actions.TryGetValue(r.Key, out var a) && r.Row.Blocked == null
                    && ((a == RowAction.Sync && r.State == RowState.Differs) || (a == RowAction.Get && r.State == RowState.OnlyInOffice)))
                    r.Action = a;
            foreach (var r in _all)
                if (r.CanTick && ticked.Contains(r.Key)) r.IsTicked = true;

            Requests = IsMaintainer ? _library.Suggestions.Select(s => new SuggestionViewModel(this, s)).ToList() : new List<SuggestionViewModel>();
            OnPropertyChanged(nameof(Requests));
            OnPropertyChanged(nameof(RequestsHeader));
            OnPropertyChanged(nameof(HasNoRequests));
            SelectedRequest = Requests.FirstOrDefault(x => x.Suggestion.Id == request) ?? Requests.FirstOrDefault();

            _selected = null;
            Detail = null;
            Refresh(selected);
            ActionsChanged();
        }

        private static bool Needs(RowViewModel r) => r.State == RowState.Differs || r.State == RowState.OnlyInProject;

        private bool InView(RowViewModel r)
        {
            if (_query.Length > 0)
                return _query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .All(w => r.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
            return _nav?.Kind == null ? Needs(r) : r.Kind == _nav.Kind;
        }

        private void Refresh(string? keep = null)
        {
            keep ??= _selected?.Key;
            var pool = _all.Where(r => (_showOffice || r.State != RowState.OnlyInOffice) && (_showUnused || !r.IsHidden)).ToList();
            foreach (var n in Nav.Where(n => !n.IsHeading))
            {
                var mine = n.Kind == null ? pool : pool.Where(r => r.Kind == n.Kind).ToList();
                int attention = mine.Count(Needs);
                n.Attention = attention == 0 ? "" : attention.ToString(CultureInfo.InvariantCulture);
                n.Total = n.Kind == null ? "" : mine.Count.ToString(CultureInfo.InvariantCulture);
            }

            bool multi = _query.Length > 0 || _nav?.Kind == null;
            Rows = pool.Where(InView).ToList();
            foreach (var r in Rows) r.Sub = SubOf(r, multi);
            int hidden = _showUnused ? 0 : _all.Count(r => r.IsHidden && InView(r));
            HiddenText = hidden == 0 ? "" : hidden + (hidden == 1 ? " type" : " types")
                + " only in this project that nothing uses, or left over from an import, " + (hidden == 1 ? "is" : "are") + " hidden: Show unused lists them.";

            OnPropertyChanged(nameof(Rows));
            foreach (var name in new[] { nameof(ListTitle), nameof(ListCount), nameof(IsEmpty), nameof(EmptyText), nameof(HiddenText),
                         nameof(HasHidden), nameof(ShowsSyncAll), nameof(SyncAllText), nameof(ShowsAddAll), nameof(PickingText) })
                OnPropertyChanged(name);
            var next = Rows.FirstOrDefault(r => r.Key == keep) ?? Rows.FirstOrDefault();
            if (next != _selected) Selected = next;
            else OnPropertyChanged(nameof(Selected));
        }

        private static string SubOf(RowViewModel r, bool multi)
        {
            var parts = new List<string>();
            if (multi) parts.Add(r.Kind.Label);
            if (r.Row.Project != null) parts.Add(r.Kind.Uses(r.Row.Project.Uses));
            switch (r.State)
            {
                case RowState.Same: parts.Add(r.Row.Renamed ? "the office calls it " + r.Row.Office!.Name : "same as the office's"); break;
                case RowState.Differs: parts.Add(r.Row.Differences.Count == 0 ? "the office calls it " + r.Row.Office!.Name : "differs from the office's"); break;
                case RowState.OnlyInProject: parts.Add("this project only"); break;
                default: parts.Add("in the office library, not in this project"); break;
            }
            return string.Join(" · ", parts);
        }

        // ── What the rows and the detail show ──────────────────────────────

        /// <summary>The kind's fields, one side beside the office's. With <paramref name="changed"/>, the office's side is a draft being edited: each value goes into it as typed.</summary>
        internal List<FieldRow> FieldsOf(StandardKind kind, StandardType? left, StandardType? office, IReadOnlyList<string> differences, Action? changed) =>
            kind.Fields.Select(f => new FieldRow(f, left == null ? "—" : left.Get(f.Name), office == null ? "—" : office.Get(f.Name),
                differences.Contains(f.Name), changed == null ? null : ChoicesFor(f, office!.Get(f.Name)),
                changed == null || f.Kind == FieldKind.Fixed ? (Action<string>?)null : v => { office!.Set(f.Name, v); changed(); })).ToList();

        private IReadOnlyList<string>? ChoicesFor(FieldSpec f, string current)
        {
            IEnumerable<string>? list;
            switch (f.Kind)
            {
                case FieldKind.Pen: list = Enumerable.Range(1, 16).Select(i => i.ToString(CultureInfo.InvariantCulture)); break;
                case FieldKind.YesNo: list = new[] { "Yes", "No" }; break;
                case FieldKind.Choice: list = f.Choices; break;
                case FieldKind.LinePattern: list = new[] { FieldRules.SolidLine }.Concat(Names(StandardKind.LinePatternKey)); break;
                case FieldKind.DraftingPattern: list = new[] { "", FieldRules.SolidFill }.Concat(Names(StandardKind.DraftingPatternKey)); break;
                case FieldKind.FillPattern:
                    list = new[] { "", FieldRules.SolidFill }.Concat(Names(StandardKind.DraftingPatternKey))
                        .Concat(Names(StandardKind.ModelPatternKey).Select(n => FieldRules.FillPatternField(n, true)));
                    break;
                default: return null;
            }
            var choices = list.ToList();
            if (!choices.Contains(current)) choices.Add(current);
            return choices;
        }

        private IEnumerable<string> Names(string kind) => _library.Of(kind).Select(t => t.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase);

        internal List<NeedRow> NeedsOf(RowViewModel row)
        {
            var result = new List<NeedRow>();
            if (row.Row.Office != null)
            {
                foreach (var (kind, name) in row.Kind.References(row.Row.Office))
                {
                    var noun = StandardKind.Find(kind)!.Noun;
                    var mine = ProjectType(kind, name);
                    var office = OfficeType(kind, name);
                    result.Add(new NeedRow(name, noun, mine == null ? "This project lacks it: it comes along"
                        : office != null && StandardsComparer.Differences(StandardKind.Find(kind)!, mine, office).Count > 0
                            ? "In this project, but different: its own row" : "In this project"));
                }
            }
            else if (row.Row.Project != null)
            {
                foreach (var (kind, name) in row.Kind.References(row.Row.Project.Type))
                    result.Add(new NeedRow(name, StandardKind.Find(kind)!.Noun,
                        OfficeType(kind, name) == null ? "The office lacks it: it goes with it" : "In the office library"));
            }
            return result;
        }

        internal StandardType? OfficeType(string kind, string name) => _library.Find(kind, name);

        private StandardType? ProjectType(string kind, string name) =>
            _project.TryGetValue(kind, out var list) ? list.FirstOrDefault(p => StandardsComparer.Key(p.Type.Name) == StandardsComparer.Key(name))?.Type : null;

        // Patterns by kind and name, for drawing what draws with them: the project's own, and the library's.
        private readonly Dictionary<string, IReadOnlyList<PatternGrid>> _projectFills;
        private readonly Dictionary<string, double[]> _projectLines;
        private Dictionary<string, IReadOnlyList<PatternGrid>> _officeFills = new Dictionary<string, IReadOnlyList<PatternGrid>>();
        private Dictionary<string, double[]> _officeLines = new Dictionary<string, double[]>();

        private static Dictionary<string, IReadOnlyList<PatternGrid>> Fills(IEnumerable<StandardType> types) =>
            types.Where(t => t.Kind == StandardKind.DraftingPatternKey || t.Kind == StandardKind.ModelPatternKey)
                .GroupBy(t => t.Kind + "|" + StandardsComparer.Key(t.Name))
                .ToDictionary(g => g.Key, g => (IReadOnlyList<PatternGrid>)(PatternText.TryParseGrids(g.First().Get("Grids"), out var grids, out _) ? grids : new List<PatternGrid>()));

        private static Dictionary<string, double[]> Lines(IEnumerable<StandardType> types) =>
            types.Where(t => t.Kind == StandardKind.LinePatternKey)
                .GroupBy(t => StandardsComparer.Key(t.Name))
                .ToDictionary(g => g.Key, g => PatternText.SegmentFeet(g.First().Get("Segments")));

        /// <summary>How a type looks, the patterns it names found on its own side first: the project's for a project's type.</summary>
        internal Preview? Look(StandardType? t, bool project)
        {
            if (t == null) return null;
            switch (t.Kind)
            {
                case StandardKind.LinePatternKey:
                    return new Preview { Line = new LinePatternInfo { Name = t.Name, Segments = PatternText.SegmentFeet(t.Get("Segments")) }, LineColour = Black };
                case StandardKind.DraftingPatternKey:
                case StandardKind.ModelPatternKey:
                    return new Preview { Swatch = new SwatchLook { Foreground = Fill(t.Kind, PatternText.TryParseGrids(t.Get("Grids"), out var g, out _) ? g : new List<PatternGrid>()), ForegroundColour = Black } };
                case StandardKind.LineStyleKey:
                    return new Preview { Line = new LinePatternInfo { Segments = LineSegments(t.Get("Pattern"), project) }, LineColour = FieldRules.ParseColour(t.Get("Colour")) };
                case StandardKind.FilledRegionKey:
                    return new Preview
                    {
                        Swatch = new SwatchLook
                        {
                            Foreground = FillOf(t.Get("Foreground pattern"), project),
                            ForegroundColour = FieldRules.ParseColour(t.Get("Foreground colour")),
                            Background = FillOf(t.Get("Background pattern"), project),
                            BackgroundColour = FieldRules.ParseColour(t.Get("Background colour")),
                        },
                    };
                default:
                    return null;
            }
        }

        private static FillPatternInfo Fill(string kind, IReadOnlyList<PatternGrid> grids) =>
            new FillPatternInfo { Id = 0, IsDrafting = kind == StandardKind.DraftingPatternKey, Grids = grids };

        private FillPatternInfo? FillOf(string field, bool project)
        {
            if (string.Equals(field.Trim(), FieldRules.SolidFill, StringComparison.OrdinalIgnoreCase))
                return new FillPatternInfo { Id = 0, IsDrafting = true, IsSolid = true };
            var r = FieldRules.Reference(StandardKind.FilledRegions.Fields[0], field);
            if (r == null) return null;
            var key = r.Value.Kind + "|" + StandardsComparer.Key(r.Value.Name);
            var (first, second) = project ? (_projectFills, _officeFills) : (_officeFills, _projectFills);
            return first.TryGetValue(key, out var grids) || second.TryGetValue(key, out grids) ? Fill(r.Value.Kind, grids) : null;
        }

        private double[] LineSegments(string name, bool project)
        {
            var key = StandardsComparer.Key(name);
            var (first, second) = project ? (_projectLines, _officeLines) : (_officeLines, _projectLines);
            return first.TryGetValue(key, out var s) || second.TryGetValue(key, out s) ? s : new double[0];
        }

        internal static string Date(string utc) =>
            DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)
                ? d.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "";

        internal static string Saved(StandardType t)
        {
            var date = Date(t.SavedUtc);
            return date.Length == 0 ? "" : "saved " + date + (t.By.Length > 0 ? " by " + t.By : "");
        }

        // ── Doing ──────────────────────────────────────────────────────────

        internal void Act(RowViewModel row)
        {
            Selected = row;
            switch (row.State)
            {
                case RowState.Differs when row.Row.Blocked == null: row.Action = row.Action == RowAction.Sync ? RowAction.None : RowAction.Sync; break;
                case RowState.OnlyInOffice when row.Row.Blocked == null: row.Action = row.Action == RowAction.Get ? RowAction.None : RowAction.Get; break;
                case RowState.OnlyInProject:
                    if (IsMaintainer) Add(row);
                    else Suggest(row);
                    break;
            }
        }

        private void DoSyncAll()
        {
            var d = VisibleDiffering;
            var to = d.All(r => r.Action == RowAction.Sync) ? RowAction.None : RowAction.Sync;
            foreach (var r in d) r.Action = to;
        }

        /// <summary>The type, then what it draws with that the library lacks, from this project.</summary>
        private List<StandardType> WithNeeds(StandardKind kind, StandardType t)
        {
            var list = new List<StandardType> { t };
            foreach (var (k, n) in kind.References(t))
            {
                var mine = ProjectType(k, n);
                if (OfficeType(k, n) == null && mine != null && !list.Any(x => x.Kind == k && StandardsComparer.Key(x.Name) == StandardsComparer.Key(n)))
                    list.Add(mine.Copy());
            }
            return list;
        }

        /// <summary>The office's type with this project's values: what Update and Suggest this change send.</summary>
        private static StandardType FromProject(StandardRow row)
        {
            var t = row.Office!.Copy();
            foreach (var f in row.Kind.Fields) t.Set(f.Name, row.Project!.Type.Get(f.Name));
            return t;
        }

        internal void Add(RowViewModel row)
        {
            var t = row.Row.Project!.Type.Copy();
            t.Note = "Added from " + _projectTitle + ".";
            Done(Save(WithNeeds(row.Kind, t)), "Added " + row.Name + " to the office library. Every project can get it now.");
        }

        internal void Update(RowViewModel row)
        {
            var t = FromProject(row.Row);
            t.Note = "Updated from " + _projectTitle + ".";
            Done(Save(WithNeeds(row.Kind, t)), "The office's " + t.Name + " is now this project's. Other projects see ⟲ Sync.");
        }

        internal void Suggest(RowViewModel row)
        {
            var t = row.State == RowState.Differs ? FromProject(row.Row) : row.Row.Project!.Type.Copy();
            t.Note = (row.State == RowState.Differs ? "A change suggested from " : "Suggested from ") + _projectTitle + ".";
            Done(_library.Suggest(WithNeeds(row.Kind, t)), "Suggested " + t.Name + ". The library's maintainer decides.");
        }

        private string? Save(IReadOnlyList<StandardType> types) => _library.Save(types.Select(x => (x, (string?)null)).ToList());

        private void Done(string? error, string status)
        {
            if (error != null) { ShowMessage?.Invoke(error); return; }
            Rebuild();
            Status = status;
        }

        private void SetPicking(bool on)
        {
            _picking = on;
            foreach (var r in _all) r.IsTicked = on && r.CanTick && Rows.Contains(r);
            foreach (var r in _all) r.PickingChanged();
            foreach (var name in new[] { nameof(IsPicking), nameof(ShowsAddAll), nameof(ShowsSyncAll), nameof(AddTickedText), nameof(PickingText) })
                OnPropertyChanged(name);
        }

        private void DoAddTicked()
        {
            var ticked = _all.Where(r => r.IsTicked && r.CanTick).ToList();
            if (ticked.Count == 0) return;
            var types = new List<StandardType>();
            foreach (var r in ticked)
            {
                var t = r.Row.Project!.Type.Copy();
                t.Note = "Added from " + _projectTitle + ".";
                foreach (var x in WithNeeds(r.Kind, t))
                    if (!types.Any(y => y.Kind == x.Kind && StandardsComparer.Key(y.Name) == StandardsComparer.Key(x.Name))) types.Add(x);
            }
            var error = Save(types);
            if (error != null) { ShowMessage?.Invoke(error); return; }
            SetPicking(false);
            Rebuild();
            Status = "Added " + types.Count + (types.Count == 1 ? " type" : " types") + " to the office library.";
        }

        internal void SaveEdit(DetailViewModel d)
        {
            var draft = d.Draft!.Copy();
            draft.Name = d.EditName.Trim();
            if (d.EditNote.Trim().Length == 0) { ShowMessage?.Invoke("Write a note for the office: what changed, and why. Projects that differ read it."); return; }
            draft.Note = d.EditNote.Trim();
            var error = Check(draft) ?? _tryInRevit?.Invoke(draft);
            if (error != null) { ShowMessage?.Invoke(error); return; }
            error = _library.Save(new[] { (draft, (string?)d.Row.Row.Office!.Name) });
            Done(error, "Saved the office's " + draft.Name + ". Projects that differ see ⟲ Sync.");
        }

        // The library checks again on Save; this catches a value before Revit is asked to build it.
        private static string? Check(StandardType t)
        {
            if (t.Name.Length == 0) return "Give it a name.";
            foreach (var f in StandardKind.Find(t.Kind)!.Fields)
            {
                var e = FieldRules.Check(f, t.Get(f.Name));
                if (e != null) return e;
            }
            return null;
        }

        internal void CancelEdit()
        {
            var row = _selected;
            Selected = null;
            Selected = row;
        }

        internal void DeleteOffice(RowViewModel row)
        {
            var o = row.Row.Office!;
            if (Confirm?.Invoke("Delete " + o.Name + " from the office library? Every project stops being offered it, now.") != true) return;
            Done(_library.Delete(o.Kind, o.Name), "Deleted " + o.Name + " from the office library.");
        }

        internal void Accept(SuggestionViewModel s) => Done(_library.Accept(s.Suggestion),
            (s.Office == null ? "Added " : "Updated ") + s.Name + " in the office library.");

        internal void Decline(SuggestionViewModel s) => Done(_library.Decline(s.Suggestion, s.Reason),
            "Declined " + s.Name + ". The reason is kept with the suggestion.");
    }
}
