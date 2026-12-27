using System.Text;
using System.Text.RegularExpressions;
using TernarySim.Toolchain;
using TernarySim.Toolchain.C;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>
/// A check that is left out says nothing, so these tests count: every index that has to be checked is in the output of both
/// compilers, with its line, the size of its array and its limit, and no other one.
/// CC gives the memory of a function to the next one. What it remembers about an index must not outlive that (found in a review, 2026-12-26).
/// </summary>
public sealed partial class CheckedPlacesTests
{
    /// <summary>Limit is one more than Size where the place behind the end is allowed: &amp;a[n].</summary>
    private readonly record struct Place(int Line, int Size, int Limit);

    /// <summary>Reads assembly: CMP r, limit / JGE way out ... way out: ... MOV A, size / MOV B, line / CALL __bounds_.</summary>
    private static SortedSet<string> PlacesIn(string assembly)
    {
        Dictionary<string, int> limits = [];
        SortedSet<string> places = new(StringComparer.Ordinal);
        string label = "";
        int last = 0;
        int size = 0;
        int line = 0;
        foreach (string text in assembly.Split('\n').Select(text => text.Trim()))
        {
            if (Compare().Match(text) is { Success: true } compare)
            {
                last = int.Parse(compare.Groups[1].Value);
            }
            else if (Greater().Match(text) is { Success: true } jump)
            {
                limits[jump.Groups[1].Value] = last;
            }
            else if (Label().Match(text) is { Success: true } mark)
            {
                label = mark.Groups[1].Value;
            }
            else if (Number().Match(text) is { Success: true } number)
            {
                (size, line) = number.Groups[1].Value == "A" ? (int.Parse(number.Groups[2].Value), line) : (size, int.Parse(number.Groups[2].Value));
            }
            else if (text.StartsWith("CALL", StringComparison.Ordinal) && text.Contains("__bounds_"))
            {
                places.Add(new Place(line, size, limits[label]).ToString());
            }
            else if (text.Contains(".func"))
            {
                limits.Clear();                /* labels count from 1 again */
            }
        }
        return places;
    }

    private static (SortedSet<string> Host, SortedSet<string> Native) Compile(string text)
    {
        CompilerOutput host = TernCompiler.Compile(new SourceText("T.C", text), new CompilerOptions { UnitName = "t", Bounds = true, Optimize = false });
        Assert.True(host.Success, string.Join('\n', host.Diagnostics));
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("T.C", text);
        NativeRun compiler = machine.Run(NativeTools.Cc, "/B", "-S", "T.C");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        return (PlacesIn(host.Assembly), PlacesIn(machine.ReadText("T.ASM")));
    }

    /// <summary>The second function makes the same tree as the first one, so in the same memory. Its array has a size, though.</summary>
    [Theory]
    [InlineData("return p->t[i];")]
    [InlineData("p->t[i] = 4; return 0;")]
    [InlineData("int k = 3; while (k--) { p->t[i + k] += k; } return p->t[i];")]
    public void AnArrayWithoutSizeLeavesNothingBehind(string body)
    {
        string text = $"struct open {{ int n; int t[1]; }};\nstruct fixed {{ int n; int t[5]; }};\n"
            + $"int f(struct open *p, int i) {{ {body} }}\nint g(struct fixed *p, int i) {{ {body} }}\n";
        (SortedSet<string> host, SortedSet<string> native) = Compile(text);
        Assert.Equal([new Place(4, 5, 5).ToString()], host);
        Assert.Equal(host, native);
    }

    /// <summary>
    /// Values that are numbers give their memory back at once. The expressions before them move the next ones to
    /// other addresses, so that many pairs of old and new meet.
    /// </summary>
    [Fact]
    public void ListsOfFirstValuesLeaveNothingBehind()
    {
        StringBuilder text = new("struct open { int n; int t[1]; };\nstruct fixed { int n; int t[5]; };\nstruct open o; struct fixed x; int a[4];\n");
        SortedSet<string> expected = new(StringComparer.Ordinal);
        int line = 4;
        for (int i = 0; i < 12; i++)
        {
            string shift = string.Concat(Enumerable.Repeat("1 + ", i % 6));
            text.Append($"int f{i}(int i) {{ int v[4] = {{ {shift}sizeof(o.t[i]), {shift}sizeof(x.t), &a[4] - a, i }};\n");
            text.Append($"int w[3] = {{ {shift}sizeof(o.t[i]), x.t[i], i }};\n");
            text.Append("return w[1] +\nv[i]; }\n");
            expected.Add(new Place(line + 1, 5, 5).ToString());
            expected.Add(new Place(line + 3, 4, 4).ToString());
            line += 4;
        }
        (SortedSet<string> host, SortedSet<string> native) = Compile(text.ToString());
        Assert.Equal(expected, host);
        Assert.Equal(expected, native);
    }

    [Theory]
    [InlineData("int a[3];\nint t[6] = { 1, &a[7] - &a[0], 2, 3, 4, 5 };\n")]
    [InlineData("int a[3];\nint t[9] = { &a[7] - a,\n &a[3] - a,\n &a[4] - a, 3 + 4 * 5, sizeof(a[9]),\n &a[-1] - a, 7, 8 + 1, 9 };\n")]
    [InlineData("int a[3];\nint f(int i) { int t[7] = { &a[7] - a, 1, 2 + 3,\n &a[8] - a, i, &a[3] - a, 5 }; return t[2]; }\nint g(void) { int t[2] = { 1, 2 };\n return a[5] + t[1]; }")]
    public void AWrongConstantInAListOfFirstValuesIsReported(string text)
    {
        CompilerOutput host = TernCompiler.Compile(new SourceText("T.C", text), new CompilerOptions { UnitName = "t", Bounds = true });
        Assert.NotEmpty(host.Diagnostics);
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("T.C", text);
        NativeRun compiler = machine.Run(NativeTools.Cc, "/B", "-S", "T.C");
        Assert.Equal(host.Diagnostics.Select(item => (item.Line, item.IsError, item.Message)), NativeTools.Messages(compiler.Output));
    }

    /// <summary>An &amp; may only change the check that belongs to it, and nothing else in the tree.</summary>
    [Fact]
    public void AddressesChangeNothingElse()
    {
        StringBuilder text = new("#include <stdio.h>\nint a[4]; int *q;\n");
        StringBuilder calls = new();
        for (int before = 0; before < 9; before++)
        {
            for (int between = 0; between < 9; between++)
            {
                string name = $"{before}_{between}";
                text.Append($"int f{name}(int i) {{ return a[i]; }}\n");
                text.Append($"int g{name}(int x) {{ int y = 2; return {string.Concat(Enumerable.Repeat("x + ", before))}++x + {string.Concat(Enumerable.Repeat("x + ", between))}*&y; }}\n");
                calls.Append($"printf(\"%d \", f{name}(1) + g{name}(5));\n");
            }
        }
        text.Append("int main(void) {\n").Append(calls).Append("return 0; }\n");
        NativeMachine machine = NativeTools.Machine(true);
        machine.Write("T.C", text.ToString());
        Assert.Equal(0, machine.Run(NativeTools.Cc, "T.C", "-o", "PLAIN.EXE").ExitCode);
        NativeRun compiler = machine.Run(NativeTools.Cc, "/B", "T.C", "-o", "CHECKED.EXE");
        Assert.True(compiler.ExitCode == 0, compiler.Output);
        Assert.Equal(machine.Run("PLAIN.EXE").Output, machine.Run("CHECKED.EXE").Output);
    }

    /// <summary>Makes functions full of indexes and knows which of them have to be checked.</summary>
    private sealed class Generator(int seed)
    {
        private const int Arrays = 24;
        private readonly Random _random = new(seed);
        private readonly StringBuilder _text = new();
        private int _line = 1;
        private bool _off;
        private bool _functionOff;

        public SortedSet<string> Expected { get; } = new(StringComparer.Ordinal);

        private void Line(string text)
        {
            _text.Append(text).Append('\n');
            _line++;
        }

        /// <summary>One access to array number k. Each has a size of its own, so two on a line cannot be taken for one.</summary>
        private string Access(int k, bool isUnchecked)
        {
            int size = k + 10;
            string index = _random.Next(5) switch
            {
                0 => "i",
                1 => "i + 1",
                2 => "(i * 3 - k)",
                3 => "one(i)",
                _ => "c",
            };
            int limit = size;
            string text;
            switch (_random.Next(13))
            {
                case 0:
                    text = $"&a{k}[{index}] - a{k}";
                    limit++;
                    break;
                case 1:
                    text = $"*&(a{k}[{index}])";
                    limit++;
                    break;
                case 2:
                    text = $"*&s{k}.r[{index}].y";
                    break;
                case 3:
                    text = $"s{k}.t[{index}]";
                    break;
                case 4:
                    text = $"p{k}->t[{index}]";
                    break;
                case 5:
                    text = $"({index})[a{k}]";
                    break;
                case 6:
                    text = $"m{k}[1][{index}]";
                    break;
                case 7:
                    text = $"a{k}[{index}]++";
                    break;
                case 8:
                    text = $"\"{new string('x', size - 1)}\"[{index}]";
                    break;
                // These have no size that is known, or nothing is worked out.
                case 9:
                    return $"o.t[{index}]";
                case 10:
                    return $"q->t[{index}] + z[{index}]";
                case 11:
                    return $"sizeof(a{k}[{index}])";
                default:
                    return $"a{k}[{_random.Next(size)}] + (&a{k}[{size}] - a{k})";
            }
            if (!isUnchecked && !_off && !_functionOff)
            {
                Expected.Add(new Place(_line, size, limit).ToString());
            }
            return text;
        }

        private string Expression()
        {
            int[] arrays = [.. Enumerable.Range(0, Arrays).OrderBy(_ => _random.Next()).Take(_random.Next(1, 5))];
            return string.Join(" + ", arrays.Select(k => _random.Next(6) == 0 ? $"UNCHECKED({Access(k, true)})" : $"({Access(k, false)})"));
        }

        private void Statement(int number)
        {
            switch (_random.Next(8))
            {
                case 0:
                    Line($"int v{number}[5] = {{ {_random.Next(9)}, sizeof(o.t[i]),");
                    Line($"&a3[13] - a3, {Expression()},");
                    Line($"{_random.Next(99)} * 3 }}; k += v{number}[2];");
                    break;
                case 1:
                    Line($"static int w{number}[4] = {{ 1, sizeof(a1[3]), &a2[12] - a2, 5 }}; k += w{number}[1];");
                    break;
                case 2:
                    Line($"if ({Expression()}) {{");
                    Line($"k += {Expression()};");
                    Line("}");
                    break;
                case 3:
                    Line($"for (c = 0; c < 3; c++) {{ k += {Expression()}; }}");
                    break;
                default:
                    Line($"k += {Expression()};");
                    break;
            }
        }

        public string Program()
        {
            Line("struct open { int n; int t[1]; } o, *q; int *z; struct point { int x; int y; };");
            for (int k = 0; k < Arrays; k++)
            {
                int size = k + 10;
                Line($"int a{k}[{size}]; int m{k}[3][{size}]; struct s{k} {{ int n; int t[{size}]; struct point r[{size}]; }} s{k}, *p{k};");
            }
            Line("int one(int n) { return n; }");
            for (int f = 0; f < 14; f++)
            {
                _functionOff = _random.Next(5) == 0;
                if (_functionOff)
                {
                    Line("#pragma bounds off function");
                }
                Line($"int f{f}(int i, int c)");
                Line("{ int k = 0;");
                for (int s = _random.Next(2, 9); s > 0; s--)
                {
                    if (_random.Next(4) == 0)
                    {
                        _off = !_off;
                        Line(_off ? "#pragma bounds off" : "#pragma bounds on");
                    }
                    Statement(s);
                }
                Line("return k; }");
            }
            return _text.ToString();
        }
    }

    [Fact]
    public void BothCompilersCheckEveryPlaceThatHasToBeChecked()
    {
        int count = 0;
        Parallel.For(0, 90, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Generator generator = new(seed);
            string text = generator.Program();
            (SortedSet<string> host, SortedSet<string> native) = Compile(text);
            Assert.True(generator.Expected.SetEquals(host), Difference(seed, "host", generator.Expected, host, text));
            Assert.True(generator.Expected.SetEquals(native), Difference(seed, "CC", generator.Expected, native, text));
            Interlocked.Add(ref count, native.Count);
        });
        Assert.True(count > 3000, $"only {count} checks were compared");
    }

    private static string Difference(int seed, string compiler, SortedSet<string> expected, SortedSet<string> actual, string text)
    {
        string[] lines = text.Split('\n');
        IEnumerable<string> wrong = [.. expected.Except(actual).Select(place => "missing " + place), .. actual.Except(expected).Select(place => "too much " + place)];
        return $"seed {seed}, {compiler}:\n" + string.Join('\n', wrong.Take(5).Select(place => place + "  " + lines[int.Parse(Digits().Match(place).Value) - 1]));
    }

    [GeneratedRegex(@"^CMP\s+\w+, (-?\d+)$")]
    private static partial Regex Compare();

    [GeneratedRegex(@"^JGE(?:\.\w)?\s+(\S+)$")]
    private static partial Regex Greater();

    [GeneratedRegex(@"^(\S+):$")]
    private static partial Regex Label();

    [GeneratedRegex(@"^MOV\s+([AB]), (-?\d+)$")]
    private static partial Regex Number();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
