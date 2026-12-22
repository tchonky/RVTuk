using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using RVTuk.Core.DetailSheets;

namespace RVTuk.UI.DetailSheets.ViewModels
{
    /// <summary>A line of the Sheets tab: a detail sheet as it will be after OK. Read-only.</summary>
    public sealed class SheetRow : INotifyPropertyChanged
    {
        // Never raised: implemented so WPF binds without the reflection path that keeps rows alive.
        public event PropertyChangedEventHandler? PropertyChanged { add { } remove { } }

        internal SheetRow(DetailSheet sheet) { Sheet = sheet; }

        public DetailSheet Sheet { get; }
        public string Number { get; internal set; } = "";
        public string Name { get; internal set; } = "";
        public string Item { get; internal set; } = "";
        public string Types { get; internal set; } = "";
        public string Placed { get; internal set; } = "";
        public string Status { get; internal set; } = "";
        /// <summary>Something to look at: not linked, or nothing placed.</summary>
        public bool IsWarning { get; internal set; }
    }

    /// <summary>
    /// The sheets (PR 3): one per item or series, numbered by its code, made, linked and renumbered on OK with the
    /// rest. v1 tracks them; the texts' table is drawn on them in v2.
    /// </summary>
    public sealed partial class DetailSheetsViewModel
    {
        private long _lastTitleBlock;

        public ObservableCollection<SheetRow> SheetRows { get; } = new ObservableCollection<SheetRow>();
        /// <summary>Set by "OK and open sheet": the sheet Revit shows once OK is done.</summary>
        public long? OpenSheet { get; set; }

        public int NoSheetCount => Project.Keys.Count(k => SheetOf(k) == null);
        public DetailSheet? SheetOf(DetailKey k) => DetailRules.SheetOf(Project, k);
        public string? SheetProblem(DetailKey k) => DetailRules.SheetProblem(Project, k);
        public string SheetsHint
        {
            get
            {
                int n = NoSheetCount;
                return n == 0 ? "Every item has its sheet. Its number is the item's code; a number changed by hand in Revit stays."
                    : $"{n} item{(n > 1 ? "s have" : " has")} no sheet: on My Model, choose the No sheet filter and right-click an item to create or link its sheet.";
            }
        }

        /// <summary>The title block Create sheet starts on: the last one chosen here, else the newest detail sheet's.</summary>
        public long TitleBlockToStart => _lastTitleBlock != 0 ? _lastTitleBlock : Project.DefaultTitleBlock;

        /// <summary>A new sheet's name: the item's Description, as Revit takes it, else its code.</summary>
        public static string NameFor(DetailKey k) => DetailRules.CleanName(k.Value("desc")) is { Length: > 0 } d ? d : k.Name;

        /// <summary>Why this number can't be a sheet's once OK is done, or null: another sheet has it then.</summary>
        public string? NumberProblem(string number, DetailSheet? except) =>
            Plan.Holder(Project, number, except) is { } s
                ? $"{number} is the number of sheet \"{s.Name}\". {(DetailRules.Linked(Project, s) ? "Renumber it in Revit first." : "Link that one instead, or renumber it in Revit first.")}"
                : null;

        /// <summary>
        /// Carries out a change to the items and says which of the model's sheets it left with no item (a series keeps
        /// one sheet), or null.
        /// </summary>
        public string? SheetsLost(Action change)
        {
            var had = Project.Sheets.Where(s => s.Id != 0 && DetailRules.Linked(Project, s)).ToList();
            change();
            var lost = had.Where(s => !DetailRules.Linked(Project, s)).Select(s => s.Number).ToList();
            return lost.Count == 0 ? null
                : $"Sheet{(lost.Count > 1 ? "s" : "")} {string.Join(", ", lost)} {(lost.Count > 1 ? "are" : "is")} no item's now: delete "
                  + $"{(lost.Count > 1 ? "them" : "it")} in Revit, or link {(lost.Count > 1 ? "them" : "it")} to another item. The Sheets tab lists {(lost.Count > 1 ? "them" : "it")}.";
        }

        /// <summary>The model's sheets an item can be linked to: those of no item, by number.</summary>
        public List<DetailSheet> FreeSheets() =>
            Project.Sheets.Where(s => s.Id != 0 && !DetailRules.Linked(Project, s)).OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase).ToList();

        public void CreateSheet(DetailKey k, string name, long titleBlock)
        {
            Project.Sheets.Add(new DetailSheet { Number = k.Name, Name = name.Trim(), Tagged = true, TitleBlock = titleBlock, Key = k });
            _lastTitleBlock = titleBlock;
            Status = $"Sheet {k.Name} is made on OK.";
            Refresh();
            RefreshSheets();
        }

        public void LinkSheet(DetailKey k, DetailSheet s)
        {
            s.Key = k;
            Status = $"Sheet {s.Number} is linked to {k.Name} on OK{(s.Number == k.Name ? "" : ", and renumbered " + k.Name)}.";
            Refresh();
            RefreshSheets();
        }

        /// <summary>The detail sheets, as OK leaves them: those tagged as read, and those made or linked here.</summary>
        public void RefreshSheets()
        {
            SheetRows.Clear();
            var plan = Plan;
            var planned = new HashSet<DetailSheet>(plan.Sheets.Select(x => x.Sheet));
            var rows = new List<SheetRow>();
            // A sheet made here whose item then went is never made, so it isn't listed.
            foreach (var s in Project.Sheets.Where(s => DetailRules.Linked(Project, s) || s.Id != 0 && s.Tagged))
            {
                bool linked = DetailRules.Linked(Project, s);
                var k = linked ? s.Key! : null;
                var members = k == null ? new List<DetailType>() : DetailRules.Members(Project, k);
                int placed = members.Sum(t => t.Placed);
                var number = plan.NumberAfter(s);
                var holder = plan.Holder(Project, number, s);
                var status = new List<string>();
                if (k == null)
                    status.Add(Project.Keys.FirstOrDefault(x => x.Id != 0 && x.Id == s.Row) is { } its && SheetOf(its) is { } copy
                        ? $"not linked: a copy, {its.Name}'s sheet is {plan.NumberAfter(copy)}"
                        : "not linked: its item is gone");
                else if (s.Id == 0) status.Add("made on OK");
                else if (planned.Contains(s)) status.Add(s.Number == k.Name ? "linked on OK" : "renumbered on OK, was " + s.Number);
                else if (s.Number != k.Name) status.Add("numbered by hand");
                if (holder != null) status.Add($"sheet \"{holder.Name}\" has this number too: renumber one in Revit");
                if (k != null && placed == 0) status.Add("nothing placed");
                rows.Add(new SheetRow(s)
                {
                    Number = number,
                    Name = s.Name,
                    Item = k?.Name ?? "—",
                    Types = string.Join(", ", members.Select(t => k!.IsSeries ? t.Model : t.Name)),
                    Placed = k == null ? "" : placed.ToString(),
                    Status = status.Count == 0 ? "ok" : string.Join(" · ", status),
                    IsWarning = k == null || placed == 0 || holder != null,
                });
            }
            foreach (var r in rows.OrderBy(r => r.Number, StringComparer.OrdinalIgnoreCase)) SheetRows.Add(r);
            OnPropertyChanged(nameof(SheetsHint));
        }
    }
}
