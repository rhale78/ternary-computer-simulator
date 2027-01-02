using System.Text;
using TernarySim.Core;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>
/// Random programs, checked against a C# model of the language. Every piece is built twice at once: as C text and as a
/// function that does the same on ordinary ints with the rules of Tern C.
/// </summary>
public class FuzzTests
{
    private const int GlobalCount = 5;
    private const int ArraySize = 9;

    private sealed class State
    {
        public int[] Globals = new int[GlobalCount];
        public int[] Array = new int[ArraySize];
        public int[] Characters = new int[ArraySize];
        public int[] Fields = new int[3];
        public int Result;
        public StringBuilder Output = new();
        public int Steps;
    }

    /// <summary>The variables of one call.</summary>
    private sealed class Frame(State state, int size)
    {
        public readonly State State = state;
        public readonly int[] Locals = new int[size];
    }

    private enum Exit
    {
        Normal,
        Break,
        Continue,
        Return,
    }

    private readonly record struct Expression(string Text, Func<Frame, int> Run);

    private readonly record struct Statement(string Text, Func<Frame, Exit> Run);

    private enum Kind
    {
        Int,
        Char,
        Trit,
    }

    private sealed record Place(string Text, Kind Kind, Func<Frame, int> Read, Action<Frame, int> Write);

    private sealed record Function(string Name, int Parameters, Func<State, int[], int> Run);

    internal sealed class Generator(int seed)
    {
        private Random _random = new(seed);

        private readonly Random _endings = new(seed + 1_000_003);
        private readonly List<Function> _functions = [];
        private readonly List<Place> _places = [];
        private readonly StringBuilder _declarations = new();
        private int _localCount;
        private int _loops;
        private int _depth;
        private bool _pure;

        public (string Text, string Expected) Program()
        {
            StringBuilder text = new();
            text.Append($"int g[{GlobalCount}]; int g0, g1; char gc; trit gt; int ga[{ArraySize}]; char gs[{ArraySize}];\n");
            text.Append("struct s { int a; char b; int c; } st;\n");
            for (int i = 0; i < 3; i++)
            {
                text.Append(MakeFunction("f" + i, _random.Next(0, 4), true));
            }
            text.Append(MakeFunction("work", 0, false));
            List<(Function Function, int[] Arguments)> relays = [.. Enumerable.Range(0, 4).Select(i => MakeRelay("t" + i, text))];
            text.Append("int main() { int i; int (*go)(); show(work()); show(g0); show(g1); show(gc); show(gt);\n");
            text.Append($"for (i = 0; i < {ArraySize}; i++) {{ show(ga[i]); show(gs[i]); }}\nshow(st.a); show(st.b); show(st.c);\n");
            foreach ((Function function, int[] arguments) in relays)
            {
                // Through a pointer, so that it is not written in place.
                text.Append($"go = (int (*)()){function.Name}; show(go({string.Join(", ", arguments)}));\n");
            }
            text.Append("return 0; }\n");
            State state = new();
            int result = _functions[^1].Run(state, []);
            foreach (int value in (int[])[result, state.Globals[0], state.Globals[1], state.Globals[2], state.Globals[3]])
            {
                state.Output.Append(value).Append(' ');
            }
            for (int i = 0; i < ArraySize; i++)
            {
                state.Output.Append(state.Array[i]).Append(' ').Append(state.Characters[i]).Append(' ');
            }
            foreach (int value in state.Fields)
            {
                state.Output.Append(value).Append(' ');
            }
            foreach ((Function function, int[] arguments) in relays)
            {
                state.Output.Append(function.Run(state, arguments)).Append(' ');
            }
            return (text.ToString(), state.Output.ToString());
        }

        /// <summary>A function that only changes a parameter and hands everything on. In the large ones nearly every parameter is also read, and that hid the errors.</summary>
        private (Function Function, int[] Arguments) MakeRelay(string name, StringBuilder text)
        {
            int parameters = _endings.Next(1, 4);
            _pure = true;
            _places.Clear();
            _declarations.Clear();
            _localCount = 0;
            List<string> header = [];
            for (int i = 0; i < parameters; i++)
            {
                AddLocal("p" + i, (Kind)(_endings.Next(4) == 0 ? 1 : 0), false);
                header.Add((_places[^1].Kind == Kind.Char ? "char p" : "int p") + i);
            }
            Kind[] kinds = [.. _places.Select(place => place.Kind)];
            (string before, Action<Frame> prepare, Expression result) = LastCall(parameters);
            if (_endings.Next(3) == 0)
            {
                // Quotient and remainder of the same two numbers, one or the other first: with -O2 one DIVM.
                Place number = _places[_endings.Next(parameters)];
                Place other = _places[_endings.Next(parameters)];
                Expression call = result;
                string divisor = $"(({other.Text} @ 13) + 20)";
                bool quotientFirst = _endings.Next(2) == 0;
                string quotient = $"{number.Text} / {divisor}";
                string remainder = $"{number.Text} % {divisor} * 2";
                result = new Expression($"({(quotientFirst ? quotient : remainder)} + {call.Text} + {(quotientFirst ? remainder : quotient)})", f =>
                {
                    int by = T3.Mask(other.Read(f), 13) + 20;
                    int n = number.Read(f);
                    return T3.Wrap18((long)call.Run(f) + (n / by) + (n % by * 2));
                });
            }
            int count = _localCount;
            text.Append($"int {name}({string.Join(", ", header)}) {{ {before}return {result.Text}; }}\n");
            Function function = new(name, parameters, (state, arguments) =>
            {
                Frame frame = new(state, count);
                for (int i = 0; i < arguments.Length; i++)
                {
                    frame.Locals[i] = Fit(arguments[i], kinds[i]);
                }
                prepare(frame);
                return result.Run(frame);
            });
            return (function, [.. Enumerable.Range(0, parameters).Select(_ => _endings.Next(-100_000, 100_000))]);
        }

        private string MakeFunction(string name, int parameters, bool pure)
        {
            _pure = pure;
            _places.Clear();
            _declarations.Clear();
            _localCount = 0;
            List<string> header = [];
            for (int i = 0; i < parameters; i++)
            {
                AddLocal("p" + i, (Kind)(_random.Next(4) == 0 ? 1 : 0), false);
                header.Add((_places[^1].Kind == Kind.Char ? "char p" : "int p") + i);
            }
            if (!pure)
            {
                AddGlobals();
            }
            for (int i = _random.Next(2, 6); i > 0; i--)
            {
                AddLocal("v" + i, (Kind)(_random.Next(5) switch { 0 => 1, 1 => 2, _ => 0 }), true);
            }
            Statement body = Block(pure ? 3 : 9, 3);
            Expression result = Value(3);
            int count = _localCount;
            Kind[] kinds = [.. _places.Take(parameters).Select(place => place.Kind)];
            _functions.Add(new Function(name, parameters, (state, arguments) =>
            {
                Frame frame = new(state, count);
                for (int i = 0; i < arguments.Length; i++)
                {
                    frame.Locals[i] = Fit(arguments[i], kinds[i]);
                }
                return body.Run(frame) == Exit.Return ? state.Result : result.Run(frame);
            }));
            return $"int {name}({string.Join(", ", header)}) {{\n{_declarations}{body.Text}return {result.Text};\n}}\n";
        }

        /// <summary>
        /// A parameter gets a new value, and the parameters, new and old, go on to another function: what -O2 makes a jump of. Three errors of 2027-01-01
        /// were here. It has random numbers of its own, so that the programs with the old numbers stay as they were.
        /// </summary>
        private (string Before, Action<Frame> Prepare, Expression Result) LastCall(int parameters)
        {
            Random usual = _random;
            _random = _endings;
            Place changed = _places[_random.Next(parameters)];
            Expression value = Value(1);
            Function function = _functions[_random.Next(_functions.Count)];
            Expression[] arguments = new Expression[function.Parameters];
            for (int i = 0; i < arguments.Length; i++)
            {
                Place place = _places[_random.Next(2) == 0 ? Math.Min(i, parameters - 1) : _random.Next(parameters)];
                arguments[i] = _random.Next(5) == 0 ? Value(1) : new Expression(place.Text, place.Read);
            }
            Expression call = new($"{function.Name}({string.Join(", ", arguments.Select(item => item.Text))})", f =>
            {
                Tick(f);
                return function.Run(f.State, [.. arguments.Select(item => item.Run(f))]);
            });
            _random = usual;
            return ($"{changed.Text} = {value.Text};\n", f => changed.Write(f, value.Run(f)), call);
        }

        private static int Fit(int value, Kind kind)
        {
            return kind == Kind.Int ? value : kind == Kind.Char ? T3.Lo(value) : T3.GetTrit(value, 0);
        }

        private int AddLocal(string name, Kind kind, bool declare)
        {
            int index = _localCount++;
            _places.Add(new Place(name, kind, frame => frame.Locals[index], (frame, value) => frame.Locals[index] = Fit(value, kind)));
            if (declare)
            {
                int start = Constant(kind == Kind.Trit ? 1 : 100);
                string type = kind == Kind.Int ? "int" : kind == Kind.Char ? "char" : "trit";
                _declarations.Append($"{type} {name} = {start};\n");
                _starts.Add((index, Fit(start, kind)));
            }
            return index;
        }

        private readonly List<(int Index, int Value)> _starts = [];

        private void AddGlobals()
        {
            (string Name, Kind Kind)[] simple = [("g0", Kind.Int), ("g1", Kind.Int), ("gc", Kind.Char), ("gt", Kind.Trit)];
            for (int i = 0; i < simple.Length; i++)
            {
                int index = i;
                Kind kind = simple[i].Kind;
                _places.Add(new Place(simple[i].Name, kind, frame => frame.State.Globals[index], (frame, value) => frame.State.Globals[index] = Fit(value, kind)));
            }
            for (int i = 0; i < 2; i++)
            {
                int index = _random.Next(ArraySize);
                _places.Add(new Place($"ga[{index}]", Kind.Int, frame => frame.State.Array[index], (frame, value) => frame.State.Array[index] = value));
                int other = _random.Next(ArraySize);
                _places.Add(new Place($"gs[{other}]", Kind.Char, frame => frame.State.Characters[other], (frame, value) => frame.State.Characters[other] = Fit(value, Kind.Char)));
            }
            (string Name, Kind Kind)[] fields = [("st.a", Kind.Int), ("(&st)->b", Kind.Char), ("st.c", Kind.Int)];
            for (int i = 0; i < fields.Length; i++)
            {
                int index = i;
                Kind kind = fields[i].Kind;
                _places.Add(new Place(fields[i].Name, kind, frame => frame.State.Fields[index], (frame, value) => frame.State.Fields[index] = Fit(value, kind)));
            }
        }

        // ---- expressions ----

        private int Constant(int size)
        {
            return _random.Next(12) switch
            {
                0 => 0,
                1 => 1,
                2 => -1,
                3 => (_random.Next(2) == 0 ? 1 : -1) * T3.Pow3(_random.Next(0, size > 1000 ? 17 : 4)),
                4 when size > 1000 => T3.WordMax - _random.Next(3),
                5 when size > 1000 => _random.Next(-T3.WordMax, T3.WordMax),
                _ => _random.Next(-size, size + 1),
            };
        }

        private Expression Leaf()
        {
            if (_random.Next(3) == 0)
            {
                int value = Constant(_random.Next(2) == 0 ? 20 : 2000);
                return new Expression(value < 0 ? $"({value})" : value.ToString(), _ => value);
            }
            Place place = _places[_random.Next(_places.Count)];
            return new Expression(place.Text, place.Read);
        }

        private Expression Value(int depth)
        {
            if (depth == 0 || _random.Next(6) == 0)
            {
                return Leaf();
            }
            Expression a = Value(depth - 1);
            switch (_random.Next(17))
            {
                case 0:
                    return new Expression($"(-{a.Text})", f => -a.Run(f));
                case 1:
                    return new Expression($"(!{a.Text})", f => a.Run(f) == 0 ? 1 : 0);
                case 2:
                    return _random.Next(3) switch
                    {
                        0 => new Expression($"__nti({a.Text})", f => T3.Nti(a.Run(f))),
                        1 => new Expression($"__pti({a.Text})", f => T3.Pti(a.Run(f))),
                        _ => Trit(a),
                    };
                case 3:
                    return _random.Next(2) == 0
                        ? new Expression($"((char){a.Text})", f => T3.Lo(a.Run(f)))
                        : new Expression($"((trit){a.Text})", f => T3.GetTrit(a.Run(f), 0));
                case 4:
                {
                    Expression yes = Value(depth - 1);
                    Expression no = Value(depth - 1);
                    return new Expression($"({a.Text} ? {yes.Text} : {no.Text})", f => a.Run(f) != 0 ? yes.Run(f) : no.Run(f));
                }
                case 5:
                {
                    Expression n = Value(depth - 1);
                    Expression z = Value(depth - 1);
                    Expression p = Value(depth - 1);
                    return new Expression($"({a.Text} ?? {n.Text} : {z.Text} : {p.Text})", f => a.Run(f) is int s && s < 0 ? n.Run(f) : s > 0 ? p.Run(f) : z.Run(f));
                }
                case 6 when _functions.Count > 0:
                    return Call(depth);
                case 7:
                case 8:
                    return Division(a, Value(depth - 1));
                case 9:
                    return Shift(a, depth);
                default:
                    return Binary(a, Value(depth - 1));
            }
        }

        private Expression Trit(Expression a)
        {
            if (_random.Next(2) == 0)
            {
                int index = _random.Next(18);
                return new Expression($"__trit({a.Text}, {index})", f => T3.GetTrit(a.Run(f), index));
            }
            Expression place = Leaf();
            return new Expression($"__trit({a.Text}, ({place.Text} @ 13) % 9 + 8)", f => T3.GetTrit(a.Run(f), (T3.Mask(place.Run(f), 13) % 9) + 8));
        }

        private Expression Call(int depth)
        {
            Function function = _functions[_random.Next(_functions.Count)];
            Expression[] arguments = new Expression[function.Parameters];
            for (int i = 0; i < arguments.Length; i++)
            {
                arguments[i] = Value(Math.Min(1, depth - 1));
            }
            return new Expression(
                $"{function.Name}({string.Join(", ", arguments.Select(item => item.Text))})",
                f =>
                {
                    Tick(f);
                    int[] values = new int[arguments.Length];
                    for (int i = 0; i < values.Length; i++)
                    {
                        values[i] = arguments[i].Run(f);
                    }
                    return function.Run(f.State, values);
                });
        }

        private Expression Division(Expression a, Expression b)
        {
            bool isDivision = _random.Next(2) == 0;
            string op = isDivision ? "/" : "%";
            if (_random.Next(4) != 0)
            {
                int divisor = _random.Next(3) == 0 ? T3.Pow3(_random.Next(1, 12)) : _random.Next(3) == 0 ? -_random.Next(1, 30) : _random.Next(1, 30);
                return new Expression($"({a.Text} {op} {(divisor < 0 ? $"({divisor})" : divisor)})", f => isDivision ? a.Run(f) / divisor : a.Run(f) % divisor);
            }
            return new Expression(
                $"({a.Text} {op} ({b.Text} ? {b.Text} : 7))",
                f =>
                {
                    int left = a.Run(f);
                    int right = b.Run(f);
                    right = right != 0 ? right : 7;
                    return isDivision ? left / right : left % right;
                });
        }

        private Expression Shift(Expression a, int depth)
        {
            bool left = _random.Next(2) == 0;
            string op = left ? "<<" : ">>";
            if (_random.Next(3) != 0)
            {
                int count = _random.Next(20);
                return new Expression($"({a.Text} {op} {count})", f => LongShift(a.Run(f), left ? count : -count));
            }
            Expression by = Value(depth - 1);
            // Not a written constant, so the count uses its low three trits only.
            if (int.TryParse(by.Text.Trim('(', ')'), out _) || !by.Text.Any(char.IsLetter))
            {
                return a;
            }
            by = new Expression($"(g[0] + {by.Text})", by.Run);
            return new Expression($"({a.Text} {op} {by.Text})", f =>
            {
                int value = a.Run(f);
                int count = by.Run(f);
                return left ? T3.Shl(value, count) : T3.Shr(value, count);
            });
        }

        private static int LongShift(int value, int count)
        {
            long result = value;
            for (; count > 0; count--)
            {
                result = T3.Wrap18(result * 3);
            }
            for (; count < 0; count++)
            {
                result = (long)Math.Round(result / 3.0, MidpointRounding.ToEven);
            }
            return (int)result;
        }

        private Expression Binary(Expression a, Expression b)
        {
            (string Op, Func<int, int, int> Run)[] operators =
            [
                ("+", (x, y) => T3.Wrap18((long)x + y)),
                ("+", (x, y) => T3.Wrap18((long)x + y)),
                ("-", (x, y) => T3.Wrap18((long)x - y)),
                ("-", (x, y) => T3.Wrap18((long)x - y)),
                ("*", (x, y) => T3.Wrap18((long)x * y)),
                ("*", (x, y) => T3.Wrap18((long)x * y)),
                ("&", T3.Min),
                ("|", T3.Max),
                ("^", T3.Sum),
                ("@", T3.Mask),
                ("<", (x, y) => x < y ? 1 : 0),
                ("<=", (x, y) => x <= y ? 1 : 0),
                (">", (x, y) => x > y ? 1 : 0),
                (">=", (x, y) => x >= y ? 1 : 0),
                ("==", (x, y) => x == y ? 1 : 0),
                ("!=", (x, y) => x != y ? 1 : 0),
                ("<=>", (x, y) => Math.Sign((long)x - y)),
                ("&&", (x, y) => x != 0 && y != 0 ? 1 : 0),
                ("||", (x, y) => x != 0 || y != 0 ? 1 : 0),
                ("__cons", T3.Consensus),
                ("__dot", T3.Dot),
                ("__mulh", (x, y) => (int)((((long)x * y) - T3.Wrap18((long)x * y)) / T3.WordMod)),
            ];
            (string op, Func<int, int, int> run) = operators[_random.Next(operators.Length)];
            string text = op.StartsWith('_') ? $"{op}({a.Text}, {b.Text})" : $"({a.Text} {op} {b.Text})";
            return new Expression(text, f =>
            {
                int left = a.Run(f);
                return run(left, b.Run(f));
            });
        }

        // ---- statements ----

        private static void Tick(Frame frame)
        {
            if (++frame.State.Steps > 20000)
            {
                throw new TimeoutException();
            }
        }

        private Statement Block(int count, int depth)
        {
            List<Statement> parts = [];
            // The declarations of the function give the locals their first values, so the model does it here.
            (int Index, int Value)[] starts = [.. _starts];
            _starts.Clear();
            for (int i = 0; i < count; i++)
            {
                parts.Add(One(depth));
            }
            string text = string.Concat(parts.Select(part => part.Text));
            return new Statement(text, f =>
            {
                foreach ((int index, int value) in starts)
                {
                    f.Locals[index] = value;
                }
                foreach (Statement part in parts)
                {
                    Exit exit = part.Run(f);
                    if (exit != Exit.Normal)
                    {
                        return exit;
                    }
                }
                return Exit.Normal;
            });
        }

        private Statement One(int depth)
        {
            int choice = _random.Next(depth > 0 ? 20 : 10);
            switch (choice)
            {
                case 10 or 11 or 12:
                    return If(depth);
                case 13 or 14:
                    return For(depth);
                case 15:
                    return While(depth);
                case 16:
                    return Branch(depth);
                case 17:
                    return Switch(depth);
                case 18 when !_pure:
                    return ArrayLoop();
                case 19 when _depth > 0:
                {
                    Expression condition = Value(1);
                    bool isBreak = _random.Next(2) == 0;
                    return new Statement(
                        $"if ({condition.Text}) {{ {(isBreak ? "break" : "continue")}; }}\n",
                        f => condition.Run(f) == 0 ? Exit.Normal : isBreak ? Exit.Break : Exit.Continue);
                }
                case 9 when _random.Next(4) == 0:
                {
                    Expression condition = Value(1);
                    Expression value = Value(2);
                    return new Statement($"if ({condition.Text}) {{ return {value.Text}; }}\n", f =>
                    {
                        if (condition.Run(f) == 0)
                        {
                            return Exit.Normal;
                        }
                        f.State.Result = value.Run(f);
                        return Exit.Return;
                    });
                }
                default:
                    return Assign();
            }
        }

        private Statement Assign()
        {
            Place target = _places[_random.Next(_places.Count)];
            Expression value = Value(3);
            switch (_random.Next(8))
            {
                case 0:
                    return new Statement($"{target.Text}++;\n", f => Set(target, f, T3.Wrap18((long)target.Read(f) + 1)));
                case 1:
                    return new Statement($"--{target.Text};\n", f => Set(target, f, T3.Wrap18((long)target.Read(f) - 1)));
                case 2:
                {
                    (string op, Func<int, int, int> run) = _random.Next(6) switch
                    {
                        0 => ("+", (Func<int, int, int>)((x, y) => T3.Wrap18((long)x + y))),
                        1 => ("-", (x, y) => T3.Wrap18((long)x - y)),
                        2 => ("*", (x, y) => T3.Wrap18((long)x * y)),
                        3 => ("^", T3.Sum),
                        4 => ("@", T3.Mask),
                        _ => ("|", T3.Max),
                    };
                    return new Statement($"{target.Text} {op}= {value.Text};\n", f =>
                    {
                        int right = value.Run(f);
                        return Set(target, f, run(target.Read(f), right));
                    });
                }
                case 3:
                {
                    Place second = _places[_random.Next(_places.Count)];
                    if (second.Text == target.Text)
                    {
                        break;
                    }
                    return new Statement($"{target.Text} = {second.Text} = {value.Text};\n", f =>
                    {
                        second.Write(f, value.Run(f));
                        return Set(target, f, second.Read(f));
                    });
                }
                case 4:
                {
                    Place second = _places[_random.Next(_places.Count)];
                    if (second.Text == target.Text)
                    {
                        break;
                    }
                    return new Statement($"{target.Text} = {second.Text}++ + 3;\n", f =>
                    {
                        int old = second.Read(f);
                        second.Write(f, T3.Wrap18((long)old + 1));
                        return Set(target, f, T3.Wrap18((long)old + 3));
                    });
                }
            }
            return new Statement($"{target.Text} = {value.Text};\n", f => Set(target, f, value.Run(f)));
        }

        private static Exit Set(Place place, Frame frame, int value)
        {
            Tick(frame);
            place.Write(frame, value);
            return Exit.Normal;
        }

        private Statement If(int depth)
        {
            Expression condition = Value(3);
            Statement yes = Block(_random.Next(1, 3), depth - 1);
            if (_random.Next(2) == 0)
            {
                return new Statement($"if ({condition.Text}) {{\n{yes.Text}}}\n", f => condition.Run(f) != 0 ? yes.Run(f) : Exit.Normal);
            }
            Statement no = Block(_random.Next(1, 3), depth - 1);
            return new Statement($"if ({condition.Text}) {{\n{yes.Text}}} else {{\n{no.Text}}}\n", f => condition.Run(f) != 0 ? yes.Run(f) : no.Run(f));
        }

        private static Exit AfterRound(Exit exit)
        {
            return exit == Exit.Continue ? Exit.Normal : exit;
        }

        private Statement For(int depth)
        {
            string counter = "i" + _loops++;
            int index = _localCount++;
            _declarations.Append($"int {counter};\n");
            int count = _random.Next(1, 6);
            bool down = _random.Next(3) == 0;
            bool readable = _random.Next(2) == 0;
            if (readable)
            {
                _places.Add(new Place(counter, Kind.Int, f => f.Locals[index], (_, _) => { }));
            }
            int marker = _places.Count - 1;
            _depth++;
            Statement body = BodyWithout(readable ? counter : null, depth);
            _depth--;
            if (readable)
            {
                _places.RemoveAt(marker);
            }
            int from = down ? count : 0;
            string head = down ? $"for ({counter} = {count}; {counter} > 0; {counter}--)" : $"for ({counter} = 0; {counter} < {count}; {counter}++)";
            return new Statement($"{head} {{\n{body.Text}}}\n", f =>
            {
                for (f.Locals[index] = from; down ? f.Locals[index] > 0 : f.Locals[index] < count; f.Locals[index] += down ? -1 : 1)
                {
                    Tick(f);
                    Exit exit = AfterRound(body.Run(f));
                    if (exit != Exit.Normal)
                    {
                        return exit == Exit.Break ? Exit.Normal : exit;
                    }
                }
                return Exit.Normal;
            });
        }

        /// <summary>A loop body that may read the counter but never assigns it.</summary>
        private Statement BodyWithout(string? counter, int depth)
        {
            while (true)
            {
                int places = _places.Count;
                Statement body = Block(_random.Next(1, 4), depth - 1);
                if (counter is null || !System.Text.RegularExpressions.Regex.IsMatch(body.Text, $@"\b{counter} (=|\S=) |\b{counter}\+\+|--{counter}\b"))
                {
                    return body;
                }
                _places.RemoveRange(places, _places.Count - places);
            }
        }

        private Statement While(int depth)
        {
            string counter = "i" + _loops++;
            int index = _localCount++;
            int count = _random.Next(1, 5);
            _declarations.Append($"int {counter};\n");
            Expression condition = Value(2);
            bool testLast = _random.Next(2) == 0;
            _depth++;
            Statement body = Block(_random.Next(1, 3), depth - 1);
            _depth--;
            string text = testLast
                ? $"{counter} = {count};\ndo {{\n{body.Text}}} while (--{counter} > 0 && {condition.Text});\n"
                : $"{counter} = {count};\nwhile ({counter}-- && {condition.Text}) {{\n{body.Text}}}\n";
            return new Statement(text, f =>
            {
                f.Locals[index] = count;
                bool Test()
                {
                    Tick(f);
                    return (testLast ? --f.Locals[index] > 0 : f.Locals[index]-- != 0) && condition.Run(f) != 0;
                }
                if (!testLast && !Test())
                {
                    return Exit.Normal;
                }
                do
                {
                    Exit exit = AfterRound(body.Run(f));
                    if (exit != Exit.Normal)
                    {
                        return exit == Exit.Break ? Exit.Normal : exit;
                    }
                }
                while (Test());
                return Exit.Normal;
            });
        }

        private Statement Branch(int depth)
        {
            Expression a = Value(2);
            Expression b = Value(1);
            bool compares = _random.Next(2) == 0;
            Statement n = Block(1, depth - 1);
            Statement z = Block(1, depth - 1);
            Statement p = Block(1, depth - 1);
            string selector = compares ? $"{a.Text} <=> {b.Text}" : a.Text;
            return new Statement($"branch ({selector}) {{ neg: {n.Text} zero: {z.Text} pos: {p.Text} }}\n", f =>
            {
                int left = a.Run(f);
                int sign = compares ? Math.Sign((long)left - b.Run(f)) : Math.Sign(left);
                return sign < 0 ? n.Run(f) : sign > 0 ? p.Run(f) : z.Run(f);
            });
        }

        private Statement Switch(int depth)
        {
            Expression selector = Value(2);
            int modulus = _random.Next(3, 12);
            int spread = _random.Next(3) == 0 ? 50 : 1;
            List<(int Value, Statement Body, bool Break)> cases = [];
            for (int i = -modulus + 1; i < modulus; i++)
            {
                if (_random.Next(3) != 0)
                {
                    cases.Add((i * spread, NoLoopControl(depth), _random.Next(3) != 0));
                }
            }
            Statement otherwise = NoLoopControl(depth);
            StringBuilder text = new($"switch (({selector.Text} % {modulus}) * {spread}) {{\n");
            foreach ((int value, Statement body, bool stops) in cases)
            {
                text.Append($"case {value}: {body.Text}{(stops ? "break;\n" : "")}");
            }
            text.Append($"default: {otherwise.Text}}}\n");
            return new Statement(text.ToString(), f =>
            {
                int value = selector.Run(f) % modulus * spread;
                int start = cases.FindIndex(item => item.Value == value);
                for (int i = start < 0 ? cases.Count : start; i < cases.Count; i++)
                {
                    Exit exit = cases[i].Body.Run(f);
                    if (exit != Exit.Normal)
                    {
                        return exit;
                    }
                    if (cases[i].Break)
                    {
                        return Exit.Normal;
                    }
                }
                return otherwise.Run(f);
            });
        }

        private Statement NoLoopControl(int depth)
        {
            int outer = _depth;
            _depth = 0;
            Statement result = Block(1, Math.Min(depth - 1, 1));
            _depth = outer;
            return result;
        }

        /// <summary>Walks an array with a pointer or an index.</summary>
        private Statement ArrayLoop()
        {
            string counter = "i" + _loops++;
            string pointer = "p" + _loops;
            int index = _localCount++;
            Expression value = Value(2);
            _declarations.Append($"int {counter}; int *{pointer};\n");
            switch (_random.Next(3))
            {
                case 0:
                    return new Statement($"for ({counter} = 0; {counter} < {ArraySize}; {counter}++) {{ ga[{counter}] += {counter} * 3; gs[{counter}] = ga[{counter}]; }}\n", f =>
                    {
                        Tick(f);
                        for (int i = 0; i < ArraySize; i++)
                        {
                            f.State.Array[i] = T3.Wrap18(f.State.Array[i] + (i * 3L));
                            f.State.Characters[i] = T3.Lo(f.State.Array[i]);
                        }
                        f.Locals[index] = ArraySize;
                        return Exit.Normal;
                    });
                case 1:
                    return new Statement($"{pointer} = ga; for ({counter} = {ArraySize}; {counter}; {counter}--) {{ *{pointer}++ = {counter}; }}\n", f =>
                    {
                        Tick(f);
                        for (int i = 0; i < ArraySize; i++)
                        {
                            f.State.Array[i] = ArraySize - i;
                        }
                        return Exit.Normal;
                    });
                default:
                    return new Statement($"{counter} = {value.Text}; {pointer} = &ga[{ArraySize}]; while ({pointer} > ga) {{ {counter} ^= *--{pointer}; }} g0 = {counter};\n", f =>
                    {
                        Tick(f);
                        int sum = value.Run(f);
                        for (int i = ArraySize - 1; i >= 0; i--)
                        {
                            sum = T3.Sum(sum, f.State.Array[i]);
                        }
                        f.State.Globals[0] = sum;
                        return Exit.Normal;
                    });
            }
        }
    }

    /// <summary>Returns what went wrong, or null.</summary>
    private static string? Check(int seed)
    {
        string text;
        string expected;
        try
        {
            (text, expected) = new Generator(seed).Program();
        }
        catch (TimeoutException)
        {
            return null;
        }
        foreach ((bool optimize, int inline, bool shared) in CProgram.Levels)
        {
            string actual;
            try
            {
                // On its own task, so that a compiler that never finishes is reported with its program.
                Task<string> run = Task.Run(() => CProgram.Run(CProgram.Prelude + text, optimize, limit: 3_000_000, inline: inline, shared: shared).Output);
                actual = run.Wait(TimeSpan.FromSeconds(10)) ? run.Result : "no end after 10 seconds";
            }
            catch (Exception error)
            {
                actual = (error.InnerException ?? error).ToString();
            }
            if (actual != expected)
            {
                return $"{text}\nseed {seed}, optimize={optimize}, inline={inline}, shared={shared}\nexpected: {expected}\nactual:   {actual}";
            }
        }
        return null;
    }

    /// <summary>Programs that once found a mistake in the compiler.</summary>
    [Theory]
    [InlineData(16453)]
    public void Programs_that_failed_before(int seed)
    {
        Assert.Null(Check(seed));
    }

    [Fact]
    public void Random_programs_match_the_model()
    {
        // TERNARYSIM_FUZZ="first,count" runs another range, for a longer hunt.
        string[] range = (Environment.GetEnvironmentVariable("TERNARYSIM_FUZZ") ?? "1,300").Split(',');
        System.Collections.Concurrent.ConcurrentBag<string> failures = [];
        Parallel.For(int.Parse(range[0]), int.Parse(range[0]) + int.Parse(range[1]), new ParallelOptions { MaxDegreeOfParallelism = 6 }, seed =>
        {
            if (Check(seed) is { } failure)
            {
                failures.Add(failure);
            }
        });
        // The shortest program is the easiest one to understand.
        Assert.True(failures.IsEmpty, $"{failures.Count} programs failed; the shortest:\n{failures.MinBy(item => item.Length)}");
    }
}
