using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>TERNARY, the page that shows numbers and how they are added and multiplied. T3 is the judge.</summary>
public sealed class TernaryTests
{
    private const int Esc = 27, Left = 37, Right = 39, End = 35, F1 = 96, F2 = 97, F3 = 98, F4 = 99, F5 = 100;

    private static void Press(ShellSystem system, int key)
    {
        system.Session.Press(key);
        system.Session.RunFor(6_000_000);
    }

    /// <summary>The line that begins with this word, without the blanks between the trits.</summary>
    private static string Row(ShellSystem system, string name)
    {
        string? line = system.Screen.Split('\n').FirstOrDefault(l => l.TrimStart().StartsWith(name + " ", StringComparison.Ordinal) && !l.Contains('='));
        Assert.True(line != null, $"{name} is not in\n{system.Screen}");
        return line.Trim()[name.Length..].Replace(" ", "");
    }

    private static string Trits(int value, int count = 18) => T3.ToTernary(value, count);

    [Fact]
    public void Shows_one_number_in_all_its_forms()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("ternary \"6*7\"\n");
        system.Expect("Esc Leave");
        Assert.Equal(Trits(42), Row(system, "trits"));
        Assert.Contains("81 - 27 - 9 - 3", system.Screen);
        Assert.Contains("high 0, low 42", system.Screen);
        Assert.Contains("0z2N", system.Screen);
        Assert.Contains("81 = 42 + 27 + 9 + 3", system.Screen);
        // The arrows choose a trit, T 0 1 set it, - turns all of them around.
        system.Session.Type("-");
        system.Session.RunFor(6_000_000);
        Assert.Equal(Trits(-42), Row(system, "trits"));
        Press(system, Left);
        Press(system, Left);
        system.Session.Type("t");
        system.Session.RunFor(6_000_000);
        Assert.Equal(Trits(-42 - 18), Row(system, "trits"));
        system.Session.Type("=");
        system.Session.RunFor(6_000_000);
        system.Session.Type("0t1T0T * 1000\n");
        system.Session.RunFor(12_000_000);
        Assert.Equal(Trits(17000), Row(system, "trits"));
        Assert.Contains("high 1, low -2683", system.Screen);
        Press(system, Esc);
        system.Expect(@"C:\>");
    }

    [Theory]
    [InlineData(42, -17)]
    [InlineData(193710244, 1)]
    [InlineData(-9841, -9841)]
    [InlineData(0, 0)]
    [InlineData(121, 121)]
    public void Adds_trit_by_trit(int a, int b)
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type($"ternary {a} {b}\n");
        system.Expect("Esc Leave");
        Press(system, F3);
        Assert.Equal(Trits(a), Row(system, "a"));
        Assert.Equal(Trits(b), Row(system, "b"));
        int carry = 0;
        string sum = "";
        string carries = "";
        for (int i = 0; i < 18; i++)
        {
            int all = T3.GetTrit(a, i) + T3.GetTrit(b, i) + carry;
            Press(system, Right);
            Assert.Contains($"{T3.GetTrit(a, i)} + {T3.GetTrit(b, i)} + {carry} = {all}".Replace("+ -", "- "), system.Screen);
            carry = all > 1 ? 1 : all < -1 ? -1 : 0;
            sum = "T01"[all - (3 * carry) + 1] + sum;
            carries = "T01"[carry + 1] + carries;
            Assert.Equal(sum, Row(system, "sum"));
            Assert.Equal(carries, Row(system, "carry"));
        }
        long real = (long)a + b;
        Assert.Contains(real == T3.Wrap18(real) ? $"The sum is {real}" : $"The sum {real} needs 19 trits", system.Screen);
        Press(system, Left);
        Assert.Equal(sum[1..], Row(system, "sum"));
    }

    [Fact]
    public void Multiplies_with_a_line_for_each_trit()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("ternary 100 -7\n");
        system.Expect("Esc Leave");
        Press(system, F4);
        // -7 is T1T... : -9 + 3 - 1
        Press(system, Right);
        Assert.Contains("T: a turned around", system.Screen);
        Assert.Equal(Trits(-100), Row(system, "sum"));
        Press(system, Right);
        Assert.Equal(Trits(200), Row(system, "sum"));
        Press(system, End);
        Assert.Equal(Trits(-700), Row(system, "sum"));
        Assert.Contains("100 * -7 = -700", system.Screen);
        system.Session.Type("a9841\n");
        system.Session.Type("b-9841\n");
        system.Session.RunFor(20_000_000);
        Press(system, End);
        Assert.Contains("9841 * -9841 = -96845281", system.Screen);
        Assert.Equal(Trits(-96845281), Row(system, "sum"));
        system.Session.Type("a9842\n");
        system.Expect("needs more than 9 trits");
    }

    [Fact]
    public void The_truth_tables_are_those_of_the_processor()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("ternary 4567 -1234\n");
        system.Expect("Esc Leave");
        Press(system, F5);
        (string Name, Func<int, int, int> Does)[] all = [("AND", T3.Min), ("OR", T3.Max), ("XOR", T3.Sum), ("MSK", T3.Mask), ("CNS", T3.Consensus)];
        string[] lines = system.Screen.Split('\n');
        int top = Array.FindIndex(lines, l => l.Contains("AND") && l.Contains("CNS"));
        foreach ((string name, Func<int, int, int> does) in all)
        {
            int left = lines[top].IndexOf(name, StringComparison.Ordinal);
            for (int a = -1; a <= 1; a++)
            {
                string cells = lines[top + 4 + a].PadRight(80).Substring(left, 11).Replace(" ", "").Replace("│", "");
                Assert.Equal("T01"[a + 1] + string.Concat(Enumerable.Range(-1, 3).Select(b => "T01"[does(a, b) + 1])), cells);
            }
            Assert.Equal(Trits(does(4567, -1234)), Row(system, "a " + name + " b"));
        }
        Assert.Equal(Trits(T3.Nti(4567)), Row(system, "NTI a"));
        Assert.Equal(Trits(T3.Pti(4567)), Row(system, "PTI a"));
        Assert.Equal(Trits(-4567), Row(system, "NEG a"));
        Press(system, F1);
        system.Expect("Numbers on this machine");
        Press(system, Esc);
        Press(system, F2);
        Assert.Equal(Trits(4567), Row(system, "trits"));
    }

    [Fact]
    public void Wrong_input()
    {
        ShellSystem system = ShellSystem.Boot();
        Assert.Contains("HELP TERNARY", system.Run("ternary 1 2 3"));
        Assert.Contains("TERNARY", system.Run("ternary 1+"));
        Assert.Contains("needs a screen", system.Run("ternary 5 | more"));
        Assert.Contains("Numbers on this machine", system.Run("ternary /?"));
        system.Session.Type("ternary\n");
        system.Expect("Esc Leave");
        system.Session.Type("=2 +\n");
        system.Session.RunFor(20_000_000);
        Assert.Contains("2 +", system.Screen);
        system.Session.Type(" 1\n");
        system.Session.RunFor(20_000_000);
        Assert.Contains("low 3", system.Screen);
    }
}
