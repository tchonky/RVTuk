using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace RVTuk.Core.DetailSheets
{
    /// <summary>A Model the window offers, and why.</summary>
    public sealed class FreeModel
    {
        public string Model { get; set; } = "";
        public string Note { get; set; } = "";
    }

    /// <summary>
    /// The rules of items and series, as settled on the mock (2026-12-22): an item is the types of one
    /// Assembly Code + Model; a series (1XX) is one key row for a whole hundred (a ten for two-digit
    /// Models), its items differing only in size. Two types of one Assembly Code + Model are an error,
    /// and so is an item of its own inside a series' hundred. An Assembly Code may be used in several
    /// categories (Daniel, 2026-12-23), each with its own key schedule: a code (A-WN 205, A-WN 1XX) is still
    /// one item, and a series is one category's.
    /// </summary>
    public static class DetailRules
    {
        /// <summary>A Model is two or three digits (Daniel: not enforced to two, three at most).</summary>
        public static bool IsModel(string? m) => m != null && m.Length >= 2 && m.Length <= 3 && m.All(c => c >= '0' && c <= '9');

        /// <summary>The series a Model would belong to: 152 → 1XX, 52 → 5X.</summary>
        public static string SeriesCode(string model) => model[0] + new string('X', model.Length - 1);

        /// <summary>The series row a Model falls in; of one category's schedule when <paramref name="category"/> is given.</summary>
        public static DetailKey? Series(DetailProject p, string ac, string model, string? category = null) =>
            p.Keys.FirstOrDefault(k => k.AssemblyCode == ac && k.IsSeries && k.Code == SeriesCode(model) && (category == null || k.Category == category));

        /// <summary>
        /// The key row a type's instances take: its series when there is one, else its own; null without a Model.
        /// Only a row of its own category's schedule: a key row of another category can't be given to its instances.
        /// </summary>
        public static DetailKey? KeyFor(DetailProject p, DetailType t)
        {
            if (!IsModel(t.Model)) return null;
            return Series(p, t.AssemblyCode, t.Model, t.Category)
                   ?? p.Keys.FirstOrDefault(k => k.AssemblyCode == t.AssemblyCode && k.Code == t.Model && k.Category == t.Category);
        }

        /// <summary>
        /// A row for every item that has none yet: a type with a Model in a project before its first OK, or one given its
        /// Model in Revit. Its Description is the type's. Returns how many were added; OK makes them.
        /// </summary>
        public static int AddMissingKeys(DetailProject p)
        {
            int added = 0;
            foreach (var t in p.Types.Where(t => IsModel(t.Model)).OrderBy(t => t.Id))
            {
                if (KeyFor(p, t) != null) continue;
                p.Keys.Add(new DetailKey
                {
                    Category = t.Category, AssemblyCode = t.AssemblyCode, Code = t.Model,
                    Values = new Dictionary<string, string> { ["desc"] = t.Description.Trim() },
                });
                added++;
            }
            return added;
        }

        public static List<DetailType> Members(DetailProject p, DetailKey k) =>
            p.Types.Where(t => KeyFor(p, t) == k).OrderBy(t => t.Model, StringComparer.Ordinal).ThenBy(t => t.Id).ToList();

        /// <summary>The earlier type of the same Assembly Code + Model, when this one is the later copy.</summary>
        public static DetailType? DuplicateOf(DetailProject p, DetailType t) =>
            !IsModel(t.Model) ? null
            : p.Types.Where(x => x != t && x.AssemblyCode == t.AssemblyCode && x.Model == t.Model && x.Id < t.Id).OrderBy(x => x.Id).FirstOrDefault();

        /// <summary>An item of its own inside a series' hundred: 205 while 2XX exists, whichever category's the series is.</summary>
        public static DetailKey? ClashWith(DetailProject p, DetailKey k) => k.IsSeries ? null : Series(p, k.AssemblyCode, k.Code);

        /// <summary>
        /// Free Models for a type of this code: a new hundred first (a type with no Model is taken for a
        /// different family, Daniel), then the next free one in each hundred in use. Its own Model counts as used,
        /// and so do the code's Models in every category; a hundred that is another category's series is skipped.
        /// </summary>
        public static List<FreeModel> FreeModels(DetailProject p, string ac, string? category = null)
        {
            var used = new HashSet<string>(p.Types.Where(t => t.AssemblyCode == ac && IsModel(t.Model)).Select(t => t.Model));
            var codes = used.Concat(p.Keys.Where(k => k.AssemblyCode == ac).Select(k => k.Code)).ToList();
            int len = codes.Count > 0 && codes.All(c => c.Length == 2) ? 2 : 3;
            var digits = codes.Where(c => c.Length == len).Select(c => c[0]).Distinct().OrderBy(c => c).ToList();
            var result = new List<FreeModel>();
            foreach (var d in digits)
            {
                var m = FreeIn(used, d, len);
                if (m == null) continue;
                var s = (category == null ? null : Series(p, ac, m, category)) ?? Series(p, ac, m);
                if (s != null && category != null && s.Category != category) continue;
                result.Add(new FreeModel
                {
                    Model = m,
                    Note = s != null ? $"joins series {s.Name}: its text"
                        : "beside " + string.Join(", ", used.Where(x => x.Length == len && x[0] == d).OrderBy(x => x, StringComparer.Ordinal)),
                });
            }
            var next = "123456789".FirstOrDefault(c => !digits.Contains(c));
            if (next != default)
                result.Insert(0, new FreeModel
                {
                    Model = next + new string('0', len - 2) + "1",
                    Note = digits.Count > 0 ? $"a different family: the next free {(len == 2 ? "ten" : "hundred")}" : $"the first {ac} item",
                });
            return result;
        }

        /// <summary>The first free Model of a hundred (or ten), never its x00.</summary>
        public static string? FreeIn(ICollection<string> used, char digit, int len)
        {
            for (int n = 1; n < (len == 2 ? 10 : 100); n++)
            {
                var m = digit + n.ToString().PadLeft(len - 1, '0');
                if (!used.Contains(m)) return m;
            }
            return null;
        }

        /// <summary>Why a typed Model cannot be given to the type, or null.</summary>
        public static string? ModelProblem(DetailProject p, DetailType t, string m)
        {
            if (!IsModel(m)) return "A Model is two or three digits.";
            if (m == t.Model) return $"It is {m} already.";
            var other = p.Types.FirstOrDefault(x => x != t && x.AssemblyCode == t.AssemblyCode && x.Model == m);
            if (other != null) return $"{t.AssemblyCode} {m} already exists: {other.Name}.";
            return Series(p, t.AssemblyCode, m, t.Category) == null && Series(p, t.AssemblyCode, m) is { } s
                ? $"{s.Name} is a series of another category, which this type can't join: give it a Model outside that hundred."
                : null;
        }

        /// <summary>
        /// Gives a type a Model. Inside a series' hundred it joins the series. Otherwise it takes the key row
        /// of that code, or a new one with the text it had; when it was its row's only type, that row is
        /// renamed instead, so its instances stay attached. A row left with no type goes.
        /// </summary>
        public static DetailKey? SetModel(DetailProject p, DetailType t, string model)
        {
            var old = KeyFor(p, t);
            bool alone = old != null && !old.IsSeries && Members(p, old).Count == 1;
            t.Model = model;
            var target = KeyFor(p, t);
            if (target != null && target != old && !target.IsSeries && Members(p, target).Count == 1)
            {
                // A row of that code with no type left (its types were deleted in Revit): the item brings its own text,
                // and keeps its own row when it was its only type, so its instances stay attached.
                if (alone) { TakeSheet(p, target, old!); p.Keys.Remove(target); old!.Code = model; }
                else if (old != null) target.Values = new Dictionary<string, string>(old.Values);
            }
            else if (target == null && IsModel(model))
            {
                if (alone) old!.Code = model;
                else p.Keys.Add(new DetailKey
                {
                    Category = t.Category, AssemblyCode = t.AssemblyCode, Code = model,
                    Values = old != null ? new Dictionary<string, string>(old.Values)
                        : new Dictionary<string, string> { ["desc"] = t.Description.Trim() },
                });
            }
            var now = KeyFor(p, t);
            if (old != null && old != now && Members(p, old).Count == 0)
            {
                if (now != null) TakeSheet(p, old, now);
                p.Keys.Remove(old);
            }
            return now;
        }

        /// <summary>
        /// Makes the hundred of <paramref name="model"/> one series with the texts given: its existing
        /// series row, else the first own row of the hundred renamed, else a new row. The own rows of the
        /// hundred go, and their types join the series.
        /// </summary>
        public static DetailKey MakeSeries(DetailProject p, string ac, string model, Dictionary<string, string> values, string category)
        {
            var code = SeriesCode(model);
            var mine = p.Keys.Where(k => k.AssemblyCode == ac && k.Category == category).ToList();
            var own = mine.Where(k => !k.IsSeries && k.Code.Length == model.Length && k.Code[0] == model[0])
                .OrderBy(k => k.Code, StringComparer.Ordinal).ToList();
            var series = mine.FirstOrDefault(k => k.Code == code);
            if (series == null && own.Count > 0) { series = own[0]; own.RemoveAt(0); series.Code = code; }
            if (series == null) p.Keys.Add(series = new DetailKey { Category = category, AssemblyCode = ac, Code = code });
            foreach (var k in own) { TakeSheet(p, k, series); p.Keys.Remove(k); }
            series.Values = new Dictionary<string, string>(values);
            return series;
        }

        // ── Sheets ──────────────────────────────────────────────────────────

        /// <summary>The characters Revit refuses in a name or a sheet number.</summary>
        public const string Forbidden = "\\:{}[]|;<>?`~";

        /// <summary>The sheet of an item or series, if it has one.</summary>
        public static DetailSheet? SheetOf(DetailProject p, DetailKey k) => p.Sheets.FirstOrDefault(s => s.Key == k);

        /// <summary>Linked to an item still in the project; a sheet whose row went (it joined a series) is not.</summary>
        public static bool Linked(DetailProject p, DetailSheet s) => s.Key != null && p.Keys.Contains(s.Key);

        /// <summary>A row that goes hands its sheet to the row its types join, unless that one has a sheet of its own.</summary>
        private static void TakeSheet(DetailProject p, DetailKey from, DetailKey to)
        {
            if (SheetOf(p, to) == null && SheetOf(p, from) is { } s) s.Key = to;
        }

        /// <summary>
        /// On reading: each tagged sheet to the key row its tag names. A copied sheet carries the tag too, so a row can
        /// come back with several: the one numbered as the row wins, else the oldest, and the rest are not linked. A tag
        /// whose row is gone (deleted, and made again by the window) takes the item numbered as the sheet, if it has no sheet.
        /// </summary>
        public static void LinkSheets(DetailProject p)
        {
            foreach (var g in p.Sheets.Where(s => s.Tagged && s.Row != 0).GroupBy(s => s.Row))
                if (p.Keys.FirstOrDefault(k => k.Id == g.Key) is { } key)
                    g.OrderBy(s => s.Number == key.Name ? 0 : 1).ThenBy(s => s.Id).First().Key = key;
            foreach (var s in p.Sheets.Where(s => s.Tagged && s.Key == null && p.Keys.All(k => k.Id != s.Row)).OrderBy(s => s.Id))
                if (p.Keys.FirstOrDefault(k => k.Name == s.Number && SheetOf(p, k) == null) is { } key) s.Key = key;
        }

        /// <summary>Why an item can't take a sheet now, or null: one sheet each, and its number must be its own.</summary>
        public static string? SheetProblem(DetailProject p, DetailKey k)
        {
            if (SheetOf(p, k) is { } s) return $"{k.Name} has sheet {s.Number} already.";
            if (ClashWith(p, k) is { } series)
                return series.Category == k.Category
                    ? $"{k.Name} is inside the series {series.Name}, which has the sheet for the whole hundred. Make it part of the series (right-click › Make series), or give it a Model outside that hundred."
                    : $"{k.Name} is inside {series.Name}, a series of another category, which has the sheet for the whole hundred: give it a Model outside that hundred.";
            return null;
        }

        /// <summary>Text on one line, its line breaks and runs of spaces made one space.</summary>
        public static string OneLine(string? text) => Regex.Replace(text ?? "", @"\s+", " ").Trim();

        /// <summary>Text as Revit takes it for a sheet's name: on one line, without the characters it refuses.</summary>
        public static string CleanName(string text) =>
            OneLine(new string((text ?? "").Where(c => Forbidden.IndexOf(c) < 0 && (char.IsWhiteSpace(c) || !char.IsControl(c))).ToArray()));

        /// <summary>Why Revit would refuse this sheet name, or null.</summary>
        public static string? NameProblem(string name) =>
            name.Trim().Length == 0 ? "A sheet needs a name."
            : name.Any(c => Forbidden.IndexOf(c) >= 0 || char.IsControl(c)) ? "Revit refuses these in a name: \\ : { } [ ] | ; < > ? ` ~, and line breaks"
            : null;

        /// <summary>The fields whose texts differ between an item and a library text, trimmed as OK writes them. Compare and Apply count with this.</summary>
        public static List<DetailField> Differences(DetailKey k, DetailText l) =>
            DetailField.All.Where(f => k.Value(f.Id) != l.Value(f.Id)).ToList();

        /// <summary>A library text into an item, one field or all of them; nothing stays linked.</summary>
        public static void CopyFrom(DetailKey k, DetailText l, DetailField? only = null)
        {
            foreach (var f in only == null ? DetailField.All : new[] { only }) k.Values[f.Id] = l.Value(f.Id);
        }
    }
}
