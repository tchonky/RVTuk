using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using RVTuk.Core.DetailSheets;
using RVTuk.Core.Shared.Config;
using Xunit;

namespace RVTuk.Core.Tests.DetailSheets;

// The office library of detail texts: the maintainer writes RVTukStandards.db at once, everybody else
// reads it and suggests through files in DB\Requests\Details, as Office Standards and the Material Browser.
public class DetailLibraryTests : IDisposable
{
    // The library folder; DB beside it, inside the test's own temp folder.
    private readonly string _library = Path.Combine(Path.GetTempPath(), "rvtuk_dlib_" + Guid.NewGuid().ToString("N"), "Families");
    private string Db => Path.Combine(AppConfig.DbFolderFor(_library), "RVTukStandards.db");
    private string Requests => Path.Combine(AppConfig.DbFolderFor(_library), "Requests", DetailLibrary.RequestsFolder);

    public void Dispose()
    {
        try { Directory.Delete(Path.GetDirectoryName(_library)!, true); } catch { /* best effort */ }
    }

    private DetailLibrary Maintainer() => new DetailLibrary(Db, _library, true, "daniel");
    private DetailLibrary Staff() => new DetailLibrary(Db, _library, false, "dana");

    private static DetailText Text(string ac, string name, string desc = "חלון הזזה", string glazing = "4+4") =>
        new DetailText { AssemblyCode = ac, Name = name, Values = { new() { Field = "desc", Value = desc }, new() { Field = "glazing", Value = glazing } } };

    [Fact]
    public void TheMaintainersTextIsReadBackByEverybody()
    {
        Assert.Null(Maintainer().Save(Text("A-WN", " Sliding, 2 wings ", glazing: " 6+6 ")));

        var read = Assert.Single(Staff().Texts);
        Assert.Equal("Sliding, 2 wings", read.Name);
        Assert.Equal("חלון הזזה", read.Value("desc"));
        Assert.Equal("6+6", read.Value("glazing"));
        Assert.Equal("", read.Value("remarks"));
        Assert.Equal(32, read.Id.Length);
    }

    [Fact]
    public void ANameIsTakenOnlyWithinItsCode()
    {
        var m = Maintainer();
        Assert.Null(m.Save(Text("A-WN", "Sliding")));
        Assert.Contains("already has", m.Save(Text("a-wn", "SLIDING")));
        Assert.Null(m.Save(Text("M-AD", "Sliding")));
        Assert.Equal("Give it a name.", m.Save(Text("A-WN", " ")));
        Assert.Contains("no text", m.Save(Text("A-WN", "Empty", desc: "", glazing: " ")));

        // An edit keeps its id, so it is no clash with itself.
        var mine = m.For("A-WN").Single().Copy();
        mine.Set("glazing", "8+8");
        Assert.Null(m.Save(mine));
        Assert.Equal("8+8", Assert.Single(Staff().For("A-WN")).Value("glazing"));
    }

    [Fact]
    public void StaffCannotWriteAndAFileWithoutTheTableIsAnEmptyLibrary()
    {
        // Before the split a view-only user's standards file is still RVTuk.db: no DetailText table there.
        Directory.CreateDirectory(Path.GetDirectoryName(Db)!);
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Db, Pooling = false }.ToString()))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE Families (Id INTEGER)";
            cmd.ExecuteNonQuery();
        }
        var staff = Staff();
        Assert.Empty(staff.Texts);
        Assert.False(staff.IsAdmin);

        // A row nobody can read is left out; the rest of the library still opens.
        Assert.Null(Maintainer().Save(Text("A-WN", "Sliding")));
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Db, Pooling = false }.ToString()))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "INSERT INTO DetailText (Id, Json) VALUES ('bad', 'not json')";
            cmd.ExecuteNonQuery();
        }
        Assert.Equal("Sliding", Assert.Single(Staff().Texts).Name);
        Assert.Contains("maintainer", staff.Save(Text("A-WN", "Sliding")));

        Assert.False(new DetailLibrary(null, null, true, "daniel").IsAvailable);
        Assert.Empty(new DetailLibrary(Db + ".missing", _library, false, "dana").Texts);
    }

    [Fact]
    public void ASuggestionWaitsForTheFolderTheMaintainerMakesThenIsAdded()
    {
        Assert.Contains("maintainer makes it", Staff().Suggest(Text("A-WN", "Sliding"), "A-WN 205"));

        Maintainer();
        Assert.Null(Staff().Suggest(Text("A-WN", "Sliding"), "A-WN 205"));

        var m = Maintainer();
        var s = Assert.Single(m.Suggestions);
        Assert.Equal("A-WN 205", s.From);
        Assert.Equal("dana", s.By);
        Assert.Null(m.Accept(s));
        Assert.Empty(m.Suggestions);
        Assert.True(File.Exists(Path.Combine(Requests, "Done", s.Id + ".json")));
        Assert.Equal("Sliding", Assert.Single(Maintainer().Texts).Name);
        Assert.Empty(Maintainer().Suggestions);

        // A second one by the same name is refused before it is even sent.
        Assert.Contains("already has", Staff().Suggest(Text("A-WN", "sliding"), "A-WN 206"));
    }

    [Fact]
    public void ADeclinedSuggestionKeepsItsReasonInDone()
    {
        Maintainer();
        Assert.Null(Staff().Suggest(Text("A-WN", "Sliding"), "A-WN 205"));
        var m = Maintainer();
        var s = m.Suggestions[0];
        Assert.NotNull(m.Decline(s, "  "));
        Assert.Null(m.Decline(s, "We have one already"));
        Assert.Empty(m.Suggestions);
        Assert.Contains("We have one already", File.ReadAllText(Path.Combine(Requests, "Done", s.Id + ".json")));
        Assert.Empty(Maintainer().Texts);
    }

    [Fact]
    public void AHalfSyncedSuggestionIsSkipped()
    {
        Maintainer();
        File.WriteAllText(Path.Combine(Requests, "20261222-1200-dana-abc.json"), "{\"Text\": {\"Name\": ");
        Assert.Empty(Maintainer().Suggestions);
    }

    [Fact]
    public void DeleteTakesTheTextOutForEverybody()
    {
        var m = Maintainer();
        Assert.Null(m.Save(Text("A-WN", "Sliding")));
        Assert.Null(m.Delete(m.Texts[0]));
        Assert.Empty(m.Texts);
        Assert.Empty(Staff().Texts);
    }
}

public class DetailCopyTests
{
    [Fact]
    public void CopyingALibraryTextWritesOnlyTheFieldsThatDiffer()
    {
        var k = new DetailKey
        {
            Id = 11, Category = "Windows", AssemblyCode = "A-WN", Code = "205",
            Values = new Dictionary<string, string> { ["desc"] = "Slide", ["glazing"] = "4+4", ["colour"] = "RAL 9016 " },
        };
        var p = new DetailProject
        {
            Types = { new DetailType { Id = 5, Category = "Windows", Name = "T5", AssemblyCode = "A-WN", Model = "205", Description = "Slide" } },
            Keys = { k },
        };
        var before = p.Copy();
        var l = new DetailText { AssemblyCode = "A-WN", Name = "Sliding" };
        l.Set("desc", "Slide");
        l.Set("glazing", "6+6");
        l.Set("colour", "RAL 9016");
        l.Set("hardware", "Roto");

        Assert.Equal(new[] { "hardware", "glazing" }, DetailRules.Differences(k, l).Select(f => f.Id)); // in the fields' order
        DetailRules.CopyFrom(k, l, DetailField.All.Single(f => f.Id == "glazing"));
        Assert.Equal(new[] { "hardware" }, DetailRules.Differences(k, l).Select(f => f.Id));
        DetailRules.CopyFrom(k, l);
        Assert.Empty(DetailRules.Differences(k, l));

        var plan = DetailPlan.Between(before, p);
        Assert.Equal(new[] { (11L, "glazing", "6+6"), (11L, "hardware", "Roto") }, plan.Write.OrderBy(w => w.Field));
        Assert.Empty(plan.Descriptions);
    }

    [Fact]
    public void TheFieldIdsAreFrozen()
    {
        // They are the office library's stored format (DetailText's values): renaming one loses its texts.
        Assert.Equal("desc series opening wing frame finish colour hardware glazing details remarks",
            string.Join(" ", DetailField.All.Select(f => f.Id)));
    }
}
