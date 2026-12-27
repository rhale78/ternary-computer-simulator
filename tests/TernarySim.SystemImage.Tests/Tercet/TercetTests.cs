using TernarySim.SystemImage.Tests.Native;
using Xunit;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>Small Tercet programs, compiled and run on the T18 by TCT.EXE, CC.EXE and ASM.EXE themselves.</summary>
public class TercetTests
{
    public static TheoryData<TercetCase> Core => Data("core");

    public static TheoryData<TercetCase> Classes => Data("classes");

    public static TheoryData<TercetCase> Sizes => Data("sizes");

    public static TheoryData<TercetCase> Watches => Data("watches");

    public static TheoryData<TercetCase> ObjectWatches => Data("data");

    public static TheoryData<TercetCase> Kinds => Data("kinds");

    public static TheoryData<TercetCase> Errors => Data("events");

    public static TheoryData<TercetCase> More => Data("more");

    public static TheoryData<TercetCase> Mistakes => Data("mistakes");

    internal static TheoryData<TercetCase> Data(string file)
    {
        TheoryData<TercetCase> data = [];
        foreach (TercetCase one in TercetTools.Cases(file))
        {
            data.Add(one);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Core), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Classes), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Sizes), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Watches), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(ObjectWatches), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Kinds), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Errors), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(More), DisableDiscoveryEnumeration = true)]
    public void AProgramPrintsWhatItShould(TercetCase one)
    {
        Assert.Equal(one.Expected, TercetTools.Run(one.Source));
    }

    /// <summary>Whatever the program or the library still needs has to be found by the collector, at any moment.</summary>
    [Theory]
    [MemberData(nameof(Core), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Classes), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Watches), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(ObjectWatches), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Kinds), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(Errors), DisableDiscoveryEnumeration = true)]
    [MemberData(nameof(More), DisableDiscoveryEnumeration = true)]
    public void ACollectionAtEveryAllocationChangesNothing(TercetCase one)
    {
        if (one.Name == "no memory left")
        {
            return;                         // it fills the whole memory, which takes too long this way
        }
        Assert.Equal(one.Expected, TercetTools.Run(one.Source, restless: true));
    }

    [Fact]
    public void TestBlocksRunWithTheirSwitchInsteadOfTheProgram()
    {
        NativeMachine machine = TercetTools.Machine();
        TercetTools.WriteSources(machine, """
            use other
            var total = 5
            var seen = 0
            fun twice(n: int) -> int = 2 * n
            on change(total) do seen += 1
            total = 100
            say "the program itself"

            test "twice"
                assert twice(2) = 4
                assert twice(-3) = -6
            end test

            test "a variable of the program"
                total += 1
                assert total = 7
                say "not reached"
            end test

            test "the reaction, {seen} time"
                assert total = 6 and seen = 1
                assert thrice(2) = 6
            end test

            test "an error"
                let l = [1]
                say l[twice(1)]
            end test
            ~~~~ OTHER.TCT
            fun thrice(n: int) -> int = 3 * n
            test "of another file"
                assert false_name
            end test
            """.ReplaceLineEndings("\n"));
        NativeRun run = machine.Run(TercetTools.Tct, "/T", "A.TCT");
        Assert.Equal("""
            good: twice
            A.TCT(16): error: a variable of the program: this is not true: total = 7
            good: the reaction, 1 time
            A.TCT(27): error: an error: place 2 is outside of 0..0
            4 tests, 2 failed

            """.ReplaceLineEndings("\n"), run.Output[(run.Output.IndexOf('\n') + 1)..]);      // without a pipe here, ASM tells the size
        Assert.Equal(1, run.ExitCode);
        Assert.False(machine.Exists(@"C:\T\A.EXE"));
        Assert.False(machine.Exists(@"C:\T\A.SYM"));
        Assert.False(machine.Exists(@"C:\T\TCT$$$.EXE"));
        Assert.False(machine.Exists(@"C:\T\TCT$$$.SYM"));
    }

    /// <summary>The collector would lose something in silence if it did not know a root.</summary>
    [Theory]
    [InlineData(27, "27 fit\n", 0)]
    [InlineData(28, "error: the collector has no room for another root\n", 1)]
    public void TheCollectorSaysWhenItHasNoRoomForARoot(int count, string output, int exit)
    {
        NativeMachine machine = TercetTools.Machine();
        machine.Write(@"C:\T\R.C", $$"""
            #include <stdio.h>
            #include <tercet.h>
            static int words[28];
            int main(void) {
                for (int i = 0; i < {{count}}; i++) t_root(words + i);
                printf("{{count}} fit\n");
                return 0;
            }
            """);
        NativeRun compiled = machine.Run(NativeTools.Cc, "R.C");
        Assert.True(compiled.ExitCode == 0, compiled.Output);
        NativeRun run = machine.Run(@"C:\T\R.EXE");
        Assert.Equal(output, run.Output);
        Assert.Equal(exit, run.ExitCode);
    }

    [Theory]
    [MemberData(nameof(Mistakes), DisableDiscoveryEnumeration = true)]
    public void AMistakeIsToldWithItsLine(TercetCase one)
    {
        Assert.Equal(one.Expected, TercetTools.Run(one.Source));
    }
}
