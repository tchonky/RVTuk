using System.Collections.Generic;

namespace RVTuk.Core.MaterialBrowser
{
    /// <summary>
    /// The browser's tabs: each shows the materials whose Class is its own, and a last tab,
    /// Other, the rest, so they can be given a class. Edit here to rename a class or add a tab.
    /// </summary>
    public static class MaterialTabs
    {
        public static readonly IReadOnlyList<(string Title, string Class)> All = new[]
        {
            ("Walls", "KK_Walls"),
            ("Floors", "KK_Floors"),
            ("Ceilings", "KK_Ceilings"),
            ("General", "KK_General"),
        };

        /// <summary>The last tab: materials of none of the classes above.</summary>
        public const string OtherTitle = "Other";
    }

    /// <summary>An RGB colour, or none (Revit's unset colour).</summary>
    public sealed class Rgb
    {
        public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
        public byte R { get; }
        public byte G { get; }
        public byte B { get; }
        public override bool Equals(object? obj) => obj is Rgb o && o.R == R && o.G == G && o.B == B;
        public override int GetHashCode() => (R << 16) | (G << 8) | B;
    }

    /// <summary>One family of parallel lines of a fill pattern, in feet and radians, as Revit's FillGrid.</summary>
    public sealed class PatternGrid
    {
        public double Angle { get; set; }
        public double OriginU { get; set; }
        public double OriginV { get; set; }
        public double Offset { get; set; }
        public double Shift { get; set; }
        /// <summary>Dash, space, dash, space… lengths; empty for a continuous line.</summary>
        public double[] Segments { get; set; } = new double[0];
    }

    /// <summary>A fill pattern the document holds. Id -1 is "none".</summary>
    public sealed class FillPatternInfo
    {
        public long Id { get; set; } = -1;
        public string Name { get; set; } = "<none>";
        public bool IsDrafting { get; set; }
        public bool IsSolid { get; set; }
        public IReadOnlyList<PatternGrid> Grids { get; set; } = new PatternGrid[0];
    }

    /// <summary>A line pattern the document holds. Segments as Revit's: dash and space lengths in feet, a dot 0.</summary>
    public sealed class LinePatternInfo
    {
        public long Id { get; set; }
        public string Name { get; set; } = "Solid";
        /// <summary>Lengths in feet, alternating mark and gap, starting with a mark; empty for solid.</summary>
        public double[] Segments { get; set; } = new double[0];
    }

    /// <summary>A line style (a subcategory of Lines) the project holds, and its projection pattern and colour.</summary>
    public sealed class LineStyleInfo
    {
        public string Name { get; set; } = "";
        public PatternSlot Look { get; set; } = new PatternSlot();
    }

    /// <summary>A material's cut or surface graphics: a foreground pattern drawn over a background one.</summary>
    public sealed class PatternPair
    {
        public PatternSlot Foreground { get; set; } = new PatternSlot();
        public PatternSlot Background { get; set; } = new PatternSlot();

        public PatternPair Copy() => new PatternPair { Foreground = Foreground.Copy(), Background = Background.Copy() };
        public bool SameAs(PatternPair o) => Foreground.SameAs(o.Foreground) && Background.SameAs(o.Background);
    }

    /// <summary>One entry of the project's keynote file; Depth 0 for a top heading.</summary>
    public sealed class KeynoteInfo
    {
        public string Key { get; set; } = "";
        public string Text { get; set; } = "";
        public int Depth { get; set; }
    }

    /// <summary>A pattern and its colour: a material's cut or surface foreground, or a line style.</summary>
    public sealed class PatternSlot
    {
        public long PatternId { get; set; } = -1;
        public Rgb? Colour { get; set; }

        public PatternSlot Copy() => new PatternSlot { PatternId = PatternId, Colour = Colour };
        public bool SameAs(PatternSlot o) => o.PatternId == PatternId && Equals(o.Colour, Colour);
    }

    /// <summary>A text value on a material: its Class or one of its string parameters.</summary>
    public sealed class MaterialField
    {
        public string Name { get; set; } = "";
        public string Value { get; set; } = "";
    }

    /// <summary>What the browser shows and edits of one material.</summary>
    public sealed class MaterialRecord
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public string Class { get; set; } = "";
        public PatternPair Cut { get; set; } = new PatternPair();
        public PatternPair Surface { get; set; } = new PatternPair();
        /// <summary>
        /// The line style Wall Finishes draws the material with: the library database's choice,
        /// else <c>_DP-Mat &lt;name&gt;</c>. It may not exist in the project yet.
        /// </summary>
        public string LineStyleName { get; set; } = "";
        /// <summary>How the style looks when it has to be made: the database's look, else the material's colour, solid.</summary>
        public PatternSlot NewLineLook { get; set; } = new PatternSlot();
        /// <summary>The material's Class and its editable string parameters, in display order.</summary>
        public List<MaterialField> Fields { get; set; } = new List<MaterialField>();

        public MaterialRecord Copy() => new MaterialRecord
        {
            Id = Id,
            Name = Name,
            Class = Class,
            Cut = Cut.Copy(),
            Surface = Surface.Copy(),
            LineStyleName = LineStyleName,
            NewLineLook = NewLineLook.Copy(),
            Fields = Fields.ConvertAll(f => new MaterialField { Name = f.Name, Value = f.Value }),
        };
    }
}
