using System.Globalization;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>Whole programs with the output worked out by hand: Programs.txt for good ones, Mistakes.txt for errors.</summary>
public sealed class ProgramTests
{
    private static readonly Lazy<Dictionary<string, (string Actual, string Expected)>> Good = new(() => RunFile("Programs.txt"));
    private static readonly Lazy<Dictionary<string, (string Actual, string Expected)>> Bad = new(() => RunFile("Mistakes.txt"));

    public static TheoryData<string> GoodNames => Names("Programs.txt");

    public static TheoryData<string> BadNames => Names("Mistakes.txt");

    [Theory]
    [MemberData(nameof(GoodNames))]
    public void A_program_prints_what_it_should(string name)
    {
        (string actual, string expected) = Good.Value[name];
        Assert.Equal(expected + "\nexit 0", actual);
    }

    [Theory]
    [MemberData(nameof(BadNames))]
    public void A_mistake_is_explained_with_its_line(string name)
    {
        (string actual, string expected) = Bad.Value[name];
        Assert.Equal(expected + "\nexit 1", actual);
    }

    /// <summary>
    /// Programs with words left out, doubled, exchanged or cut off. Whatever comes of them, BASIC has to end by itself
    /// with 0 or 1 and not with a crash.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Damaged_programs_do_not_crash_the_translator(int seed)
    {
        Random random = new(int.Parse(Environment.GetEnvironmentVariable("BASIC_SEED") ?? "0", CultureInfo.InvariantCulture) + seed);
        string[] sources = [.. Sections("Programs.txt").Where(s => !s.Name.EndsWith(".in", StringComparison.Ordinal)).Select(s => s.Program)];
        string[] words = [.. sources.SelectMany(s => s.Split(' ', '\n')).Where(w => w.Length > 0).Distinct()];
        List<(string, string)> programs = [];
        for (int i = 0; i < 150; i++)
        {
            List<string> parts = [.. System.Text.RegularExpressions.Regex.Split(sources[random.Next(sources.Length)], @"(\W)")];
            for (int change = random.Next(1, 5); change > 0; change--)
            {
                int at = random.Next(parts.Count);
                switch (random.Next(5))
                {
                    case 0: parts.RemoveAt(at); break;
                    case 1: parts.Insert(at, parts[at]); break;
                    case 2: parts[at] = words[random.Next(words.Length)]; break;
                    case 3: (parts[at], parts[^1]) = (parts[^1], parts[at]); break;
                    default: parts.RemoveRange(at, Math.Min(random.Next(20), parts.Count - at)); break;
                }
            }
            programs.Add(($"D{i}", string.Concat(parts)));
        }
        Dictionary<string, string> outputs = BasicSystem.RunAll(programs, options: "/C ");
        Assert.All(programs, p => Assert.True(Clean(outputs[p.Item1]).EndsWith("exit 0", StringComparison.Ordinal) || Clean(outputs[p.Item1]).EndsWith("exit 1", StringComparison.Ordinal), p.Item2 + "\n" + outputs[p.Item1]));
        Assert.Contains(outputs.Values, o => o.StartsWith("exit 0", StringComparison.Ordinal));
        Assert.Contains(outputs.Values, o => o.Contains("): error: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Real_numbers_agree_with_doubles_to_eight_digits()
    {
        double[] numbers = [0.001, 0.37, 1, 1.5, 2.718, 10, 33.3, 123.456, -0.25, -7, -98.6, 5000.125];
        List<(string Code, double Value)> cases = [];
        foreach (double x in numbers)
        {
            string a = Text(x);
            cases.Add(($"SIN({a})", Math.Sin(x)));
            cases.Add(($"COS({a})", Math.Cos(x)));
            cases.Add(($"TAN({a})", Math.Tan(x)));
            cases.Add(($"ATN({a})", Math.Atan(x)));
            cases.Add(($"EXP({a} / 10)", Math.Exp(x / 10)));
            cases.Add(($"LOG(ABS({a}))", Math.Log(Math.Abs(x))));
            cases.Add(($"SQR(ABS({a}))", Math.Sqrt(Math.Abs(x))));
            cases.Add(($"ABS({a}) ^ 2.5", Math.Pow(Math.Abs(x), 2.5)));
            cases.Add(($"({a}) ^ 3", x * x * x));
            cases.Add(($"INT({a})", Math.Floor(x)));
            cases.Add(($"FIX({a})", Math.Truncate(x)));
            foreach (double y in numbers)
            {
                string b = Text(y);
                cases.Add(($"{a} + {b}", x + y));
                cases.Add(($"{a} - ({b})", x - y));
                cases.Add(($"{a} * {b}", x * y));
                cases.Add(($"{a} / ({b})", x / y));
            }
        }
        string program = string.Concat(cases.Select(c => $"PRINT {c.Code}\n"));
        string[] lines = BasicSystem.RunAll([("REALS", program)])["REALS"].Split('\n');
        for (int i = 0; i < cases.Count; i++)
        {
            double actual = double.Parse(lines[i], CultureInfo.InvariantCulture);
            double allowed = Math.Max(1e-8 * Math.Abs(cases[i].Value), 1e-12);
            Assert.True(Math.Abs(actual - cases[i].Value) <= allowed, $"{cases[i].Code} is {cases[i].Value}, not {actual}");
        }
    }

    private static string Text(double number)
    {
        return number.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static List<(string Name, string Program, string Expected)> Sections(string file)
    {
        List<(string, string, string)> sections = [];
        string text = File.ReadAllText(Path.Combine(BasicSystem.TestFolder, file)).Replace("\r\n", "\n");
        foreach (string section in text.Split("### ", StringSplitOptions.RemoveEmptyEntries))
        {
            int end = section.IndexOf('\n');
            string name = section[..end];
            string[] parts = section[(end + 1)..].Split("---\n");
            sections.Add((name, parts[0], parts.Length > 1 ? Clean(parts[1]) : string.Empty));
        }
        return sections;
    }

    internal static TheoryData<string> Names(string file)
    {
        TheoryData<string> names = [];
        foreach ((string name, _, _) in Sections(file))
        {
            if (!name.EndsWith(".in", StringComparison.Ordinal))
            {
                names.Add(name);
            }
        }
        return names;
    }

    internal static Dictionary<string, (string Actual, string Expected)> RunFile(string file)
    {
        List<(string Name, string Program, string Expected)> sections = Sections(file);

        // The expected output stands behind the input when a program has one. File names on the disk are short.
        Dictionary<string, string> expected = [];
        Dictionary<string, string> alias = [];
        List<(string, string)> programs = [];
        foreach ((string name, string program, string output) in sections)
        {
            string plain = name.EndsWith(".in", StringComparison.Ordinal) ? name[..^3] : name;
            alias.TryAdd(plain, $"P{alias.Count}");
            programs.Add((alias[plain] + name[plain.Length..], program));
            expected[plain] = output;
        }
        Dictionary<string, string> outputs = BasicSystem.RunAll(programs);
        return expected.ToDictionary(pair => pair.Key, pair => (Clean(outputs[alias[pair.Key]]), pair.Value));
    }

    /// <summary>Spaces at the ends of lines do not matter, except that numbers have one.</summary>
    private static string Clean(string text)
    {
        return string.Join('\n', text.Split('\n').Select(line => line.TrimEnd())).TrimEnd('\n');
    }
}
