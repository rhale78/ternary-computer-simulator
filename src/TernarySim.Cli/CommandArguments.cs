namespace TernarySim.Cli;

/// <summary>The command line was wrong: show how it should look and exit with 2.</summary>
internal sealed class UsageException(string message) : Exception(message);

/// <summary>Splits arguments into flags, options with a value ("-o x" or "--out=x") and the rest.</summary>
internal sealed class CommandArguments
{
    private readonly HashSet<string> _flags = [];
    private readonly List<(string Name, string Value)> _values = [];
    private readonly List<string> _positionals = [];

    public IReadOnlyList<string> Positionals => _positionals;

    public static CommandArguments Parse(IReadOnlyList<string> arguments, string[] flags, string[] valued)
    {
        CommandArguments result = new();
        for (int i = 0; i < arguments.Count; i++)
        {
            string argument = arguments[i];
            if (argument == "--")
            {
                result._positionals.AddRange(arguments.Skip(i + 1));
                break;
            }
            if (argument.Length < 2 || argument[0] != '-')
            {
                result._positionals.Add(argument);
                continue;
            }
            int equals = argument.IndexOf('=');
            string name = equals < 0 ? argument : argument[..equals];
            if (valued.Contains(name))
            {
                if (equals < 0 && i + 1 >= arguments.Count)
                {
                    throw new UsageException($"{name} needs a value.");
                }
                result._values.Add((name, equals < 0 ? arguments[++i] : argument[(equals + 1)..]));
            }
            else if (flags.Contains(argument))
            {
                result._flags.Add(argument);
            }
            else
            {
                throw new UsageException($"Unknown option {argument}.");
            }
        }
        return result;
    }

    public CommandArguments Expect(int least, int most)
    {
        if (_positionals.Count < least)
        {
            throw new UsageException("Something is missing.");
        }
        if (_positionals.Count > most)
        {
            throw new UsageException($"Did not expect '{_positionals[most]}'.");
        }
        return this;
    }

    public bool Has(string flag)
    {
        return _flags.Contains(flag);
    }

    public string? Value(string name)
    {
        return Values(name).LastOrDefault();
    }

    /// <summary>All values of an option that may be repeated.</summary>
    public IReadOnlyList<string> Values(string name)
    {
        return _values.Where(pair => pair.Name == name).Select(pair => pair.Value).ToList();
    }

    public string? At(int index)
    {
        return index < _positionals.Count ? _positionals[index] : null;
    }
}
