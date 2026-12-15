using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using RVTuk.Core.MaterialBrowser;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.MaterialBrowser.ViewModels
{
    /// <summary>
    /// The browser, as designed on the HTML mock (2026-12-10): a tab per material class, Other,
    /// Requests (the library's maintainer only) and Configuration; a search over every field that
    /// also shows the office library's materials; read-only rows, edited one at a time after a
    /// right-click; edits to the project held until OK. Library actions (Add, Update, Suggest,
    /// accepting or ignoring a request) touch only the library, and happen at once.
    /// </summary>
    public sealed class MaterialBrowserViewModel : ViewModelBase
    {
        public const string WallsClass = "KK_Walls";
        internal const double ColumnWidth = 300, ColumnGap = 14, RowHeight = 28;

        private readonly List<MaterialRowViewModel> _rows;
        private readonly List<MaterialRowViewModel> _libraryRows = new List<MaterialRowViewModel>();
        private readonly List<MaterialRowViewModel> _requestRows = new List<MaterialRowViewModel>();
        private readonly Dictionary<long, FillPatternInfo> _fills;
        private readonly Dictionary<long, LinePatternInfo> _lines;
        private readonly Dictionary<string, LineStyleInfo> _styles;
        private string _query = "";
        private MaterialRowViewModel? _selected;
        private List<(string Name, int Column, int Row, int RowSpan)> _placed = new List<(string, int, int, int)>();
        private bool _description;

        public MaterialBrowserViewModel(IEnumerable<MaterialRecord> materials,
            IReadOnlyList<FillPatternInfo> fillPatterns, IReadOnlyList<LinePatternInfo> linePatterns,
            IReadOnlyList<LineStyleInfo> lineStyles,
            IEnumerable<MaterialFieldSetting>? savedFields, bool canChooseLineStyles, string? note,
            MaterialLibrary? library = null)
        {
            FillPatterns = fillPatterns;
            LineStyles = lineStyles;
            CanChooseLineStyles = canChooseLineStyles;
            Note = note;
            Library = library != null && library.IsAvailable ? library : null;
            _fills = fillPatterns.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
            _lines = linePatterns.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
            _styles = lineStyles.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var list = materials.ToList();
            var names = list.SelectMany(m => m.Fields.Select(f => f.Name));
            FieldSettings = new ObservableCollection<FieldSettingViewModel>(
                MaterialFieldLayout.Merge(savedFields, names).Select(s => new FieldSettingViewModel(this, s)));

            _rows = list.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(m => new MaterialRowViewModel(this, m, m.Copy(), RowKind.Model, isNew: false)).ToList();
            if (Library != null)
            {
                _libraryRows.AddRange(Library.Entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(e => new MaterialRowViewModel(this, e, e, RowKind.Library, isNew: false)));
                _requestRows.AddRange(Library.Suggestions.Select(s =>
                    new MaterialRowViewModel(this, s.Record, s.Record, RowKind.Request, isNew: false) { Suggestion = s }));
            }

            ClassTabs = MaterialTabs.All.Select(t => new MaterialTabViewModel(this, t.Title, t.Class))
                .Append(new MaterialTabViewModel(this, MaterialTabs.OtherTitle, null)).ToList();
            RequestsTab = new MaterialTabViewModel(this, "Requests", null);
            var tabs = ClassTabs.Cast<object>().ToList();
            if (IsAdmin) tabs.Add(RequestsTab);
            tabs.Add(new ConfigurationTabViewModel(this));
            AllTabs = tabs;
            Relayout();
        }

        public IReadOnlyList<MaterialTabViewModel> ClassTabs { get; }
        public MaterialTabViewModel RequestsTab { get; }
        /// <summary>The class tabs, Requests for the maintainer, then Configuration.</summary>
        public IReadOnlyList<object> AllTabs { get; }
        public ObservableCollection<FieldSettingViewModel> FieldSettings { get; }
        public IReadOnlyList<FillPatternInfo> FillPatterns { get; }
        public IReadOnlyList<LineStyleInfo> LineStyles { get; }
        /// <summary>False when the library database, where the choice is kept, cannot be written here.</summary>
        public bool CanChooseLineStyles { get; }
        public string? Note { get; }
        /// <summary>The office library; null when no library is set on this PC.</summary>
        public MaterialLibrary? Library { get; }
        public bool IsAdmin => Library?.IsAdmin == true;
        public bool HasLibrary => Library != null;

        private bool _showLibrary = true;
        /// <summary>The Configuration tab's switch: list the office library's materials the project lacks, or hide them.</summary>
        public bool ShowLibrary
        {
            get => _showLibrary;
            set { SetProperty(ref _showLibrary, value); Refilter(); }
        }

        public string Query
        {
            get => _query;
            set { SetProperty(ref _query, value ?? ""); Refilter(); }
        }

        public MaterialRowViewModel? Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                if (_selected != null) _selected.IsSelected = false;
                _selected = value;
                if (value != null) value.IsSelected = true;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanDuplicate));
            }
        }

        public bool CanDuplicate => _selected != null && _selected.Kind == RowKind.Model;

        public IEnumerable<MaterialRowViewModel> Changed => _rows.Where(r => !r.IsDeleted && (r.IsNew || r.IsChanged));

        /// <summary>A material being edited, of the project or the library; null when none is.</summary>
        public MaterialRowViewModel? EditingRow => _rows.Concat(_libraryRows).FirstOrDefault(r => r.IsEditing);

        /// <summary>The project's materials marked Delete, deleted on OK.</summary>
        public IEnumerable<long> Deleted => _rows.Where(r => r.IsDeleted).Select(r => r.Original.Id);

        /// <summary>Right-click, Delete: a material not yet made just goes; the project's own is marked, deleted on OK.</summary>
        public void Delete(MaterialRowViewModel row)
        {
            if (row.IsNew) { _rows.Remove(row); if (_selected == row) Selected = null; }
            else row.IsDeleted = true;
            Refilter();
        }

        /// <summary>The maintainer's ✓ on a library material: saved to the library now, under its new name if renamed.</summary>
        public string? SaveLibraryEdit(MaterialRowViewModel row, string oldName) => Try(() =>
        {
            Library!.Save(row.Current);
            if (!string.Equals(oldName, row.Current.Name, StringComparison.OrdinalIgnoreCase)) Library.Delete(oldName);
            RefreshLibraryRows();
        });

        /// <summary>The maintainer's Delete on a library material: it leaves the library now.</summary>
        public string? DeleteFromLibrary(MaterialRowViewModel row) => Try(() =>
        {
            Library!.Delete(row.Current.Name);
            RefreshLibraryRows();
        });

        public IEnumerable<MaterialFieldSetting> FieldSettingsToSave =>
            FieldSettings.Select(s => new MaterialFieldSetting { Name = s.Name, Show = s.Show });

        internal bool InTab(MaterialRowViewModel r, string? cls)
        {
            var c = r.Current.Class;
            return cls != null
                ? string.Equals(c, cls, StringComparison.OrdinalIgnoreCase)
                : !MaterialTabs.All.Any(t => string.Equals(c, t.Class, StringComparison.OrdinalIgnoreCase));
        }

        internal FillPatternInfo? Fill(long id) => _fills.TryGetValue(id, out var p) ? p : null;
        internal LinePatternInfo? LinePattern(long id) => _lines.TryGetValue(id, out var p) ? p : null;
        public LinePatternInfo? LinePatternOf(LineStyleInfo s) => LinePattern(s.Look.PatternId);
        internal LineStyleInfo? Style(string name) => _styles.TryGetValue(name, out var s) ? s : null;

        private bool InProject(string name) =>
            _rows.Any(r => string.Equals(r.Current.Name, name, StringComparison.OrdinalIgnoreCase));

        internal void Refilter()
        {
            foreach (var t in ClassTabs)
                t.Refresh(_rows.Where(r => InTab(r, t.Class) && MaterialSearch.Matches(r.SearchText, _query))
                    .Concat(_showLibrary
                        ? _libraryRows.Where(r => !InProject(r.Name) && InTab(r, t.Class) && MaterialSearch.Matches(r.SearchText, _query))
                        : Enumerable.Empty<MaterialRowViewModel>()));
            RequestsTab.Refresh(_requestRows.Where(r => MaterialSearch.Matches(r.SearchText, _query)));
        }

        /// <summary>Re-lays every row's fields after the Configuration tab changed.</summary>
        internal void Relayout()
        {
            var shown = FieldSettings.Where(s => s.Show).Select(s => s.Name).ToList();
            _placed = MaterialFieldLayout.Place(shown);
            _description = shown.Contains(MaterialFieldLayout.Description, StringComparer.OrdinalIgnoreCase);
            foreach (var r in _rows.Concat(_libraryRows).Concat(_requestRows)) r.Layout(_placed, _description);
            Refilter();
        }

        internal void Relayout(MaterialRowViewModel r) => r.Layout(_placed, _description);

        internal void Move(FieldSettingViewModel s, int by)
        {
            int i = FieldSettings.IndexOf(s), j = i + by;
            if (j < 0 || j >= FieldSettings.Count) return;
            FieldSettings.Move(i, j);
            Relayout();
        }

        /// <summary>A name for a copy of <paramref name="name"/> that no material has yet.</summary>
        public string SuggestCopyName(string name)
        {
            for (int k = 2; ; k++)
            {
                var candidate = name + " " + k;
                if (!NameTaken(candidate)) return candidate;
            }
        }

        public bool NameTaken(string name, MaterialRowViewModel? except = null) =>
            (except?.Kind == RowKind.Library ? _libraryRows : _rows)
                .Any(r => r != except && string.Equals(r.Current.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Adds a copy of the selected material under <paramref name="name"/>, right after it; Revit makes it on OK.</summary>
        public void Duplicate(string name)
        {
            var source = _selected;
            if (source == null || source.Kind != RowKind.Model) return;
            var current = source.Current.Copy();
            current.Name = name;
            foreach (var f in current.Fields)
                if (string.Equals(f.Name, "Mark", StringComparison.OrdinalIgnoreCase)) f.Value = "";
            var copy = new MaterialRowViewModel(this, source.Current.Copy(), current, RowKind.Model, isNew: true) { SourceId = source.Current.Id };
            _rows.Insert(_rows.IndexOf(source) + 1, copy);
            Relayout(copy);
            Refilter();
            Selected = copy;
        }

        // ── The office library ──────────────────────────────────────────────

        /// <summary>⬇: the library's material into the project, made on OK.</summary>
        public void Download(MaterialRowViewModel libraryRow)
        {
            var entry = libraryRow.Current;
            if (InProject(entry.Name)) return;
            // Against an empty original, everything it carries counts as an edit to apply.
            var blank = new MaterialRecord
            {
                Name = entry.Name,
                Fields = entry.Fields.ConvertAll(f => new MaterialField { Name = f.Name, Value = "" }),
            };
            var row = new MaterialRowViewModel(this, blank, entry.Copy(), RowKind.Model, isNew: true) { FromLibrary = true };
            _rows.Add(row);
            Relayout(row);
            Refilter();
            Selected = row;
        }

        /// <summary>⟲: the project's material takes the library's version (on OK).</summary>
        public void Sync(MaterialRowViewModel row)
        {
            var entry = Library?.Find(row.Current.Name);
            if (entry == null) return;
            MaterialLibrary.CopyInto(entry, row.Current);
            row.Reload();
            Refilter();
        }

        /// <summary>⇪ Add and ⇧ Update, the maintainer's: the library takes the project's version now. Returns an error, or null.</summary>
        public string? SaveToLibrary(MaterialRowViewModel row) => Try(() =>
        {
            Library!.Save(row.Current);
            RefreshLibraryRows();
        });

        /// <summary>⇪ Suggest: a file for the maintainer. Returns an error, or null.</summary>
        public string? Suggest(MaterialRowViewModel row) => Try(() =>
        {
            Library!.Suggest(row.Current);
            row.Suggested = true;
            row.RefreshActions();
        });

        /// <summary>✓ on the Requests tab: into the library; ✕: put aside. Returns an error, or null.</summary>
        public string? Resolve(MaterialRowViewModel request, bool accept) => Try(() =>
        {
            if (accept) Library!.Accept(request.Suggestion!);
            else Library!.Ignore(request.Suggestion!);
            _requestRows.Remove(request);
            if (accept) RefreshLibraryRows();
            Refilter();
        });

        private void RefreshLibraryRows()
        {
            _libraryRows.Clear();
            _libraryRows.AddRange(Library!.Entries.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(e => new MaterialRowViewModel(this, e, e, RowKind.Library, isNew: false)));
            foreach (var r in _libraryRows) Relayout(r);
            foreach (var r in _rows) r.RefreshActions();
            Refilter();
        }

        private static string? Try(Action a)
        {
            try { a(); return null; }
            catch (Exception ex) { return ex.Message; }
        }
    }

    public enum RowKind { Model, Library, Request }

    public sealed class MaterialTabViewModel : ViewModelBase
    {
        private readonly MaterialBrowserViewModel _owner;
        private readonly string _title;

        public MaterialTabViewModel(MaterialBrowserViewModel owner, string title, string? cls)
        {
            _owner = owner;
            _title = title;
            Class = cls;
        }

        /// <summary>The class this tab shows; null for Other.</summary>
        public string? Class { get; }
        public string Header { get; private set; } = "";
        public IReadOnlyList<MaterialRowViewModel> Rows { get; private set; } = new MaterialRowViewModel[0];
        public bool IsEmpty => Rows.Count == 0;
        public string Empty => !string.IsNullOrWhiteSpace(_owner.Query) ? "No material matches the search."
            : this == _owner.RequestsTab ? "No suggestions waiting." : "No materials on this tab.";

        internal void Refresh(IEnumerable<MaterialRowViewModel> rows)
        {
            Rows = rows.ToList();
            Header = $"{_title} ({Rows.Count})";
            OnPropertyChanged(nameof(Rows));
            OnPropertyChanged(nameof(Header));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(Empty));
        }
    }

    public sealed class ConfigurationTabViewModel
    {
        public ConfigurationTabViewModel(MaterialBrowserViewModel owner) => Owner = owner;
        public string Header => "Configuration";
        public MaterialBrowserViewModel Owner { get; }
    }

    public sealed class FieldSettingViewModel : ViewModelBase
    {
        private readonly MaterialBrowserViewModel _owner;
        private bool _show;

        public FieldSettingViewModel(MaterialBrowserViewModel owner, MaterialFieldSetting s)
        {
            _owner = owner;
            Name = s.Name;
            _show = s.Show;
        }

        public string Name { get; }
        public string Hint => string.Equals(Name, MaterialFieldLayout.Description, StringComparison.OrdinalIgnoreCase)
            ? "always on top, two columns wide" : "";
        /// <summary>Moves this parameter by <paramref name="by"/> places (Alt+Up/Down).</summary>
        public void MoveBy(int by) => _owner.Move(this, by);

        /// <summary>Moves this parameter to <paramref name="target"/>'s place (drag and drop).</summary>
        public void MoveOnto(FieldSettingViewModel target) =>
            _owner.Move(this, _owner.FieldSettings.IndexOf(target) - _owner.FieldSettings.IndexOf(this));

        public bool Show
        {
            get => _show;
            set { SetProperty(ref _show, value); _owner.Relayout(); }
        }
    }

    /// <summary>What a swatch draws: a foreground pattern over a background one, on white.</summary>
    public sealed class SwatchLook
    {
        public FillPatternInfo? Foreground { get; set; }
        public Rgb? ForegroundColour { get; set; }
        public FillPatternInfo? Background { get; set; }
        public Rgb? BackgroundColour { get; set; }
    }

    /// <summary>One parameter in a row, placed by <see cref="MaterialFieldLayout.Place"/>.</summary>
    public sealed class FieldCellViewModel : ViewModelBase
    {
        private readonly MaterialRowViewModel _row;
        private readonly MaterialField _field;
        private readonly string _original;

        internal FieldCellViewModel(MaterialRowViewModel row, MaterialField field, string original, int column, int rowIndex, int span)
        {
            _row = row;
            _field = field;
            _original = original;
            Left = column * (MaterialBrowserViewModel.ColumnWidth + MaterialBrowserViewModel.ColumnGap);
            Top = rowIndex * MaterialBrowserViewModel.RowHeight;
            Height = span * MaterialBrowserViewModel.RowHeight - 2;
        }

        public MaterialRowViewModel Row => _row;
        public string Name => _field.Name;
        public double Left { get; }
        public double Top { get; }
        public double Height { get; }
        /// <summary>One column; Description two, with the gap between them.</summary>
        public double Width => string.Equals(Name, MaterialFieldLayout.Description, StringComparison.OrdinalIgnoreCase)
            ? 2 * MaterialBrowserViewModel.ColumnWidth + MaterialBrowserViewModel.ColumnGap
            : MaterialBrowserViewModel.ColumnWidth;
        /// <summary>Only a row being edited takes typing (Daniel, 2026-12-10: right-click, Edit).</summary>
        public bool IsReadOnly => !_row.IsEditing;
        public bool IsChanged => _row.Kind == RowKind.Model && (_row.IsNew || _field.Value != _original);

        /// <summary>While ⟲ Sync is offered and this value differs from the library's: "Office library: …", shown as the box's tooltip and outline (Daniel, 2026-12-15).</summary>
        public string? LibraryTip
        {
            get
            {
                var lib = _row.OffLibrary?.Fields.FirstOrDefault(f => string.Equals(f.Name, Name, StringComparison.OrdinalIgnoreCase));
                if (lib == null || (lib.Value ?? "") == (_field.Value ?? "")) return null;
                return "Office library: " + (string.IsNullOrEmpty(lib.Value) ? "(empty)" : lib.Value);
            }
        }

        public bool DiffersFromLibrary => LibraryTip != null;

        internal void RefreshLibrary()
        {
            OnPropertyChanged(nameof(LibraryTip));
            OnPropertyChanged(nameof(DiffersFromLibrary));
        }

        public string Value
        {
            get => _field.Value;
            set
            {
                if (_field.Value == value) return;
                _field.Value = value ?? "";
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsChanged));
                _row.FieldEdited(_field);
            }
        }
    }

    /// <summary>
    /// One material: of the project (<see cref="RowKind.Model"/>), of the office library shown while
    /// searching, or a suggestion on the Requests tab. <see cref="Current"/> is edited;
    /// <see cref="Original"/> is what the document holds.
    /// </summary>
    public sealed class MaterialRowViewModel : ViewModelBase
    {
        private readonly MaterialBrowserViewModel _owner;
        private bool _selected, _editing, _deleted;
        private MaterialRecord? _snapshot;
        private string _nameError = "";

        internal MaterialRowViewModel(MaterialBrowserViewModel owner, MaterialRecord original, MaterialRecord current, RowKind kind, bool isNew)
        {
            _owner = owner;
            Original = original;
            Current = current;
            Kind = kind;
            IsNew = isNew;
        }

        public MaterialRecord Original { get; }
        public MaterialRecord Current { get; }
        public RowKind Kind { get; }
        public bool IsModel => Kind == RowKind.Model;
        /// <summary>Drawn highlighted and never edited: the library's, or a suggestion.</summary>
        public bool IsFromOffice => Kind != RowKind.Model;
        /// <summary>Not yet in the project: a duplicate of <see cref="SourceId"/>, or a download (<see cref="FromLibrary"/>).</summary>
        public bool IsNew { get; }
        public long SourceId { get; internal set; }
        public bool FromLibrary { get; internal set; }
        public bool Suggested { get; internal set; }
        public MaterialSuggestion? Suggestion { get; internal set; }

        public IReadOnlyList<FieldCellViewModel> Cells { get; private set; } = new FieldCellViewModel[0];
        public FieldCellViewModel? DescriptionCell { get; private set; }
        public bool HasDescription => DescriptionCell != null;
        public double CellsWidth { get; private set; }
        public double CellsHeight => MaterialFieldLayout.Rows * MaterialBrowserViewModel.RowHeight;

        public bool IsSelected
        {
            get => _selected;
            set => SetProperty(ref _selected, value);
        }

        // ── Name and editing ────────────────────────────────────────────────

        public string Name
        {
            get => Current.Name;
            set
            {
                var n = (value ?? "").Trim();
                NameError = n.Length == 0 ? "Give it a name."
                    : _owner.NameTaken(n, this) ? "A material of that name already exists." : "";
                if (NameError.Length == 0 && n != Current.Name)
                {
                    Current.Name = n;
                    OnPropertyChanged();
                }
            }
        }

        public string NameError
        {
            get => _nameError;
            private set { SetProperty(ref _nameError, value); OnPropertyChanged(nameof(HasNameError)); }
        }

        public bool HasNameError => _nameError.Length > 0;
        public bool NameChanged => Current.Name != Original.Name;

        public bool IsEditing
        {
            get => _editing;
            private set
            {
                if (_editing == value) return;
                SetProperty(ref _editing, value);
                _owner.Relayout(this);
                RefreshActions();
            }
        }

        /// <summary>Who may right-click, Edit: the project's materials, and the library's for its maintainer (Daniel, 2026-12-15).</summary>
        public bool CanEdit => !_editing && !_deleted && (Kind == RowKind.Model || (Kind == RowKind.Library && _owner.IsAdmin));

        /// <summary>Marked Delete: deleted from the project on OK; right-click, Restore takes it back.</summary>
        public bool IsDeleted
        {
            get => _deleted;
            set { SetProperty(ref _deleted, value); RefreshActions(); }
        }

        /// <summary>The name when Edit began: a library material renamed is saved under the new one and the old one goes.</summary>
        public string EditedFromName => _snapshot?.Name ?? Current.Name;

        public void BeginEdit()
        {
            if (!CanEdit) return;
            _snapshot = Current.Copy();
            IsEditing = true;
        }

        public void AcceptEdit()
        {
            NameError = "";
            IsEditing = false;
            _owner.Refilter();
        }

        public void CancelEdit()
        {
            if (_snapshot != null)
            {
                Current.Name = _snapshot.Name;
                Current.Class = _snapshot.Class;
                Current.Cut = _snapshot.Cut.Copy();
                Current.Surface = _snapshot.Surface.Copy();
                Current.LineStyleName = _snapshot.LineStyleName;
                for (int i = 0; i < Current.Fields.Count && i < _snapshot.Fields.Count; i++)
                    Current.Fields[i].Value = _snapshot.Fields[i].Value;
            }
            NameError = "";
            IsEditing = false;
            Reload();
            _owner.Refilter();
        }

        /// <summary>After <see cref="Current"/> changed under the row: redraw all of it.</summary>
        internal void Reload()
        {
            _owner.Relayout(this);
            foreach (var p in new[] { nameof(Name), nameof(CutLook), nameof(SurfaceLook), nameof(Mark), nameof(ShowsLine),
                         nameof(LinePattern), nameof(LineColour), nameof(LineStyleLabel) })
                OnPropertyChanged(p);
            RefreshActions();
        }

        private string Value(string name) =>
            Current.Fields.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";

        /// <summary>The Mark, above the name (the keynote went to a keynote tag, 2026-12-10).</summary>
        public string Mark => Value("Mark").Trim();

        internal string SearchText => string.Join(" | ",
            new[] { Current.Name, Current.LineStyleName }.Concat(Current.Fields.Select(f => f.Value)));

        // ── The button right of the parameters ─────────────────────────────

        private enum Act { None, Editing, Download, Request, Sync, Suggest, Add }
        private Act Action
        {
            get
            {
                if (_editing) return Act.Editing;
                if (Kind == RowKind.Library) return Act.Download;
                if (Kind == RowKind.Request) return Act.Request;
                if (_deleted) return Act.None;
                var library = _owner.Library;
                if (IsNew || library == null) return Act.None;
                var entry = library.Find(Current.Name);
                if (entry != null) return MaterialLibrary.Same(Current, entry) ? Act.None : Act.Sync;
                if (library.IsAdmin) return Act.Add;
                return Suggested ? Act.None : Act.Suggest;
            }
        }

        public bool ShowsEditButtons => Action == Act.Editing;
        public bool ShowsDownload => Action == Act.Download;
        public bool ShowsRequestButtons => Action == Act.Request;
        public bool ShowsSync => Action == Act.Sync;
        /// <summary>The maintainer's ⇧ beside ⟲: the library takes the project's version.</summary>
        public bool ShowsUpdate => Action == Act.Sync && _owner.IsAdmin;
        public bool ShowsSuggest => Action == Act.Suggest;
        public bool ShowsAdd => Action == Act.Add;

        public string ActionHint => Kind == RowKind.Request
                ? $"suggested by {Suggestion?.Material.By}, {ShortDate(Suggestion?.Material.SavedUtc)}"
            : Kind == RowKind.Library ? "office library"
            : _deleted ? "deleted on OK"
            : FromLibrary ? "from the library, loaded on OK"
            : Suggested ? "suggested, waiting for the library's maintainer"
            : "";

        private static string ShortDate(string? utc) =>
            DateTime.TryParse(utc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var d)
                ? d.ToLocalTime().ToString("d MMM") : "";

        internal void RefreshActions()
        {
            foreach (var p in new[] { nameof(ShowsEditButtons), nameof(ShowsDownload), nameof(ShowsRequestButtons), nameof(ShowsSync),
                         nameof(ShowsUpdate), nameof(ShowsSuggest), nameof(ShowsAdd), nameof(ActionHint),
                         nameof(CutLibraryTip), nameof(SurfaceLibraryTip) })
                OnPropertyChanged(p);
            foreach (var c in Cells) c.RefreshLibrary();
            DescriptionCell?.RefreshLibrary();
        }

        /// <summary>The library's version while ⟲ Sync is offered, else null: what differs from it is outlined.</summary>
        internal MaterialRecord? OffLibrary => ShowsSync ? _owner.Library?.Find(Current.Name) : null;
        public string? CutLibraryTip => PatternTip(Current.Cut, OffLibrary?.Cut);
        public string? SurfaceLibraryTip => PatternTip(Current.Surface, OffLibrary?.Surface);

        private string? PatternTip(PatternPair mine, PatternPair? lib)
        {
            if (lib == null || lib.SameAs(mine)) return null;
            string Slot(PatternSlot p) => (_owner.Fill(p.PatternId)?.Name ?? "<none>")
                + (p.Colour == null ? "" : $" RGB {p.Colour.R}-{p.Colour.G}-{p.Colour.B}");
            return "Office library: " + Slot(lib.Foreground)
                + (_owner.Fill(lib.Background.PatternId) != null ? " over " + Slot(lib.Background) : "");
        }

        // ── Patterns ────────────────────────────────────────────────────────
        public SwatchLook CutLook => Look(Current.Cut);
        public SwatchLook SurfaceLook => Look(Current.Surface);

        private SwatchLook Look(PatternPair p) => new SwatchLook
        {
            Foreground = _owner.Fill(p.Foreground.PatternId),
            ForegroundColour = p.Foreground.Colour,
            Background = _owner.Fill(p.Background.PatternId),
            BackgroundColour = p.Background.Colour,
        };

        public void SetCut(PatternPair p) { Current.Cut = p; OnPropertyChanged(nameof(CutLook)); }
        public void SetSurface(PatternPair p) { Current.Surface = p; OnPropertyChanged(nameof(SurfaceLook)); }

        // ── Finish line (KK_Walls only) ─────────────────────────────────────
        public bool ShowsLine => string.Equals(Value("Class"), MaterialBrowserViewModel.WallsClass, StringComparison.OrdinalIgnoreCase);
        public bool LineStyleExists => _owner.Style(Current.LineStyleName) != null;
        private PatternSlot LineLook => _owner.Style(Current.LineStyleName)?.Look ?? Current.NewLineLook;
        public LinePatternInfo? LinePattern => _owner.LinePattern(LineLook.PatternId);
        public Rgb? LineColour => LineLook.Colour;
        public string LineStyleLabel => Current.LineStyleName + (LineStyleExists || Current.LineStyleName.Length == 0 ? "" : "  (not in this project yet)");

        public void SetLineStyle(string name)
        {
            Current.LineStyleName = name;
            OnPropertyChanged(nameof(LinePattern));
            OnPropertyChanged(nameof(LineColour));
            OnPropertyChanged(nameof(LineStyleLabel));
        }

        // ── Fields ──────────────────────────────────────────────────────────
        internal void Layout(List<(string Name, int Column, int Row, int RowSpan)> placed, bool description)
        {
            FieldCellViewModel? Cell(string name, int c, int r, int span)
            {
                var f = Current.Fields.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (f == null) return null;
                var o = Original.Fields.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                return new FieldCellViewModel(this, f, o?.Value ?? "", c, r, span);
            }

            Cells = placed.Select(p => Cell(p.Name, p.Column, p.Row, p.RowSpan))
                .Where(c => c != null).Select(c => c!).ToList();
            DescriptionCell = description ? Cell(MaterialFieldLayout.Description, 0, 0, 1) : null;
            int columns = placed.Count == 0 ? 0 : placed.Max(p => p.Column) + 1;
            CellsWidth = Math.Max(0, columns * (MaterialBrowserViewModel.ColumnWidth + MaterialBrowserViewModel.ColumnGap)
                                     - MaterialBrowserViewModel.ColumnGap);
            OnPropertyChanged(nameof(Cells));
            OnPropertyChanged(nameof(DescriptionCell));
            OnPropertyChanged(nameof(HasDescription));
            OnPropertyChanged(nameof(CellsWidth));
        }

        internal void FieldEdited(MaterialField field)
        {
            if (string.Equals(field.Name, "Class", StringComparison.OrdinalIgnoreCase)) Current.Class = field.Value;
            OnPropertyChanged(nameof(Mark));
            OnPropertyChanged(nameof(ShowsLine));
        }

        public bool CutChanged => !Current.Cut.SameAs(Original.Cut);
        public bool SurfaceChanged => !Current.Surface.SameAs(Original.Surface);
        public bool LineChanged => Current.LineStyleName != Original.LineStyleName;

        public IEnumerable<MaterialField> ChangedFields =>
            Current.Fields.Where((f, i) => i >= Original.Fields.Count || f.Value != Original.Fields[i].Value);

        public bool IsChanged => NameChanged || CutChanged || SurfaceChanged || LineChanged || ChangedFields.Any();
    }
}
