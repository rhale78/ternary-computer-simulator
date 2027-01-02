using System.Runtime.CompilerServices;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>Every C:\SAMPLES\*.TCT, compiled and used on the finished system.</summary>
public sealed class TercetSampleTests
{
    /// <summary>What happens to the program: see TercetSystem.Run(). At the end stands what is left on the screen.</summary>
    [Theory]
    [InlineData("GREET", "see name?|type Ada\\n", "Hello, Ada! Your name has 3 letters.")]
    [InlineData("HILO", "see 100):|type 0\\n|see Too low|type 101\\n|see Too high|break", "Too high.")]
    [InlineData("SHAPES", "", "a circle with an area of 12.5664")]
    [InlineData("PLANETS", "see old|type 24\\n", "On Jupiter you would be 2.0.")]
    [InlineData("LIARS", "", "Ada lies, Cleo is honest, Bert lies")]
    [InlineData("BANK", "", "The bank has grown by 1200.50")]
    [InlineData("JAR", "", "Line 27 has taken 6 biscuits.")]
    [InlineData("DIARY", "see A key ends it|key 97 alt|run 500|type echo good morning >> c:\\diary.log\\n|run 500|key 96 alt|see   good morning|type x", "1 new lines")]
    [InlineData("LAMPS", "see pin 1|pin 1 1|see forward|pin 1 -1|see backward|pin 1 0|see stop|break", "stop")]
    [InlineData("TALK", "see no cable|plug Cable|type hello\\n|run 100|serial good \\e[2Jday\\n|see > good [2Jday|run 600|noise|see 1 characters|type \\n", "damaged or lost")]
    [InlineData("SUMS", "see Product      9|type 100\\t2\\t|see Sum          102|see Quotient     50|key 87 alt|see Quotient     0.02|key 99 alt", "")]
    [InlineData("SUNSET", "see 8 trees|mouse 20 18 1 0|run 50|mouse 20 18 0 0|see 9 trees|key 99 alt", "")]
    [InlineData("MOTHS", "see Arrow keys|key 39|run 500|type  |see Light -1|type  |see Light 0|run 1000|key 99 alt", "")]
    [InlineData("BIRTHDAY", "", "Born on a Sunday: ")]
    [InlineData("GRAINS", "", "That number has 48 digits, and 10 different ones.")]
    [InlineData("STAIRS", "see stairs?|type 60\\n", "nobody has worked out the others.")]
    [InlineData("LANTERNS", "run 500|type  |key 39|run 200|pixel 100 60 1|run 100|pixel 110 60 1|run 100|pixel 110 60 0|run 500|key 27", "6 lanterns went up, and 6 can still be seen.")]
    [InlineData("ICICLES", "run 500|down 37|run 700|up 37|pixel 100 60 0|run 3000|down 27", "You have caught ")]
    [InlineData("RELAY", "", "One too far, in Tercet: the pointer shows to place 500, outside of 0..499")]
    [InlineData("SHEEP", "", "somebody has written to place 9: 1001 (line 31)")]
    [InlineData("WEBCLOCK", "start A GET name=%3Ch1%3EAda", "Good day, &lt;h1&gt;Ada.")]
    public void ASampleDoesWhatItSays(string name, string script, string last)
    {
        string source = File.ReadAllText(Path.Combine(Samples(), name + ".TCT")).ReplaceLineEndings("\n");
        string orders = script.Length == 0 ? "" : "~~~~\n" + script.Replace('|', '\n') + "\n";
        NativeMachine machine = TercetTools.Machine();
        foreach (string more in new[] { ".C", ".ASM", ".H" }.Where(kind => File.Exists(Path.Combine(Samples(), name + kind))))
        {
            machine.Write(@"C:\T\" + name + more, File.ReadAllText(Path.Combine(Samples(), name + more)).ReplaceLineEndings("\n"));
        }
        string output = TercetSystem.Run(ShellSystem.Built, machine, source + orders);
        Assert.Contains(last, output);
        Assert.DoesNotContain("error", output);
        Assert.True(!output.Contains("was not to be seen", StringComparison.Ordinal), output);
        Assert.DoesNotContain("has not ended", output);
    }

    private static string Samples([CallerFilePath] string here = "")
    {
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "os", "samples"));
    }

    [Fact]
    public void EverySampleIsTested()
    {
        int samples = Directory.GetFiles(Samples(), "*.TCT").Length;
        Assert.Equal(21, samples);
    }
}
