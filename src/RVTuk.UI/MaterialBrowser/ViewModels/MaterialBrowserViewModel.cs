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
    /// and Configuration; a search over every field; Duplicate; edits held until OK.
    /// </summary>
    public sealed class MaterialBrowserViewModel : ViewModelBase
    {
        public const string WallsClass = "KK_Walls";
        internal const double ColumnWidth = 280, ColumnGap = 14, RowHeight = 28;

        private readonly List<MaterialRowViewModel> _rows;
        private readonly Dictionary<long, FillPatternInfo> _fills;
        private readonly Dictionary<long, LinePatternInfo> _lines;
        private readonly Dictionary<string, LineStyleInfo> _styles;
        private string _query = "";
        private MaterialRowViewModel? _selected;

        public MaterialBrowserViewModel(IEnumerable<MaterialRecord> materials,
            IReadOnlyList<FillPatternInfo> fillPatterns, IReadOnlyList<LinePatternInfo> linePatterns,
            IReadOnlyList<LineStyleInfo> lineStyles, IReadOnlyList<KeynoteInfo> keynotes,
            IEnumerable<MaterialFieldSetting>? savedFields, bool canChooseLineStyles, string? note)
        {
            FillPatterns = fillPatterns;
            LineStyles = lineStyles;
            Keynotes = keynotes;
            CanChooseLineStyles = canChooseLineStyles;
            Note = note;
            _fills = fillPatterns.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
            _lines = linePatterns.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First());
            _styles = lineStyles.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var list = materials.ToList();
            FieldSettings = new ObservableCollection<FieldSettingViewModel>(
                MaterialFieldLayout.Merge(savedFields, list.SelectMany(m => m.Fields.Select(f => f.Name)))
                    .Select(s => new FieldSettingViewModel(this, s)));

            _rows = list.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(m => new MaterialRowViewModel(this, m, m.Copy(), isNew: false)).ToList();

            ClassTabs = MaterialTabs.All.Select(t => new MaterialTabViewModel(this, t.Title, t.Class))
                .Append(new MaterialTabViewModel(this, MaterialTabs.OtherTitle, null)).ToList();
            AllTabs = ClassTabs.Cast<object>().Append(new ConfigurationTabViewModel(this)).ToList();
            Relayout();
        }

        public IReadOnlyList<MaterialTabViewModel> ClassTabs { get; }
        /// <summary>The class tabs, then Configuration.</summary>
        public IReadOnlyList<object> AllTabs { get; }
        public ObservableCollection<FieldSettingViewModel> FieldSettings { get; }
        public IReadOnlyList<FillPatternInfo> FillPatterns { get; }
        public IReadOnlyList<LineStyleInfo> LineStyles { get; }
        public IReadOnlyList<KeynoteInfo> Keynotes { get; }
        /// <summary>False when the library database, where the choice is kept, cannot be written here.</summary>
        public bool CanChooseLineStyles { get; }
        public string? Note { get; }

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

        public bool CanDuplicate => _selected != null;

        public IEnumerable<MaterialRowViewModel> Changed => _rows.Where(r => r.IsNew || r.IsChanged);

        public IEnumerable<MaterialFieldSetting> FieldSettingsToSave =>
            FieldSettings.Select(s => new MaterialFieldSetting { Name = s.Name, Show = s.Show });

        internal bool InTab(MaterialRowViewModel r, string? cls) => cls != null
            ? string.Equals(r.Original.Class, cls, StringComparison.OrdinalIgnoreCase)
            : !MaterialTabs.All.Any(t => string.Equals(r.Original.Class, t.Class, StringComparison.OrdinalIgnoreCase));

        internal FillPatternInfo? Fill(long id) => _fills.TryGetValue(id, out var p) ? p : null;
        internal LinePatternInfo? LinePattern(long id) => _lines.TryGetValue(id, out var p) ? p : null;
        public LinePatternInfo? LinePatternOf(LineStyleInfo s) => LinePattern(s.Look.PatternId);
        internal LineStyleInfo? Style(string name) => _styles.TryGetValue(name, out var s) ? s : null;

        internal void Refilter()
        {
            foreach (var t in ClassTabs)
                t.Refresh(_rows.Where(r => InTab(r, t.Class) && MaterialSearch.Matches(r.SearchText, _query)));
        }

        /// <summary>Re-lays every row's fields after the Configuration tab changed.</summary>
        internal void Relayout()
        {
            var shown = FieldSettings.Where(s => s.Show).Select(s => s.Name).ToList();
            var placed = MaterialFieldLayout.Place(shown);
            bool description = shown.Contains(MaterialFieldLayout.Description, StringComparer.OrdinalIgnoreCase);
            foreach (var r in _rows) r.Layout(placed, description);
            Refilter();
        }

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

        public bool NameTaken(string name) =>
            _rows.Any(r => string.Equals(r.Current.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Adds a copy of the selected material under <paramref name="name"/>, right after it; Revit makes it on OK.</summary>
        public void Duplicate(string name)
        {
            var source = _selected;
            if (source == null) return;
            var current = source.Current.Copy();
            current.Name = name;
            foreach (var f in current.Fields)
                if (string.Equals(f.Name, "Mark", StringComparison.OrdinalIgnoreCase)) f.Value = "";
            var copy = new MaterialRowViewModel(this, source.Current.Copy(), current, isNew: true) { SourceId = source.Current.Id };
            _rows.Insert(_rows.IndexOf(source) + 1, copy);
            Relayout();
            Selected = copy;
        }
    }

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
        public string Empty => string.IsNullOrWhiteSpace(_owner.Query) ? "No materials on this tab." : "No material matches the search.";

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
            Up = new RelayCommand(() => _owner.Move(this, -1), () => _owner.FieldSettings.IndexOf(this) > 0);
            Down = new RelayCommand(() => _owner.Move(this, 1),
                () => _owner.FieldSettings.IndexOf(this) < _owner.FieldSettings.Count - 1);
        }

        public string Name { get; }
        public string Hint => string.Equals(Name, MaterialFieldLayout.Description, StringComparison.OrdinalIgnoreCase)
            ? "always on top, two columns wide" : "";
        public RelayCommand Up { get; }
        public RelayCommand Down { get; }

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
        public bool IsComments => string.Equals(Name, MaterialFieldLayout.Comments, StringComparison.OrdinalIgnoreCase);
        public bool IsKeynote => string.Equals(Name, "Keynote", StringComparison.OrdinalIgnoreCase);
        public bool IsChanged => _row.IsNew || _field.Value != _original;

        public string Value
        {
            get => _field.Value;
            set
            {
                if (_field.Value == value) return;
                _field.Value = value ?? "";
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsChanged));
                _row.FieldEdited();
            }
        }
    }

    /// <summary>One material. <see cref="Current"/> is edited; <see cref="Original"/> is what the document holds.</summary>
    public sealed class MaterialRowViewModel : ViewModelBase
    {
        private readonly MaterialBrowserViewModel _owner;
        private bool _selected;

        internal MaterialRowViewModel(MaterialBrowserViewModel owner, MaterialRecord original, MaterialRecord current, bool isNew)
        {
            _owner = owner;
            Original = original;
            Current = current;
            IsNew = isNew;
        }

        public MaterialRecord Original { get; }
        public MaterialRecord Current { get; }
        /// <summary>A duplicate not yet in the project; <see cref="SourceId"/> is the material it copies.</summary>
        public bool IsNew { get; }
        public long SourceId { get; internal set; }

        public string Name => Current.Name;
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

        private string Value(string name) =>
            Current.Fields.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";

        /// <summary>"Keynote-Mark" above the name; one alone when the other is empty.</summary>
        public string KeynoteMark =>
            string.Join("-", new[] { Value("Keynote").Trim(), Value("Mark").Trim() }.Where(s => s.Length > 0));

        internal string SearchText => string.Join(" | ",
            new[] { Current.Name, Current.LineStyleName }.Concat(Current.Fields.Select(f => f.Value)));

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
        public string LineStyleLabel => Current.LineStyleName + (LineStyleExists ? "" : "  (not in this project yet)");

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

        internal void FieldEdited()
        {
            OnPropertyChanged(nameof(KeynoteMark));
            OnPropertyChanged(nameof(ShowsLine));
        }

        public bool CutChanged => !Current.Cut.SameAs(Original.Cut);
        public bool SurfaceChanged => !Current.Surface.SameAs(Original.Surface);
        public bool LineChanged => Current.LineStyleName != Original.LineStyleName;

        public IEnumerable<MaterialField> ChangedFields =>
            Current.Fields.Where((f, i) => f.Value != Original.Fields[i].Value);

        public bool IsChanged => CutChanged || SurfaceChanged || LineChanged || ChangedFields.Any();
    }
}
