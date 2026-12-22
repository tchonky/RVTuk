using System;
using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.DetailSheets
{
    /// <summary>
    /// The texts a detail sheet lists: instance shared parameters of the office file that a key
    /// schedule drives, and the type's Description. Empty ones are allowed and left off the sheet.
    /// </summary>
    public sealed class DetailField
    {
        public DetailField(string id, string hebrew, string english, string? parameter)
        {
            Id = id; Hebrew = hebrew; English = english; Parameter = parameter;
        }

        public string Id { get; }
        public string Hebrew { get; }
        public string English { get; }
        /// <summary>The shared parameter's name in the office file; null for Revit's own type Description.</summary>
        public string? Parameter { get; }

        /// <summary>
        /// The office file's names (Daniel, 2026-12-22, group .KKarc). Description is Revit's own type
        /// parameter (<see cref="Parameter"/> null): a key cannot drive a type parameter, so OK writes it
        /// on every type of the item instead.
        /// </summary>
        public static readonly IReadOnlyList<DetailField> All = new[]
        {
            new DetailField("desc", "תיאור", "Description", null),
            new DetailField("series", "סדרה", "Series", "Series"),
            new DetailField("opening", "פתיחה", "Opening", "Opening"),
            new DetailField("wing", "כנף", "Wing", "Wing"),
            new DetailField("frame", "משקוף", "Frame", "Frame"),
            new DetailField("finish", "גמר", "Finish", "Finishing"),
            new DetailField("colour", "גוון", "Colour", "Color"),
            new DetailField("hardware", "פרזול", "Hardware", "Hardware"),
            new DetailField("glazing", "זיגוג", "Glazing", "Glazing"),
            new DetailField("details", "פרטים", "Details", "Details"),
            new DetailField("remarks", "הערות", "Remarks", "Remarks"),
        };
    }

    /// <summary>A Revit type of one of the detail categories that has an Assembly Code.</summary>
    public sealed class DetailType
    {
        public long Id { get; set; }
        /// <summary>The Revit category's name, e.g. Windows: one key schedule each.</summary>
        public string Category { get; set; } = "";
        /// <summary>Family : type.</summary>
        public string Name { get; set; } = "";
        public string AssemblyCode { get; set; } = "";
        /// <summary>The type's Model as typed; it counts only when <see cref="DetailRules.IsModel"/>.</summary>
        public string Model { get; set; } = "";
        /// <summary>Its built-in Description, the one field kept on the type.</summary>
        public string Description { get; set; } = "";
        /// <summary>How many instances of it are placed.</summary>
        public int Placed { get; set; }
    }

    /// <summary>
    /// A key row: one item (A-WN 205) or one series (A-WN 1XX), with the texts every instance of its
    /// types shows. Which types it drives is never stored: it is worked out from their Assembly Code
    /// and Model each time (<see cref="DetailRules.KeyFor"/>).
    /// </summary>
    public sealed class DetailKey
    {
        /// <summary>The key row's element id; 0 for a row OK has still to make.</summary>
        public long Id { get; set; }
        public string Category { get; set; } = "";
        public string AssemblyCode { get; set; } = "";
        /// <summary>205, or 1XX for a series.</summary>
        public string Code { get; set; } = "";
        /// <summary>By <see cref="DetailField.Id"/>; a missing field is empty.</summary>
        public Dictionary<string, string> Values { get; set; } = new Dictionary<string, string>();

        public string Name => AssemblyCode + " " + Code;
        public bool IsSeries => Code.IndexOf('X') >= 0;
        public string Value(string field) => Values.TryGetValue(field, out var v) ? (v ?? "").Trim() : "";
        public bool HasText => DetailField.All.Any(f => Value(f.Id).Length > 0);

        public DetailKey Copy() => new DetailKey
        {
            Id = Id, Category = Category, AssemblyCode = AssemblyCode, Code = Code,
            Values = new Dictionary<string, string>(Values),
        };

        /// <summary>
        /// A key row's name read back as Assembly Code and code: "A-WN 205" or "A-WN 1XX". Null for a
        /// row of any other name, which the tool leaves alone.
        /// </summary>
        public static (string AssemblyCode, string Code)? ParseName(string name)
        {
            var n = (name ?? "").Trim();
            int i = n.LastIndexOf(' ');
            if (i <= 0) return null;
            var code = n.Substring(i + 1);
            bool ok = DetailRules.IsModel(code)
                      || (code.Length >= 2 && code.Length <= 3 && char.IsDigit(code[0]) && code.Substring(1).All(c => c == 'X'));
            return ok ? (n.Substring(0, i).Trim(), code) : ((string, string)?)null;
        }
    }

    /// <summary>
    /// A sheet of the model. A detail sheet carries RVTuk's tag naming its item's key row, so renumbering or
    /// renaming it keeps the link; one item or series has one sheet, numbered by its code (A-WN 1XX).
    /// </summary>
    public sealed class DetailSheet
    {
        /// <summary>The sheet's element id; 0 for one OK has still to make.</summary>
        public long Id { get; set; }
        /// <summary>As read; a new or relinked sheet takes its item's code on OK.</summary>
        public string Number { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>Carries RVTuk's tag: a detail sheet, linked or not.</summary>
        public bool Tagged { get; set; }
        /// <summary>The key row its tag named as read, or 0 (untagged, or the row is gone).</summary>
        public long Row { get; set; }
        /// <summary>The title block type a new sheet is made with; 0 for none.</summary>
        public long TitleBlock { get; set; }
        /// <summary>The item or series it is linked to; a key no longer in the project leaves it unlinked.</summary>
        public DetailKey? Key { get; set; }
    }

    /// <summary>The project as the window shows and edits it.</summary>
    public sealed class DetailProject
    {
        public List<DetailType> Types { get; set; } = new List<DetailType>();
        public List<DetailKey> Keys { get; set; } = new List<DetailKey>();
        /// <summary>Every sheet of the model but placeholders: the detail sheets, and the rest to link one from.</summary>
        public List<DetailSheet> Sheets { get; set; } = new List<DetailSheet>();
        /// <summary>The project's title block types, (id, Family : Type), for a new sheet.</summary>
        public List<(long Id, string Name)> TitleBlocks { get; set; } = new List<(long, string)>();
        /// <summary>The title block the newest detail sheet uses, where a new one starts (Daniel, 2026-12-23); 0 for none.</summary>
        public long DefaultTitleBlock { get; set; }

        public DetailProject Copy()
        {
            var keys = Keys.Select(k => k.Copy()).ToList();
            return new DetailProject
            {
                Types = Types.Select(t => new DetailType
                {
                    Id = t.Id, Category = t.Category, Name = t.Name, AssemblyCode = t.AssemblyCode, Model = t.Model, Placed = t.Placed, Description = t.Description,
                }).ToList(),
                Keys = keys,
                Sheets = Sheets.Select(s => new DetailSheet
                {
                    Id = s.Id, Number = s.Number, Name = s.Name, Tagged = s.Tagged, Row = s.Row, TitleBlock = s.TitleBlock,
                    Key = s.Key == null || Keys.IndexOf(s.Key) < 0 ? null : keys[Keys.IndexOf(s.Key)],
                }).ToList(),
                TitleBlocks = TitleBlocks.ToList(),
                DefaultTitleBlock = DefaultTitleBlock,
            };
        }
    }
}
