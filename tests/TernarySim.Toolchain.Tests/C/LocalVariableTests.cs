using TernarySim.Isa;
using TernarySim.Toolchain.C;
using TernarySim.Toolchain.Formats;
using Xunit.Abstractions;
using Claim = TernarySim.Toolchain.Tests.C.VariableProbe.Claim;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>
/// What the compiler tells the debugger about local variables. The most important property is that it never says something wrong. So random
/// programs run twice: as plain code, where every variable is in memory, and optimised. Whenever the optimised program claims to know a
/// variable, it must be the value that the plain program has there. For a longer run set TERNARYSIM_FUZZ_LOCALS="first,count".
/// </summary>
public class LocalVariableTests(ITestOutputHelper log)
{
    private static string Compile(string text, bool optimize, bool debug)
    {
        CompilerOutput output = TernCompiler.Compile(new SourceText("test.c", text), new CompilerOptions { Optimize = optimize, Debug = debug });
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return output.Assembly;
    }

    private static string WithoutNotes(string assembly)
    {
        return string.Join('\n', assembly.Split('\n').Where(line => !line.TrimStart().StartsWith(".note"))).Replace("\n        .text\n\0", "");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Notes_change_nothing_in_the_code(bool optimize)
    {
        for (int seed = 1; seed <= 25; seed++)
        {
            foreach (string text in (string[])[new FuzzTests.Generator(seed).Program().Text, new MemoryFuzzTests.Generator(seed).Program()])
            {
                string plain = Compile(CProgram.Prelude + text, optimize, false);
                string noted = Compile(CProgram.Prelude + text, optimize, true);
                Assert.Contains(".note", noted);
                Assert.DoesNotContain(".note", plain);
                Assert.Equal(plain.TrimEnd(), WithoutNotes(noted).TrimEnd()[..^".text".Length].TrimEnd());
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Variables_are_seen_with_their_types(bool optimize)
    {
        VariableProbe probe = VariableProbe.Compile("""
            struct node { int value; char tag; struct node *next; };
            struct node list[2]; int plain; char *names[3];
            union { int i; float f; } either;
            int work(int a, char b, struct node *n) {
                static int calls = 3;
                float f = 1.5; trit t = 1; int v[4]; char s[5] = "ab"; struct node here;
                int i;
                v[0] = a; here.value = b;
                calls++;
                for (i = 0; i < 4; i++) { v[i] = a + i; }
                return v[3] + here.value + calls + s[0] + t + n->value;
            }
            int main() { names[1] = 0; plain = 1; either.i = 2; return work(1, 2, list); }
            """, optimize);
        SymbolFile symbols = probe.Symbols;
        FunctionRecord work = symbols.Debug.Functions.Single(function => function.Name == "work");
        Assert.Equal(
            ["a i p", "b c p", "n *#1 p", "f f l", "t t l", "v [4]i l", "s [5]c l", "here #1 l", "i i l", "calls i l"],
            work.Variables.Select(variable => $"{variable.Name} {variable.Type} {(variable.IsParameter ? "p" : "l")}"));
        Assert.Equal((7, 12), (work.Variables[8].FirstLine, work.Variables[8].LastLine));
        Assert.Equal(StorageKind.Static, work.Variables[9].PlaceAt(work.Offset).Kind);
        Assert.Equal(
            new[] { new MemberRecord("value", 0, "i"), new MemberRecord("tag", 2, "c"), new MemberRecord("next", 3, "*#1") }, symbols.Debug.Structs["#1"].Members);
        Assert.Equal("[2]#1", symbols.Debug.GlobalTypes[symbols.Find("list")!.Value]);
        Assert.Equal("[3]*c", symbols.Debug.GlobalTypes[symbols.Find("names")!.Value]);
        Assert.False(symbols.Debug.GlobalTypes.ContainsKey(symbols.Find("plain")!.Value));
        Assert.True(symbols.Debug.Structs[symbols.Debug.GlobalTypes[symbols.Find("either")!.Value]].IsUnion);
    }

    /// <summary>An independent look: the program itself says what its variables are.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_loop_can_be_watched(bool optimize)
    {
        VariableProbe probe = VariableProbe.Compile(VariableProbe.Counter + """
            int data[5] = { 3, 1, 4, 1, 5 };
            volatile int seen_i, seen_sum;
            int add(int *p, int n) {
                int sum = 0;
                int i;
                for (i = 0; i < n; i++) {
                    sum += p[i];
                    seen_i = i;
                    seen_sum = sum;
                    gk++;
                }
                return sum;
            }
            int main() { return add(data, 5); }
            """, optimize);
        int known = 0;
        int ticks = 0;
        int before = probe.Pc;
        while (probe.Step())
        {
            if (probe.Ticks != ticks)
            {
                ticks = probe.Ticks;
                List<Claim> claims = probe.Claims(before);
                foreach ((string name, int value) in (ReadOnlySpan<(string, int)>)[("i", probe.Global("seen_i")), ("sum", probe.Global("seen_sum")), ("n", 5)])
                {
                    Claim claim = claims.Single(item => item.Name == name && item.Function == "add");
                    Assert.True(claim.Value is null || claim.Value == value.ToString(), $"{claim} should be {value}\n{probe.Assembly}");
                    known += claim.IsKnown ? 1 : 0;
                }
            }
            before = probe.Pc;
        }
        Assert.Equal(5, ticks);
        Assert.True(known >= (optimize ? 5 : 15), $"{known} known\n{probe.Assembly}");
    }

    [Fact]
    public void A_variable_without_a_value_says_so()
    {
        VariableProbe probe = VariableProbe.Compile("int f(int a) { int late; a += 2; late = a * a; return late + a; }\nint main() { return f(3); }", true);
        List<StorageKind> kinds = [];
        do
        {
            foreach (Claim claim in probe.Claims(onlyTop: true).Where(claim => claim.Name == "late"))
            {
                kinds.Add(claim.Kind);
                Assert.True(claim.Value is null or "25", claim.ToString());
            }
        }
        while (probe.Step());
        Assert.Equal(StorageKind.Unset, kinds[0]);
        Assert.Contains(StorageKind.Register, kinds);
    }

    // ---- random programs ----

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void Random_programs_never_show_a_wrong_value(int part, bool faster)
    {
        (int first, int count) = (part * 1000, 40);
        if (Environment.GetEnvironmentVariable("TERNARYSIM_FUZZ_LOCALS") is { Length: > 0 } wish)
        {
            int[] numbers = [.. wish.Split(',').Select(int.Parse)];
            (first, count) = (numbers[0] + (part * numbers[1]), numbers[1]);
        }
        long known = 0;
        long asked = 0;
        for (int seed = first; seed < first + count; seed++)
        {
            string text = part % 2 == 0 ? new FuzzTests.Generator(seed).Program().Text : new MemoryFuzzTests.Generator(seed).Program();
            text = VariableProbe.WithCounter(CProgram.Prelude + text);
            try
            {
                (int yes, int all) = VariableComparison.Compare(text, VariableProbe.Compile(text, true, faster), $"seed {seed}");
                known += yes;
                asked += all;
            }
            catch (TimeoutException)
            {
                // A random loop that takes too long.
            }
        }
        log.WriteLine($"{known} of {asked} values known");
        // Not a promise, only a sign that the test looks at something.
        Assert.True(known * 10 > asked * 4, $"only {known} of {asked} values are known");
    }
}
