using System.Collections.Generic;
using System.Linq;
using RVTuk.Core.DetailSheets;
using Xunit;

namespace RVTuk.Core.Tests.DetailSheets;

/// <summary>A detail sheet per item or series, numbered by its code, found by its tag.</summary>
public class DetailSheetTests
{
    private static DetailType T(long id, string ac, string m) => new() { Id = id, Category = "Windows", Name = "T" + id, AssemblyCode = ac, Model = m, Placed = 1 };
    private static DetailKey K(long id, string ac, string code) =>
        new() { Id = id, Category = "Windows", AssemblyCode = ac, Code = code, Values = new Dictionary<string, string> { ["desc"] = "d" + code } };
    private static DetailSheet S(long id, string number, long row) => new() { Id = id, Number = number, Name = "n", Tagged = row != -1, Row = row < 0 ? 0 : row };

    // A-WN 1XX (101, 102) and A-WN 205; the sheet of 205 is tagged with its row.
    private static DetailProject Windows(params DetailSheet[] sheets)
    {
        var p = new DetailProject
        {
            Types = { T(1, "A-WN", "101"), T(2, "A-WN", "102"), T(5, "A-WN", "205") },
            Keys = { K(10, "A-WN", "1XX"), K(11, "A-WN", "205") },
        };
        foreach (var t in p.Types) t.Description = DetailRules.KeyFor(p, t)!.Value("desc");
        p.Sheets.AddRange(sheets);
        DetailRules.LinkSheets(p);
        return p;
    }

    [Fact]
    public void ASheetFollowsItsItemToItsNewCode()
    {
        var before = Windows(S(100, "A-WN 205", 11));
        var now = before.Copy();
        DetailRules.SetModel(now, now.Types[2], "301");
        var x = Assert.Single(DetailPlan.Between(before, now).Sheets);
        Assert.Equal((100L, "Windows", "A-WN 301", true), (x.Sheet.Id, x.Category, x.Key, x.Renumber));
    }

    [Fact]
    public void ANumberChangedByHandStaysWhileItsItemKeepsItsCode()
    {
        var before = Windows(S(100, "DT-07", 11));
        Assert.Same(before.Keys[1], before.Sheets[0].Key);
        var now = before.Copy();
        now.Keys[1].Values["glazing"] = "4+4";
        Assert.Empty(DetailPlan.Between(before, now).Sheets);
    }

    [Fact]
    public void ANewSheetTakesItsItemsCodeAndCountsAsAChange()
    {
        var before = Windows();
        Assert.False(DetailPlan.Between(before, before.Copy()).ChangesRows);
        var now = before.Copy();
        now.Sheets.Add(new DetailSheet { Number = "A-WN 205", Name = "d205", Tagged = true, TitleBlock = 7, Key = now.Keys[1] });
        var plan = DetailPlan.Between(before, now);
        Assert.True(plan.ChangesRows);
        var x = Assert.Single(plan.Sheets);
        Assert.Equal((0L, "A-WN 205", false), (x.Sheet.Id, x.Key, x.Renumber));
    }

    [Fact]
    public void ALinkedSheetIsTaggedAndRenumbered()
    {
        var before = Windows(S(300, "DT-12", -1));
        Assert.Null(before.Sheets[0].Key);
        var now = before.Copy();
        now.Sheets[0].Key = now.Keys[0];
        var x = Assert.Single(DetailPlan.Between(before, now).Sheets);
        Assert.Equal((300L, "A-WN 1XX", true), (x.Sheet.Id, x.Key, x.Renumber));
    }

    [Fact]
    public void ASeriesTakesTheFirstSheetOfTheRowsThatGo()
    {
        var p = new DetailProject
        {
            Types = { T(1, "M-AD", "301"), T(2, "M-AD", "302"), T(3, "M-AD", "303") },
            Keys = { K(20, "M-AD", "301"), K(21, "M-AD", "302"), K(22, "M-AD", "303") },
            Sheets = { S(102, "M-AD 302", 21), S(103, "M-AD 303", 22) },
        };
        DetailRules.LinkSheets(p);
        var before = p.Copy();
        var series = DetailRules.MakeSeries(p, "M-AD", "301", new Dictionary<string, string>(), "Windows");
        Assert.Same(series, p.Sheets[0].Key);
        Assert.False(DetailRules.Linked(p, p.Sheets[1]));
        var x = Assert.Single(DetailPlan.Between(before, p).Sheets);
        Assert.Equal((102L, "M-AD 3XX", true), (x.Sheet.Id, x.Key, x.Renumber));
    }

    [Fact]
    public void ARowThatBecomesTheSeriesKeepsItsOwnSheet()
    {
        var p = new DetailProject
        {
            Types = { T(1, "M-AD", "301"), T(2, "M-AD", "302") },
            Keys = { K(20, "M-AD", "301"), K(21, "M-AD", "302") },
            Sheets = { S(101, "M-AD 301", 20), S(102, "M-AD 302", 21) },
        };
        DetailRules.LinkSheets(p);
        var series = DetailRules.MakeSeries(p, "M-AD", "301", new Dictionary<string, string>(), "Windows");
        Assert.Same(series, p.Sheets[0].Key);
        Assert.False(DetailRules.Linked(p, p.Sheets[1]));
    }

    [Fact]
    public void ACopiedSheetLosesToTheOneNumberedAsItsItem()
    {
        var p = Windows(S(101, "A-WN 205 - copy", 11), S(102, "A-WN 205", 11));
        Assert.Null(p.Sheets[0].Key);
        Assert.Same(p.Keys[1], p.Sheets[1].Key);

        var q = Windows(S(105, "x", 11), S(104, "y", 11));
        Assert.Same(q.Keys[1], q.Sheets[1].Key);
    }

    [Fact]
    public void ATagWhoseRowIsGoneFindsTheItemNumberedAsTheSheet()
    {
        var before = Windows(S(100, "A-WN 205", 0));
        Assert.Same(before.Keys[1], before.Sheets[0].Key);
        var x = Assert.Single(DetailPlan.Between(before, before.Copy()).Sheets);
        Assert.Equal((100L, "A-WN 205", false), (x.Sheet.Id, x.Key, x.Renumber));
    }

    [Fact]
    public void AnItemTakesOneSheetWithANumberOfItsOwn()
    {
        var p = Windows(S(100, "A-WN 205", 11), S(200, "A-WN 1XX", -1));
        Assert.Contains("has sheet A-WN 205", DetailRules.SheetProblem(p, p.Keys[1]));
        Assert.Null(DetailRules.SheetProblem(p, p.Keys[0]));
        var plan = DetailPlan.Between(p, p);
        Assert.Same(p.Sheets[1], plan.Holder(p, "A-WN 1XX"));
        Assert.Null(plan.Holder(p, "A-WN 1XX", p.Sheets[1]));

        p.Keys.Add(K(12, "A-WN", "152"));
        Assert.Contains("inside the series A-WN 1XX", DetailRules.SheetProblem(p, p.Keys[2]));
        // The code in another category too (Daniel, 2026-12-23) is no reason to refuse.
        p.Types.Add(new DetailType { Id = 9, Category = "Doors", AssemblyCode = "A-WN", Model = "901" });
        Assert.Null(DetailRules.SheetProblem(p, p.Keys[0]));
    }

    [Fact]
    public void TwoItemsTradeCodesAndTheirSheetsWithThemButANumberHeldElsewhereIsFlagged()
    {
        var before = Windows(S(100, "A-WN 205", 11), S(300, "A-WN 207", -1));
        before.Types.Add(T(6, "A-WN", "206"));
        before.Keys.Add(K(12, "A-WN", "206"));
        before.Sheets.Add(S(101, "A-WN 206", 12));
        DetailRules.LinkSheets(before);
        var now = before.Copy();
        DetailRules.SetModel(now, now.Types[2], "208");
        DetailRules.SetModel(now, now.Types[3], "205");
        DetailRules.SetModel(now, now.Types[2], "206");
        var plan = DetailPlan.Between(before, now);
        Assert.Equal(new[] { (100L, "A-WN 206"), (101L, "A-WN 205") }, plan.Sheets.Select(x => (x.Sheet.Id, x.Key)).OrderBy(x => x.Item1));
        Assert.Null(plan.Holder(now, "A-WN 206", now.Sheets.Single(s => s.Id == 100)));
        Assert.Null(plan.Holder(now, "A-WN 205", now.Sheets.Single(s => s.Id == 101)));

        // 206 → 207, which an ordinary sheet has: the window says so before OK.
        DetailRules.SetModel(now, now.Types[2], "207");
        plan = DetailPlan.Between(before, now);
        var mine = now.Sheets.Single(s => s.Id == 100);
        Assert.Equal("A-WN 207", plan.NumberAfter(mine));
        Assert.Equal(300, plan.Holder(now, "A-WN 207", mine)!.Id);
    }

    [Fact]
    public void ASheetNameLosesWhatRevitRefuses()
    {
        Assert.Equal("חלון ציר A", DetailRules.CleanName("חלון: ציר; [A]"));
        Assert.Equal("חלון ציר", DetailRules.CleanName("חלון\r\nציר"));
        Assert.NotNull(DetailRules.NameProblem("a:b"));
        Assert.NotNull(DetailRules.NameProblem("  "));
        Assert.Null(DetailRules.NameProblem("חלון ציר"));
    }
}
