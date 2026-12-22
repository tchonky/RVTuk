using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RVTuk.Core.FamilyBrowser.Database;
using RVTuk.Core.FamilyBrowser.Models;
using RVTuk.Core.FamilyBrowser.Standards;
using RVTuk.Core.Shared.Standards;
using Xunit;

namespace RVTuk.Core.Tests.FamilyBrowser.Standards;

public class ParameterStandardTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "rvtuk_std_" + Guid.NewGuid().ToString("N"));
    public ParameterStandardTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private const string VersionGuid = "7622332f-db4d-4d5e-9b93-db8831cf9532";
    private static readonly ParameterRule Version = new() { Guid = VersionGuid, Name = "_Code", GroupTypeId = "", IsInstance = false };
    private static readonly ParameterRule Width = new() { Guid = "56ae50b6-0d0c-4017-9bcc-ed4ec4276971", Name = "_Width", GroupTypeId = "dim", Categories = { "Doors" } };
    private static string Label(string typeId) => typeId == "dim" ? "Dimensions" : "Other";

    private static ParameterModel Shared(string name, string guid, string? group, bool inst = false) =>
        new() { ParameterName = name, Guid = guid, ParamGroup = group, IsInstance = inst, Kind = "Shared" };

    private static RuleResult One(ParameterRule rule, params ParameterModel[] ps) =>
        Assert.Single(ParameterStandard.Check(new[] { rule }, "Doors", ps, Label));

    [Fact] public void Missing() => Assert.Equal(RuleState.Missing, One(Version).State);
    [Fact] public void SameGuidOtherGroup_IsWrongGroup() => Assert.Equal(RuleState.WrongGroup, One(Version, Shared("_Code", VersionGuid, "Graphics")).State);
    [Fact] public void NullGroup_IsOther() => Assert.Equal(RuleState.Ok, One(Version, Shared("_Code", VersionGuid.ToUpperInvariant(), null)).State);
    [Fact] public void TypeDiffers_InRightGroup() => Assert.Equal(RuleState.TypeDiffers, One(Version, Shared("_Code", VersionGuid, "Other", inst: true)).State);

    [Fact]
    public void WrongGroupAndTypeDiffers_IsFixableAndFlagged()
    {
        var r = One(Version, Shared("_Code", VersionGuid, "Data", inst: true));
        Assert.Equal(RuleState.WrongGroup, r.State);
        Assert.True(r.TypeDiffers);
        Assert.True(r.IsFixable);
        Assert.Contains("Force fix", r.Describe("Other"));
    }

    [Theory]
    [InlineData("1", true)]   // a formula keeps the value: Fix makes it type
    [InlineData(null, false)] // no formula: instances may differ, only reported
    public void InstanceWhereTypeIsWanted_FixableOnlyWithAFormula(string? formula, bool fixable)
    {
        var rule = new ParameterRule { Guid = Guid.NewGuid().ToString(), Name = "_Code", GroupTypeId = "", IsInstance = false };
        var r = ParameterStandard.Check(new[] { rule }, null,
            new[] { new ParameterModel { ParameterName = "_Code", Guid = rule.Guid, Kind = "Shared", ParamGroup = "Other", IsInstance = true, Formula = formula } },
            _ => "Other").Single();
        Assert.Equal(RuleState.TypeDiffers, r.State);
        Assert.Equal(fixable, r.IsFixable);
    }

    [Theory]
    [InlineData("Version", null, true)]      // no formula: Fix locks it
    [InlineData("_Version", "", true)]       // the old name too
    [InlineData("Version", "\"2.0\"", false)] // already locked
    [InlineData("_Code", null, false)]       // only the version parameter
    public void VersionWithoutFormula_IsFixable(string name, string? formula, bool needs)
    {
        var rule = new ParameterRule { Guid = Guid.NewGuid().ToString(), Name = name, GroupTypeId = "", IsInstance = false };
        var r = ParameterStandard.Check(new[] { rule }, null,
            new[] { new ParameterModel { ParameterName = name, Guid = rule.Guid, Kind = "Shared", ParamGroup = "Other", Formula = formula } },
            _ => "Other").Single();
        Assert.Equal(needs, r.NeedsFormula);
        Assert.Equal(needs, r.IsProblem && r.IsFixable);
    }

    [Fact]
    public void FamilyParameterWithTheName_IsAClash_FixedByReplacing()
    {
        var r = One(Version, new ParameterModel { ParameterName = "_code", Kind = "Family", ParamGroup = "Other" });
        Assert.Equal(RuleState.NameClash, r.State);
        Assert.True(r.IsFixable);
    }

    [Fact]
    public void OtherSharedParameterWithTheName_IsAClash_LeftAlone()
    {
        var r = One(Version, new ParameterModel { ParameterName = "_code", Kind = "Shared", Guid = Guid.NewGuid().ToString(), ParamGroup = "Other" });
        Assert.Equal(RuleState.NameClash, r.State);
        Assert.False(r.IsFixable);
        Assert.True(r.IsFixableWith(force: true));
    }

    [Fact]
    public void RuleOutsideItsCategories_IsNotChecked()
    {
        Assert.Empty(ParameterStandard.Check(new[] { Width }, "Furniture", new List<ParameterModel>(), Label));
        Assert.Single(ParameterStandard.Check(new[] { Width }, "doors", new List<ParameterModel>(), Label));
    }

    [Fact]
    public void NotStandard_IsABuiltInTag()
    {
        Assert.Contains("Not standard", RVTuk.Core.FamilyBrowser.Util.FamilyFilter.TagsOf(null, VersionStatus.None, false, notStandard: true));
        Assert.Equal(new[] { "Library" }, RVTuk.Core.FamilyBrowser.Util.FamilyFilter.TagsOf("not standard", VersionStatus.None, false));
    }

    [Fact]
    public void LibraryYear_AndSkips()
    {
        Assert.Equal(2024, ParameterStandard.LibraryYear(Enumerable.Repeat(2024, 87).Concat(Enumerable.Repeat(2023, 11)).Append(0)));
        Assert.Equal(2023, ParameterStandard.LibraryYear(new[] { 2024, 2023 }));
        Assert.Equal(0, ParameterStandard.LibraryYear(new[] { 0 }));
        Assert.Null(ParameterStandard.SkipReason(2023, 2024));
        Assert.Null(ParameterStandard.SkipReason(2024, 2024));
        Assert.NotNull(ParameterStandard.SkipReason(2025, 2024));
        Assert.NotNull(ParameterStandard.SkipReason(0, 2024));
    }

    [Fact]
    public void Backups_FindsOnlyThisFamilysNumberedCopies()
    {
        foreach (var f in new[] { "Desk.rfa", "Desk.0001.rfa", "Desk.0012.rfa", "Desk.1.rfa", "Desk 2.0001.rfa" })
            File.WriteAllText(Path.Combine(_root, f), "");
        var found = ParameterStandard.Backups(Path.Combine(_root, "Desk.rfa")).Select(Path.GetFileName).OrderBy(x => x);
        Assert.Equal(new[] { "Desk.0001.rfa", "Desk.0012.rfa" }, found);
    }

    [Theory]
    [InlineData("utf-16")]
    [InlineData("utf-8")]
    public void SharedParameterFile_ReadsParamsWithTheirGroup(string encoding)
    {
        var path = Path.Combine(_root, "sp.txt");
        File.WriteAllText(path,
            "# This is a Revit shared parameter file.\r\n*META\tVERSION\tMINVERSION\r\nMETA\t2\t1\r\n" +
            "*GROUP\tID\tNAME\r\nGROUP\t1\tBasic\r\n" +
            "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\tHIDEWHENNOEDITABLE\r\n" +
            $"PARAM\t{VersionGuid}\t_Version\tTEXT\t\t1\t1\t\t1\t0\r\n" +
            "PARAM\t56ae50b6-0d0c-4017-9bcc-ed4ec4276971\t_Width\tLENGTH\t\t1\t1\t\t1\t0\r\n",
            encoding == "utf-16" ? Encoding.Unicode : new UTF8Encoding(false));
        var defs = SharedParameterFile.Read(path);
        Assert.Equal(new[] { "_Version", "_Width" }, defs.Select(d => d.Name));
        Assert.Equal(VersionGuid, defs[0].Guid);
        Assert.Equal("LENGTH", defs[1].DataType);
        Assert.All(defs, d => Assert.Equal("Basic", d.GroupName));
    }

    [Fact]
    public void SharedParameterFile_MissingOrWrong_ThrowsIOException()
    {
        Assert.Throws<IOException>(() => SharedParameterFile.Read(Path.Combine(_root, "none.txt")));
        var junk = Path.Combine(_root, "junk.txt");
        File.WriteAllText(junk, "hello");
        Assert.Throws<IOException>(() => SharedParameterFile.Read(junk));
    }

    [Fact]
    public void Store_RoundTrips_AndReplaces()
    {
        var db = Path.Combine(_root, "RVTuk.db");
        Assert.Empty(ParameterStandardStore.ReadAll(db));
        new IndexRepository(db).Dispose();
        Assert.Empty(ParameterStandardStore.ReadAll(db)); // no table yet

        ParameterStandardStore.Save(db, new[] { Width, Version });
        var read = ParameterStandardStore.ReadAll(db);
        Assert.Equal(new[] { "_Width", "_Code" }, read.Select(r => r.Name));
        Assert.Equal(new[] { "Doors" }, read[0].Categories);
        Assert.Empty(read[1].Categories);
        Assert.Equal("dim", read[0].GroupTypeId);

        ParameterStandardStore.Save(db, new[] { Version });
        Assert.Equal("_Code", Assert.Single(ParameterStandardStore.ReadAll(db)).Name);
    }

    [Fact]
    public void GetAllParameters_HasScannedFamiliesOnly()
    {
        var db = Path.Combine(_root, "RVTuk.db");
        long scanned, bare;
        using (var index = new IndexRepository(db))
        {
            scanned = index.InsertFamily("Doors/A.rfa", "A.rfa");
            index.UpdateFamilyMetadata(scanned, "Doors", new List<ParameterModel> { Shared("_Version", VersionGuid, "Other") },
                null, revitYear: 2024, modifiedDate: DateTime.UtcNow, fileSize: 1, familyVersion: null);
            bare = index.InsertFamily("Doors/B.rfa", "B.rfa");
        }
        using var repo = new BrowserRepository(db);
        var all = repo.GetAllParameters();
        Assert.Equal(VersionGuid, Assert.Single(all[scanned]).Guid);
        Assert.False(all.ContainsKey(bare));
    }
}
