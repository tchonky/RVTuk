using RVTuk.Core.AutoDimensions;
using RVTuk.Core.Shared.Geometry;
using Xunit;

namespace RVTuk.Core.Tests.AutoDimensions;

public class OutlineEdgeMatcherTests
{
    private static WallCandidate Seg(double x1, double y1, double x2, double y2) =>
        new(new XyPoint(x1, y1), new XyPoint(x2, y2));

    [Fact]
    public void EdgesOfALightCutOutAreNeverChosen()
    {
        var light = new[] { Seg(4, 4, 6, 4), Seg(6, 4, 6, 6), Seg(6, 6, 4, 6), Seg(4, 6, 4, 4) };

        Assert.Equal(-1, OutlineEdgeMatcher.Find(Seg(0, 0, 10, 0), light));
        Assert.Equal(-1, OutlineEdgeMatcher.Find(Seg(10, 0, 10, 10), light));
    }

    [Fact]
    public void AnOutlineEdgeBrokenByALightIsStillFound()
    {
        // The light bites the border between 4 and 6; another outline line lies further along it.
        var edges = new[] { Seg(20, 0, 30, 0), Seg(4, 0, 4, 1), Seg(4, 1, 6, 1), Seg(10, 0, 6, 0), Seg(3, 0, 0, 0) };

        Assert.Equal(3, OutlineEdgeMatcher.Find(Seg(0, 0, 10, 0), edges));
    }
}
