using System.Collections.Generic;

namespace RVTuk.Core.Shared.Graphics
{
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
}
