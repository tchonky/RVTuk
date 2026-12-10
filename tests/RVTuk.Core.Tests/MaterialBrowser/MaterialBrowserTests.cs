using System;
using System.IO;
using System.Linq;
using RVTuk.Core.MaterialBrowser;
using Xunit;

namespace RVTuk.Core.Tests.MaterialBrowser;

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

public class MaterialFieldLayoutTests
{
    [Fact]
    public void CommentsTakesAColumnAndTheNextFieldsFillTheGapBeforeIt()
    {
        // As in the mock: Class | Comments (3 rows) | Mark, with Keywords and Keynote under Class.
        var placed = MaterialFieldLayout.Place(new[]
            { "Description", "Class", "Comments", "Keywords", "Keynote", "Mark", "Manufacturer", "Model" });

        Assert.DoesNotContain(placed, p => p.Name == "Description");
        Assert.Equal(("Class", 0, 0, 1), placed[0]);
        Assert.Equal(("Comments", 1, 0, 3), placed[1]);
        Assert.Equal(("Keywords", 0, 1, 1), placed[2]);
        Assert.Equal(("Keynote", 0, 2, 1), placed[3]);
        Assert.Equal(("Mark", 2, 0, 1), placed[4]);
        Assert.Equal(("Model", 2, 2, 1), placed[6]);
    }

    [Fact]
    public void CommentsFirstUsesTheFirstColumn() =>
        Assert.Equal(("Comments", 0, 0, 3), MaterialFieldLayout.Place(new[] { "Comments", "Mark" })[0]);

    [Fact]
    public void SavedSettingsLeadThenNewParametersByDefaultThenByName()
    {
        var saved = new[] { new MaterialFieldSetting { Name = "Mark", Show = false } };
        var merged = MaterialFieldLayout.Merge(saved, new[] { "Zeta", "Mark", "Description", "alpha" });

        Assert.Equal(new[] { "Mark", "Description", "alpha", "Zeta" }, merged.Select(m => m.Name).ToArray());
        Assert.Equal(new[] { false, true, false, false }, merged.Select(m => m.Show).ToArray());
    }
}

public class MaterialSearchTests
{
    [Theory]
    [InlineData("64 001", true)]
    [InlineData("001 09", true)]
    [InlineData("64 002", false)]
    [InlineData("  ", true)]
    [InlineData("OAK", true)]
    public void EveryWordMustAppearAnywhere(string query, bool expected) =>
        Assert.Equal(expected, MaterialSearch.Matches("Oak parquet | KK_Floors | 09 64 00 | 001", query));
}

public class MaterialLineStyleStoreTests : IDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), "rvtuk_mls_" + Guid.NewGuid().ToString("N"), "RVTuk.db");

    public void Dispose()
    {
        try { Directory.Delete(Path.GetDirectoryName(_db)!, true); } catch (IOException) { }
    }

    [Fact]
    public void AMissingDatabaseReadsEmpty() => Assert.Empty(MaterialLineStyleStore.ReadAll(_db));

    [Fact]
    public void SavedStylesReadBackAndASecondSaveReplaces()
    {
        MaterialLineStyleStore.Save(_db, new[]
        {
            new MaterialLineStyle { MaterialName = "Plaster", StyleName = "_DP-Mat Plaster", PatternName = "Dash dot", Colour = new Rgb(255, 0, 0) },
            new MaterialLineStyle { MaterialName = "Tile", StyleName = "_DP-Mat Tile" },
        });
        MaterialLineStyleStore.Save(_db, new[]
        {
            new MaterialLineStyle { MaterialName = "PLASTER", StyleName = "_DP-Mat Plaster", PatternName = null, Colour = new Rgb(0, 0, 255) },
        });

        var all = MaterialLineStyleStore.ReadAll(_db);
        Assert.Equal(2, all.Count);
        Assert.Null(all["plaster"].PatternName);
        Assert.Equal(new Rgb(0, 0, 255), all["Plaster"].Colour);
        Assert.Null(all["Tile"].Colour);
    }

    [Fact]
    public void ADatabaseWithoutTheTableReadsEmpty()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_db)!);
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + _db + ";Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE Families (Id INTEGER)";
            cmd.ExecuteNonQuery();
        }
        Assert.Empty(MaterialLineStyleStore.ReadAll(_db));
    }
}
