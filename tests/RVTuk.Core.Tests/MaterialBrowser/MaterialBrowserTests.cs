using System;
using System.IO;
using System.Linq;
using RVTuk.Core.MaterialBrowser;
using RVTuk.Core.Shared.Standards;
using Xunit;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.Core.Tests.MaterialBrowser;

public class MaterialFieldLayoutTests
{
    [Fact]
    public void FieldsFillColumnsOfThreeTopToBottom()
    {
        var placed = MaterialFieldLayout.Place(new[]
            { "Description", "Class", "Comments", "Keywords", "Mark", "Manufacturer", "Model", "Cost" });

        Assert.DoesNotContain(placed, p => p.Name == "Description");
        Assert.Equal(("Class", 0, 0, 1), placed[0]);
        Assert.Equal(("Keywords", 0, 2, 1), placed[2]);
        Assert.Equal(("Mark", 1, 0, 1), placed[3]);
        Assert.Equal(("Cost", 2, 0, 1), placed[6]);
    }

    [Fact]
    public void KeynoteIsNeverListed()
    {
        var saved = new[] { new MaterialFieldSetting { Name = "Keynote", Show = true } };
        Assert.DoesNotContain(MaterialFieldLayout.Merge(saved, new[] { "Keynote", "Mark" }), m => m.Name == "Keynote");
    }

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

public class MaterialLibraryTests : IDisposable
{
    // The library folder; its requests go to DB\Requests beside it, inside the temp folder.
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rvtuk_mlib_" + Guid.NewGuid().ToString("N"), "Families");
    private string Db => Path.Combine(_root, ".DB", "RVTuk.db");

    public void Dispose()
    {
        try { Directory.Delete(Path.GetDirectoryName(_root)!, true); } catch { }
    }

    private static System.Collections.Generic.List<FillPatternInfo> Fills() => new System.Collections.Generic.List<FillPatternInfo>
    {
        new FillPatternInfo { Id = 10, Name = "<Solid fill>", IsDrafting = true, IsSolid = true },
        new FillPatternInfo { Id = 11, Name = "Diagonal up", IsDrafting = true, Grids = new[] { new PatternGrid { Angle = 0.785, Offset = 0.01 } } },
    };

    private static MaterialRecord Record(string name, string description) => new MaterialRecord
    {
        Name = name,
        Class = "KK_Walls",
        Cut = new PatternPair { Foreground = new PatternSlot { PatternId = 11, Colour = new Rgb(1, 2, 3) } },
        Surface = new PatternPair { Foreground = new PatternSlot { PatternId = 10, Colour = new Rgb(200, 200, 200) } },
        Fields = new System.Collections.Generic.List<MaterialField>
        {
            new MaterialField { Name = "Class", Value = "KK_Walls" },
            new MaterialField { Name = "Description", Value = description },
        },
    };

    [Fact]
    public void Saved_material_reads_back_and_matches()
    {
        var admin = new MaterialLibrary(Db, _root, true, Fills(), "daniel");
        admin.Save(Record("Plaster", "15 mm"));

        var other = new MaterialLibrary(Db, _root, false, Fills(), "dana");
        var entry = Assert.Single(other.Entries);
        Assert.True(MaterialLibrary.Same(Record("Plaster", "15 mm"), entry));
        Assert.False(MaterialLibrary.Same(Record("Plaster", "20 mm"), entry));
    }

    [Fact]
    public void Deleted_material_leaves_the_library()
    {
        var admin = new MaterialLibrary(Db, _root, true, Fills(), "daniel");
        admin.Save(Record("Plaster", "15 mm"));
        admin.Save(Record("Brick", ""));
        admin.Delete("Plaster");
        Assert.Null(admin.Find("Plaster"));
        Assert.Equal("Brick", Assert.Single(new MaterialLibrary(Db, _root, false, Fills(), "dana").Entries).Name);
        Assert.Throws<InvalidOperationException>(() => new MaterialLibrary(Db, _root, false, Fills(), "dana").Delete("Brick"));
    }

    [Fact]
    public void A_pattern_the_project_lacks_gets_a_made_up_id_and_its_grids()
    {
        new MaterialLibrary(Db, _root, true, Fills(), "daniel").Save(Record("Plaster", "15 mm"));
        var fills = Fills().Where(f => f.Id != 11).ToList();
        var lib = new MaterialLibrary(Db, _root, false, fills, "dana");
        var id = lib.Entries[0].Cut.Foreground.PatternId;
        Assert.True(id < -1);
        var made = fills.Single(f => f.Id == id);
        Assert.Equal("Diagonal up", made.Name);
        Assert.Single(made.Grids);
        Assert.Equal(10, lib.Entries[0].Surface.Foreground.PatternId); // solid matches the project's own
    }

    [Fact]
    public void Suggestion_reaches_the_admin_and_accepting_files_it()
    {
        new MaterialLibrary(Db, _root, true, Fills(), "daniel"); // the maintainer's first open makes the folder
        new MaterialLibrary(Db, _root, false, Fills(), "dana").Suggest(Record("Brick", "Reclaimed"));

        var admin = new MaterialLibrary(Db, _root, true, Fills(), "daniel");
        var s = Assert.Single(admin.Suggestions);
        Assert.Equal("dana", s.Material.By);
        admin.Accept(s);
        Assert.Empty(admin.Suggestions);
        Assert.NotNull(admin.Find("brick"));
        Assert.Empty(new MaterialLibrary(Db, _root, true, Fills(), "daniel").Suggestions);
    }

    [Fact]
    public void Suggesting_without_the_folder_says_so()
    {
        var lib = new MaterialLibrary(Db, _root, false, Fills(), "dana");
        Assert.Throws<DirectoryNotFoundException>(() => lib.Suggest(Record("Brick", "")));
    }

    [Fact]
    public void Sync_copies_values_the_project_has()
    {
        var project = Record("Plaster", "old");
        project.Fields.Add(new MaterialField { Name = "Mark", Value = "P1" });
        MaterialLibrary.CopyInto(Record("Plaster", "new"), project);
        Assert.Equal("new", project.Fields.Single(f => f.Name == "Description").Value);
        Assert.Equal("P1", project.Fields.Single(f => f.Name == "Mark").Value);
    }
}

public class StandardsDatabaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rvtuk_mdb_" + Guid.NewGuid().ToString("N"), ".DB");
    private string Families => Path.Combine(_dir, "RVTuk.db");
    private string Materials => Path.Combine(_dir, StandardsDatabase.FileName);

    public void Dispose()
    {
        try { File.SetAttributes(Families, FileAttributes.Normal); } catch { }
        try { Directory.Delete(Path.GetDirectoryName(_dir)!, true); } catch { }
    }

    private static Microsoft.Data.Sqlite.SqliteConnection Open(string path)
    {
        var c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path + ";Pooling=False");
        c.Open();
        return c;
    }

    private static void Exec(string path, string sql)
    {
        using var c = Open(path);
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private void OldLibrary()
    {
        Directory.CreateDirectory(_dir);
        Exec(Families, "CREATE TABLE Families (Id INTEGER)");
        MaterialLineStyleStore.Save(Families, new[] { new MaterialLineStyle { MaterialName = "Plaster", StyleName = "_DP-Mat Plaster" } });
        Exec(Families, "CREATE TABLE MaterialLibrary (Name TEXT NOT NULL PRIMARY KEY COLLATE NOCASE, Json TEXT NOT NULL); " +
                       "INSERT INTO MaterialLibrary VALUES ('Tile', '{\"Name\":\"Tile\"}')");
    }

    [Fact]
    public void The_maintainers_first_open_copies_both_tables_out_and_leaves_them_in_place()
    {
        OldLibrary();

        Assert.Equal(Materials, StandardsDatabase.Resolve(Families));

        Assert.Equal("_DP-Mat Plaster", MaterialLineStyleStore.ReadAll(Materials)["plaster"].StyleName);
        using (var c = Open(Materials))
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT Json FROM MaterialLibrary WHERE Name = 'Tile'";
            Assert.Equal("{\"Name\":\"Tile\"}", cmd.ExecuteScalar());
        }
        Assert.Single(MaterialLineStyleStore.ReadAll(Families));   // older add-ins still read it
        Assert.Single(Directory.GetFiles(_dir, StandardsDatabase.FileName + "*"));   // no temp file left
    }

    [Fact]
    public void An_existing_materials_file_is_used_as_it_is()
    {
        OldLibrary();
        MaterialLineStyleStore.Save(Materials, new[] { new MaterialLineStyle { MaterialName = "Oak", StyleName = "_DP-Mat Oak" } });

        Assert.Equal(Materials, StandardsDatabase.Resolve(Families));
        Assert.Equal(new[] { "Oak" }, MaterialLineStyleStore.ReadAll(Materials).Keys.ToArray());
    }

    [Fact]
    public void A_library_without_materials_starts_the_new_file_empty()
    {
        Directory.CreateDirectory(_dir);
        Exec(Families, "CREATE TABLE Families (Id INTEGER)");

        Assert.Equal(Materials, StandardsDatabase.Resolve(Families));
        Assert.False(File.Exists(Materials));
    }

    [Fact]
    public void A_view_only_user_keeps_reading_the_old_file_until_the_new_one_arrives()
    {
        OldLibrary();
        File.SetAttributes(Families, FileAttributes.ReadOnly);

        Assert.Equal(Families, StandardsDatabase.Resolve(Families));
        Assert.False(File.Exists(Materials));
    }
}
