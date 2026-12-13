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

        Assert.Equal(new[] { "4-TE_1WP – Walls", "4-TE_1WP – Walls 2", "4-TE_1FP – Floors" },
            legends.Select(l => l.ViewName).ToArray());
        Assert.Equal(new[] { "W-1", "W-2" }, legends[0].Materials.Select(m => m.Mark).ToArray());
        Assert.Equal(new[] { "W-3" }, legends[1].Materials.Select(m => m.Mark).ToArray());
    }

    [Fact]
    public void SettingsSurviveTheirJsonAndFillWhatIsMissing()
    {
        var s = new LegendSettings { Scale = 20, Hidden = { "a" } };
        s.Titles[1] = "רצפות";
        var back = LegendSettings.FromJson(s.ToJson());
        Assert.Equal(20, back.Scale);
        Assert.Equal(new[] { "a" }, back.Hidden);
        Assert.Equal("רצפות", back.TitleOf("KK_Floors"));

        var old = LegendSettings.FromJson("{\"Scale\":5}");
        Assert.Equal(8, old.PerLegend);
        Assert.Equal(4, old.Titles.Count);
        Assert.Equal(1, LegendSettings.FromJson("not json").Scale);
    }
}
