using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media;
using RVTuk.Core.AssemblyCodeEditor;
using RVTuk.Core.DetailSheets;

namespace RVTuk.UI.DetailSheets.ViewModels
{
    public enum LibraryRowKind { Requests, Request, Code, Text }

    /// <summary>A line of the Library tab, or an entry of Compare's list of library texts. Read-only.</summary>
    public sealed class LibraryRow : INotifyPropertyChanged
    {
        // Never raised: implemented so WPF binds without the reflection path that keeps rows alive.
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }

        internal LibraryRow(LibraryRowKind kind) { Kind = kind; }

        public LibraryRowKind Kind { get; }
        public DetailText? Text { get; internal set; }
        public DetailSuggestion? Suggestion { get; internal set; }
        public string Name { get; internal set; } = "";
        public string Sub { get; internal set; } = "";
        public Brush Tint { get; internal set; } = Brushes.Transparent;
        public bool IsHeading => Kind == LibraryRowKind.Requests || Kind == LibraryRowKind.Code;
        public string this[string field] => Text?.Value(field) ?? "";
    }

    public sealed partial class DetailSheetsViewModel
    {
        private string _librarySearch = "";
        private string _compareSearch = "";
        private string _status = "";

        /// <summary>The office library; null when none could be read.</summary>
        public DetailLibrary? Library { get; }
        public bool IsMaintainer => Library?.IsAdmin == true;
        /// <summary>The tab the window shows: 0 My Model, 1 Compare, 2 Library, 3 Sheets; kept across ⌖ Pick.</summary>
        public int Tab { get; set; }
        /// <summary>Set by ⌖ Pick: the window closed so Revit can take a click, and opens again after it.</summary>
        public bool PickRequested { get; set; }

        /// <summary>What the last library action did.</summary>
        public string Status { get => _status; set => SetProperty(ref _status, value ?? ""); }

        public string SuggestLabel => IsMaintainer ? "+ Add a project text…" : "⇪ Suggest a project text…";
        public string LibraryHint =>
            Library?.IsAvailable != true ? "No office library on this PC: choose the library folder in the Family Browser's settings."
            : IsMaintainer ? "You maintain the office library: right-click a text to edit or delete it. Library changes are saved at once, OK or Cancel."
            : "The office library, read-only. ⇪ Suggest sends one of this project's texts to the library's maintainer.";

        // ── Library tab ─────────────────────────────────────────────────────

        public ObservableCollection<LibraryRow> LibraryRows { get; } = new ObservableCollection<LibraryRow>();
        public string LibrarySearch { get => _librarySearch; set { SetProperty(ref _librarySearch, value ?? ""); RefreshLibrary(); } }

        /// <summary>The maintainer's waiting suggestions first, then the texts under their Assembly Codes.</summary>
        public void RefreshLibrary()
        {
            LibraryRows.Clear();
            if (Library == null) return;
            if (IsMaintainer && Library.Suggestions.Count > 0)
            {
                LibraryRows.Add(new LibraryRow(LibraryRowKind.Requests)
                {
                    Name = "Requests", Sub = Library.Suggestions.Count + " suggestion" + (Library.Suggestions.Count > 1 ? "s" : "") + " waiting for you",
                });
                foreach (var s in Library.Suggestions)
                    LibraryRows.Add(new LibraryRow(LibraryRowKind.Request)
                    {
                        Suggestion = s, Text = s.Text, Name = s.Text.Name,
                        Sub = $"{s.Text.AssemblyCode} · from {s.From} · {s.By}, {(s.SavedUtc.Length >= 10 ? s.SavedUtc.Substring(0, 10) : s.SavedUtc)}",
                    });
            }
            foreach (var g in Library.Texts
                         .Where(t => Has(string.Join(" ", new[] { t.AssemblyCode, t.Name }.Concat(t.Values.Select(v => v.Value))), _librarySearch))
                         .GroupBy(t => t.AssemblyCode.Trim().ToUpperInvariant())
                         .OrderBy(g => g.Key, Comparer<string>.Create(AssemblyCodeFile.CompareKeys)))
            {
                var tint = TintOf(Path(g.Key)[0]);
                LibraryRows.Add(new LibraryRow(LibraryRowKind.Code)
                {
                    Name = g.Key, Tint = tint, Sub = _tree.TryGetValue(g.Key, out var e) ? e.Text : "",
                });
                foreach (var t in g.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
                    LibraryRows.Add(new LibraryRow(LibraryRowKind.Text) { Text = t, Name = t.Name, Tint = tint });
            }
        }

        /// <summary>The codes a new library text can take: the office file's, under a heading, and the model's.</summary>
        public List<string> TextCodes => _tree.Where(e => e.Value.Parent.Length > 0).Select(e => e.Key)
            .Concat(Project.Types.Select(t => t.AssemblyCode)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, Comparer<string>.Create(AssemblyCodeFile.CompareKeys)).ToList();

        /// <summary>This model's items of a code, for Apply to item.</summary>
        public List<DetailKey> KeysOf(string assemblyCode) => Project.Keys
            .Where(k => string.Equals(k.AssemblyCode, assemblyCode.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(k => k.Code.Replace('X', '0'), StringComparer.Ordinal).ToList();

        /// <summary>The items Suggest or Add can send: those with some text.</summary>
        public List<DetailKey> KeysWithText => Project.Keys.Where(k => k.HasText)
            .OrderBy(k => k.AssemblyCode, Comparer<string>.Create(AssemblyCodeFile.CompareKeys))
            .ThenBy(k => k.Code.Replace('X', '0'), StringComparer.Ordinal).ToList();

        /// <summary>Every field of a library text into an item (a series: all its items); it applies on OK, with the rest.</summary>
        public void ApplyText(DetailText text, DetailKey key)
        {
            Refreshing?.Invoke();
            DetailRules.CopyFrom(key, text);
            Status = $"{key.Name} now has the library's \"{text.Name}\" text. OK writes it to the model.";
            Refresh();
            RefreshCompare();
        }

        /// <summary>A project item's text into the library: the maintainer's at once, anybody else's as a suggestion.</summary>
        public string? SendText(DetailKey key, string name)
        {
            if (Library == null) return "No office library on this PC.";
            var text = DetailText.From(key, name);
            var error = IsMaintainer ? Library.Save(text) : Library.Suggest(text, key.Name);
            if (error != null) return error;
            Status = IsMaintainer ? $"\"{text.Name}\" is in the office library under {text.AssemblyCode}."
                : $"Suggested \"{text.Name}\": the library's maintainer finds it under Requests.";
            LibraryChanged();
            return null;
        }

        public string? SaveText(DetailText text)
        {
            var error = Library?.Save(text) ?? "No office library on this PC.";
            if (error == null) { Status = $"\"{text.Name.Trim()}\" saved in the office library."; LibraryChanged(); }
            return error;
        }

        public string? DeleteText(DetailText text)
        {
            var error = Library?.Delete(text) ?? "No office library on this PC.";
            if (error == null) { Status = $"\"{text.Name}\" deleted from the office library. Projects that copied it keep their text."; LibraryChanged(); }
            return error;
        }

        /// <summary>The maintainer's Add of a suggestion, as they corrected it in the dialog.</summary>
        public string? Accept(DetailSuggestion s, DetailText text)
        {
            if (Library == null) return "No office library on this PC.";
            var was = s.Text;
            s.Text = text;
            var error = Library.Accept(s);
            // Saved but its file not moved is still added: the lists show it, the dialog says the rest.
            if (Library.Texts.All(t => t.Id != s.Text.Id)) { s.Text = was; return error; }
            Status = $"\"{text.Name.Trim()}\" from {s.By} is in the office library.";
            LibraryChanged();
            return error;
        }

        public string? Decline(DetailSuggestion s, string reason)
        {
            var error = Library?.Decline(s, reason) ?? "No office library on this PC.";
            if (error == null) { Status = $"\"{s.Text.Name}\" declined; the reason is kept with the request."; LibraryChanged(); }
            return error;
        }

        private void LibraryChanged() { RefreshLibrary(); RefreshCompare(); }

        // ── Compare tab ─────────────────────────────────────────────────────

        /// <summary>The left list: the model's items and the types with no Model, under their codes.</summary>
        public ObservableCollection<DetailRow> CompareRows { get; } = new ObservableCollection<DetailRow>();
        /// <summary>The right list: the library's texts for the chosen item's code.</summary>
        public ObservableCollection<LibraryRow> CompareTexts { get; } = new ObservableCollection<LibraryRow>();
        public string CompareSearch { get => _compareSearch; set { SetProperty(ref _compareSearch, value ?? ""); RefreshCompare(); } }

        /// <summary>The item chosen on the left, or the type with no Model; at most one is set.</summary>
        public DetailKey? CompareKey { get; private set; }
        public DetailType? CompareType { get; private set; }
        /// <summary>The library text chosen on the right.</summary>
        public DetailText? CompareText { get; private set; }

        /// <summary>Raised when the middle has to be drawn again.</summary>
        public event Action? CompareChanged;

        public void CompareOn(DetailRow row)
        {
            if (row.Kind == DetailRowKind.Key && row.Key != null) { CompareKey = row.Key; CompareType = null; }
            else if (row.Kind == DetailRowKind.NoModel && row.Type != null) { CompareType = row.Type; CompareKey = null; }
            else return;
            CompareText = null;
            RefreshTexts();
        }

        /// <summary>Another library text on the right: only the middle changes.</summary>
        public void CompareWith(DetailText text) { CompareText = text; CompareChanged?.Invoke(); }

        /// <summary>The left list. The chosen item stays in it whatever the search, as the mock's (Daniel).</summary>
        public void RefreshCompare()
        {
            // The chosen item or type may have gone: a Model given, a series made.
            if (CompareKey != null && !Project.Keys.Contains(CompareKey)) CompareKey = null;
            if (CompareType != null && DetailRules.IsModel(CompareType.Model))
            {
                CompareKey = DetailRules.KeyFor(Project, CompareType);
                CompareType = null;
            }
            CompareRows.Clear();
            var bare = Project.Types.Where(t => !DetailRules.IsModel(t.Model)).ToLookup(t => t.AssemblyCode);
            var codes = Project.Keys.Select(k => k.AssemblyCode).Concat(bare.Select(g => g.Key)).Distinct()
                .OrderBy(c => c, Comparer<string>.Create(AssemblyCodeFile.CompareKeys));
            foreach (var ac in codes)
            {
                var tint = TintOf(Path(ac)[0]);
                var rows = new List<DetailRow>();
                foreach (var k in KeysOf(ac))
                {
                    var members = DetailRules.Members(Project, k);
                    if (k != CompareKey && !Has(string.Join(" ", new[] { k.Name }.Concat(members.Select(t => t.Name)).Concat(k.Values.Values)), _compareSearch)) continue;
                    rows.Add(new DetailRow(this, DetailRowKind.Key)
                    {
                        Key = k, Code = k.Name, Tint = tint, Problems = k.HasText ? "" : "no text",
                        Types = k.IsSeries ? "series: " + string.Join(", ", members.Select(t => t.Model)) : string.Join(", ", members.Select(t => t.Name)),
                    });
                }
                foreach (var t in bare[ac])
                {
                    if (t != CompareType && !Has(t.AssemblyCode + " " + t.Name, _compareSearch)) continue;
                    rows.Add(new DetailRow(this, DetailRowKind.NoModel) { Type = t, Code = ac + " ?", Tint = tint, Problems = "no Model", Types = t.Name });
                }
                if (rows.Count == 0) continue;
                CompareRows.Add(new DetailRow(this, DetailRowKind.Code)
                {
                    Code = ac, Tint = tint, Types = _tree.TryGetValue(ac, out var e) ? e.Text : "",
                });
                foreach (var r in rows) CompareRows.Add(r);
            }
            RefreshTexts();
        }

        private void RefreshTexts()
        {
            CompareTexts.Clear();
            var ac = CompareKey?.AssemblyCode ?? CompareType?.AssemblyCode;
            var texts = ac == null || Library == null ? new List<DetailText>() : Library.For(ac).ToList();
            // By id: a maintainer's save replaces the text's object.
            CompareText = texts.FirstOrDefault(t => t.Id == CompareText?.Id) ?? texts.FirstOrDefault();
            var tint = ac == null ? Brushes.Transparent : TintOf(Path(ac)[0]);
            foreach (var t in texts)
            {
                int n = CompareKey == null ? 0 : DetailRules.Differences(CompareKey, t).Count;
                CompareTexts.Add(new LibraryRow(LibraryRowKind.Text)
                {
                    Text = t, Name = t.Name, Tint = tint,
                    Sub = CompareKey == null ? t.Value("desc") : n == 0 ? "same text" : n + (n > 1 ? " fields differ" : " field differs"),
                });
            }
            CompareChanged?.Invoke();
        }

        /// <summary>← : one field of the chosen library text into the chosen item; Copy all: every field. On OK, with the rest.</summary>
        public void CopyField(DetailField? field)
        {
            if (CompareKey == null || CompareText == null) return;
            Refreshing?.Invoke();
            DetailRules.CopyFrom(CompareKey, CompareText, field);
            Refresh();
            RefreshTexts();
        }
    }
}
