using System.Text;
using TernarySim.Toolchain.Asm;
using Xunit;

namespace TernarySim.SystemImage.Tests.Native;

/// <summary>Random programs with fixed seeds, translated by both toolchains.</summary>
public class RandomProgramTests
{
    private const int CPrograms = 60;
    private const int AssemblyPrograms = 150;

    /// <summary>Makes C programs without undefined behaviour: indexes and divisors are always made safe.</summary>
    internal sealed class CGenerator(int seed)
    {
        private static readonly string[] Binary = ["+", "-", "*", "&", "|", "^", "@", "<=>", "==", "!=", "<", ">", "<=", ">=", "&&", "||"];
        private static readonly string[] Assignments = ["=", "=", "=", "+=", "-=", "*=", "&=", "|=", "^=", "@="];
        private static readonly string[] Types = ["int", "int", "char", "trit"];
        private static readonly string[] Numbers = ["0", "1", "2", "7", "-3", "13", "27", "121", "9841", "9842", "193710244", "0t1T0", "0z01M", "'a'"];

        private readonly Random _random = new(seed);
        private readonly StringBuilder _text = new();
        private readonly List<string> _functions = [];
        private List<string> _places = [];
        private List<string> _counters = [];
        private int _names;
        private int _statements;

        private string Pick(IReadOnlyList<string> from)
        {
            return from[_random.Next(from.Count)];
        }

        private string Index(int depth)
        {
            return _counters.Count > 0 && _random.Next(2) == 0 ? Pick(_counters) : $"ix({Expression(depth - 1)}, 6)";
        }

        private string Place(int depth)
        {
            return _random.Next(8) switch
            {
                0 => $"ga[{Index(depth)}]",
                1 => $"gc[{Index(depth)}]",
                2 => $"gs.a[{Index(depth)}]",
                3 => $"gp->{Pick(["i", "c", "t"])}",
                4 => $"*(ga + {Index(depth)})",
                _ => Pick(_places),
            };
        }

        private string Expression(int depth)
        {
            if (depth <= 0)
            {
                return _random.Next(3) == 0 ? $"({Pick(Numbers)})" : Pick(_places);
            }
            string a = Expression(depth - 1);
            string b = Expression(depth - 1 - _random.Next(2));
            return _random.Next(16) switch
            {
                < 7 => $"({a} {Pick(Binary)} {b})",
                7 => $"({a} {Pick(["/", "%"])} nz({b}))",
                8 => $"({a} {Pick(["<<", ">>"])} ix({b}, 9))",
                9 => $"{Pick(["-", "~", "!", "(char)", "(trit)"])}({a})",
                10 => $"({a} ? {b} : {Expression(depth - 1)})",
                11 => $"({a} ?? {b} : {Expression(depth - 2)} : {Expression(depth - 2)})",
                12 => $"{Pick(["__mulh", "__dot"])}({a}, {b})",
                13 when _functions.Count > 0 => $"{Pick(_functions)}({a}, {b})",
                _ => Place(depth),
            };
        }

        private void Block(int depth)
        {
            List<string> places = _places;
            _places = [.. places];
            _text.Append("{\n");
            for (int i = _random.Next(3); i > 0; i--)
            {
                string name = "v" + ++_names;
                _text.Append($"{Pick(Types)} {name} = {Expression(2)};\n");
                _places.Add(name);
            }
            for (int i = _random.Next(1, 4); i > 0; i--)
            {
                Statement(depth);
            }
            _text.Append("}\n");
            _places = places;
        }

        private void Statement(int depth)
        {
            switch (++_statements > 40 || depth <= 0 ? 0 : _random.Next(9))
            {
                case 4:
                    _text.Append($"if ({Expression(3)}) ");
                    Block(depth - 1);
                    _text.Append("else ");
                    Block(depth - 1);
                    break;
                case 5:
                {
                    string counter = "i" + ++_names;
                    _text.Append($"for (int {counter} = 0; {counter} < {_random.Next(1, 6)}; {counter}++) ");
                    _counters.Add(counter);
                    Block(depth - 1);
                    _counters.RemoveAt(_counters.Count - 1);
                    break;
                }
                case 6:
                {
                    _text.Append($"switch ({Expression(2)}) {{\n");
                    int step = _random.Next(2) == 0 ? 1 : 1000;
                    for (int i = _random.Next(1, 8); i > 0; i--)
                    {
                        _text.Append($"case {(i - 3) * step}: ");
                        Block(depth - 2);
                        _text.Append(_random.Next(3) == 0 ? "" : "break;\n");
                    }
                    _text.Append("default: ;\n}\n");
                    break;
                }
                case 7:
                    _text.Append($"branch ({Expression(3)}) {{\nneg: ");
                    Block(depth - 1);
                    _text.Append("pos: ");
                    Block(depth - 1);
                    _text.Append("}\n");
                    break;
                case 8:
                {
                    string array = "a" + ++_names;
                    _text.Append($"{{ int {array}[9] = {{ 1, 2, {Expression(1)}, 4, 5, 6, 7, {Expression(1)} }}; for (int k = 0; k < 9; k++) show({array}[k]); }}\n");
                    break;
                }
                default:
                    _text.Append($"{Place(1)} {Pick(Assignments)} {Expression(3)};\n");
                    break;
            }
        }

        public string Program()
        {
            _text.Append("""
                #include <stdio.h>
                struct s { int i; char c; trit t; int a[6]; };
                int g0 = 3; char g1 = -7; trit g2 = 1; int ga[6] = { 1, -2, 40000 }; char gc[6] = "ab";
                struct s gs = { 1, 2, 1, { 3, 4, 5 } }; struct s *gp = &gs; int sum;
                void show(int n) { sum = sum * 3 + n + (sum >> 9); }
                int ix(int n, int m) { n %= m; return n < 0 ? n + m : n; }
                int nz(int n) { return n ? n : 3; }

                """);
            List<string> globals = ["g0", "g1", "g2", "gs.i", "gs.c"];
            for (int i = 0; i < 4; i++)
            {
                _places = [.. globals, "x", "y"];
                _statements = 0;
                _text.Append($"int f{i}({Pick(Types)} x, int y)\n{{\n");
                Block(4);
                _text.Append($"return {Expression(3)};\n}}\n");
                _functions.Add("f" + i);
            }
            _text.Append("int main(void)\n{\nfor (int k = 0; k < 3; k++) {\n");
            foreach (string function in _functions)
            {
                _text.Append($"show({function}(k * 5 - 4, {Pick(Numbers)})); printf(\"%d %d %d %d\\n\", sum, g0, g1, g2);\n");
            }
            _text.Append("for (int i = 0; i < 6; i++) { show(ga[i]); show(gc[i]); show(gs.a[i]); }\n}\nprintf(\"%d\\n\", sum);\nreturn ix(sum, 100);\n}\n");
            return _text.ToString();
        }
    }

    /// <summary>Makes assembly that is not meant to run: every form of every operand, near and far labels, gaps between them.</summary>
    private sealed class AssemblyGenerator(int seed)
    {
        private static readonly string[] Registers = ["A", "B", "C", "D", "E", "X", "Y", "FP", "SP"];
        private static readonly string[] Conditions = ["EQ", "NE", "LT", "GT", "LE", "GE", "CS", "CC"];
        private static readonly int[] Edges = [0, 1, -1, 13, 14, -14, 9841, -9841, 9842, -9842, 193710244, -193710244];

        private readonly Random _random = new(seed);
        private const int Labels = 12;

        private string Pick(IReadOnlyList<string> from)
        {
            return from[_random.Next(from.Count)];
        }

        private string Register => Pick(Registers);

        private string Label => "l" + _random.Next(Labels);

        private string Constant()
        {
            return _random.Next(6) switch
            {
                0 => Label,
                1 => $"@{Label}{_random.Next(-60, 60):+0;-0}",
                2 => $"{Label}-{Label}",
                3 => $"-(size*{_random.Next(9)}+'a')",
                4 => $"{Pick(["lo", "hi"])}({_random.Next(-193710244, 193710244)})",
                _ => Edges[_random.Next(Edges.Length)].ToString(),
            };
        }

        private string Memory()
        {
            return _random.Next(4) switch
            {
                0 => $"[{Register}]",
                1 => $"[{Register}{Edges[_random.Next(Edges.Length)]:+0;-0;+0}]",
                2 => $"[{Register}+{Label}]",
                _ => $"[{Label}+size]",
            };
        }

        private string Instruction()
        {
            return _random.Next(12) switch
            {
                0 => $"MOV {Register}, {Register}",
                1 or 2 => $"MOV {Register}, {Constant()}",
                3 => $"{Pick(["ADD", "SUB", "AND", "XOR", "MSK", "MUL", "DIV"])} {Register}, {Register}, {Constant()}",
                4 => $"{Pick(["LD", "LDT"])} {Register}, {Memory()}",
                5 => $"{Pick(["ST", "STT"])} {Memory()}, {Register}",
                6 => $"{Pick(["LD", "LDT"])} {Register}, [{Register}]+",
                7 or 8 => $"J{Pick(Conditions)} {Label}",
                9 => $"{Pick(["JMP", "CALL"])} {Pick([Label, $"[{Register}]", $"{Label}+3"])}",
                10 => $"{Pick(["PUSH", "POP", "NEG", "TST", "SETEQ"])} {Register}",
                _ => $"SHL {Register}, {Register}, {_random.Next(-9, 10)}",
            };
        }

        public string Program()
        {
            StringBuilder text = new();
            text.Append($".equ size, {_random.Next(1, 99)}\n.macro TWICE r\n ADD \\r, \\r\n.again: JNE .again\n.endm\n_start:\n");
            bool far = _random.Next(2) == 0;
            for (int i = 0; i < Labels; i++)
            {
                bool function = _random.Next(3) == 0;
                text.Append(function ? $".func l{i}\nl{i}:\n" : $"l{i}:\n");
                for (int k = _random.Next(1, 12); k > 0; k--)
                {
                    text.Append(_random.Next(12) == 0 ? " TWICE B\n" : $" {Instruction()}\n");
                }
                text.Append(far ? $" .space {_random.Next(3000)}\n" : "");
                text.Append(_random.Next(4) == 0 ? $" .align {_random.Next(2, 10)}\n" : "");
                text.Append($".data\n .tryte {_random.Next(-99, 99)}, \"a;b\"\n .word {Label}, {Label}-{Label}\n.bss\n .space {_random.Next(1, 2000)}\n.text\n");
                text.Append(function ? ".endfunc\n" : "");
            }
            return text.ToString();
        }
    }

    private static AssemblyOutput Host(string text, string extension)
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + extension);
        File.WriteAllText(path, text);
        try
        {
            return SystemBuilder.BuildProgram([path], NativeTools.LibFolder);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void C_programs_do_the_same()
    {
        Parallel.For(0, CPrograms, seed =>
        {
            string text = new CGenerator(seed).Program();
            AssemblyOutput host = Host(text, ".c");
            Assert.True(host.Success, $"seed {seed}: {string.Join('\n', host.Diagnostics)}\n{text}");
            NativeMachine machine = NativeTools.Machine(true);
            machine.MaxCycles = 2_000_000_000;
            machine.Write("MAIN.C", text);
            machine.Write("HOST.EXE", host.Program!.ToTrytes());
            NativeRun compiler = machine.Run(NativeTools.Cc, "MAIN.C");
            Assert.True(compiler.ExitCode == 0, $"seed {seed}: {compiler.Output}\n{text}");
            NativeRun expected = machine.Run("HOST.EXE");
            NativeRun actual = machine.Run("MAIN.EXE");
            Assert.True(expected.Output == actual.Output && expected.ExitCode == actual.ExitCode, $"seed {seed}: expected\n{expected.Output}\nbut got\n{actual.Output}\n{text}");
        });
    }

    [Fact]
    public void Assembly_becomes_the_same_trytes()
    {
        int translated = 0;
        Parallel.For(0, AssemblyPrograms, seed =>
        {
            string text = new AssemblyGenerator(seed).Program();
            AssemblyOutput host = Host(text, ".asm");
            NativeMachine machine = NativeTools.Machine();
            machine.Write("MAIN.ASM", text);
            NativeRun run = machine.Run(NativeTools.Asm, "MAIN.ASM");
            Assert.True(host.Success == (run.ExitCode == 0), $"seed {seed}: {string.Join('\n', host.Diagnostics)}\nbut\n{run.Output}\n{text}");
            if (host.Success)
            {
                Interlocked.Increment(ref translated);
                Assert.True(host.Program!.ToTrytes().AsSpan().SequenceEqual(machine.Read("MAIN.EXE")), $"seed {seed} differs\n{text}");
            }
        });
        Assert.True(translated > AssemblyPrograms / 2, $"Only {translated} programs were correct.");
    }
}
