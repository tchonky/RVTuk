using System.Collections.Generic;
using System.Linq;
using System.Text;
using RVTuk.Core.KeynoteEditor;
using Xunit;

namespace RVTuk.Core.Tests.KeynoteEditor;

public class KeynoteFileTests
{
    [Fact]
    public void ReadsKeynotesKeepsOtherLinesAndWritesBackTheSameBytes()
    {
        var text = "# office keynotes\r\n09\tFinishes\r\n09 30 00\tTiling\t09\r\n\r\n09 30 33\tריצוף פורצלן 60/60\t09 30 00\r\n";
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(text)).ToArray();

        var file = KeynoteFile.Parse(bytes);

        Assert.Equal(new[] { "09", "09 30 00", "09 30 33" }, file.Keynotes.Select(k => k.Key));
        Assert.Equal("ריצוף פורצלן 60/60", file.Keynotes[2].Text);
        Assert.Equal("09 30 00", file.Keynotes[2].Parent);
        Assert.Equal(new[] { "# office keynotes" }, file.Other);
        // Blank lines go; everything else, and the encoding, stay.
        Assert.Equal(text.Replace("\r\n\r\n", "\r\n"), Encoding.Unicode.GetString(file.ToBytes().Skip(2).ToArray()));
    }

    [Fact]
    public void AFileWithoutAMarkThatIsNotUtf8IsReadAsHebrewWindows()
    {
#if !NETFRAMEWORK
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
        var cp = Encoding.GetEncoding(1255);
        var file = KeynoteFile.Parse(cp.GetBytes("1\tטיח\r\n"));

        Assert.Equal("טיח", file.Keynotes[0].Text);
        Assert.Equal(cp.GetBytes("1\tטיח\r\n"), file.ToBytes());
    }

    [Fact]
    public void ATabOrLineBreakInATextIsWrittenAsASpace()
    {
        var file = KeynoteFile.Parse(new byte[0]);
        file.Keynotes.Add(new Keynote { Key = "1", Text = "a\tb\r\nc" });

        Assert.Equal("1\ta b c\r\n", Encoding.Unicode.GetString(file.ToBytes().Skip(2).ToArray()));
    }

    [Theory]
    [InlineData("", "", "A keynote has no key.")]
    [InlineData("1", "", "Key 1 is used twice.")]
    [InlineData("2", "9", "2 is under 9, which is not in the file.")]
    [InlineData("2", "3", "3 is inside itself.")]
    public void ProblemsAreNamed(string key, string parent, string problem)
    {
        var list = new List<Keynote>
        {
            new Keynote { Key = "1" },
            new Keynote { Key = "3", Parent = "2" },
            new Keynote { Key = key, Parent = parent },
        };
        Assert.Equal(problem, KeynoteFile.Problem(list));
    }

    [Fact]
    public void AGoodListHasNoProblem() =>
        Assert.Null(KeynoteFile.Problem(new[] { new Keynote { Key = "1" }, new Keynote { Key = "1.1", Parent = "1" } }));

    [Fact]
    public void KeysSortByTheirNumbers()
    {
        var keys = new List<string> { "10", "9", "09 30 13", "09 30 2", "A" };
        keys.Sort(KeynoteFile.CompareKeys);
        Assert.Equal(new[] { "9", "09 30 2", "09 30 13", "10", "A" }, keys);
    }
}
