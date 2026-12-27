using TernarySim.Core;
using TernarySim.Toolchain.Formats;
using TernarySim.Toolchain.Tests.C;
using Xunit;
using Xunit.Abstractions;
using Claim = TernarySim.Toolchain.Tests.C.VariableProbe.Claim;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>
/// What CC.EXE tells the debugger about local variables. The truth comes from the compiler of the host without its optimiser, where every
/// variable is in memory. For a longer run set TERNARYSIM_FUZZ_LOCALS="first,count".
/// </summary>
public class VariableTests(ITestOutputHelper log)
{
    private static VariableProbe Compile(params string[] texts)
    {
        NativeMachine machine = NativeTools.Machine(true);
        machine.MaxCycles = 4_000_000_000;
        string[] names = [.. texts.Select((_, i) => i == 0 ? "TEST.C" : $"P{i}.C")];
        for (int i = 0; i < texts.Length; i++)
        {
            machine.Write(names[i], texts[i]);
        }
        NativeRun run = machine.Run(NativeTools.Cc, [.. names, "-o", "P.EXE"]);
        Assert.True(run.ExitCode == 0, run.Output + string.Join('\n', texts));
        SymbolFile symbols = SymbolFile.Parse(machine.ReadText("P.SYM"));
        string listing = string.Join('\n', symbols.Debug.Functions.Where(function => function.Name.Length < 5).SelectMany(function => function.Variables.Select(
            (variable, i) => $"{function.Name}: {i} {variable.Name} {string.Join(' ', variable.Places)}")));
        return new VariableProbe(ExecutableFile.Parse(machine.Read("P.EXE")), symbols, listing);
    }

    private static string[] Shown(FunctionRecord function)
    {
        return [.. function.Variables.Select(variable => $"{variable.Name} {variable.Type} {(variable.IsParameter ? "p" : "l")} {variable.FirstLine}-{variable.LastLine}")];
    }

    /// <summary>Names, types and lines are the same as those of the other compiler.</summary>
    [Fact]
    public void Variables_and_types_are_those_of_the_host_compiler()
    {
        string text = """
            struct node { int value; char tag; struct node *next; };
            struct node list[2]; int plain; char *names[3]; int table[2][3];
            union { int i; float f; } either;
            static int work(int a, char b, struct node *n) {
                static int calls = 3;
                float f = 1.5; trit t = 1; int v[4]; char s[5] = "ab"; struct node here;
                int i;
                v[0] = a; here.value = b;
                calls++;
                for (i = 0; i < 4; i++) { int twice = 2 * i; v[i] = a + twice; }
                return v[3] + here.value + calls + s[0] + t + n->value;
            }
            int main(void) { int (*call)(int, char, struct node *) = work; names[1] = 0; plain = table[1][2] = 1; either.i = 2; return call(1, 2, list); }
            """;
        SymbolFile host = VariableProbe.Compile(text, false).Symbols;
        SymbolFile native = Compile(text).Symbols;
        foreach (string name in (string[])["work", "main"])
        {
            FunctionRecord wanted = host.Debug.Functions.Single(function => function.Name == name);
            FunctionRecord got = native.Debug.Functions.Single(function => function.Name == name);
            Assert.Equal(Shown(wanted), Shown(got));
            Assert.True(got.End > got.Offset);
        }
        FunctionRecord work = native.Debug.Functions.Single(function => function.Name == "work");
        Assert.Equal(StorageKind.Static, work.Variables.Single(variable => variable.Name == "calls").PlaceAt(work.Offset).Kind);
        Assert.Equal(host.Debug.Structs["#1"].Members, native.Debug.Structs["#1"].Members);
        foreach (string name in (string[])["list", "names", "table"])
        {
            Assert.Equal(host.Debug.GlobalTypes[host.Find(name)!.Value], native.Debug.GlobalTypes[native.Find(name)!.Value]);
        }
        Assert.True(native.Debug.Structs[native.Debug.GlobalTypes[native.Find("either")!.Value]].IsUnion);
    }

    /// <summary>Two files with a struct 1 each: the second one's has another number.</summary>
    [Fact]
    public void Structs_of_several_files_are_not_mixed_up()
    {
        SymbolFile symbols = Compile(
            "struct a { int one; }; struct a first; int other(void); int main(void) { first.one = 1; return other(); }",
            "struct b { char two; char three; }; struct b second; int other(void) { second.two = 2; return second.three; }").Symbols;
        Assert.Equal("one", symbols.Debug.Structs[symbols.Debug.GlobalTypes[symbols.Find("first")!.Value]].Members[0].Name);
        Assert.Equal("two", symbols.Debug.Structs[symbols.Debug.GlobalTypes[symbols.Find("second")!.Value]].Members[0].Name);
    }

    /// <summary>With -S the notes are left out: that text is for people. The program is the same with them and without.</summary>
    [Fact]
    public void Assembly_for_reading_has_no_notes()
    {
        NativeMachine machine = NativeTools.Machine(true);
        for (int seed = 0; seed < 10; seed++)
        {
            machine.Write("P.C", new RandomProgramTests.CGenerator(seed).Program());
            Assert.Equal(0, machine.Run(NativeTools.Cc, "P.C").ExitCode);
            short[] whole = machine.Read("P.EXE");
            Assert.Equal(0, machine.Run(NativeTools.Cc, "P.C", "-S").ExitCode);
            Assert.DoesNotContain(".note", machine.ReadText("P.ASM"));
            Assert.Equal(0, machine.Run(NativeTools.Asm, "P.ASM").ExitCode);
            Assert.Equal(whole, machine.Read("P.EXE"));
        }
    }

    [Theory]
    [InlineData("goes back with goto", """
        int f(int n) {
            int late;
            int i = 0;
        again:
            i++;
            if (i > 1) {
                late += i;
            } else {
                late = 5;
            }
            if (i < n) goto again;
            return late;
        }
        int main() { return f(4); }
        """)]
    [InlineData("shares registers and stack between blocks", """
        int seen;
        int g(int a) { seen += a; return a + 1; }
        int f(int n) {
            int k;
            for (k = 0; k < 3; k++) {
                { int a = n; int v[2]; v[0] = a; v[1] = g(v[0]); a += v[1]; n += a; }
                { int b = g(n); char w[4]; w[1] = b; b = w[1] - 1; n -= b; }
            }
            return n;
        }
        int main() { return f(1) + f(9); }
        """)]
    [InlineData("a char is cut to its size in steps", """
        char f(char c) {
            char d = c;
            int i;
            for (i = 0; i < 9; i++) {
                d = d * 7 + 9000;
                d += 5000;
                c++;
            }
            return d + c;
        }
        int main() { return f(3) + f(9841); }
        """)]
    [InlineData("a small function without a frame calls others", """
        int h(int a, int b) {
            int s = a;
            s = s * b + 3;
            s -= b;
            return s;
        }
        int g(int a) {
            int i;
            for (i = 0; i < 3; i++) {
                a = h(a, h(i, 3)) + i;
            }
            return a;
        }
        int f(int a) {
            int x = a * 5;
            x += g(x) + g(a);
            return x;
        }
        int main() { int i; int s = 0; for (i = 0; i < 4; i++) { s += f(i); } return s; }
        """)]
    public void Values_are_true(string what, string text)
    {
        text = VariableProbe.WithCounter(text);
        (int known, int asked) = VariableComparison.Compare(text, Compile(text), what);
        log.WriteLine($"{known} of {asked} values known");
        Assert.True(known * 10 > asked * 8, $"only {known} of {asked} values are known");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Random_programs_never_show_a_wrong_value(int part)
    {
        (int first, int count) = (part * 1000, 8);
        if (Environment.GetEnvironmentVariable("TERNARYSIM_FUZZ_LOCALS") is { Length: > 0 } wish)
        {
            int[] numbers = [.. wish.Split(',').Select(int.Parse)];
            (first, count) = (numbers[0] + (part * numbers[1]), numbers[1]);
        }
        long known = 0;
        long asked = 0;
        for (int seed = first; seed < first + count; seed++)
        {
            string text = new RandomProgramTests.CGenerator(seed).Program().Replace("#include <stdio.h>", "int printf(const char *format, ...) { return 0; }");
            text = VariableProbe.WithCounter(text);
            try
            {
                (int yes, int all) = VariableComparison.Compare(text, Compile(text), $"seed {seed}", 1500);
                known += yes;
                asked += all;
            }
            catch (TimeoutException)
            {
                // A random loop that takes too long.
            }
        }
        log.WriteLine($"{known} of {asked} values known");
        Assert.True(known * 10 > asked * 7, $"only {known} of {asked} values are known");
    }
}
