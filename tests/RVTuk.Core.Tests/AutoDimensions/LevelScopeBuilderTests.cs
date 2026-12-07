using System.Linq;
using RVTuk.Core.AutoDimensions;
using Xunit;

namespace RVTuk.Core.Tests.AutoDimensions;

public class LevelScopeBuilderTests
{
    private static PlanViewInfo Floor(long id, bool strings = false) => new(id, "F" + id, PlanKind.Floor, strings);
    private static PlanViewInfo Ceiling(long id, bool strings = false) => new(id, "C" + id, PlanKind.Ceiling, strings);

    private static LevelScope? Build(PlanKind kind, params PlanViewInfo[] views) =>
        LevelScopeBuilder.Build(1, "Level", views, kind);

    [Fact]
    public void ATabListsOnlyItsOwnViews()
    {
        var views = new[] { Floor(1), Ceiling(2), Floor(3) };

        Assert.Equal(new long[] { 1, 3 }, Build(PlanKind.Floor, views)!.Views.Select(v => v.ViewId));
        Assert.Equal(new long[] { 2 }, Build(PlanKind.Ceiling, views)!.Views.Select(v => v.ViewId));
    }

    [Fact]
    public void ALevelWithoutViewsOfTheKindIsLeftOut()
    {
        Assert.Null(Build(PlanKind.Ceiling, Floor(1, strings: true)));
    }

    [Fact]
    public void CeilingPlansPreferTheirOwnLines()
    {
        var scope = Build(PlanKind.Ceiling, Floor(1, strings: true), Ceiling(2, strings: true))!;

        Assert.Equal(2, scope.ReferenceViewId);
        Assert.Null(scope.BorrowedFrom);
    }

    [Fact]
    public void CeilingPlansWithoutLinesBorrowTheFloorPlans()
    {
        var scope = Build(PlanKind.Ceiling, Floor(1, strings: true), Ceiling(2))!;

        Assert.Equal(1, scope.ReferenceViewId);
        Assert.Equal("F1", scope.BorrowedFrom);
    }

    [Fact]
    public void FloorPlansNeverBorrow()
    {
        Assert.False(Build(PlanKind.Floor, Floor(1), Ceiling(2, strings: true))!.HasReferenceView);
    }

    [Fact]
    public void NoLinesAnywhereMeansNoReferenceView()
    {
        var scope = Build(PlanKind.Ceiling, Floor(1), Ceiling(2))!;

        Assert.False(scope.HasReferenceView);
        Assert.Null(scope.BorrowedFrom);
    }

    [Fact]
    public void TheLowestIdWinsWhateverTheOrder()
    {
        Assert.Equal(3, Build(PlanKind.Floor, Floor(9, strings: true), Floor(3, strings: true), Floor(1))!.ReferenceViewId);
    }
}
