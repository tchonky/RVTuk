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

        public bool ChangesRows => Create.Count + Rename.Count + Write.Count + Delete.Count + Models.Count + Descriptions.Count > 0;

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
                bool emptied = key.Id == 0 || was.TryGetValue(key.Id, out var b) && b.Value("desc") != text;
                if (text != t.Description.Trim() && (text.Length > 0 || emptied)) plan.Descriptions.Add((t.Id, text));
            }
            return plan;
        }
    }
}
