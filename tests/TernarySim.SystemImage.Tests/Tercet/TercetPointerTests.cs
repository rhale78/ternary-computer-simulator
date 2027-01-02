using TernarySim.SystemImage.Tests.Native;
using Xunit;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>Pointers of Tercet, and functions in C and in assembly behind <c>use "FAST.C"</c>.</summary>
public class TercetPointerTests
{
    public static TheoryData<TercetCase> Pointers => TercetTests.Data("pointers");

    public static TheoryData<TercetCase> Foreign => TercetTests.Data("foreign");

    [Theory]
    [MemberData(nameof(Pointers), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Foreign), DisableDiscoveryEnumeration = true)]
    public void AProgramPrintsWhatItShould(TercetCase one)
    {
        Same(one.Expected, TercetTools.Run(one.Source));
    }

    /// <summary>What a pointer shows to has to be found by the collector, at any moment.</summary>
    [Theory]
    [MemberData(nameof(Pointers), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Foreign), DisableDiscoveryEnumeration = true)]
    public void ACollectionAtEveryAllocationChangesNothing(TercetCase one)
    {
        Same(one.Expected, TercetTools.Run(one.Source, restless: true));
    }

    [Fact]
    public void TheCFileOfAProgramIsNeverOverwritten()
    {
        const string mine = "int f(int a) { return a + 1; }\n";
        NativeMachine machine = TercetTools.Machine();
        TercetTools.WriteSources(machine, "use \"A.C\"\nsay f(1)\n~~~~ A.C\n" + mine);
        NativeRun kept = machine.Run(TercetTools.Tct, "/S", "A.TCT");
        Assert.Equal(1, kept.ExitCode);
        Assert.Contains("A.C belongs to the program and would be overwritten", kept.Output);
        Assert.Equal(mine, machine.ReadText(@"C:\T\A.C"));
        Assert.Equal(0, machine.Run(TercetTools.Tct, "A.TCT").ExitCode);
        Assert.Equal("2\n", machine.Run(@"C:\T\A.EXE").Output);
        Assert.Equal(mine, machine.ReadText(@"C:\T\A.C"));
        Assert.False(machine.Exists(@"C:\T\A.$$1"));
        Assert.False(machine.Exists(@"C:\T\A.$$S"));
    }

    /// <summary>Assert.Equal cuts long texts, and the messages of a compiler are long.</summary>
    private static void Same(string expected, string actual)
    {
        Assert.True(expected == actual, "wanted:\n" + expected + "\nfound:\n" + actual);
    }
}
