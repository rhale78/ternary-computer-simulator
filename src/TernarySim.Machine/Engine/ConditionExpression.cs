using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>Something in the program that has a type, for expressions such as p->next or v[i]. Every method may throw a FormatException that says why not.</summary>
public interface ITypedPlace
{
    ITypedPlace Member(string name);

    ITypedPlace Element(int index);

    /// <summary>What a pointer points to.</summary>
    ITypedPlace Target();

    /// <summary>Its value as a word.</summary>
    int Read();
}

/// <summary>
/// The condition text of a breakpoint, such as <c>A &gt; 5 &amp;&amp; [counter] == 3</c>.
/// Operands: registers (SP FP Y X A B C D E PC), special registers (FLAGS EPC EFL IVEC CFG CAUSE CYC SCR0 SCR1),
/// flags (S, CARRY, I), numbers in every literal form, 'x', symbols, <c>[address]</c> for a word and
/// <c>tryte[address]</c> for a tryte. Operators as in C, from || down to unary - and !.
/// </summary>
public sealed class ConditionExpression
{
    // Both parsing and evaluating recurse. Without limits, a long enough text would end the process.
    private const int MaxLength = 1000;
    private const int MaxDepth = 50;

    private static readonly string[][] Levels =
    [
        ["||"],
        ["&&"],
        ["==", "!="],
        ["<=", ">=", "<", ">"],
        ["+", "-"],
        ["*", "/", "%"],
    ];

    private static readonly string[] Operators = ["||", "&&", "->", "==", "!=", "<=", ">=", "<", ">", "+", "-", "*", "/", "%", "!", "(", ")", "[", "]"];

    private readonly Func<Computer, long> _evaluate;

    private ConditionExpression(string text, Func<Computer, long> evaluate, ITypedPlace? place = null)
    {
        Text = text;
        _evaluate = evaluate;
        Place = place;
    }

    /// <summary>Set when the text names one typed place and not a sum.</summary>
    public ITypedPlace? Place { get; }

    public string Text { get; }

    /// <param name="text">The condition.</param>
    /// <param name="symbols">Turns a name from the program into its address or value.</param>
    /// <exception cref="FormatException">The text is not a valid condition. The message says where.</exception>
    public static ConditionExpression Parse(string text, Func<string, int?>? symbols = null)
    {
        if (text.Length > MaxLength)
        {
            throw new FormatException($"A condition has at most {MaxLength} characters.");
        }
        Parser parser = new(Split(text), symbols);
        return new ConditionExpression(text, parser.ParseAll());
    }

    /// <summary>
    /// For a look at the program where it stands now: names mean variables with their types, and p->x, s.x, v[i] and *p work. The result is
    /// only good for this moment.
    /// </summary>
    /// <param name="text">The expression.</param>
    /// <param name="symbols">The address of a name, for use inside of [ ].</param>
    /// <param name="places">Finds a variable. When the second argument is true, only local variables count: the name is a register too, or stands in [ ].</param>
    /// <param name="now">For the indexes.</param>
    public static ConditionExpression ParseTyped(string text, Func<string, int?> symbols, Func<string, bool, ITypedPlace?> places, Computer now)
    {
        if (text.Length > MaxLength)
        {
            throw new FormatException($"An expression has at most {MaxLength} characters.");
        }
        Parser parser = new(Split(text), symbols, places, now);
        Func<Computer, long> evaluate = parser.ParseAll();
        return new ConditionExpression(text, evaluate, parser.Whole);
    }

    public int Evaluate(Computer computer)
    {
        return T3.Wrap18(_evaluate(computer));
    }

    public bool Holds(Computer computer)
    {
        return _evaluate(computer) != 0;
    }

    private static List<string> Split(string text)
    {
        List<string> tokens = [];
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            if (c == '\'')
            {
                if (i + 2 >= text.Length || text[i + 2] != '\'')
                {
                    throw new FormatException($"A character constant such as 'x' is expected at position {i + 1}.");
                }
                tokens.Add(text.Substring(i, 3));
                i += 3;
                continue;
            }
            if (char.IsLetterOrDigit(c) || c is '_' or '.' or '$')
            {
                int start = i;
                // 0t+-0 spells the digits as signs, but 0t1-1 is a subtraction.
                bool signDigits = c == '0' && i + 2 < text.Length && text[i + 1] is 't' or 'T' && text[i + 2] is '+' or '-';
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '.' or '$' || (signDigits && text[i] is '+' or '-')))
                {
                    i++;
                }
                tokens.Add(text[start..i]);
                continue;
            }
            string? match = Array.Find(Operators, (string candidate) => string.CompareOrdinal(text, i, candidate, 0, candidate.Length) == 0);
            if (match is null)
            {
                throw new FormatException($"Unexpected character '{c}' at position {i + 1}.");
            }
            tokens.Add(match);
            i += match.Length;
        }
        return tokens;
    }

    private sealed class Parser(List<string> tokens, Func<string, int?>? symbols, Func<string, bool, ITypedPlace?>? places = null, Computer? now = null)
    {
        private int _next;
        private int _depth;

        /// <summary>Inside of [ ], where a name is an address.</summary>
        private bool _isAddress;

        /// <summary>The place that is the whole text.</summary>
        public ITypedPlace? Whole { get; private set; }

        private string? Current => _next < tokens.Count ? tokens[_next] : null;

        public Func<Computer, long> ParseAll()
        {
            Func<Computer, long> result = Binary(0);
            if (Current is not null)
            {
                throw new FormatException($"'{Current}' was not expected here.");
            }
            return result;
        }

        private Func<Computer, long> Binary(int level)
        {
            if (level == Levels.Length)
            {
                return Unary();
            }
            Func<Computer, long> left = Binary(level + 1);
            while (Current is not null && Array.IndexOf(Levels[level], Current) >= 0)
            {
                string op = tokens[_next++];
                left = Combine(op, left, Binary(level + 1));
            }
            return left;
        }

        private static Func<Computer, long> Combine(string op, Func<Computer, long> a, Func<Computer, long> b)
        {
            return op switch
            {
                "||" => (Computer m) => a(m) != 0 || b(m) != 0 ? 1 : 0,
                "&&" => (Computer m) => a(m) != 0 && b(m) != 0 ? 1 : 0,
                "==" => (Computer m) => a(m) == b(m) ? 1 : 0,
                "!=" => (Computer m) => a(m) != b(m) ? 1 : 0,
                "<=" => (Computer m) => a(m) <= b(m) ? 1 : 0,
                ">=" => (Computer m) => a(m) >= b(m) ? 1 : 0,
                "<" => (Computer m) => a(m) < b(m) ? 1 : 0,
                ">" => (Computer m) => a(m) > b(m) ? 1 : 0,
                "+" => (Computer m) => T3.Wrap18(a(m) + b(m)),
                "-" => (Computer m) => T3.Wrap18(a(m) - b(m)),
                "*" => (Computer m) => T3.Wrap18(a(m) * b(m)),
                "/" => (Computer m) => b(m) is long divisor and not 0 ? a(m) / divisor : 0,
                _ => (Computer m) => b(m) is long divisor and not 0 ? a(m) % divisor : 0,
            };
        }

        private Func<Computer, long> Unary()
        {
            if (++_depth > MaxDepth)
            {
                throw new FormatException("The condition is nested too deeply.");
            }
            Func<Computer, long> result = UnaryInside();
            _depth--;
            return result;
        }

        private Func<Computer, long> UnaryInside()
        {
            int start = _next;
            if (places is not null && Place() is { } place)
            {
                Whole = start == 0 && _next == tokens.Count ? place : null;
                return (Computer _) => place.Read();
            }
            if (Current == "-")
            {
                _next++;
                Func<Computer, long> operand = Unary();
                return (Computer m) => -operand(m);
            }
            if (Current == "!")
            {
                _next++;
                Func<Computer, long> operand = Unary();
                return (Computer m) => operand(m) == 0 ? 1 : 0;
            }
            return Primary();
        }

        /// <summary>A variable with whatever follows it, or null if something else stands here.</summary>
        private ITypedPlace? Place()
        {
            int start = _next;
            int stars = 0;
            while (Current == "*")
            {
                stars++;
                _next++;
            }
            string name = Current ?? "";
            ITypedPlace? place = null;
            if (name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_'))
            {
                _next++;
                bool onlyLocal = _isAddress || IsRegister(name);
                place = Current == "[" && name.Equals("tryte", StringComparison.OrdinalIgnoreCase) ? null : places!(name, onlyLocal);
                if (place is null && name.IndexOf('.') is > 0 and int dot && places!(name[..dot], onlyLocal) is { } whole)
                {
                    place = Members(whole, name[(dot + 1)..]);
                }
            }
            if (place is null)
            {
                if (stars > 0)
                {
                    throw new FormatException("Behind * the name of a pointer is expected.");
                }
                _next = start;
                return null;
            }
            while (Current is not null)
            {
                if (Current == "[")
                {
                    _next++;
                    bool outer = _isAddress;
                    _isAddress = false;
                    Func<Computer, long> index = Binary(0);
                    _isAddress = outer;
                    Expect("]");
                    place = place.Element(T3.Wrap18(index(now!)));
                }
                else if (Current == "->")
                {
                    _next++;
                    string member = Current ?? throw new FormatException("Behind -> the name of a member is missing.");
                    _next++;
                    place = Members(place.Target(), member);
                }
                else if (Current.Length > 1 && Current[0] == '.')
                {
                    place = Members(place, tokens[_next++][1..]);
                }
                else
                {
                    break;
                }
            }
            for (; stars > 0; stars--)
            {
                place = place.Target();
            }
            return place;
        }

        private static ITypedPlace Members(ITypedPlace place, string path)
        {
            foreach (string name in path.Split('.'))
            {
                place = place.Member(name);
            }
            return place;
        }

        private static bool IsRegister(string name)
        {
            string upper = name.ToUpperInvariant();
            return (Enum.TryParse(upper, out Reg register) && Enum.IsDefined(register) && register.ToString() == upper)
                || upper is "PC" or "FLAGS" or "S" or "CARRY" or "I" or "EPC" or "EFL" or "IVEC" or "CFG" or "CAUSE" or "CYC" or "SCR0" or "SCR1";
        }

        private Func<Computer, long> Primary()
        {
            string token = Current ?? throw new FormatException("The condition ends too early.");
            _next++;
            if (token == "(")
            {
                Func<Computer, long> inner = Binary(0);
                Expect(")");
                return inner;
            }
            if (token == "[")
            {
                Func<Computer, long> address = Address();
                return (Computer m) => m.Memory.ReadWord(T3.Wrap18(address(m)));
            }
            if (token.Equals("tryte", StringComparison.OrdinalIgnoreCase) && Current == "[")
            {
                _next++;
                Func<Computer, long> address = Address();
                return (Computer m) => m.Memory.ReadTryte(T3.Wrap18(address(m)));
            }
            if (token[0] == '\'')
            {
                long character = token[1];
                return (Computer _) => character;
            }
            if (char.IsDigit(token[0]))
            {
                if (!T3.TryParse(token, out int number))
                {
                    throw new FormatException($"'{token}' is not a number that fits a word.");
                }
                return (Computer _) => number;
            }
            return Named(token);
        }

        private Func<Computer, long> Address()
        {
            bool outer = _isAddress;
            _isAddress = true;
            Func<Computer, long> address = Binary(0);
            _isAddress = outer;
            Expect("]");
            return address;
        }

        private Func<Computer, long> Named(string name)
        {
            string upper = name.ToUpperInvariant();
            if (Enum.TryParse(upper, out Reg register) && Enum.IsDefined(register) && register.ToString() == upper)
            {
                int index = (int)register + 4;
                return (Computer m) => m.Cpu.Registers[index];
            }
            switch (upper)
            {
                case "PC": return (Computer m) => m.Cpu.Pc;
                case "FLAGS": return (Computer m) => m.Cpu.Flags;
                case "S": return (Computer m) => m.Cpu.S;
                case "CARRY": return (Computer m) => m.Cpu.C;
                case "I": return (Computer m) => m.Cpu.I;
                case "EPC": return (Computer m) => m.Cpu.Epc;
                case "EFL": return (Computer m) => m.Cpu.Efl;
                case "IVEC": return (Computer m) => m.Cpu.Ivec;
                case "CFG": return (Computer m) => m.Cpu.Cfg;
                case "CAUSE": return (Computer m) => m.Cpu.Cause;
                case "CYC": return (Computer m) => T3.Wrap18(m.Cpu.Cycles);
                case "SCR0": return (Computer m) => m.Cpu.Scratch0;
                case "SCR1": return (Computer m) => m.Cpu.Scratch1;
            }
            int? value = symbols?.Invoke(name);
            if (value is null)
            {
                throw new FormatException($"Unknown name '{name}'.");
            }
            int constant = value.Value;
            return (Computer _) => constant;
        }

        private void Expect(string token)
        {
            if (Current != token)
            {
                throw new FormatException(Current is null ? $"'{token}' is missing at the end." : $"'{token}' expected, not '{Current}'.");
            }
            _next++;
        }
    }
}
