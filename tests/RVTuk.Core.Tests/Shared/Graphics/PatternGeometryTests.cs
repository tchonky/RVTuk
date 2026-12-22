using System;
using System.Linq;
using RVTuk.Core.Shared.Graphics;
using Xunit;

namespace RVTuk.Core.Tests.Shared.Graphics;

public class PatternGeometryTests
{
    [Fact]
    public void HorizontalLinesEveryQuarterCrossTheWholeSquare()
    {
        var grid = new PatternGrid { Angle = 0, Offset = 0.25 };
        var lines = PatternGeometry.Lines(new[] { grid }, 1.0);

        // y = 0, 0.25, 0.5, 0.75, 1 — each from x 0 to 1.
        Assert.Equal(new[] { 0, 0.25, 0.5, 0.75, 1 }, lines.Select(l => l.Y1).OrderBy(y => y).ToArray());
        Assert.All(lines, l => Assert.Equal(1.0, Math.Abs(l.X2 - l.X1), 9));
    }

    [Fact]
    public void ANegativeOffsetDrawsTheSameLines()
    {
        // .pat files may give the offset negative; dropping that grid drew squares as U shapes.
        var down = new PatternGrid { Angle = 0, Offset = -0.25, Shift = 0.1 };
        var up = new PatternGrid { Angle = 0, Offset = 0.25, Shift = -0.1 };
        Assert.Equal(
            PatternGeometry.Lines(new[] { up }, 1.0).Select(l => Math.Round(l.Y1, 9)).OrderBy(y => y),
            PatternGeometry.Lines(new[] { down }, 1.0).Select(l => Math.Round(l.Y1, 9)).OrderBy(y => y));
        Assert.Equal(5, PatternGeometry.Lines(new[] { down }, 1.0).Count);
    }

    [Fact]
    public void DashesAreCutAtTheSquaresEdge()
    {
        // Dash 0.4, gap 0.2 along y = 0.5, starting at x = -0.1: 0–0.3, 0.5–0.9, then 1.1 is outside.
        var grid = new PatternGrid { Angle = 0, OriginU = -0.1, OriginV = 0.5, Offset = 10, Segments = new[] { 0.4, 0.2 } };
        var lines = PatternGeometry.Lines(new[] { grid }, 1.0).OrderBy(l => l.X1).ToList();

        Assert.Equal(2, lines.Count);
        Assert.Equal((0.0, 0.3), (Math.Round(lines[0].X1, 9), Math.Round(lines[0].X2, 9)));
        Assert.Equal((0.5, 0.9), (Math.Round(lines[1].X1, 9), Math.Round(lines[1].X2, 9)));
    }

    [Fact]
    public void ADiagonalStaysInsideTheSquare()
    {
        var grid = new PatternGrid { Angle = Math.PI / 4, Offset = 0.1 };
        var lines = PatternGeometry.Lines(new[] { grid }, 1.0);

        Assert.NotEmpty(lines);
        Assert.All(lines, l =>
        {
            foreach (var v in new[] { l.X1, l.Y1, l.X2, l.Y2 }) Assert.InRange(v, -1e-9, 1 + 1e-9);
        });
    }

    [Fact]
    public void ANonPositiveOffsetDrawsNothing() =>
        Assert.Empty(PatternGeometry.Lines(new[] { new PatternGrid { Offset = 0 } }, 1.0));
}
