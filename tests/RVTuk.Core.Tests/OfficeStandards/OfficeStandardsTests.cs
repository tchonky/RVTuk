using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RVTuk.Core.OfficeStandards;
using RVTuk.Core.Shared.Graphics;
using Xunit;

namespace RVTuk.Core.Tests.OfficeStandards;

internal static class Types
{
    public static StandardType Style(string name, string pen = "1", string colour = "#000000", string pattern = "Solid") =>
        Make(StandardKind.LineStyleKey, name, ("Pen", pen), ("Colour", colour), ("Pattern", pattern));

    public static StandardType Dashes(string name, string segments = "Dash 3, Space 1.5") =>
        Make(StandardKind.LinePatternKey, name, ("Segments", segments));

    public static StandardType Drafting(string name, string grids = "45, 0, 0, 0, 1.5") =>
        Make(StandardKind.DraftingPatternKey, name, ("Grids", grids), ("Orientation", "Orient to view"));

    public static StandardType Region(string name, string foreground = "Solid fill", string background = "") =>
        Make(StandardKind.FilledRegionKey, name, ("Foreground pattern", foreground), ("Foreground colour", "#808080"),
            ("Background pattern", background), ("Background colour", "#FFFFFF"), ("Line weight", "1"), ("Masking", "Yes"));

    public static StandardType Param(string name, string guid = "6f1c2a3b-0000-4000-8000-000000000001", string group = "Identity Data",
        string binding = "Instance", string categories = "Doors\nWalls") =>
        Make(StandardKind.ProjectParameterKey, name, ("GUID", guid), ("Data type", "Text"), ("Group", group), ("Binding", binding), ("Categories", categories));

    public static StandardType Make(string kind, string name, params (string Field, string Value)[] fields)
    {
        var t = new StandardType { Kind = kind, Name = name };
        foreach (var (f, v) in fields) t.Set(f, v);
        return t;
    }

    public static ProjectType InProject(StandardType t, int uses = 1) => new ProjectType { Id = 100, Uses = uses, Type = t };
}

public class StandardsComparerTests
{
    private static List<StandardRow> Compare(StandardKind kind, IEnumerable<StandardType> project, params StandardType[] office) =>
        StandardsComparer.Compare(kind, project.Select(t => Types.InProject(t)), office);

    private static StandardRow Param(StandardType project, StandardType office) =>
        Assert.Single(Compare(StandardKind.ProjectParameters, new[] { project }, office));

    [Fact]
    public void A_parameter_s_categories_compare_in_any_order_and_case()
    {
        Assert.Equal(RowState.Same, Param(Types.Param("KK_Code", categories: "walls\nDoors"), Types.Param("KK_Code")).State);
    }

    [Fact]
    public void One_shared_parameter_is_the_same_whatever_its_data_type_is_called()
    {
        var project = Types.Param("KK_Code");
        project.Set("Data type", "Texte");
        Assert.Equal(RowState.Same, Param(project, Types.Param("KK_Code")).State);
    }

    [Fact]
    public void Another_parameter_of_the_same_name_cannot_be_synced()
    {
        var row = Param(Types.Param("KK_Code", guid: "6f1c2a3b-0000-4000-8000-0000000000ff"), Types.Param("KK_Code"));
        Assert.Equal(RowState.Differs, row.State);
        Assert.Contains("GUID", row.Blocked);
    }

    [Fact]
    public void Sync_adds_categories_and_moves_the_group_but_keeps_what_would_lose_values()
    {
        // The office's group, and Doors, Sync can do; Windows and the type binding stay as this project has them.
        var row = Param(Types.Param("KK_Code", group: "Other", binding: "Type", categories: "Walls\nWindows"), Types.Param("KK_Code"));
        Assert.Null(row.Blocked);
        Assert.Contains("Windows", row.SyncLeaves);
        Assert.Contains("a type parameter", row.SyncLeaves);

        // With only those left, Sync has nothing to do.
        row = Param(Types.Param("KK_Code", categories: "Doors\nWalls\nWindows"), Types.Param("KK_Code"));
        Assert.Contains("Windows", row.Blocked);
    }

    [Fact]
    public void A_plain_project_parameter_cannot_be_got()
    {
        var row = Assert.Single(Compare(StandardKind.ProjectParameters, new StandardType[0], Types.Param("KK_Note", guid: "")));
        Assert.Equal(RowState.OnlyInOffice, row.State);
        Assert.Contains("shared", row.Blocked);
    }

    [Fact]
    public void Each_pair_gets_its_state()
    {
        var rows = Compare(StandardKind.LineStyles,
            new[] { Types.Style("Same"), Types.Style("Differs", pen: "3"), Types.Style("Mine") },
            Types.Style("Same"), Types.Style("Differs", pen: "1"), Types.Style("Theirs"));

        Assert.Equal(RowState.Same, rows.Single(r => r.Name == "Same").State);
        var differs = rows.Single(r => r.Name == "Differs");
        Assert.Equal(RowState.Differs, differs.State);
        Assert.Equal(new[] { "Pen" }, differs.Differences);
        Assert.Equal(RowState.OnlyInProject, rows.Single(r => r.Name == "Mine").State);
        Assert.Equal(RowState.OnlyInOffice, rows.Single(r => r.Name == "Theirs").State);
    }

    [Fact]
    public void Names_match_with_case_and_outer_spaces_ignored()
    {
        var row = Assert.Single(Compare(StandardKind.LineStyles, new[] { Types.Style(" kk_thin ") }, Types.Style("KK_Thin")));
        Assert.Equal(RowState.Same, row.State);
    }

    [Fact]
    public void Values_are_compared_as_what_they_mean()
    {
        var project = Types.Dashes("KK_Dash", "dash 3.0, space 1.50");
        var row = Assert.Single(Compare(StandardKind.LinePatterns, new[] { project }, Types.Dashes("KK_Dash", "Dash 3, Space 1.5")));
        Assert.Equal(RowState.Same, row.State);

        var style = Assert.Single(Compare(StandardKind.LineStyles, new[] { Types.Style("A", colour: "#ff0000") }, Types.Style("A", colour: "#FF0000")));
        Assert.Equal(RowState.Same, style.State);
    }

    [Fact]
    public void A_former_name_matches_and_is_a_difference_where_Revit_can_rename()
    {
        var office = Types.Dashes("KK_Dash 3-1.5");
        office.FormerNames.Add("KK_Dash");
        var row = Assert.Single(Compare(StandardKind.LinePatterns, new[] { Types.Dashes("KK_Dash") }, office));
        Assert.True(row.Renamed);
        Assert.Equal(RowState.Differs, row.State);
        Assert.Empty(row.Differences);
    }

    [Fact]
    public void A_renamed_line_style_with_the_same_look_is_the_same()
    {
        // Revit cannot rename a line style, so a Sync could never make the names agree.
        var office = Types.Style("KK_Thin 1");
        office.FormerNames.Add("KK_Thin");
        var row = Assert.Single(Compare(StandardKind.LineStyles, new[] { Types.Style("KK_Thin") }, office));
        Assert.True(row.Renamed);
        Assert.Equal(RowState.Same, row.State);
    }

    [Fact]
    public void A_former_name_never_takes_a_type_the_office_still_names()
    {
        var renamed = Types.Dashes("New");
        renamed.FormerNames.Add("Old");
        var rows = Compare(StandardKind.LinePatterns, new[] { Types.Dashes("Old") }, renamed, Types.Dashes("Old"));
        Assert.Equal(RowState.Same, rows.Single(r => r.Name == "Old").State);
        Assert.Equal(RowState.OnlyInOffice, rows.Single(r => r.Name == "New").State);
    }
}

public class PatternTextTests
{
    [Fact]
    public void Segments_read_back_as_written()
    {
        Assert.True(PatternText.TryParseSegments("Dash 3, Space 1.5, Dot, Space 1.5", out var s, out _));
        Assert.Equal(new[] { SegmentMark.Dash, SegmentMark.Space, SegmentMark.Dot, SegmentMark.Space }, s.Select(x => x.Mark));
        Assert.Equal(3 / 304.8, s[0].Feet, 9);
        Assert.Equal("Dash 3, Space 1.5, Dot, Space 1.5", PatternText.FormatSegments(s));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Dash 3")]
    [InlineData("Space 1, Dash 3")]
    [InlineData("Dash 3, Dash 2")]
    [InlineData("Dash 0, Space 1")]
    [InlineData("Dash x, Space 1")]
    public void Segments_Revit_would_refuse_are_refused(string text)
    {
        Assert.False(PatternText.TryParseSegments(text, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void Grids_round_trip_through_pat_lines()
    {
        var grid = new PatternGrid { Angle = Math.PI / 4, OriginU = 1 / 304.8, OriginV = 0, Shift = 0.5 / 304.8, Offset = 1.5 / 304.8, Segments = new[] { 3 / 304.8, 1.5 / 304.8 } };
        var text = PatternText.FormatGrids(new[] { grid });
        Assert.Equal("45, 1, 0, 0.5, 1.5, 3, -1.5", text);

        Assert.True(PatternText.TryParseGrids(text, out var back, out _));
        var g = Assert.Single(back);
        Assert.Equal(grid.Angle, g.Angle, 9);
        Assert.Equal(grid.Offset, g.Offset, 9);
        Assert.Equal(grid.Segments, g.Segments.Select(x => Math.Round(x, 12)).ToArray(), new ToleranceComparer());
        Assert.Equal(text, PatternText.FormatGrids(back));
    }

    [Theory]
    [InlineData("")]
    [InlineData("45, 0, 0, 0")]
    [InlineData("45, 0, 0, 0, 0")]
    [InlineData("45, 0, 0, 0, 1.5, 3")]
    [InlineData("45, 0, 0, a, 1.5")]
    [InlineData("45, 0, 0, 0, 1.5, 0, -1")]
    public void Grids_Revit_would_refuse_are_refused(string text)
    {
        Assert.False(PatternText.TryParseGrids(text, out _, out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    private sealed class ToleranceComparer : IEqualityComparer<double>
    {
        public bool Equals(double a, double b) => Math.Abs(a - b) < 1e-9;
        public int GetHashCode(double obj) => 0;
    }
}

public class FieldRulesTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("17")]
    [InlineData("2.5")]
    [InlineData("")]
    public void A_pen_is_1_to_16(string pen) =>
        Assert.NotNull(FieldRules.Check(StandardKind.LineStyles.Fields[0], pen));

    [Theory]
    [InlineData("#00000")]
    [InlineData("000000")]
    [InlineData("#GG0000")]
    public void A_colour_is_hash_and_six_hex_digits(string colour) =>
        Assert.NotNull(FieldRules.Check(StandardKind.LineStyles.Fields[1], colour));

    [Fact]
    public void A_pattern_field_names_its_kind()
    {
        var fg = StandardKind.FilledRegions.Fields[0];
        Assert.Equal((StandardKind.ModelPatternKey, "Brick"), FieldRules.Reference(fg, "Brick [model]"));
        Assert.Equal((StandardKind.DraftingPatternKey, "Diagonal up"), FieldRules.Reference(fg, "Diagonal up"));
        Assert.Null(FieldRules.Reference(fg, "Solid fill"));
        Assert.Null(FieldRules.Reference(fg, ""));
        Assert.Null(FieldRules.Reference(StandardKind.LineStyles.Fields[2], "Solid"));
    }
}

public class StandardsLibraryTests : IDisposable
{
    // The library folder; its requests go to DB\Requests beside it, inside the temp folder.
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rvtuk_std_" + Guid.NewGuid().ToString("N"), "Families");
    private string Db => Path.Combine(_root, ".DB", "RVTukStandards.db");

    public void Dispose()
    {
        try { Directory.Delete(Path.GetDirectoryName(_root)!, true); } catch { }
    }

    private StandardsLibrary Admin() => new StandardsLibrary(Db, _root, true, "daniel");
    private StandardsLibrary Staff() => new StandardsLibrary(Db, _root, false, "dana");

    private static (StandardType, string?) New(StandardType t) => (t, null);

    [Fact]
    public void Saved_types_read_back_for_everybody()
    {
        Assert.Null(Admin().Save(new[] { New(Types.Dashes("KK_Dash")), New(Types.Style("KK_Hidden", pattern: "KK_Dash")) }));

        var staff = Staff();
        Assert.Equal(2, staff.Types.Count);
        var style = staff.Find(StandardKind.LineStyleKey, "kk_hidden")!;
        Assert.Equal("KK_Dash", style.Get("Pattern"));
        Assert.Equal("daniel", style.By);
    }

    [Fact]
    public void Only_the_maintainer_saves()
    {
        Assert.NotNull(Staff().Save(new[] { New(Types.Dashes("KK_Dash")) }));
    }

    [Fact]
    public void A_type_drawing_with_a_pattern_the_library_lacks_is_refused()
    {
        var error = Admin().Save(new[] { New(Types.Style("KK_Hidden", pattern: "KK_Dash")) });
        Assert.Contains("KK_Dash", error);
        Assert.Empty(Staff().Types);
    }

    [Fact]
    public void A_parameter_needs_a_category()
    {
        Assert.Contains("Categories", Admin().Save(new[] { New(Types.Param("KK_Code", categories: " \n ")) }));
    }

    [Fact]
    public void A_bad_value_is_refused_with_its_field()
    {
        var error = Admin().Save(new[] { New(Types.Style("KK_Thin", pen: "20")) });
        Assert.Contains("Pen", error);
    }

    [Fact]
    public void A_rename_keeps_the_old_name_and_what_drew_with_it_follows()
    {
        var admin = Admin();
        Assert.Null(admin.Save(new[] { New(Types.Dashes("KK_Dash")), New(Types.Style("KK_Hidden", pattern: "KK_Dash")) }));

        var renamed = admin.Find(StandardKind.LinePatternKey, "KK_Dash")!.Copy();
        renamed.Name = "KK_Dash 3-1.5";
        Assert.Null(admin.Save(new[] { (renamed, (string?)"KK_Dash") }));

        var staff = Staff();
        Assert.Null(staff.Find(StandardKind.LinePatternKey, "KK_Dash"));
        Assert.Equal(new[] { "KK_Dash" }, staff.Find(StandardKind.LinePatternKey, "KK_Dash 3-1.5")!.FormerNames);
        Assert.Equal("KK_Dash 3-1.5", staff.Find(StandardKind.LineStyleKey, "KK_Hidden")!.Get("Pattern"));
    }

    [Fact]
    public void Both_fields_follow_a_rename_of_the_pattern_they_name()
    {
        var admin = Admin();
        Assert.Null(admin.Save(new[] { New(Types.Drafting("Diagonal up")), New(Types.Region("KK_Hatch", "Diagonal up", "Diagonal up")) }));

        var renamed = admin.Find(StandardKind.DraftingPatternKey, "Diagonal up")!.Copy();
        renamed.Name = "KK_Diagonal";
        Assert.Null(admin.Save(new[] { (renamed, (string?)"Diagonal up") }));

        var hatch = Staff().Find(StandardKind.FilledRegionKey, "KK_Hatch")!;
        Assert.Equal("KK_Diagonal", hatch.Get("Foreground pattern"));
        Assert.Equal("KK_Diagonal", hatch.Get("Background pattern"));
    }

    [Fact]
    public void A_rename_onto_another_type_is_refused()
    {
        var admin = Admin();
        Assert.Null(admin.Save(new[] { New(Types.Dashes("A")), New(Types.Dashes("B")) }));
        var a = admin.Find(StandardKind.LinePatternKey, "A")!.Copy();
        a.Name = "b";
        Assert.NotNull(admin.Save(new[] { (a, (string?)"A") }));
    }

    [Fact]
    public void A_pattern_something_draws_with_cannot_be_deleted()
    {
        var admin = Admin();
        Assert.Null(admin.Save(new[] { New(Types.Drafting("Diagonal up")), New(Types.Region("KK_Hatch", "Diagonal up")) }));
        Assert.Contains("KK_Hatch", admin.Delete(StandardKind.DraftingPatternKey, "Diagonal up"));
        Assert.Null(admin.Delete(StandardKind.FilledRegionKey, "KK_Hatch"));
        Assert.Null(admin.Delete(StandardKind.DraftingPatternKey, "Diagonal up"));
        Assert.Empty(Staff().Types);
    }

    [Fact]
    public void A_suggestion_carries_what_it_draws_with_and_is_accepted_whole()
    {
        Admin(); // the maintainer's first opening makes the requests folder
        Assert.Null(Staff().Suggest(new[] { Types.Style("KK_Hidden", pattern: "KK_Dash"), Types.Dashes("KK_Dash") }));

        var admin = Admin();
        var s = Assert.Single(admin.Suggestions);
        Assert.Equal("KK_Hidden", s.Type.Name);
        Assert.Equal("dana", s.Type.By);
        Assert.Null(admin.Accept(s));

        Assert.Equal(2, Staff().Types.Count);
        Assert.Empty(Admin().Suggestions);
    }

    [Fact]
    public void Accepting_keeps_a_pattern_the_office_added_since()
    {
        Admin();
        Assert.Null(Staff().Suggest(new[] { Types.Style("KK_Hidden", pattern: "KK_Dash"), Types.Dashes("KK_Dash", "Dash 1, Space 1") }));
        var admin = Admin();
        Assert.Null(admin.Save(new[] { New(Types.Dashes("KK_Dash", "Dash 3, Space 1.5")) }));

        Assert.Null(admin.Accept(Assert.Single(admin.Suggestions)));
        Assert.Equal("Dash 3, Space 1.5", Staff().Find(StandardKind.LinePatternKey, "KK_Dash")!.Get("Segments"));
        Assert.NotNull(Staff().Find(StandardKind.LineStyleKey, "KK_Hidden"));
    }

    [Fact]
    public void Everybody_sees_the_suggestions_waiting()
    {
        Admin();
        var staff = Staff();
        Assert.Null(staff.Suggest(new[] { Types.Dashes("KK_Dash") }));
        Assert.Single(staff.Suggestions);
        Assert.Equal("dana", Assert.Single(Staff().Suggestions).Type.By);
    }

    [Fact]
    public void A_suggestion_is_declined_only_with_a_reason()
    {
        Admin();
        Assert.Null(Staff().Suggest(new[] { Types.Dashes("KK_Dash") }));
        var admin = Admin();
        var s = Assert.Single(admin.Suggestions);
        Assert.NotNull(admin.Decline(s, "  "));
        Assert.Null(admin.Decline(s, "We have KK_Dash 3-1.5"));
        Assert.Empty(Admin().Suggestions);
        Assert.Empty(Staff().Types);
    }

    [Fact]
    public void Suggesting_before_the_maintainer_made_the_folder_says_so()
    {
        Assert.Contains("Requests", Staff().Suggest(new[] { Types.Dashes("KK_Dash") }));
    }
}
