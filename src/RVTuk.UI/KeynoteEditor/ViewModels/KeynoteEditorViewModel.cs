using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using RVTuk.Core.KeynoteEditor;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.KeynoteEditor.ViewModels
{
    /// <summary>
    /// The keynote file as a tree, edited in memory until OK, and the keys this project's elements
    /// use that the file lacks, each to be changed to a keynote of the file or cleared.
    /// </summary>
    public sealed class KeynoteEditorViewModel : ViewModelBase
    {
        private readonly List<KeynoteNode> _all;
        private readonly IReadOnlyDictionary<string, int> _usage;
        private readonly Dictionary<string, string?> _fixes = new Dictionary<string, string?>(StringComparer.Ordinal);
        private readonly List<KeynoteNode> _deleted = new List<KeynoteNode>();
        private KeynoteNode? _selected;
        private string _search = "";
        private string? _error;

        /// <param name="usage">Elements in the project by the keynote key they carry.</param>
        /// <param name="canEdit">False when the file's folder cannot be written: the tree is read-only.</param>
        /// <param name="note">Shown above the tree when set: read-only, a new file, another file in the project.</param>
        public KeynoteEditorViewModel(IEnumerable<Keynote> keynotes, IReadOnlyDictionary<string, int> usage, bool canEdit, string? note)
        {
            _usage = usage;
            CanEdit = canEdit;
            Note = note;
            _all = keynotes.Select(k => new KeynoteNode(this, k.Key, k.Text, k.Parent, isNew: false)).ToList();
            AddInsideCommand = new RelayCommand(() => Add(Selected?.Key ?? ""), () => CanEdit);
            AddBesideCommand = new RelayCommand(() => Add(Selected?.Parent ?? ""), () => CanEdit);
            DeleteCommand = new RelayCommand(Delete, () => CanEdit && Selected != null && !Children(Selected.Key).Any());
            Rebuild();
        }

        public bool CanEdit { get; }
        public string? Note { get; }
        public ObservableCollection<KeynoteNode> Roots { get; } = new ObservableCollection<KeynoteNode>();
        public ObservableCollection<MissingKeynote> Missing { get; } = new ObservableCollection<MissingKeynote>();
        public ICommand AddInsideCommand { get; }
        public ICommand AddBesideCommand { get; }
        public ICommand DeleteCommand { get; }

        public string Search
        {
            get => _search;
            set { SetProperty(ref _search, value ?? ""); Rebuild(); }
        }

        public KeynoteNode? Selected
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

        /// <summary>The headings the selected keynote may go under: not itself, nothing inside it.</summary>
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
                    ? $"Used by {used} elements in this project. Renaming the key re-points them; deleting leaves them on Not in the file."
                    : "Not used in this project.";
                return kids > 0 ? s + $" Holds {kids} keynote{(kids > 1 ? "s" : "")}." : s;
            }
        }

        public string MissingHeader => Missing.Count(m => m.Choice == null) is var n && n > 0 ? $"Not in the file ({n})" : "Not in the file";

        public IReadOnlyList<string> Changes
        {
            get
            {
                var c = new List<string>();
                foreach (var n in _all)
                {
                    if (n.IsNew) { c.Add($"Add {n.Key} — {n.Text}"); continue; }
                    if (n.Key != n.OriginalKey) c.Add($"Rename {n.OriginalKey} → {n.Key}" + (UsedBy(n) > 0 ? $" ({UsedBy(n)} elements re-pointed)" : ""));
                    if (n.Text != n.OriginalText) c.Add($"Text of {n.Key}: “{n.OriginalText}” → “{n.Text}”");
                    if (n.Parent != n.OriginalParent) c.Add($"Move {n.Key} under {(n.Parent.Length > 0 ? n.Parent : "the top level")}");
                }
                foreach (var d in _deleted) c.Add($"Delete {d.OriginalKey} — {d.OriginalText}");
                foreach (var m in Missing.Where(m => m.Choice != null))
                    c.Add(m.Choice!.Length > 0 ? $"Re-point {m.Used} elements from {m.Key} to {m.Choice}" : $"Clear the keynote of {m.Used} elements ({m.Key})");
                return c;
            }
        }

        public string ChangesLabel => Changes.Count is var n && n > 0 ? $"{n} change{(n > 1 ? "s" : "")} to write" : "";

        /// <summary>What OK writes to the file, in the file's order, or null when the file is unchanged.</summary>
        public IReadOnlyList<Keynote>? FileToWrite =>
            _deleted.Count == 0 && _all.All(n => !n.IsNew && n.Key == n.OriginalKey && n.Text == n.OriginalText && n.Parent == n.OriginalParent)
                ? null
                : _all.Select(n => new Keynote { Key = n.Key, Text = n.Text, Parent = n.Parent }).ToList();

        /// <summary>Old key → new key ("" clears) for the project's elements: renamed keys, and the fixes.</summary>
        public IReadOnlyDictionary<string, string> Repoint
        {
            get
            {
                var r = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var n in _all.Where(n => !n.IsNew && n.Key != n.OriginalKey && UsedBy(n) > 0)) r[n.OriginalKey!] = n.Key;
                foreach (var m in Missing.Where(m => m.Choice != null)) r[m.Key] = m.Choice!;
                return r;
            }
        }

        /// <summary>Why OK cannot write, or null.</summary>
        public string? Problem() => FileToWrite is { } list ? KeynoteFile.Problem(list) : null;

        internal bool TryRename(KeynoteNode node, string key)
        {
            key = (key ?? "").Trim();
            if (key == node.Key) return true;
            if (key.Length == 0) { Error = "A key cannot be empty."; return false; }
            if (key.Contains("\t")) { Error = "A key cannot hold a tab."; return false; }
            if (_all.Any(n => n != node && n.Key == key)) { Error = $"Key {key} is already used."; return false; }
            foreach (var c in Children(node.Key).ToList()) c.SetParent(key);
            Error = null;
            node.SetKey(key);
            Rebuild();
            return true;
        }

        internal void Moved() => Rebuild();
        internal void Edited() => Refresh();

        internal int UsedBy(KeynoteNode n) => n.OriginalKey != null && _usage.TryGetValue(n.OriginalKey, out var u) ? u : 0;

        public void SetFix(MissingKeynote m, string? choice)
        {
            if (choice == null) _fixes.Remove(m.Key); else _fixes[m.Key] = choice;
            m.Choice = choice;
            Refresh();
        }

        /// <summary>Keynotes, not headings, are what elements are re-pointed to.</summary>
        public IReadOnlyList<ParentChoice> FixChoices =>
            Sorted(_all.Where(n => !Children(n.Key).Any())).Select(n => new ParentChoice(n.Key, n.Key + " — " + n.Text)).ToList();

        private void Add(string parent)
        {
            string key = parent.Length > 0 ? parent + " new" : "new";
            for (int i = 2; _all.Any(n => n.Key == key); i++) key = (parent.Length > 0 ? parent + " " : "") + "new " + i;
            var node = new KeynoteNode(this, key, "", parent, isNew: true);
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
            Selected = null;
            Rebuild();
        }

        private IEnumerable<KeynoteNode> Children(string key) => _all.Where(n => n.Parent == key);

        private static IEnumerable<KeynoteNode> Sorted(IEnumerable<KeynoteNode> nodes) =>
            nodes.OrderBy(n => n.Key, Comparer<string>.Create(KeynoteFile.CompareKeys));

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

        private static bool Matches(KeynoteNode n, string[] words) =>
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
            List<KeynoteNode> Level(string parent, HashSet<string> seen) => Sorted(_all.Where(n => n.Parent == parent
                    && (show == null || show.Contains(n.Key)) && seen.Add(n.Key))).ToList();
            var placed = new HashSet<string>(StringComparer.Ordinal);
            void Fill(KeynoteNode n)
            {
                n.Children.Clear();
                foreach (var c in Level(n.Key, placed)) { n.Children.Add(c); Fill(c); }
                if (show != null) n.IsExpanded = true;
            }
            Roots.Clear();
            // A keynote whose heading is missing from the file still shows, at the top.
            foreach (var r in Sorted(_all.Where(n => (n.Parent.Length == 0 || !known.Contains(n.Parent))
                         && (show == null || show.Contains(n.Key)) && placed.Add(n.Key))))
            {
                Roots.Add(r);
                Fill(r);
            }

            var missing = _usage.Where(u => u.Value > 0 && !known.Contains(u.Key)
                    && !_all.Any(n => n.OriginalKey == u.Key && n.Key != u.Key))
                .OrderBy(u => u.Key, Comparer<string>.Create(KeynoteFile.CompareKeys))
                .Where(u => words.Length == 0 || words.All(w => u.Key.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0))
                .Select(u => new MissingKeynote(this, u.Key, u.Value, _fixes.TryGetValue(u.Key, out var f) ? f : null))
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

    /// <summary>One keynote of the file. <c>Original*</c> are null for a keynote added here.</summary>
    public sealed class KeynoteNode : ViewModelBase
    {
        private readonly KeynoteEditorViewModel _owner;
        private string _key, _text, _parent;
        private bool _expanded, _selected;

        internal KeynoteNode(KeynoteEditorViewModel owner, string key, string text, string parent, bool isNew)
        {
            _owner = owner;
            _key = key; _text = text; _parent = parent;
            if (!isNew) { OriginalKey = key; OriginalText = text; OriginalParent = parent; }
        }

        public string? OriginalKey { get; }
        public string? OriginalText { get; }
        public string? OriginalParent { get; }
        public bool IsNew => OriginalKey == null;
        public ObservableCollection<KeynoteNode> Children { get; } = new ObservableCollection<KeynoteNode>();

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

    /// <summary>A key elements carry that the file lacks. Choice: null untouched, "" cleared, else the new key.</summary>
    public sealed class MissingKeynote : ViewModelBase
    {
        private readonly KeynoteEditorViewModel _owner;
        private string? _choice;

        internal MissingKeynote(KeynoteEditorViewModel owner, string key, int used, string? choice)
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
