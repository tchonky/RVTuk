using System.Linq;
using RVTuk.Core.MaterialBrowser;
using Xunit;

namespace RVTuk.Core.Tests.MaterialBrowser;

public class MaterialLegendPlanTests
{
    [Fact]
    public void EachClassIsSortedByMarkSplitAndLeavesOutUnticked()
    {
        LegendMaterial M(string cls, string mark, bool show = true) => new LegendMaterial { Class = cls, Mark = mark, Name = mark, Show = show };
        var legends = MaterialLegendPlan.Legends(new[]
        {
            M("KK_Floors", "F-1"), M("KK_Walls", "W-3"), M("KK_Walls", "W-1"), M("KK_Walls", "W-2"),
            M("KK_Walls", "W-0", show: false), M("Other", "X-1"),
        }, perLegend: 2);

        Assert.Equal(new[] { "RVTuk Materials – Walls", "RVTuk Materials – Walls 2", "RVTuk Materials – Floors" },
            legends.Select(l => l.ViewName).ToArray());
        Assert.Equal(new[] { "W-1", "W-2" }, legends[0].Materials.Select(m => m.Mark).ToArray());
        Assert.Equal(new[] { "W-3" }, legends[1].Materials.Select(m => m.Mark).ToArray());
    }
}
