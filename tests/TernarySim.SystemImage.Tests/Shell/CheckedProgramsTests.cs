using TernarySim.Storage;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Which programs of the system are built with checks: those that open files or pages from strangers.</summary>
public sealed class CheckedProgramsTests
{
    [Fact]
    public void ProgramsThatOpenForeignFilesHaveChecksAndTheOthersPayNothing()
    {
        TfsVolume volume = ShellSystem.BootAsShipped().CheckedVolume();
        List<string> with = [];
        foreach (string folder in (string[])[@"C:\BIN", @"C:\SAMPLES"])
        {
            foreach (string name in volume.List(folder).Select(entry => entry.Name).Where(name => name.EndsWith(".EXE", StringComparison.Ordinal)))
            {
                if (ExecutableFile.Parse(volume.ReadFile($@"{folder}\{name}")).IsChecked)
                {
                    with.Add(name);
                }
            }
        }
        string[] expected =
        [
            "BROWSE.EXE", "FTP.EXE", "IMAGE.EXE", "OVERRUN.EXE",
            "VIEW.EXE", "WEB.EXE", "WIN.EXE",
        ];
        Assert.Equal(expected, with.Order(StringComparer.Ordinal));
    }

    /// <summary>The sample from drive C. Only the first way says nothing.</summary>
    [Theory]
    [InlineData("1", @"^Annabelle is -?\d+ years old\. She was 42\.$")]
    [InlineData("2", @"^samples/OVERRUN\.C\(\d+\): index 8 is outside of the array: it has 8 elements, 0 to ?7$")]
    [InlineData("3", @"^Copied: Annabelleheap: the block of 9 trytes, made at offset \d+ was written behind its endheap: free at offset \d+ has found it$")]
    [InlineData("4", @"^OVERRUN was stopped: memory that is not its own at offset \d+")]
    public void TheSampleShowsFourWays(string way, string expected)
    {
        ShellSystem system = ShellSystem.Boot();
        string shown = system.Run(@"\SAMPLES\OVERRUN " + way).Replace("\r", "").Replace("\n", "").Trim();          // long lines are wrapped
        Assert.Matches(expected, shown);
        Assert.DoesNotContain("is 42 years", shown);
    }
}
