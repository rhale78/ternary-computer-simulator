using System.Text;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>
/// Random programs full of pointers, structs, local arrays, side effects inside expressions and ways out of loops. The
/// optimised program must print the same as the plain one; <see cref="FuzzTests"/> checks the plain meaning of operators.
/// For a longer run set TERNARYSIM_FUZZ_MEMORY="first,count", and TERNARYSIM_FUZZ_OUT to a folder for the programs that fail.
/// </summary>
public class MemoryFuzzTests
{
    private const string Shared = """
        struct s { int a; char b; int v[4]; trit t; struct s *next; };
        struct big { int m[4]; char c[5]; int z; };
        int g0, g1, g2; char gc; trit gt; volatile int gv;
        int ga[8]; char gs[8]; struct s gst[4]; struct big gb; struct big gb2;
        int budget;
        int touch(int n) { g0 += n; gs[2]++; return n + 1; }
        int keep(int n) { return n; }
        int *slot(int n) { g1++; return &ga[((n) % 4 + 4)]; }
        void setall(int *p, int n, int v) { while (n-- > 0) { *p++ = v++; } }
        void fill(char *p, int n, int v) { int i; for (i = 0; i < n; i++) { p[i] = v * i; } }
        int find(int *p, int v) { int i; for (i = 0; i < 4; i++) { if (*p++ == v) { return i; } } return -1; }
        int length(char *s) { char *p = s; while (*p && p - s < 7) { p++; } return p - s; }
        #define AT(n) ((n) % 4 + 4)
        #define LOW(n) (((n) % 2 + 2) @ 0t11)

        """;

    internal sealed class Generator(int seed)
    {
        private readonly Random _random = new(seed);
        private readonly List<string> _functions = [];
        private readonly StringBuilder _declarations = new();
        private int _names;
        private int _loops;
        private bool _inSwitch;
        private readonly List<string> _readable = [];

        private string Pick(params string[] items)
        {
            return items[_random.Next(items.Length)];
        }

        public string Program()
        {
            StringBuilder text = new(Shared);
            int count = _random.Next(1, 4);
            for (int i = 0; i < count; i++)
            {
                text.Append(MakeFunction("work" + i));
            }
            text.Append("int main() { int i, j; struct s x = { 0, 0, { 0 }, 0, gst }; for (i = 0; i < 4; i++) { gst[i].next = &gst[(i + 1) % 4]; } gb.z = 4; budget = 60;\n");
            text.Append("x.a = 3; x.b = 1; x.t = 1; x.next = gst; setall(x.v, 4, 2);\n");
            for (int i = 0; i < count; i++)
            {
                text.Append($"show(work{i}({_random.Next(-9, 10)}, {_random.Next(-9, 10)}, ga + {_random.Next(5)}, {Pick("&x", "gst", "gst + 1")}));\n");
            }
            text.Append("""
                show(g0); show(g1); show(g2); show(gc); show(gt); show(gv);
                for (i = 0; i < 8; i++) { show(ga[i]); show(gs[i]); }
                for (i = 0; i < 4; i++) { show(gst[i].a); show(gst[i].b); show(gst[i].t); show(gst[i].next - gst); for (j = 0; j < 4; j++) { show(gst[i].v[j]); } }
                for (i = 0; i < 4; i++) { show(gb.m[i]); show(gb2.m[i]); show(gb.c[i]); show(gb2.c[i]); } show(gb.z); show(gb2.z);
                show(x.a); show(x.b); show(x.v[1]); show(x.t);
                return 0; }
                """);
            return text.ToString();
        }

        private string MakeFunction(string name)
        {
            _declarations.Clear();
            _readable.Clear();
            _names = 0;
            string body = Block(_random.Next(4, 12), 3);
            string result = Value(2);
            _functions.Add(name);
            return $$"""
                int {{name}}(int a, char b, int *p, struct s *q) {
                int x = 1, y = {{_random.Next(-20, 20)}}, z = 0; char c = 5; trit t = 0; int la[8] = { 1, 2, 3 }; char ls[8] = "ab"; struct s l = { 0, 0, { 0 }, 0, gst }, *r = &l; struct big lb = { { 1, 2 } };
                int *w = la + {{_random.Next(4)}}; char *cp = ls;
                {{_declarations}}l.a = a; l.b = b; l.t = -1; l.next = gst; setall(l.v, 4, a);
                if (budget-- < 0) { return b; }
                {{body}}show(x); show(y); show(z); show(c); show(t); show(l.a); show(l.b); show(l.v[2]); show(la[3]); show(ls[3]); show(lb.m[1]); show(lb.z);
                return {{result}};
                }

                """;
        }

        // ---- places ----

        private string Variable()
        {
            return Pick("x", "y", "z", "a", "b", "c", "t");
        }

        private string Index(int depth)
        {
            return _random.Next(3) == 0 ? _random.Next(8).ToString() : _readable.Count > 0 && _random.Next(2) == 0 ? _readable[^1] : $"AT({Value(depth)})";
        }

        private string Place(int depth)
        {
            depth = Math.Max(0, depth - 1);
            switch (_random.Next(22))
            {
                case 0:
                    return Pick("g0", "g1", "g2", "gc", "gt", "gv");
                case 1:
                    return $"ga[{Index(depth)}]";
                case 2:
                    return $"gs[{Index(depth)}]";
                case 3:
                    return $"la[{Index(depth)}]";
                case 4:
                    return $"ls[{Index(depth)}]";
                case 5:
                    return $"p[{_random.Next(4)}]";
                case 6:
                    return $"w[{_random.Next(4)}]";
                case 7:
                    return $"*(w + LOW({Value(depth)}))";
                case 8:
                    return Pick("q", "r", "q->next", "r->next", "(&l)", "gst") + "->" + Field(depth);
                case 9:
                    return "l." + Field(depth);
                case 10:
                    return $"gst[LOW({Value(depth)})].{Field(depth)}";
                case 11:
                    return Pick("lb", "gb", "(&gb2)[0]") + "." + Pick("z", $"m[LOW({Value(depth)})]", $"c[{_random.Next(5)}]", $"m[{_random.Next(4)}]");
                case 12:
                    return $"*slot({Value(depth)})";
                case 13:
                    return $"cp[{_random.Next(4)}]";
                default:
                    return Variable();
            }
        }

        private string Field(int depth)
        {
            return Pick("a", "b", "t", $"v[{_random.Next(4)}]", $"v[LOW({Value(depth)})]");
        }

        // ---- expressions ----

        private string Constant()
        {
            return _random.Next(6) switch
            {
                0 => "0",
                1 => _random.Next(1, 6).ToString(),
                2 => $"({-_random.Next(1, 30)})",
                3 => Pick("9841", "9842", "19683", "193710244", "(-193710244)", "27"),
                _ => _random.Next(100).ToString(),
            };
        }

        private string Value(int depth)
        {
            if (depth <= 0 || _random.Next(5) == 0)
            {
                return _random.Next(4) == 0 ? Constant() : _readable.Count > 0 && _random.Next(4) == 0 ? _readable[_random.Next(_readable.Count)] : Place(0);
            }
            string a = Value(depth - 1);
            switch (_random.Next(24))
            {
                case 0:
                    return $"({Place(depth)} = {a})";
                case 1:
                    return $"({Place(depth)} {Pick("+=", "-=", "*=", "^=", "@=", "|=", "&=")} {a})";
                case 2:
                    return Pick("++", "--") + Operand(depth);
                case 3:
                    return Operand(depth) + Pick("++", "--");
                case 4:
                    return $"touch({a})";
                case 5:
                    return $"keep({a})";
                case 6:
                    return $"({a} ? {Value(depth - 1)} : {Value(depth - 1)})";
                case 7:
                    return $"({a} ?? {Value(depth - 1)} : {Value(depth - 1)} : {Value(depth - 1)})";
                case 8:
                    return $"({a} {Pick("&&", "||")} {Value(depth - 1)})";
                case 9:
                    return $"(!{a})";
                case 10:
                    return $"({a}, {Value(depth - 1)})";
                case 11:
                    return $"({a} {Pick("/", "%")} {Pick("3", "9", "(-3)", "7", "10", "81", "2")})";
                case 12:
                    return $"({a} {Pick("<<", ">>")} {_random.Next(6)})";
                case 13:
                    return $"find({Pick("ga", "p", "la", "w", "l.v", "q->v", "gst[1].v", "gb.m")}, {a})";
                case 14:
                    return Pick("length(ls)", "length(gs)", "(w - la)", "(cp - ls)", "(&la[5] - w)", "(w >= la)", "(q->next == gst)", "(r == &l)");
                case 15:
                    return $"((char){a})";
                case 16:
                    return $"(- {a})";
                default:
                    return $"({a} {Pick("+", "+", "-", "*", "&", "|", "^", "@", "<", "<=", ">", ">=", "==", "!=", "<=>")} {Value(depth - 1)})";
            }
        }

        private string Operand(int depth)
        {
            string place = Place(depth);
            return place.StartsWith('*') ? "(" + place + ")" : place;
        }

        // ---- statements ----

        private string Block(int count, int depth)
        {
            StringBuilder text = new();
            for (int i = 0; i < count; i++)
            {
                text.Append(One(depth));
            }
            return text.ToString();
        }

        private string Inner(int depth)
        {
            return Block(_random.Next(1, 4), depth - 1);
        }

        private string NewName(string type)
        {
            string name = "n" + _names++;
            _declarations.Append($"{type}{name};\n");
            return name;
        }

        private string One(int depth)
        {
            switch (_random.Next(depth > 0 ? 32 : 17))
            {
                case 0:
                    return $"{Pick("l", "*r", "gst[0]", "*q", "gst[LOW(" + Value(1) + ")]")} = {Pick("l", "*q", "gst[1]", "*q->next", "(x ? l : gst[2])", "(y > 0 ? *q : *r)")};\n";
                case 1:
                    return $"{Pick("lb", "gb", "gb2")} = {Pick("lb", "gb", "gb2", "(z ? gb : lb)")};\n";
                case 2:
                    return $"w = la + LOW({Value(1)});\n";
                case 3:
                    return $"q = {Pick("&l", "gst", "q->next", "&gst[LOW(" + Value(1) + ")]")};\n";
                case 4:
                    return $"setall({Pick("ga", "la", "p", "w", "l.v", "lb.m")}, 4, {Value(1)});\n";
                case 5:
                    return $"fill({Pick("ls", "gs", "lb.c")}, 5, {Value(1)});\n";
                case 6:
                    return $"cp = ls; *cp++ = {Value(1)}; *cp++ = {Value(1)}; y = *--cp;\n";
                case 7:
                    return $"show({Value(2)});\n";
                case 8:
                case 9:
                    return $"{Value(3)};\n".Replace("\n;", ";");
                case 17 or 18 or 19:
                    return $"if ({Value(3)}) {{\n{Inner(depth)}}}{(_random.Next(2) == 0 ? $" else {{\n{Inner(depth)}}}" : "")}\n";
                case 20:
                    return CountedLoop(depth);
                case 21:
                    return ArrayLoop(depth);
                case 22:
                    return Walk(depth);
                case 23:
                {
                    string n = NewName("int ");
                    bool outer = _inSwitch;
                    _inSwitch = false;
                    _loops++;
                    string text = _random.Next(2) == 0
                        ? $"{n} = {_random.Next(1, 5)}; while ({n}-- > 0 && {Value(2)}) {{\n{Inner(depth)}}}\n"
                        : $"{n} = {_random.Next(1, 5)}; do {{\n{Inner(depth)}}} while (--{n} > 0 && {Value(2)});\n";
                    _loops--;
                    _inSwitch = outer;
                    return text;
                }
                case 24:
                    return $"branch ({Value(2)}) {{ neg: {Inner(depth)} zero: {Inner(depth)} pos: {Inner(depth)} }}\n";
                case 25 or 26:
                    return Switch(depth);
                case 27 when _loops > 0:
                    return $"if ({Value(1)}) {{ {Pick("break", "continue", "break")}; }}\n";
                case 28:
                    return $"if ({Value(1)}) {{ return {Value(2)}; }}\n";
                case 29:
                {
                    string label = "out" + _names++;
                    bool outer = _inSwitch;
                    string text = $"if ({Value(1)}) {{ goto {label}; }}\n{Inner(depth)}{label}: {Value(1)};\n";
                    _inSwitch = outer;
                    return text;
                }
                case 30 when _functions.Count > 0:
                    return $"{Variable()} = {Pick([.. _functions])}({Value(1)}, {Value(1)}, {Pick("la", "ga", "p", "w")}, {Pick("q", "r", "q->next")});\n";
                case 31:
                {
                    string array = NewName("int *");
                    return $"{{ int v[4] = {{ {Value(1)}, {Value(1)} }}; struct s k = *q; {array} = v + 1; {array}[1] = {Value(1)}; k.a += v[2]; show(v[0] + v[1] - v[2] + v[3] + k.a); }}\n";
                }
                default:
                    return $"{Place(2)} {Pick("=", "=", "=", "+=", "-=")} {Value(3)};\n";
            }
        }

        private string CountedLoop(int depth)
        {
            string n = NewName("int ");
            bool readable = _random.Next(2) == 0;
            if (readable)
            {
                _readable.Add(n);
            }
            bool outer = _inSwitch;
            _inSwitch = false;
            _loops++;
            string body = Inner(depth);
            _loops--;
            _inSwitch = outer;
            if (readable)
            {
                _readable.Remove(n);
            }
            string head = Pick($"for ({n} = 0; {n} < {_random.Next(1, 8)}; {n}++)", $"for ({n} = {_random.Next(0, 7)}; {n} >= 0; {n}--)", $"for ({n} = 1; {n} != 5; {n} += 2)");
            string after = _random.Next(2) == 0 ? $"show({n});\n" : "";
            string leave = _random.Next(3) == 0 ? $"if ({Value(1)} > 40) {{ show({n}); {Pick("break", $"return {n}")}; }}\n" : "";
            return $"{head} {{\n{body}{leave}}}\n{after}";
        }

        /// <summary>Up to four indexed places per round, bounds that are variables, steps in the middle, early ways out.</summary>
        private string ArrayLoop(int depth)
        {
            string n = NewName("int ");
            string most = NewName("int ");
            StringBuilder body = new();
            int count = _random.Next(1, 5);
            for (int i = 0; i < count; i++)
            {
                body.Append(_random.Next(9) switch
                {
                    0 => $"{Cell(n)} = {Cell(n)};\n",
                    1 => $"{Variable()} += {Cell(n)};\n",
                    2 => $"if ({Cell(n)} {Pick("==", ">", "<")} {Value(1)}) {{ {Pick("break;", $"show({n}); break;", "continue;", $"return {n};", $"{Cell(n)} = {Value(1)};")} }}\n",
                    3 => $"{Cell(n)} = {Value(2)};\n",
                    4 => $"if ({Value(1)}) {{ {Cell(n)} += {Cell(n)}; }}\n",
                    5 => $"touch({Cell(n)});\n",
                    6 => $"{Cell(n)} {Pick("+=", "-=")} {Value(1)} * {_random.Next(-5, 90)};\n",
                    7 => $"if ({Cell(n)} > {Cell(n)}) {{ x = {Cell(n)}; {Cell(n)} = x; }}\n",
                    _ => One(Math.Min(depth - 1, 1)),
                });
            }
            string setup = $"{most} = {Pick("a", "x", "y", "z", "l.a", "g1", $"touch({Value(1)})")} % 5;\n";
            string after = _random.Next(3) == 0 ? $"show({n});\n" : "";
            return setup + _random.Next(5) switch
            {
                0 => $"for ({n} = 0; {n} < 5; {n}++) {{\n",
                1 => $"for ({n} = {_random.Next(5)}; {n} >= 0; {n}--) {{\n",
                2 => $"for ({n} = 0; {n} != 4; {n} += 2) {{\n",
                _ => $"for ({n} = {Pick("0", "0", "1", $"{most} > 1 ? 1 : 0")}; {n} < {most}{Pick("", "", " - 1", " + 1")}; {n}++) {{\n",
            } + body + "}\n" + after;
        }

        private string Cell(string n)
        {
            return Pick("ga", "la", "ga", "la", "gs", "ls") + $"[{n}{Pick("", "", " + 1", " + 2")}]" is string plain && _random.Next(3) != 0
                ? plain
                : Pick($"gb.m[{n} @ 0t11 ? 1 : 0]", $"la[7 - {n}]", $"ga[5 - {n}]", $"l.v[{n} > 3 ? 3 : {n}]", $"gst[{n} > 3 ? 0 : {n}].a", $"gst[{n} > 2 ? 0 : {n}].v[{_random.Next(4)}]", $"gst[{_random.Next(4)}].v[{n} > 3 ? 1 : {n}]", $"*(la + {n})", $"(&ga[1])[{n}]");
        }

        private string Walk(int depth)
        {
            string n = NewName("int ");
            string at = NewName("int *");
            string text = NewName("char *");
            return _random.Next(4) switch
            {
                0 => $"{at} = {Pick("la", "ga", "l.v")}; for ({n} = 0; {n} < 4; {n}++) {{ {Variable()} += *{at}++; {Pick("", $"if (*{at} == {Value(1)}) {{ break; }}")} }} show({n});\n",
                1 => $"{text} = {Pick("ls", "gs")}; {n} = 7; while (*{text}++ && --{n}) {{ {Block(1, 0)} }} show({n});\n",
                2 => $"{at} = la + 7; for ({n} = 0; {n} < 5; {n}++) {{ *{at}-- = {Value(1)}; }}\n",
                _ => $"{at} = la; {text} = gs; for ({n} = 0; {n} < 7; {n}++) {{ *{text}++ = *{at}; {at}[1] = *{at} + {Value(1)}; {at}++; }}\n",
            };
        }

        private string Switch(int depth)
        {
            bool outer = _inSwitch;
            _inSwitch = true;
            int loops = _loops;
            _loops = 0;
            StringBuilder text = new($"switch ({Pick(Value(2) + " % 7", Value(1))}) {{\n");
            int count = _random.Next(1, 9);
            int step = Pick("1", "1", "3", "1000") switch { "1" => 1, "3" => 3, _ => 1000 };
            int start = _random.Next(-3, 2);
            for (int i = 0; i < count; i++)
            {
                text.Append($"case {(start + i) * step}: {(_random.Next(5) == 0 ? "" : Block(1, Math.Min(1, depth - 1)))}{(_random.Next(4) != 0 ? "break;\n" : "")}");
            }
            if (_random.Next(2) == 0)
            {
                text.Append($"default: {Block(1, 0)}");
            }
            _loops = loops;
            _inSwitch = outer;
            return text.Append("}\n").ToString();
        }
    }

    private static string? Difference(int seed)
    {
        string text = CProgram.Prelude + new Generator(seed).Program();
        CProgram.Result plain;
        try
        {
            plain = CProgram.Run(text, false, limit: 3_000_000);
        }
        catch (MiniCpuException error) when (error.Message.Contains("limit", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        CProgram.Result fast = plain;
        foreach ((bool optimize, int inline, bool shared) in CProgram.Levels.Skip(1))
        {
            fast = CProgram.Run(text, optimize, limit: 6_000_000, inline: inline, shared: shared);
            if (plain.Output != fast.Output)
            {
                break;
            }
        }
        if (plain.Output == fast.Output)
        {
            return null;
        }
        if (Environment.GetEnvironmentVariable("TERNARYSIM_FUZZ_OUT") is { } folder)
        {
            File.WriteAllText(Path.Combine(folder, $"{seed}.c"), text);
        }
        return $"seed {seed}\nplain: {plain.Output}\nfast:  {fast.Output}\n{text}";
    }

    [Fact]
    public void Optimised_programs_do_what_plain_ones_do()
    {
        string[] range = (Environment.GetEnvironmentVariable("TERNARYSIM_FUZZ_MEMORY") ?? "1,150").Split(',');
        List<string> failures = [];
        Parallel.For(int.Parse(range[0]), int.Parse(range[0]) + int.Parse(range[1]), new ParallelOptions { MaxDegreeOfParallelism = 4 }, seed =>
        {
            string? failure;
            try
            {
                failure = Difference(seed);
            }
            catch (Exception error)
            {
                failure = $"seed {seed}: {error.Message}";
            }
            if (failure is not null)
            {
                lock (failures)
                {
                    failures.Add(failure);
                }
            }
        });
        Assert.True(failures.Count == 0, $"{failures.Count} failures\n{string.Join('\n', failures.Select(item => item.Split('\n')[0]))}\n" + (failures.Count == 0 ? "" : failures.MinBy(item => item.Length)));
    }
}
