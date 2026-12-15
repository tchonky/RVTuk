using System.Collections.Generic;
using System.Linq;
using System.Text;
using RVTuk.Core.AssemblyCodeEditor;
using Xunit;

namespace RVTuk.Core.Tests.AssemblyCodeEditor;

public class AssemblyCodeFileTests
{
    [Fact]
    public void ReadsTheLevelsAsATreeAndWritesBackTheSameBytes()
    {
        // The shape of Autodesk's own file: level 4 may hold 5, and a category id may follow.
        var text = "# office codes\r\nA\tSubstructure\t1\t\r\nA10\tFoundations\t2\t\r\nA1010\tריצוף פורצלן 60/60 Tile\t3\t-2001300\r\nB\tShell\t1\t\r\n";
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray();

        var file = AssemblyCodeFile.Parse(bytes);

        Assert.Equal(new[] { "A<", "A10<A", "A1010<A10", "B<" }, file.Codes.Select(k => k.Key + "<" + k.Parent));
        Assert.Equal("ריצוף פורצלן 60/60 Tile", file.Codes[2].Text);
        Assert.Equal("-2001300", file.Codes[2].Category);
        Assert.Equal(new[] { "# office codes" }, file.Other);
        Assert.Equal(bytes, file.ToBytes());
    }

    [Fact]
    public void ACodeAddedLastIsWrittenInsideItsHeading()
    {
        var file = AssemblyCodeFile.Parse(Encoding.UTF8.GetBytes("A\tWalls\t1\r\nB\tFloors\t1\r\n"));
        file.Codes.Add(new AssemblyCode { Key = "A1", Text = "Block", Parent = "A" });

        Assert.Equal("A\tWalls\t1\t\r\nA1\tBlock\t2\t\r\nB\tFloors\t1\t\r\n", Encoding.UTF8.GetString(file.ToBytes()));
    }

    [Fact]
    public void ASixthLevelIsRefused()
    {
        var codes = Enumerable.Range(1, 6).Select(i => new AssemblyCode { Key = "L" + i, Parent = i > 1 ? "L" + (i - 1) : "" }).ToList();

        Assert.Null(AssemblyCodeFile.Problem(codes.Take(5).ToList()));
        Assert.Equal("L6 is on level 6; Revit reads 5 levels at most.", AssemblyCodeFile.Problem(codes));
    }

    [Fact]
    public void AFileWithoutAMarkThatIsNotUtf8IsReadAsHebrewWindows()
    {
#if !NETFRAMEWORK
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
        var cp = Encoding.GetEncoding(1255);
        var file = AssemblyCodeFile.Parse(cp.GetBytes("1\tטיח\r\n"));

        Assert.Equal("טיח", file.Codes[0].Text);
        Assert.Equal(cp.GetBytes("1\tטיח\t1\t\r\n"), file.ToBytes());
    }

    [Fact]
    public void ATabOrLineBreakInATextIsWrittenAsASpace()
    {
        var file = AssemblyCodeFile.Parse(new byte[0]);
        file.Codes.Add(new AssemblyCode { Key = "1", Text = "a\tb\r\nc" });

        Assert.Equal("1\ta b c\t1\t\r\n", Encoding.Unicode.GetString(file.ToBytes().Skip(2).ToArray()));
    }

    [Theory]
    [InlineData("", "", "A line has no code.")]
    [InlineData("1", "", "Code 1 is used twice.")]
    [InlineData("2", "9", "2 is under 9, which is not in the file.")]
    [InlineData("2", "3", "3 is inside itself.")]
    public void ProblemsAreNamed(string key, string parent, string problem)
    {
        var list = new List<AssemblyCode>
        {
            new AssemblyCode { Key = "1" },
            new AssemblyCode { Key = "3", Parent = "2" },
            new AssemblyCode { Key = key, Parent = parent },
        };
        Assert.Equal(problem, AssemblyCodeFile.Problem(list));
    }

    [Fact]
    public void AGoodListHasNoProblem() =>
        Assert.Null(AssemblyCodeFile.Problem(new[] { new AssemblyCode { Key = "1" }, new AssemblyCode { Key = "1.1", Parent = "1" } }));

    [Fact]
    public void KeysSortByTheirNumbers()
    {
        var keys = new List<string> { "10", "9", "09 30 13", "09 30 2", "A" };
        keys.Sort(AssemblyCodeFile.CompareKeys);
        Assert.Equal(new[] { "9", "09 30 2", "09 30 13", "10", "A" }, keys);
    }
}
