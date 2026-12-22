using System.Collections.Generic;
using System.Linq;
using RVTuk.Core.DetailSheets;
using Xunit;

namespace RVTuk.Core.Tests.DetailSheets;

public class DetailRulesTests
{
    private static DetailType T(long id, string ac, string m) => new() { Id = id, Category = "Windows", Name = "T" + id, AssemblyCode = ac, Model = m };
    private static DetailKey K(long id, string ac, string code, string desc = "") =>
        new() { Id = id, Category = "Windows", AssemblyCode = ac, Code = code, Values = new Dictionary<string, string> { ["desc"] = desc } };

    // The mock's A-WN: series 1XX (101, 102, 102 again, 103), 205 on its own.
    private static DetailProject Windows() => new DetailProject()
    {
        Types = { T(1, "A-WN", "101"), T(2, "A-WN", "102"), T(3, "A-WN", "102"), T(4, "A-WN", "103"), T(5, "A-WN", "205"), T(6, "A-WN", "") },
        Keys = { K(10, "A-WN", "1XX", "DK"), K(11, "A-WN", "205", "Slide") },
    }.WithDescriptions();

    [Fact]
    public void TheLaterOfTwoTypesWithOneModelIsTheDuplicate()
    {
        var p = Windows();
        Assert.Null(DetailRules.DuplicateOf(p, p.Types[1]));
        Assert.Same(p.Types[1], DetailRules.DuplicateOf(p, p.Types[2]));
    }

    [Fact]
    public void AnOwnItemInsideASeriesHundredClashes()
    {
        var p = Windows();
        p.Keys.Add(K(12, "A-WN", "152"));
        Assert.Equal("A-WN 1XX", DetailRules.ClashWith(p, p.Keys[2])!.Name);
        Assert.Null(DetailRules.ClashWith(p, p.Keys[1]));

        var small = new DetailProject { Keys = { K(1, "E-SI", "5X"), K(2, "E-SI", "52") } };
        Assert.Same(small.Keys[0], DetailRules.ClashWith(small, small.Keys[1]));
    }

    [Fact]
    public void ATypeTakesItsSeriesRowElseItsOwn()
    {
        var p = Windows();
        Assert.Equal("A-WN 1XX", DetailRules.KeyFor(p, p.Types[0])!.Name);
        Assert.Equal("A-WN 205", DetailRules.KeyFor(p, p.Types[4])!.Name);
        Assert.Null(DetailRules.KeyFor(p, p.Types[5]));
        Assert.Equal(4, DetailRules.Members(p, p.Keys[0]).Count);
    }

    [Fact]
    public void FreeModelsOfferANewHundredFirstThenTheNextInEachHundred()
    {
        var p = Windows();
        var free = DetailRules.FreeModels(p, "A-WN");
        Assert.Equal(new[] { "301", "104", "201" }, free.Select(f => f.Model));
        Assert.Contains("1XX", free[1].Note);

        var small = new DetailProject { Types = { T(1, "E-SI", "52") }, Keys = { K(1, "E-SI", "52") } };
        Assert.Equal(new[] { "11", "51" }, DetailRules.FreeModels(small, "E-SI").Select(f => f.Model));
        Assert.Equal("101", DetailRules.FreeModels(new DetailProject(), "W-CT").Single().Model);
    }

    [Fact]
    public void ATypedModelThatExistsOrIsNotDigitsIsRefused()
    {
        var p = Windows();
        Assert.Equal("A-WN 102 already exists: T2.", DetailRules.ModelProblem(p, p.Types[0], "102"));
        Assert.NotNull(DetailRules.ModelProblem(p, p.Types[0], "7"));
        Assert.NotNull(DetailRules.ModelProblem(p, p.Types[0], "1a2"));
        Assert.Null(DetailRules.ModelProblem(p, p.Types[0], "150"));
    }

    [Fact]
    public void ASoleItemChangingModelRenamesItsRowSoTheInstancesStay()
    {
        var p = Windows();
        var k = DetailRules.SetModel(p, p.Types[4], "301");
        Assert.Equal(11, k!.Id);
        Assert.Equal("A-WN 301", k.Name);
        Assert.Equal("Slide", k.Value("desc"));
    }

    [Fact]
    public void AModelInsideASeriesHundredJoinsItAndAnEmptiedRowGoes()
    {
        var p = Windows();
        Assert.Same(p.Keys[0], DetailRules.SetModel(p, p.Types[4], "150"));
        Assert.DoesNotContain(p.Keys, k => k.Id == 11);
    }

    [Fact]
    public void LeavingASeriesMakesANewRowWithTheSeriesText()
    {
        var p = Windows();
        var k = DetailRules.SetModel(p, p.Types[0], "301")!;
        Assert.Equal(0, k.Id);
        Assert.Equal("DK", k.Value("desc"));
        Assert.Equal(3, DetailRules.Members(p, p.Keys[0]).Count);
    }

    [Fact]
    public void MakingASeriesRenamesTheFirstOwnRowAndDropsTheOthers()
    {
        var p = new DetailProject
        {
            Types = { T(1, "M-AD", "301"), T(2, "M-AD", "302") },
            Keys = { K(20, "M-AD", "301", "a"), K(21, "M-AD", "302", "b") },
        };
        var s = DetailRules.MakeSeries(p, "M-AD", "302", new Dictionary<string, string> { ["desc"] = "b" }, "Windows");
        Assert.Equal(20, s.Id);
        Assert.Equal("M-AD 3XX", s.Name);
        Assert.Equal("b", s.Value("desc"));
        Assert.Single(p.Keys);
        Assert.Equal(2, DetailRules.Members(p, s).Count);
    }

    [Fact]
    public void AnUntouchedProjectPlansNothingAndARenameIsNotADeletion()
    {
        var before = Windows();
        Assert.False(DetailPlan.Between(before, before.Copy()).ChangesRows);

        var now = before.Copy();
        DetailRules.SetModel(now, now.Types[4], "301");
        var plan = DetailPlan.Between(before, now);
        Assert.Equal(new[] { (11L, "A-WN 301") }, plan.Rename);
        Assert.Empty(plan.Create);
        Assert.Empty(plan.Delete);
        Assert.Equal(new[] { (5L, "301") }, plan.Models);
        Assert.Contains((5L, "Windows", "A-WN 301"), plan.Keys);
    }

    [Fact]
    public void OnlyItemAndSeriesNamesAreRead()
    {
        Assert.Equal(("A-WN", "1XX"), DetailKey.ParseName("A-WN 1XX"));
        Assert.Equal(("E-SI", "52"), DetailKey.ParseName(" E-SI 52 "));
        Assert.Null(DetailKey.ParseName("Kitchen cabinets"));
        Assert.Null(DetailKey.ParseName("A-WN 1X2"));
    }
}

internal static class Fixtures
{
    /// <summary>Each type's Description as its item's, as a model in step has them.</summary>
    public static DetailProject WithDescriptions(this DetailProject p)
    {
        foreach (var t in p.Types) t.Description = DetailRules.KeyFor(p, t)?.Value("desc") ?? "";
        return p;
    }
}

public class DetailDescriptionTests
{
    [Fact]
    public void TheItemsDescriptionGoesOnEveryTypeButAnEmptyOneWipesNothing()
    {
        var before = new DetailProject
        {
            Types =
            {
                new DetailType { Id = 1, AssemblyCode = "A-WN", Model = "101", Description = "DK" },
                new DetailType { Id = 2, AssemblyCode = "A-WN", Model = "102", Description = "old" },
                new DetailType { Id = 3, AssemblyCode = "A-WN", Model = "205", Description = "maker's text" },
            },
            Keys =
            {
                new DetailKey { Id = 10, AssemblyCode = "A-WN", Code = "1XX", Values = { ["desc"] = "DK" } },
                new DetailKey { Id = 11, AssemblyCode = "A-WN", Code = "205" },
            },
        };
        Assert.Equal(new[] { (2L, "DK") }, DetailPlan.Between(before, before.Copy()).Descriptions);

        var now = before.Copy();
        now.Keys[1].Values["desc"] = "Slide";
        now.Keys[0].Values["desc"] = "";
        var plan = DetailPlan.Between(before, now);
        Assert.Contains((3L, "Slide"), plan.Descriptions);
        Assert.Contains((1L, ""), plan.Descriptions);
    }
}

/// <summary>The cases the code review found (2026-12-22).</summary>
public class DetailReviewTests
{
    [Fact]
    public void GivingAModelDoesNotWipeTheTypesOwnDescription()
    {
        var before = new DetailProject { Types = { new DetailType { Id = 1, Category = "OST_Windows", AssemblyCode = "A-WN", Model = "", Description = "maker's text" } } };
        var now = before.Copy();
        var k = DetailRules.SetModel(now, now.Types[0], "101");
        Assert.Equal("maker's text", k!.Value("desc"));
        Assert.Empty(DetailPlan.Between(before, now).Descriptions);
    }

    [Fact]
    public void ATypeWithAModelAndNoRowGetsOneRowPerItem()
    {
        var p = new DetailProject
        {
            Types =
            {
                new DetailType { Id = 1, Category = "OST_Windows", AssemblyCode = "A-WN", Model = "205", Description = "Slide" },
                new DetailType { Id = 2, Category = "OST_Windows", AssemblyCode = "A-WN", Model = "205" },
                new DetailType { Id = 3, Category = "OST_Windows", AssemblyCode = "A-WN", Model = "" },
            },
        };
        Assert.Equal(1, DetailRules.AddMissingKeys(p));
        Assert.Equal("Slide", DetailRules.KeyFor(p, p.Types[1])!.Value("desc"));
        Assert.Single(DetailPlan.Between(p, p.Copy()).Create);
        Assert.Equal(0, DetailRules.AddMissingKeys(p));
    }

    [Fact]
    public void ATypeTakesTheRowOfItsOwnCategory()
    {
        var p = new DetailProject
        {
            Types = { new DetailType { Id = 1, Category = "OST_Windows", AssemblyCode = "A-X", Model = "205" }, new DetailType { Id = 2, Category = "OST_Doors", AssemblyCode = "A-X", Model = "205" } },
            Keys = { new DetailKey { Id = 10, Category = "OST_Windows", AssemblyCode = "A-X", Code = "205" }, new DetailKey { Id = 11, Category = "OST_Doors", AssemblyCode = "A-X", Code = "205" } },
        };
        Assert.Equal("OST_Doors", DetailPlan.Between(p, p.Copy()).Keys.Single(k => k.TypeId == 2).Category);
    }

    [Fact]
    public void AnAssemblyCodeServesSeveralCategoriesWithOneItemPerCodeAndASeriesOfOneCategory()
    {
        // Daniel, 2026-12-23: E-CA cabinets as Casework and as Furniture.
        static DetailType Of(long id, string cat, string m) => new() { Id = id, Category = cat, Name = "T" + id, AssemblyCode = "E-CA", Model = m };
        var p = new DetailProject
        {
            Types = { Of(1, "OST_Casework", "101"), Of(2, "OST_Casework", "102"), Of(3, "OST_Furniture", "205") },
            Keys = { new DetailKey { Id = 10, Category = "OST_Casework", AssemblyCode = "E-CA", Code = "1XX" },
                     new DetailKey { Id = 11, Category = "OST_Furniture", AssemblyCode = "E-CA", Code = "205" } },
        };
        Assert.Null(DetailRules.ClashWith(p, p.Keys[1]));
        Assert.Null(DetailRules.ModelProblem(p, p.Types[2], "206"));
        Assert.Contains("another category", DetailRules.ModelProblem(p, p.Types[2], "103"));
        Assert.Equal("E-CA 101 already exists: T1.", DetailRules.ModelProblem(p, p.Types[2], "101"));
        // A Furniture type is offered no Model in the Casework series' hundred, and none a Casework type has.
        Assert.Equal(new[] { "301", "201" }, DetailRules.FreeModels(p, "E-CA", "OST_Furniture").Select(f => f.Model));
        Assert.Equal(new[] { "301", "103", "201" }, DetailRules.FreeModels(p, "E-CA", "OST_Casework").Select(f => f.Model));

        // Typed in Revit inside the Casework series' hundred, a Furniture item is inside that series.
        p.Types.Add(Of(4, "OST_Furniture", "150"));
        DetailRules.AddMissingKeys(p);
        Assert.Same(p.Keys[0], DetailRules.ClashWith(p, p.Keys.Single(k => k.Code == "150")));

        // Each category with a series of its own in that hundred (typed in Revit): a type joins its own category's.
        p.Keys.Add(new DetailKey { Id = 12, Category = "OST_Furniture", AssemblyCode = "E-CA", Code = "1XX" });
        Assert.Null(DetailRules.ModelProblem(p, p.Types[2], "103"));
        Assert.Contains(DetailRules.FreeModels(p, "E-CA", "OST_Furniture"), f => f.Model == "103");
    }

    [Fact]
    public void ASoleItemMovedOntoAnEmptyRowKeepsItsTextAndItsRow()
    {
        var p = new DetailProject
        {
            Types = { new DetailType { Id = 1, Category = "OST_Windows", AssemblyCode = "A-WN", Model = "205" } },
            Keys = { new DetailKey { Id = 10, Category = "OST_Windows", AssemblyCode = "A-WN", Code = "205", Values = { ["frame"] = "steel" } },
                     new DetailKey { Id = 11, Category = "OST_Windows", AssemblyCode = "A-WN", Code = "206" } },
        };
        var k = DetailRules.SetModel(p, p.Types[0], "206");
        Assert.Equal("steel", k!.Value("frame"));
        Assert.Equal(10, k.Id);
        Assert.Single(p.Keys);
    }
}
