using RVTuk.Core.AutoDimensions;
using Xunit;

namespace RVTuk.Core.Tests.AutoDimensions;

public class CategoryMaskTests
{
    private const DimensionCategories FloorSet =
        DimensionCategories.Walls | DimensionCategories.Doors | DimensionCategories.Windows;
    private const DimensionCategories CeilingSet =
        DimensionCategories.Walls | DimensionCategories.Ceilings;

    [Theory]
    [InlineData(PlanKind.Floor, FloorSet)]
    [InlineData(PlanKind.Ceiling, CeilingSet)]
    public void EachTabKeepsOnlyItsOwnCategories(PlanKind kind, DimensionCategories expected)
    {
        Assert.Equal(expected, CategoryMask.Supported(kind));
        Assert.Equal(expected, CategoryMask.FromMask(0x7FFF_FFFF, kind));
    }

    [Fact]
    public void RoundTripsAPartialSelection()
    {
        var categories = DimensionCategories.Walls | DimensionCategories.Windows;

        Assert.Equal(categories, CategoryMask.FromMask(CategoryMask.ToMask(categories), PlanKind.Floor));
    }

    [Fact]
    public void ZeroMaskDecodesToNone()
    {
        Assert.Equal(DimensionCategories.None, CategoryMask.FromMask(0, PlanKind.Ceiling));
    }
}
