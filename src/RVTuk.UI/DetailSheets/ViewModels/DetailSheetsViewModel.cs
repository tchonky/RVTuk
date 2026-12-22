using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;
using RVTuk.Core.DetailSheets;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.DetailSheets.ViewModels
{
    public enum DetailRowKind { Heading, Code, Key, Member, NoModel }

    /// <summary>A line of the My Model table: a heading of the assembly code tree, an item or series, a type inside a series, or a type with no Model.</summary>
    public sealed class DetailRow : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        private readonly DetailSheetsViewModel _owner;

        internal DetailRow(DetailSheetsViewModel owner, DetailRowKind kind) { _owner = owner; Kind = kind; }

        public DetailRowKind Kind { get; }
        public DetailKey? Key { get; internal set; }
        public DetailType? Type { get; internal set; }
        /// <summary>The heading's code, for folding.</summary>
        public string Heading { get; internal set; } = "";
        public string Code { get; internal set; } = "";
        public string Sub { get; internal set; } = "";
        public string Types { get; internal set; } = "";
        /// <summary>An item's sheet, numbered as OK leaves it; empty for none.</summary>
        public string Sheet { get; internal set; } = "";
        public string Problems { get; internal set; } = "";
        public double Indent { get; internal set; }
        /// <summary>The code cell's indent.</summary>
        public System.Windows.Thickness Margin => new System.Windows.Thickness(Indent * 12, 0, 0, 0);
        /// <summary>▸ or ▾ on a row that folds, else empty.</summary>
        public string Fold { get; internal set; } = "";
        public Brush Tint { get; internal set; } = Brushes.Transparent;
        public bool IsEditable => Kind == DetailRowKind.Key;
        /// <summary>A heading of the code tree: Compare's list never chooses one.</summary>
        public bool IsHeading => Kind == DetailRowKind.Heading || Kind == DetailRowKind.Code;
        public bool IsBold => Kind != DetailRowKind.Member;

        /// <summary>A field's text, bound as [id]: only an item or series row has any, and only it takes edits.</summary>
        public string this[string field]
        {
            get => Key?.Value(field) ?? "";
            set
            {
                if (Key == null || Key.Value(field) == (value ?? "").Trim()) return;
                Key.Values[field] = (value ?? "").Trim();
                // "no text" comes and goes with the texts; the rest of the table waits for the next rebuild.
                Problems = _owner.Problems(Key);
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Problems)));
                _owner.Edited();
            }
        }
    }

    /// <summary>
    /// The Detail Sheets window: the model's items by the office assembly code tree (My Model), the office
    /// library beside them (Compare, Library; <c>DetailSheetsViewModel.Library.cs</c>), and their sheets (Sheets;
    /// <c>DetailSheetsViewModel.Sheets.cs</c>). The model's changes wait for OK, which carries out <see cref="Plan"/>
    /// as one undo step; the library's maintainer saves at once.
    /// Every group starts folded (Daniel); a search or a filter shows its matches unfolded.
    /// </summary>
    public sealed partial class DetailSheetsViewModel : ViewModelBase
    {
        private readonly DetailProject _before;
        private readonly Dictionary<string, (string Text, string Parent)> _tree;
        private readonly HashSet<string> _folded = new HashSet<string>();
        private readonly HashSet<DetailKey> _open = new HashSet<DetailKey>();
        private string _search = "";
        private string _filter = "All";

        /// <param name="project">The model as read; the window edits it in place.</param>
        /// <param name="codes">The office assembly code file: code → (description, parent code).</param>
        /// <param name="note">Shown above the table, or null.</param>
        /// <param name="library">The office library; null shows it as not set up.</param>
        public DetailSheetsViewModel(DetailProject project, Dictionary<string, (string Text, string Parent)> codes, string? note,
            DetailLibrary? library = null)
        {
            Project = project;
            _before = project.Copy();
            _tree = codes;
            Note = note;
            Library = library;
            foreach (var t in project.Types) _folded.UnionWith(Path(t.AssemblyCode));
            Refresh();
        }

        public DetailProject Project { get; }
        public string? Note { get; }
        /// <summary>Where the window was, so the one that comes back after ⌖ Pick opens there.</summary>
        public System.Windows.Rect? Bounds { get; set; }
        public bool Maximized { get; set; }
        public ObservableCollection<DetailRow> Rows { get; } = new ObservableCollection<DetailRow>();
        public DetailPlan Plan => DetailPlan.Between(_before, Project);

        public string Search { get => _search; set { SetProperty(ref _search, value ?? ""); Refresh(); } }
        /// <summary>All, Errors, No Model or No sheet.</summary>
        public string Filter { get => _filter; set { SetProperty(ref _filter, value); Refresh(); } }

        public int ErrorCount => Project.Keys.Count(k => Problems(k).Length > 0) + Project.Types.Count(t => !DetailRules.IsModel(t.Model));
        public int NoModelCount => Project.Types.Count(t => !DetailRules.IsModel(t.Model));
        public string ChangesLabel
        {
            get
            {
                var p = Plan;
                int n = p.Create.Count + p.Rename.Count + p.Delete.Count + p.Models.Count + p.Write.Select(w => w.Id).Distinct().Count() + p.Sheets.Count;
                return n == 0 ? "" : $"{n} change{(n > 1 ? "s" : "")} to apply";
            }
        }

        internal void Edited() { OnPropertyChanged(nameof(ChangesLabel)); OnPropertyChanged(nameof(ErrorCount)); }

        // ── Folding ─────────────────────────────────────────────────────────

        public void Toggle(DetailRow r)
        {
            if (r.Kind == DetailRowKind.Key && r.Key != null && r.Key.IsSeries) { if (!_open.Remove(r.Key)) _open.Add(r.Key); }
            else if (r.Kind == DetailRowKind.Heading || r.Kind == DetailRowKind.Code) { if (!_folded.Remove(r.Heading)) _folded.Add(r.Heading); }
            else return;
            Refresh();
        }

        /// <summary>Opens the groups and series holding these types (the Revit selection on opening) and returns their rows.</summary>
        public List<DetailRow> Reveal(ICollection<long> typeIds)
        {
            foreach (var t in Project.Types.Where(t => typeIds.Contains(t.Id)))
            {
                _folded.ExceptWith(Path(t.AssemblyCode));
                if (DetailRules.KeyFor(Project, t) is { IsSeries: true } k) _open.Add(k);
            }
            Refresh();
            return Rows.Where(r => r.Type != null && typeIds.Contains(r.Type.Id)
                                   || r.Kind == DetailRowKind.Key && r.Key != null && !r.Key.IsSeries
                                      && DetailRules.Members(Project, r.Key).Any(t => typeIds.Contains(t.Id))).ToList();
        }

        // ── Changing ────────────────────────────────────────────────────────

        public List<FreeModel> FreeModels(DetailType t) => DetailRules.FreeModels(Project, t.AssemblyCode, t.Category);
        public string? ModelProblem(DetailType t, string m) => DetailRules.ModelProblem(Project, t, m);

        public void SetModel(DetailType t, string m)
        {
            if (DetailRules.SetModel(Project, t, m) is { IsSeries: true } k) _open.Add(k);
            _folded.ExceptWith(Path(t.AssemblyCode));
            Refresh();
        }

        /// <summary>The rows a Make series on these would join, or why it can't: one Assembly Code, one hundred.</summary>
        public (List<DetailKey> Keys, string? Problem) SeriesOf(IReadOnlyList<DetailKey> picked)
        {
            if (picked.Count == 0) return (new List<DetailKey>(), "Select one or more items first.");
            var ac = picked[0].AssemblyCode;
            if (picked.Any(k => k.AssemblyCode != ac || k.Category != picked[0].Category))
                return (new List<DetailKey>(), "A series holds the items of one Assembly Code, in one category.");
            var code = DetailRules.SeriesCode(picked[0].Code);
            if (picked.Any(k => DetailRules.SeriesCode(k.Code) != code))
                return (new List<DetailKey>(), "A series is one whole hundred: select the items of one hundred.");
            if (Project.Keys.FirstOrDefault(k => k.AssemblyCode == ac && k.Category != picked[0].Category && DetailRules.SeriesCode(k.Code) == code) is { } other)
                return (new List<DetailKey>(), other.IsSeries
                    ? $"{other.Name} is a series of another category, and a series is one category's: give these items Models outside that hundred."
                    : $"{other.Name}, of another category, is in the same hundred, and a series is one category's: give it a Model outside {ac} {code} first.");
            var all = Project.Keys.Where(k => k.AssemblyCode == ac && k.Category == picked[0].Category && k.Code.Length == code.Length && k.Code[0] == code[0])
                .OrderBy(k => k.IsSeries ? 0 : 1).ThenBy(k => k.Code, StringComparer.Ordinal).ToList();
            return (all, null);
        }

        public DetailKey MakeSeries(DetailKey textFrom, IReadOnlyList<DetailKey> all)
        {
            var model = all[0].Code.Replace('X', '1');
            var s = DetailRules.MakeSeries(Project, textFrom.AssemblyCode, model, new Dictionary<string, string>(textFrom.Values), textFrom.Category);
            _open.Add(s);
            Refresh();
            return s;
        }

        // ── The table ───────────────────────────────────────────────────────

        public string Problems(DetailKey k)
        {
            var p = new List<string>();
            if (DetailRules.Members(Project, k).Any(t => DetailRules.DuplicateOf(Project, t) != null)) p.Add("duplicate");
            if (DetailRules.ClashWith(Project, k) is { } s) p.Add("inside " + s.Name);
            if (Project.Keys.Any(o => o.Category != k.Category && o.Name == k.Name)) p.Add("code in another category too");
            if (!k.HasText) p.Add("no text");
            return string.Join(" · ", p);
        }

        /// <summary>The headings above a code, top first, ending with the code itself.</summary>
        private List<string> Path(string ac)
        {
            var path = new List<string> { ac };
            var seen = new HashSet<string> { ac };
            for (var c = ac; _tree.TryGetValue(c, out var e) && e.Parent.Length > 0 && seen.Add(e.Parent); c = e.Parent) path.Insert(0, e.Parent);
            return path;
        }

        private static bool Has(string text, string query) =>
            query.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>A shade per base category: Aluminium blue, Equipment green, Metal yellow, Wood brown (Daniel); others plain.</summary>
        private static Brush TintOf(string top)
        {
            var c = top.Length == 0 ? ' ' : char.ToUpperInvariant(top[0]);
            var colour = c switch
            {
                'A' => Color.FromRgb(0x2F, 0x35, 0x3D),
                'E' => Color.FromRgb(0x2F, 0x38, 0x30),
                'M' => Color.FromRgb(0x38, 0x36, 0x2A),
                'W' => Color.FromRgb(0x3A, 0x33, 0x2B),
                _ => Color.FromRgb(0x33, 0x33, 0x33),
            };
            var b = new SolidColorBrush(colour);
            b.Freeze();
            return b;
        }

        /// <summary>Raised before the rows are rebuilt, so the window can end an edit first.</summary>
        public event Action? Refreshing;

        public void Refresh()
        {
            Refreshing?.Invoke();
            Rows.Clear();
            bool unfoldAll = _search.Trim().Length > 0 || _filter != "All";
            var keysOf = Project.Keys.ToLookup(k => k.AssemblyCode);
            var bare = Project.Types.Where(t => !DetailRules.IsModel(t.Model)).ToLookup(t => t.AssemblyCode);
            var codes = Project.Types.Select(t => t.AssemblyCode).Concat(Project.Keys.Select(k => k.AssemblyCode)).Distinct()
                .OrderBy(c => c, Comparer<string>.Create(Core.AssemblyCodeEditor.AssemblyCodeFile.CompareKeys)).ToList();
            var shown = new HashSet<string>();
            var plan = Plan;

            foreach (var ac in codes)
            {
                var rows = new List<DetailRow>();
                foreach (var k in keysOf[ac].OrderBy(k => k.Code.Replace('X', '0'), StringComparer.Ordinal))
                {
                    var members = DetailRules.Members(Project, k);
                    var problems = Problems(k);
                    var sheet = SheetOf(k);
                    var after = sheet == null ? "" : plan.NumberAfter(sheet);
                    var number = sheet == null ? "" : after + (sheet.Id == 0 ? " (new)" : "") + (plan.Holder(Project, after, sheet) != null ? " (number taken)" : "");
                    if (_filter == "No Model" || _filter == "Errors" && problems.Length == 0 || _filter == "No sheet" && sheet != null) continue;
                    if (!Has(string.Join(" ", new[] { k.Name, number }.Concat(members.Select(t => t.Model + " " + t.Name)).Concat(k.Values.Values)), _search)) continue;
                    bool open = unfoldAll || _open.Contains(k);
                    int placed = members.Sum(t => t.Placed);
                    rows.Add(new DetailRow(this, DetailRowKind.Key)
                    {
                        Key = k, Code = k.Name, Problems = problems, Indent = 2, Sheet = number,
                        Sub = k.IsSeries ? $"{members.Count} items" : "",
                        Fold = k.IsSeries ? (open ? "▾" : "▸") : "",
                        Types = (k.IsSeries ? $"{members.Count} types" : string.Join(", ", members.Select(t => t.Name))) + $"  ×{placed}",
                    });
                    if (k.IsSeries && open)
                        foreach (var t in members)
                        {
                            var dup = DetailRules.DuplicateOf(Project, t);
                            rows.Add(new DetailRow(this, DetailRowKind.Member)
                            {
                                Type = t, Key = null, Code = t.Model, Sub = "×" + t.Placed, Indent = 4, Types = t.Name,
                                Problems = dup == null ? "" : "duplicate of " + dup.Name,
                            });
                        }
                }
                foreach (var t in bare[ac])
                    {
                        if (_filter == "No sheet" || !Has(t.AssemblyCode + " " + t.Name, _search)) continue;
                        rows.Add(new DetailRow(this, DetailRowKind.NoModel)
                        {
                            Type = t, Code = ac + " ?", Indent = 2, Types = t.Name + "  ×" + t.Placed, Problems = "no Model",
                        });
                    }
                if (rows.Count == 0) continue;

                // The headings above the code, then the code itself, each once.
                var path = Path(ac);
                var tint = TintOf(path[0]);
                bool hidden = false;
                for (int i = 0; i < path.Count && !hidden; i++)
                {
                    var h = path[i];
                    bool folded = !unfoldAll && _folded.Contains(h);
                    if (shown.Add(h))
                        Rows.Add(new DetailRow(this, i == path.Count - 1 ? DetailRowKind.Code : DetailRowKind.Heading)
                        {
                            Heading = h, Code = h, Indent = i * 1.5, Fold = folded ? "▸" : "▾", Tint = tint,
                            Types = _tree.TryGetValue(h, out var e) ? e.Text : (i == 0 && path.Count == 1 ? "not in the assembly code file" : ""),
                        });
                    hidden = folded;
                }
                if (hidden) continue;
                foreach (var r in rows) { r.Tint = tint; r.Indent += path.Count - 1; Rows.Add(r); }
            }
            OnPropertyChanged(nameof(ErrorCount));
            OnPropertyChanged(nameof(NoModelCount));
            OnPropertyChanged(nameof(NoSheetCount));
            OnPropertyChanged(nameof(ChangesLabel));
        }
    }
}
