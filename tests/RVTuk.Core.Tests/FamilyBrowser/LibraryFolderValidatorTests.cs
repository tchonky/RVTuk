using System;
using System.IO;
using RVTuk.Core.Shared.Config;
using RVTuk.Core.FamilyBrowser.Config;
using Xunit;

namespace RVTuk.Core.Tests.FamilyBrowser;

public class LibraryFolderValidatorTests : IDisposable
{
    private readonly string _root;

    public LibraryFolderValidatorTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "rvtuk_lib_" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    [Fact]
    public void EmptyPath_IsRejected()
    {
        Assert.NotNull(LibraryFolderValidator.Validate(""));
    }

    [Fact]
    public void NonexistentFolder_IsRejected()
    {
        Assert.NotNull(LibraryFolderValidator.Validate(Path.Combine(_root, "does-not-exist")));
    }

    // The library folder; the database goes in DB beside it, inside _root.
    private string Library => Path.Combine(_root, "Families");

    [Fact]
    public void WritableFolderWithoutDatabase_IsAccepted()
    {
        Directory.CreateDirectory(Library);
        Assert.Null(LibraryFolderValidator.Validate(Library));
    }

    [Fact]
    public void FolderWithExistingDatabase_IsAccepted()
    {
        Directory.CreateDirectory(Library);
        var dbDir = Path.Combine(_root, AppConfig.DbFolderName);
        Directory.CreateDirectory(dbDir);
        File.WriteAllText(Path.Combine(dbDir, "RVTuk.db"), "");

        Assert.Null(LibraryFolderValidator.Validate(Library));
    }

    [Fact]
    public void Validate_DoesNotLeaveProbeArtifacts()
    {
        Directory.CreateDirectory(Library);
        LibraryFolderValidator.Validate(Library);

        Assert.Empty(Directory.GetFiles(_root));
    }
}
