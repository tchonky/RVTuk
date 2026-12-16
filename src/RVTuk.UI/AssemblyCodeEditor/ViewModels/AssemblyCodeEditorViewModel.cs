using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using RVTuk.Core.AssemblyCodeEditor;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.AssemblyCodeEditor.ViewModels
{
    /// <summary>
    /// The assembly code file as a tree, edited in memory until OK, and the codes this project's types
    /// use that the file lacks, each to be changed to a code of the file or cleared.
    /// </summary>
    public sealed class AssemblyCodeEditorViewModel : ViewModelBase
    {
        private readonly List<CodeNode> _all;
        private readonly IReadOnlyDictionary<string, int> _usage;
        private readonly Dictionary<string, string?> _fixes = new Dictionary<string, string?>(StringComparer.Ordinal);
        private readonly List<CodeNode> _deleted = new List<CodeNode>();
        private CodeNode? _selected;
        private string _search = "";
        private string? _error;

        /// <param name="usage">Types in the project by the code they carry.</param>
        /// <param name="canEdit">False when the file's folder cannot be written: the tree is read-only.</param>
        /// <param name="note">Shown above the tree when set: read-only, a new file, another file in the project.</param>
        public AssemblyCodeEditorViewModel(IEnumerable<AssemblyCode> codes, IReadOnlyDictionary<string, int> usage, bool canEdit, string? note)
        {
            _usage = usage;
            CanEdit = canEdit;
            Note = note;
            _all = codes.Select(k => new CodeNode(this, k.Key, k.Text, k.Parent, k.Category, isNew: false)).ToList();
            AddInsideCommand = new RelayCommand(() => Add(Selected?.Key ?? ""), () => CanEdit);
            AddBesideCommand = new RelayCommand(() => Add(Selected?.Parent ?? ""), () => CanEdit);
            DeleteCommand = new RelayCommand(Delete, () => CanEdit && Selected != null && !Children(Selected.Key).Any());
            Rebuild();
        }

        public bool CanEdit { get; }
        public string? Note { get; }
        public ObservableCollection<CodeNode> Roots { get; } = new ObservableCollection<CodeNode>();
        public ObservableCollection<MissingCode> Missing { get; } = new ObservableCollection<MissingCode>();
        public ICommand AddInsideCommand { get; }
        public ICommand AddBesideCommand { get; }
        public ICommand DeleteCommand { get; }

        public string Search
        {
            get => _search;
            set { SetProperty(ref _search, value ?? ""); Rebuild(); }
        }

        public CodeNode? Selected
        {
            get => _selected;
            set
            {
                SetProperty(ref _selected, value);
                Error = null;
                OnPropertyChanged(nameof(ParentChoices));
                OnPropertyChanged(nameof(SelectedInfo));
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(NoSelection));
            }
        }

        public bool HasSelection => Selected != null;
        public bool NoSelection => Selected == null;
        public bool HasNote => !string.IsNullOrEmpty(Note);

        public string? Error { get => _error; set => SetProperty(ref _error, value); }

        /// <summary>The headings the selected code may go under: not itself, nothing inside it.</summary>
        public IReadOnlyList<ParentChoice> ParentChoices => Selected == null
            ? (IReadOnlyList<ParentChoice>)Array.Empty<ParentChoice>()
            : new[] { new ParentChoice("", "(top level)") }
                .Concat(Sorted(_all.Where(n => !Inside(n.Key, Selected.Key))).Select(n => new ParentChoice(n.Key, n.Key + " — " + n.Text)))
                .ToList();

        public string SelectedInfo
        {
            get
            {
                if (Selected == null) return "";
                int used = UsedBy(Selected), kids = Children(Selected.Key).Count();
                var s = used > 0
                    ? $"Used by {used} types in this project. Renaming the code re-points them; deleting leaves them on Not in the file."
                    : "Not used in this project.";
                return kids > 0 ? s + $" Holds {kids} code{(kids > 1 ? "s" : "")}." : s;
            }
        }

        /// <summary>Every fix still to apply, whether or not the search shows its row.</summary>
        private IEnumerable<KeyValuePair<string, string>> Fixes => _fixes
            .Where(f => !_all.Any(n => n.Key == f.Key || n.OriginalKey == f.Key))
            .Select(f => new KeyValuePair<string, string>(f.Key, f.Value!));

        public string MissingHeader => Missing.Count(m => m.Choice == null) is var n && n > 0 ? $"Not in the file ({n})" : "Not in the file";

        public IReadOnlyList<string> Changes
        {
            get
            {
                var c = new List<string>();
                foreach (var n in _all)
                {
                    if (n.IsNew) { c.Add($"Add {n.Key} — {n.Text}"); continue; }
                    if (n.Key != n.OriginalKey) c.Add($"Rename {n.OriginalKey} → {n.Key}" + (UsedBy(n) > 0 ? $" ({UsedBy(n)} types re-pointed)" : ""));
                    if (n.Text != n.OriginalText) c.Add($"Description of {n.Key}: “{n.OriginalText}” → “{n.Text}”");
                    if (n.Parent != n.OriginalParent) c.Add($"Move {n.Key} under {(n.Parent.Length > 0 ? n.Parent : "the top level")}");
                }
                foreach (var d in _deleted) c.Add($"Delete {d.OriginalKey} — {d.OriginalText}");
                foreach (var f in Fixes)
                    c.Add(f.Value.Length > 0 ? $"Re-point {_usage[f.Key]} types from {f.Key} to {f.Value}" : $"Clear the code of {_usage[f.Key]} types ({f.Key})");
                return c;
            }
        }

        public string ChangesLabel => Changes.Count is var n && n > 0 ? $"{n} change{(n > 1 ? "s" : "")} to write" : "";

        /// <summary>What OK writes to the file, in the file's order, or null when the file is unchanged.</summary>
        public IReadOnlyList<AssemblyCode>? FileToWrite =>
            _deleted.Count == 0 && _all.All(n => !n.IsNew && n.Key == n.OriginalKey && n.Text == n.OriginalText && n.Parent == n.OriginalParent)
                ? null
                : _all.Select(n => new AssemblyCode { Key = n.Key, Text = n.Text, Parent = n.Parent, Category = n.Category }).ToList();

        /// <summary>Old key → new key ("" clears) for the project's types: renamed keys, and the fixes.</summary>
        public IReadOnlyDictionary<string, string> Repoint
        {
            get
            {
                var r = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var n in _all.Where(n => !n.IsNew && n.Key != n.OriginalKey && UsedBy(n) > 0)) r[n.OriginalKey!] = n.Key;
                foreach (var f in Fixes) r[f.Key] = f.Value;
                return r;
            }
        }

        /// <summary>Why OK cannot write, or null.</summary>
        public string? Problem() => FileToWrite is { } list ? AssemblyCodeFile.Problem(list) : null;

        internal bool TryRename(CodeNode node, string key)
        {
            key = (key ?? "").Trim();
            if (key == node.Key) return true;
            if (key.Length == 0) { Error = "A code cannot be empty."; return false; }
            if (key.Contains("\t")) { Error = "A code cannot hold a tab."; return false; }
            if (_all.Any(n => n != node && n.Key == key)) { Error = $"Code {key} is already used."; return false; }
            foreach (var c in Children(node.Key).ToList()) c.SetParent(key);
            foreach (var f in _fixes.Where(f => f.Value == node.Key).ToList()) _fixes[f.Key] = key;
            Error = null;
            node.SetKey(key);
            Rebuild();
            return true;
        }

        internal void Moved() => Rebuild();
        internal void Edited() => Refresh();

        internal int UsedBy(CodeNode n) => n.OriginalKey != null && _usage.TryGetValue(n.OriginalKey, out var u) ? u : 0;

        public void SetFix(MissingCode m, string? choice)
        {
            if (choice == null) _fixes.Remove(m.Key); else _fixes[m.Key] = choice;
            m.Choice = choice;
            Refresh();
        }

        /// <summary>Codes, not headings, are what types are re-pointed to.</summary>
        public IReadOnlyList<ParentChoice> FixChoices =>
            Sorted(_all.Where(n => !Children(n.Key).Any())).Select(n => new ParentChoice(n.Key, n.Key + " — " + n.Text)).ToList();

        private void Add(string parent)
        {
            string key = parent.Length > 0 ? parent + " new" : "new";
            for (int i = 2; _all.Any(n => n.Key == key); i++) key = (parent.Length > 0 ? parent + " " : "") + "new " + i;
            var node = new CodeNode(this, key, "", parent, "", isNew: true);
            _all.Add(node);
            Search = "";
            Rebuild();
            Expand(parent);
            Selected = node;
            node.IsSelected = true;
        }

        private void Delete()
        {
            var n = Selected;
            if (n == null || Children(n.Key).Any()) return;
            _all.Remove(n);
            if (!n.IsNew) _deleted.Add(n);
            foreach (var f in _fixes.Where(f => f.Value == n.Key).ToList()) _fixes.Remove(f.Key);
            Selected = null;
            Rebuild();
        }

        private IEnumerable<CodeNode> Children(string key) => _all.Where(n => n.Parent == key);

        private static IEnumerable<CodeNode> Sorted(IEnumerable<CodeNode> nodes) =>
            nodes.OrderBy(n => n.Key, Comparer<string>.Create(AssemblyCodeFile.CompareKeys));

        /// <summary>True when <paramref name="key"/> is <paramref name="ancestor"/> or sits inside it.</summary>
        private bool Inside(string key, string ancestor)
        {
            var seen = new HashSet<string>();
            for (var k = key; k.Length > 0 && seen.Add(k); k = _all.FirstOrDefault(n => n.Key == k)?.Parent ?? "")
                if (k == ancestor) return true;
            return false;
        }

        private void Expand(string key)
        {
            for (var n = _all.FirstOrDefault(x => x.Key == key); n != null; n = _all.FirstOrDefault(x => x.Key == n.Parent))
                n.IsExpanded = true;
        }

        private static bool Matches(CodeNode n, string[] words) =>
            words.All(w => (n.Key + " " + n.Text).IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0);

        /// <summary>
        /// Lays the tree out again. A search keeps the matches and the headings above them, opened.
        /// </summary>
        private void Rebuild()
        {
            var words = _search.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<string>? show = null;
            if (words.Length > 0)
            {
                show = new HashSet<string>(StringComparer.Ordinal);
                foreach (var n in _all.Where(n => Matches(n, words)))
                    for (var k = n.Key; k.Length > 0 && show.Add(k); k = _all.FirstOrDefault(x => x.Key == k)?.Parent ?? "") { }
            }
            var known = new HashSet<string>(_all.Select(n => n.Key), StringComparer.Ordinal);
            List<CodeNode> Level(string parent, HashSet<string> seen) => Sorted(_all.Where(n => n.Parent == parent
                    && (show == null || show.Contains(n.Key)) && seen.Add(n.Key))).ToList();
            var placed = new HashSet<string>(StringComparer.Ordinal);
            void Fill(CodeNode n)
            {
                n.Children.Clear();
                foreach (var c in Level(n.Key, placed)) { n.Children.Add(c); Fill(c); }
                if (show != null) n.IsExpanded = true;
            }
            Roots.Clear();
            // A code whose heading is missing from the file still shows, at the top.
            foreach (var r in Sorted(_all.Where(n => (n.Parent.Length == 0 || !known.Contains(n.Parent))
                         && (show == null || show.Contains(n.Key)) && placed.Add(n.Key))))
            {
                Roots.Add(r);
                Fill(r);
            }

            var missing = _usage.Where(u => u.Value > 0 && !known.Contains(u.Key)
                    && !_all.Any(n => n.OriginalKey == u.Key && n.Key != u.Key))
                .OrderBy(u => u.Key, Comparer<string>.Create(AssemblyCodeFile.CompareKeys))
                .Where(u => words.Length == 0 || words.All(w => u.Key.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0))
                .Select(u => new MissingCode(this, u.Key, u.Value, _fixes.TryGetValue(u.Key, out var f) ? f : null))
                .ToList();
            Missing.Clear();
            foreach (var m in missing) Missing.Add(m);
            Refresh();
        }

        private void Refresh()
        {
            OnPropertyChanged(nameof(Changes));
            OnPropertyChanged(nameof(ChangesLabel));
            OnPropertyChanged(nameof(MissingHeader));
            OnPropertyChanged(nameof(FixChoices));
            OnPropertyChanged(nameof(ParentChoices));
            OnPropertyChanged(nameof(SelectedInfo));
        }
    }

    public sealed class ParentChoice
    {
        public ParentChoice(string key, string label) { Key = key; Label = label; }
        public string Key { get; }
        public string Label { get; }
    }

    /// <summary>One code of the file. <c>Original*</c> are null for a code added here.</summary>
    public sealed class CodeNode : ViewModelBase
    {
        private readonly AssemblyCodeEditorViewModel _owner;
        private string _key, _text, _parent;
        private bool _expanded, _selected;

        internal CodeNode(AssemblyCodeEditorViewModel owner, string key, string text, string parent, string category, bool isNew)
        {
            _owner = owner;
            _key = key; _text = text; _parent = parent; Category = category;
            if (!isNew) { OriginalKey = key; OriginalText = text; OriginalParent = parent; }
        }

        public string? OriginalKey { get; }
        public string? OriginalText { get; }
        public string? OriginalParent { get; }
        public string Category { get; }
        public bool IsNew => OriginalKey == null;
        public ObservableCollection<CodeNode> Children { get; } = new ObservableCollection<CodeNode>();

        /// <summary>Set from the key box: refused, with the reason in Error, when empty or taken.</summary>
        public string Key
        {
            get => _key;
            set { if (!_owner.TryRename(this, value)) OnPropertyChanged(); }
        }

        public string Text
        {
            get => _text;
            set { SetProperty(ref _text, value ?? ""); OnPropertyChanged(nameof(IsChanged)); _owner.Edited(); }
        }

        public string Parent
        {
            get => _parent;
            set { if (value == null || value == _parent) return; _parent = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsChanged)); _owner.Moved(); }
        }

        public string UsedLabel => _owner.UsedBy(this) is var u && u > 0 ? u.ToString() : "";
        public bool IsChanged => IsNew || _key != OriginalKey || _text != OriginalText || _parent != OriginalParent;
        public bool IsExpanded { get => _expanded; set => SetProperty(ref _expanded, value); }
        public bool IsSelected { get => _selected; set => SetProperty(ref _selected, value); }

        internal void SetKey(string key) { _key = key; OnPropertyChanged(nameof(Key)); OnPropertyChanged(nameof(IsChanged)); }
        internal void SetParent(string key) { _parent = key; OnPropertyChanged(nameof(Parent)); OnPropertyChanged(nameof(IsChanged)); }
    }

    /// <summary>A code types carry that the file lacks. Choice: null untouched, "" cleared, else the new key.</summary>
    public sealed class MissingCode : ViewModelBase
    {
        private readonly AssemblyCodeEditorViewModel _owner;
        private string? _choice;

        internal MissingCode(AssemblyCodeEditorViewModel owner, string key, int used, string? choice)
        {
            _owner = owner;
            Key = key;
            Used = used;
            _choice = choice;
            ClearCommand = new RelayCommand(() => _owner.SetFix(this, ""), () => _choice != "");
            UndoCommand = new RelayCommand(() => _owner.SetFix(this, null), () => _choice != null);
        }

        public string Key { get; }
        public int Used { get; }
        public ICommand ClearCommand { get; }
        public ICommand UndoCommand { get; }

        public string? Choice
        {
            get => _choice;
            set
            {
                if (_choice == value) return;
                _choice = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ChoiceKey));
                OnPropertyChanged(nameof(State));
            }
        }

        /// <summary>The combo's value: a key of the file; setting one chooses it.</summary>
        public string? ChoiceKey
        {
            get => string.IsNullOrEmpty(_choice) ? null : _choice;
            set { if (!string.IsNullOrEmpty(value) && value != _choice) _owner.SetFix(this, value); }
        }

        public string State => _choice == null ? "" : _choice.Length == 0 ? "Cleared" : "Re-pointed";
    }
}
