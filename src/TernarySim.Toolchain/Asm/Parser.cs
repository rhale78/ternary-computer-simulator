using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Toolchain.Asm;

/// <summary>
/// Reads source lines into an <see cref="AssemblyUnit"/>: labels, constants and items per section. Sizes and
/// addresses are not known here. This file walks lines, files and macros; the other parts of the class handle
/// directives, instructions and expressions.
/// </summary>
internal sealed partial class Parser(AssemblyUnit unit, DiagnosticBag diagnostics, AssemblerOptions options)
{
    private const int NestingLimit = 32;

    private readonly Dictionary<string, Macro> _macros = new(StringComparer.OrdinalIgnoreCase);

    // The text being read. Includes and macros save these and put them back.
    private Lexer _lexer = new("");
    private int _file;
    private Location? _macroUse;
    private int _macroNumber = -1;
    private int _nesting;
    private int _macroUses;
    private int _textLeft = Limits.AssemblyText;
    private int _includes;

    /// <summary>Set by .line: the C source position that stands in for the assembly position.</summary>
    private (int File, int Line)? _lineOverride;

    /// <summary>Index of the location of the current line, or -1 until something asks for it.</summary>
    private int _location = -1;

    private SectionKind _section;
    private int _block = -1;
    private SectionKind _sectionBeforeBlock;
    private int _blockPartStart;

    /// <summary>Number of the first item of the current statement: where $ points.</summary>
    private int _statementItem;

    /// <summary>The last global label, which local labels belong to.</summary>
    private string _scope = "";
    private char[] _nameBuffer = new char[256];

    /// <summary>An include was not found, so missing symbols say nothing.</summary>
    public bool IsIncomplete { get; private set; }

    public void ParseAll(IReadOnlyList<SourceText> sources)
    {
        foreach (SourceText source in sources)
        {
            _section = SectionKind.Text;
            _lineOverride = null;
            // Not a name anybody can write, so local labels before the first global label stay in their file.
            _scope = $"#{unit.FileNumber(source.Path)}";
            try
            {
                Spend(source.Text);
                ParseFile(source);
            }
            catch (AsmException error)
            {
                diagnostics.Error(Here(), error.Message);
            }
        }
        foreach (SectionKind section in Enum.GetValues<SectionKind>())
        {
            unit.Section(section).Add(new Item { Kind = ItemKind.End, Block = -1 });
        }
    }

    /// <summary>Counts text before it is read, so that macros and includes cannot fill the memory.</summary>
    private void Spend(string text)
    {
        if (text.Length > _textLeft)
        {
            throw new AsmException($"The files and macros make more than {Limits.AssemblyText:N0} characters of assembly. Does a macro double what it is given?");
        }
        _textLeft -= text.Length;
    }

    private void ParseFile(SourceText source)
    {
        int outerFile = _file;
        int outerBlock = _block;
        _file = unit.FileNumber(source.Path);
        ParseText(source.Text);
        if (_block >= 0 && _block != outerBlock)
        {
            diagnostics.Error(unit.Blocks[_block].Location, $".func {unit.Blocks[_block].Name} is not closed. Add .endfunc after it.");
            EndBlock();
        }
        _file = outerFile;
    }

    private void ParseText(string text)
    {
        Lexer outer = _lexer;
        _lexer = new Lexer(text);
        _nesting++;
        while (_lexer.NextLine())
        {
            options.Stop.ThrowIfCancellationRequested();
            _location = -1;
            try
            {
                _lexer.Advance();
                if (_lexer.Kind != TokenKind.EndOfLine)
                {
                    ParseLine();
                }
            }
            catch (AsmException error)
            {
                diagnostics.Error(Here(), error.Message);
            }
        }
        _nesting--;
        _lexer = outer;
        _location = -1;
    }

    private void ParseLine()
    {
        if (_lexer.Kind == TokenKind.Identifier && _lexer.IsFollowedBy(':'))
        {
            DefineLabel(_lexer.Text);
            _lexer.Advance();
            _lexer.Advance();
        }
        if (_lexer.Kind == TokenKind.EndOfLine)
        {
            return;
        }
        if (_lexer.Kind != TokenKind.Identifier)
        {
            throw new AsmException($"A line starts with a label, an instruction or a directive, not with {_lexer.Describe()}.");
        }
        _statementItem = unit.Section(_section).Count;
        if (_lexer.Text[0] == '.')
        {
            ParseDirective();
        }
        else
        {
            ParseInstruction();
        }
    }

    private void ExpectEndOfLine()
    {
        if (_lexer.Kind != TokenKind.EndOfLine)
        {
            throw new AsmException($"Nothing more was expected here, but found {_lexer.Describe()}. A comment starts with ';'.");
        }
    }

    private bool Accept(char mark)
    {
        if (!_lexer.Is(mark))
        {
            return false;
        }
        _lexer.Advance();
        return true;
    }

    /// <summary>The location of the current line, for items and messages.</summary>
    private int Here()
    {
        if (_location >= 0)
        {
            return _location;
        }
        Location location;
        if (_macroUse is Location use)
        {
            // Inside a macro the user sees the line that used it.
            location = use with { Macro = _macroNumber, MacroLine = _lexer.Line };
        }
        else if (_lineOverride is (int File, int Line) source)
        {
            location = new Location(source.File, source.Line, _file, _lexer.Line, -1, 0);
        }
        else
        {
            location = new Location(_file, _lexer.Line, _file, 0, -1, 0);
        }
        _location = unit.Locations.Count;
        unit.Locations.Add(location);
        return _location;
    }

    private void AddItem(Item item)
    {
        item.Block = _block;
        item.Location = Here();
        unit.Section(_section).Add(item);
    }

    // ---- symbols

    private void DefineLabel(ReadOnlySpan<char> name)
    {
        bool isLocal = name[0] == '.';
        Symbol symbol = unit.Symbols[SymbolNumber(name)];
        if (!isLocal)
        {
            _scope = symbol.Name;
        }
        if (symbol.Kind != SymbolKind.Undefined)
        {
            throw new AsmException($"'{name}' is already defined at {unit.Describe(symbol.Location)}.{(isLocal ? "" : " A name that starts with a dot is local to the label before it.")}");
        }
        PlaceLabel(symbol);
    }

    private void PlaceLabel(Symbol symbol)
    {
        symbol.Kind = SymbolKind.Label;
        symbol.Location = Here();
        symbol.Section = _section;
        symbol.Item = unit.Section(_section).Count;
        symbol.Block = _block;
    }

    /// <summary>Looks a name up, putting the last global label before a local one.</summary>
    private int SymbolNumber(ReadOnlySpan<char> name)
    {
        if (name[0] != '.')
        {
            return unit.SymbolNumber(name, false);
        }
        int length = _scope.Length + name.Length;
        if (length > _nameBuffer.Length)
        {
            _nameBuffer = new char[length * 2];
        }
        _scope.CopyTo(_nameBuffer);
        name.CopyTo(_nameBuffer.AsSpan(_scope.Length));
        return unit.SymbolNumber(_nameBuffer.AsSpan(0, length), true);
    }

    // ---- macros

    private void DefineMacro()
    {
        int location = Here();
        if (_lexer.Kind != TokenKind.Identifier)
        {
            throw new AsmException("A macro needs a name: .macro NAME a, b");
        }
        string name = _lexer.Text.ToString();
        List<string> parameters = Macro.SplitArguments(_lexer.RestOfLine());
        List<string> body = [];
        bool closed = false;
        while (!closed && _lexer.NextLine())
        {
            string line = _lexer.RestOfLine();
            ReadOnlySpan<char> trimmed = line.AsSpan().TrimStart();
            if (StartsWithWord(trimmed, ".endm"))
            {
                closed = true;
            }
            else if (StartsWithWord(trimmed, ".macro"))
            {
                throw new AsmException($"Macros cannot be defined inside each other, and {name} is still open. Add .endm before this line.");
            }
            else
            {
                body.Add(line);
            }
        }
        _location = location;
        if (!closed)
        {
            throw new AsmException($"Macro {name} is not closed. Add .endm after it.");
        }
        foreach (string parameter in parameters)
        {
            if (parameter.Length == 0 || !Lexer.IsNameStart(parameter[0]) || !parameter.All(c => Lexer.IsNamePart(c) && c != '.'))
            {
                throw new AsmException($"'{parameter}' is not a good name for a macro argument. Use letters, digits and _.");
            }
        }
        if (Mnemonics.Find(name) is not null)
        {
            throw new AsmException($"{name} is already an instruction, so it cannot be a macro.");
        }
        Macro macro = new(name, unit.MacroNames.Count, parameters, body);
        if (_macros.TryGetValue(name, out Macro? existing))
        {
            if (!existing.SameAs(macro))
            {
                throw new AsmException($"Macro {name} is already defined with a different body.");
            }
            return;
        }
        unit.MacroNames.Add(name);
        _macros.Add(name, macro);
    }

    private static bool StartsWithWord(ReadOnlySpan<char> text, string word)
    {
        return text.StartsWith(word, StringComparison.OrdinalIgnoreCase) && (text.Length == word.Length || !Lexer.IsNamePart(text[word.Length]));
    }

    private void UseMacro(Macro macro)
    {
        List<string> arguments = Macro.SplitArguments(_lexer.RestOfLine());
        if (arguments.Count != macro.Parameters.Count)
        {
            string expected = macro.Parameters.Count == 0 ? "no arguments" : $"{macro.Parameters.Count}: {string.Join(", ", macro.Parameters)}";
            throw new AsmException($"Macro {macro.Name} takes {expected}, but got {arguments.Count}.");
        }
        if (_nesting >= NestingLimit)
        {
            throw new AsmException($"Macros or includes are nested more than {NestingLimit} deep. Does {macro.Name} use itself?");
        }
        _macroUses++;
        string text = macro.Expand(arguments, _macroUses, _textLeft);
        Spend(text);
        Location? outerUse = _macroUse;
        int outerNumber = _macroNumber;
        _macroUse ??= unit.Locations[Here()];
        _macroNumber = macro.Number;
        ParseText(text);
        _macroUse = outerUse;
        _macroNumber = outerNumber;
    }
}
