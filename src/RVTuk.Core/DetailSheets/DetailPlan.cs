using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.DetailSheets
{
    /// <summary>
    /// What OK writes, worked out from the project as the window opened and as it is now: key rows to make,
    /// rename, fill and delete, the types whose Model changed, and which key row each type's instances
    /// take (by category and row name: a new row has no id until it is made).
    /// </summary>
    public sealed class DetailPlan
    {
        public List<DetailKey> Create { get; } = new List<DetailKey>();
        /// <summary>Existing rows whose name changed: (row, new name).</summary>
        public List<(long Id, string Name)> Rename { get; } = new List<(long, string)>();
        /// <summary>Existing rows with fields to write: (row, field id, value).</summary>
        public List<(long Id, string Field, string Value)> Write { get; } = new List<(long, string, string)>();
        public List<long> Delete { get; } = new List<long>();
        /// <summary>Types whose Model to write: (type, Model).</summary>
        public List<(long Id, string Model)> Models { get; } = new List<(long, string)>();
        /// <summary>
        /// Types whose Description to write: (type, text). The item's Description goes on every type of it, unless
        /// it is empty and was not emptied here, so a family's own Description is not wiped for nothing.
        /// </summary>
        public List<(long Id, string Text)> Descriptions { get; } = new List<(long, string)>();
        /// <summary>Every type with a key row: (type, category, row name). Its instances are set to that row.</summary>
        public List<(long TypeId, string Category, string Key)> Keys { get; } = new List<(long, string, string)>();
        /// <summary>
        /// Sheets to make (id 0), to tag with their item's row (linked here, or their row made again), or to renumber:
        /// (sheet, category, row name, renumber). A sheet takes its item's code when it is made or linked, or when the
        /// item's code changes here, never otherwise: a number changed by hand in Revit stays (Fable, 2026-12-23).
        /// </summary>
        public List<(DetailSheet Sheet, string Category, string Key, bool Renumber)> Sheets { get; } = new List<(DetailSheet, string, string, bool)>();

        public bool ChangesRows => Create.Count + Rename.Count + Write.Count + Delete.Count + Models.Count + Descriptions.Count + Sheets.Count > 0;

        public static DetailPlan Between(DetailProject before, DetailProject now)
        {
            var plan = new DetailPlan();
            var was = before.Keys.Where(k => k.Id != 0).ToDictionary(k => k.Id);
            foreach (var k in now.Keys)
            {
                if (k.Id == 0 || !was.TryGetValue(k.Id, out var b)) { plan.Create.Add(k); continue; }
                if (b.Name != k.Name) plan.Rename.Add((k.Id, k.Name));
                foreach (var f in DetailField.All)
                    if (b.Value(f.Id) != k.Value(f.Id)) plan.Write.Add((k.Id, f.Id, k.Value(f.Id)));
            }
            var kept = new HashSet<long>(now.Keys.Select(k => k.Id));
            plan.Delete.AddRange(was.Keys.Where(id => !kept.Contains(id)));

            var models = before.Types.ToDictionary(t => t.Id, t => t.Model);
            foreach (var t in now.Types)
            {
                if (models.TryGetValue(t.Id, out var m) && m != t.Model) plan.Models.Add((t.Id, t.Model));
                if (DetailRules.KeyFor(now, t) is not { } key) continue;
                plan.Keys.Add((t.Id, key.Category, key.Name));
                var text = key.Value("desc");
                bool emptied = was.TryGetValue(key.Id, out var b) && b.Value("desc") != text;
                if (text != t.Description.Trim() && (text.Length > 0 || emptied)) plan.Descriptions.Add((t.Id, text));
            }

            var names = before.Keys.Where(k => k.Id != 0).ToDictionary(k => k.Id, k => k.Name);
            foreach (var s in now.Sheets.Where(s => DetailRules.Linked(now, s)))
            {
                var k = s.Key!;
                bool fresh = s.Id == 0 || k.Id == 0 || k.Id != s.Row;
                bool renamed = names.TryGetValue(k.Id, out var oldName) && oldName != k.Name;
                if (fresh || renamed) plan.Sheets.Add((s, k.Category, k.Name, s.Id != 0 && s.Number != k.Name));
            }
            return plan;
        }

        /// <summary>A sheet's number once OK is done: its item's code when OK makes or renumbers it, else its own.</summary>
        public string NumberAfter(DetailSheet s)
        {
            foreach (var x in Sheets)
                if (x.Sheet == s && (x.Renumber || s.Id == 0)) return x.Key;
            return s.Number;
        }

        /// <summary>
        /// The other sheet that has this number once OK is done, or null; a sheet made here whose item then went is
        /// never made. So two items can trade codes, and their sheets with them.
        /// </summary>
        public DetailSheet? Holder(DetailProject now, string number, DetailSheet? except = null) =>
            now.Sheets.FirstOrDefault(s => s != except && (s.Id != 0 || DetailRules.Linked(now, s)) && NumberAfter(s) == number);
    }
}
