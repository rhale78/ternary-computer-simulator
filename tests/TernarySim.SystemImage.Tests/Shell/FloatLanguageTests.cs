namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>What the operators and conversions of the language do with float. CC.EXE has to give the same (Native/Programs/floats.c).</summary>
public sealed class FloatLanguageTests
{
    /// <summary>
    /// Worked out by hand. Two things look odd and are right: 1.5 to the power of 9 is off in the sixth digit, and the
    /// loop with steps of 0.125 (the last number ends in 9, not in 8) runs once more, because an eighth never ends in ternary.
    /// </summary>
    private const string Expected = """
        1.5 -2 0.25 1000 5 0.5 3 -0.333333 0 3.5 
        1.75 3.25 -1.875 -3.33333 -2.5 -0.75 9.5 4.5 -75 -2.5 1 0.333333 0 1 
        0 0 1 1 0 1 1 -1 0 1 0 1 1 1 1 0 1 1 0 1 1
        a zero less 1 3 2 neg pos 1 0.25 7 
        2 0 300 -7338 1 -9 99 2 12345 0 2 4.5 1.9371e+08 
        3.5 4.25 8.5 2.125 2.125 2.125 3.125 4.125 4.125 2.125 12 6 24 15 14 23 2.25 2.25 3.25 
        3.5 0.75 2 34 1 3.5 4.5 1 3 1 6 2.875 4 5 2 
        144.036 6.125 38.4433 -0.125 13.25 2 6 34 3 6 -1 1.82365 0 54309

        """;

    [Fact]
    public void EveryUseOfFloatGivesTheValueCPromises()
    {
        string source = File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "..", "tests", "TernarySim.SystemImage.Tests", "Native", "Programs", "floats.c"));
        (string output, int code) = LibraryHost.Run(source.Replace("printf(\"%d:%d \", word(x), (int)(x * 1000))", "printf(\"%g \", x)"));
        Assert.Equal(Expected.ReplaceLineEndings("\n"), output);
        Assert.Equal(102, code);
    }
}
