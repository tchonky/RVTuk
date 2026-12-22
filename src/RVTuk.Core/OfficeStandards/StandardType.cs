using System;
using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.OfficeStandards
{
    /// <summary>One field's value, as text.</summary>
    public sealed class StandardField
    {
        public string Name { get; set; } = "";
        public string Value { get; set; } = "";
    }

    /// <summary>
    /// One type as a project or the office holds it: its kind, its name and its fields as text.
    /// The office library's rows and the suggestions are these, as JSON. Only read/write
    /// properties, so both JSON serializers write the same keys.
    /// </summary>
    public sealed class StandardType
    {
        public string Kind { get; set; } = "";
        public string Name { get; set; } = "";
        /// <summary>The names the office gave it before, newest first. A project still using one matches it, and Sync renames it.</summary>
        public List<string> FormerNames { get; set; } = new List<string>();
        public List<StandardField> Fields { get; set; } = new List<StandardField>();
        /// <summary>The maintainer's note on its last change; on a suggestion, why it was suggested.</summary>
        public string Note { get; set; } = "";
        /// <summary>Who saved or suggested it.</summary>
        public string By { get; set; } = "";
        /// <summary>UTC, ISO-8601: a string, since the two serializers write dates differently.</summary>
        public string SavedUtc { get; set; } = "";

        public string Get(string field) =>
            Fields.FirstOrDefault(f => string.Equals(f.Name, field, StringComparison.OrdinalIgnoreCase))?.Value ?? "";

        public void Set(string field, string value)
        {
            var f = Fields.FirstOrDefault(x => string.Equals(x.Name, field, StringComparison.OrdinalIgnoreCase));
            if (f == null) Fields.Add(new StandardField { Name = field, Value = value });
            else f.Value = value;
        }

        public StandardType Copy() => new StandardType
        {
            Kind = Kind,
            Name = Name,
            FormerNames = FormerNames.ToList(),
            Fields = Fields.Select(f => new StandardField { Name = f.Name, Value = f.Value }).ToList(),
            Note = Note,
            By = By,
            SavedUtc = SavedUtc,
        };

        public override string ToString() => Kind + ": " + Name;
    }

    /// <summary>A type of the open project: its fields, its element id, and how many things use it.</summary>
    public sealed class ProjectType
    {
        public long Id { get; set; }
        public int Uses { get; set; }
        public StandardType Type { get; set; } = new StandardType();
    }

    /// <summary>What OK does to the project: Sync (<see cref="Project"/> set) or Get (null) the office's type.</summary>
    public sealed class PendingChange
    {
        public PendingChange(StandardKind kind, StandardType office, ProjectType? project)
        {
            Kind = kind;
            Office = office;
            Project = project;
        }

        public StandardKind Kind { get; }
        public StandardType Office { get; }
        public ProjectType? Project { get; }
    }
}
