using System;
using RVTuk.Core.WallFinishes;
using Xunit;

namespace RVTuk.Core.Tests.WallFinishes;

public class FinishMarkLabelTests
{
    // "P1" in 2.5 mm text: 2 × 0.9 × 2.5 + 2.5 = 7 mm on paper, 350 mm at 1:50.
    [Fact] public void FitsAtExactlyItsLength() => Assert.True(FinishMarkLabel.Fits("P1", 350, 2.5, 1, 50));

    [Fact] public void DoesNotFitOnAShorterLine() => Assert.False(FinishMarkLabel.Fits("P1", 349, 2.5, 1, 50));

    [Fact] public void TheViewScaleEnlargesTheText() => Assert.False(FinishMarkLabel.Fits("P1", 350, 2.5, 1, 100));

    [Fact] public void TheWidthFactorNarrowsTheText() => Assert.True(FinishMarkLabel.Fits("P1", 260, 2.5, 0.5, 50));

    [Fact] public void SurroundingSpacesDoNotCount() => Assert.True(FinishMarkLabel.Fits(" P1 ", 350, 2.5, 1, 50));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void AnEmptyMarkNeverFits(string? mark) => Assert.False(FinishMarkLabel.Fits(mark!, 1e6, 2.5, 1, 50));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(Math.PI / 2, Math.PI / 2)]
    [InlineData(-Math.PI / 2, Math.PI / 2)]
    [InlineData(Math.PI, 0)]
    [InlineData(3 * Math.PI / 4, -Math.PI / 4)]
    [InlineData(-3 * Math.PI / 4, Math.PI / 4)]
    public void TextNeverReadsUpsideDown(double direction, double expected) =>
        Assert.Equal(expected, FinishMarkLabel.ReadableAngle(direction), 9);
}
