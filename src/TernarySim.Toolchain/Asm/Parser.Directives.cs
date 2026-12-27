using System.Runtime.InteropServices;
using TernarySim.Core;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Asm;

internal sealed partial class Parser
{
    private static readonly string[] DirectiveNames =
    [
        ".text", ".data", ".bss", ".org", ".equ", ".tryte", ".word", ".float", ".tcd", ".asciz", ".pack", ".space", ".align", ".type", ".global",
        ".include", ".macro", ".endm", ".func", ".endfunc", ".line", ".note",
    ];

    private void ParseDirective()
    {
        Span<char> lower = stackalloc char[16];
        ReadOnlySpan<char> written = _lexer.Text;
        int length = written.Length <= lower.Length ? written.ToLowerInvariant(lower) : 0;
        _lexer.Advance();
        switch ((ReadOnlySpan<char>)lower[..length])
        {
            case ".text":
                SwitchSection(SectionKind.Text);
                break;
            case ".data":
                SwitchSection(SectionKind.Data);
                break;
            case ".bss":
                SwitchSection(SectionKind.Bss);
                break;
            case ".org":
                if (options.AbsoluteBase is null)
                {
                    throw new AsmException(".org only works in absolute builds (ROM, boot sector, kernel). The loader decides where a program goes.");
                }
                ParseSized(ItemKind.Org, "an address");
                break;
            case ".space":
                ParseSized(ItemKind.Space, "a number of trytes");
                break;
            case ".align":
                ParseSized(ItemKind.Align, "a number of trytes");
                break;
            case ".type":
                ParseType();
                break;
            case ".equ":
                ParseConstantDefinition();
                break;
            case ".tryte":
                if (ParseTrytes())
                {
                    Mean(DataKind.Char);
                }
                break;
            case ".word":
                ParseWords();
                Mean(DataKind.Word);
                break;
            case ".float":
                ParseFloats();
                Mean(DataKind.Float);
                break;
            case ".tcd":
                ParseCodedDecimals();
                Mean(DataKind.Tcd);
                break;
            case ".pack":
                Mean(ParsePacked());
                break;
            case ".asciz":
                ParseAsciz();
                Mean(DataKind.Char);
                break;
            case ".global":
                ParseGlobal();
                break;
            case ".include":
                ParseInclude();
                return;
            case ".macro":
                DefineMacro();
                return;
            case ".endm":
                throw new AsmException(".endm without a .macro before it.");
            case ".func":
                BeginBlock();
                break;
            case ".endfunc":
                if (_block < 0)
                {
                    throw new AsmException(".endfunc without a .func before it.");
                }
                EndBlock();
                break;
            case ".line":
                ParseLineMark();
                break;
            case ".note":
                ParseNote();
                break;
            default:
                throw new AsmException(UnknownDirective(written.ToString()));
        }
        ExpectEndOfLine();
    }

    private string UnknownDirective(string name)
    {
        string? near = Suggestions.Nearest(name, DirectiveNames);
        return near is null
            ? $"Unknown directive {name}. If it is a local label, put a colon after it."
            : $"Unknown directive {name}. Did you mean {near}?";
    }

    private void SwitchSection(SectionKind section)
    {
        ClosePart();
        _section = section;
        _blockPartStart = unit.Section(section).Count;
    }

    private void BeginBlock()
    {
        if (_block >= 0)
        {
            throw new AsmException($".func {unit.Blocks[_block].Name} is still open. Add .endfunc before this line.");
        }
        if (_lexer.Kind != TokenKind.Identifier)
        {
            throw new AsmException(".func needs a name: .func print");
        }
        unit.Blocks.Add(new FuncBlock(_lexer.Text.ToString(), Here()));
        _lexer.Advance();
        _block = unit.Blocks.Count - 1;
        _sectionBeforeBlock = _section;
        _blockPartStart = unit.Section(_section).Count;
    }

    private void EndBlock()
    {
        ClosePart();
        _block = -1;
        _section = _sectionBeforeBlock;
    }

    /// <summary>Notes which items of the current section belong to the open .func block.</summary>
    private void ClosePart()
    {
        int end = unit.Section(_section).Count;
        if (_block >= 0 && end > _blockPartStart)
        {
            unit.Blocks[_block].Parts.Add((_section, _blockPartStart, end));
        }
    }

    private void ParseSized(ItemKind kind, string what)
    {
        if (_lexer.Kind == TokenKind.EndOfLine)
        {
            throw new AsmException($"This directive needs {what}.");
        }
        ExprRange size = ParseExpression();
        if (_isReal)
        {
            throw new AsmException("This needs a whole number.");
        }
        AddItem(new Item { Kind = kind, First = size });
    }

    private void ParseConstantDefinition()
    {
        if (_lexer.Kind != TokenKind.Identifier)
        {
            throw new AsmException("Write a constant as .equ name, value");
        }
        int number = SymbolNumber(_lexer.Text);
        Symbol symbol = unit.Symbols[number];
        bool isNew = symbol.Kind == SymbolKind.Undefined;
        if (symbol.Kind == SymbolKind.Label)
        {
            throw new AsmException($"'{symbol.Name}' is already a label at {unit.Describe(symbol.Location)}.");
        }
        if (isNew)
        {
            // Defined before its value is read, so that a mistake in the value is reported once and not at every use.
            symbol.Kind = SymbolKind.Constant;
            symbol.Location = Here();
        }
        _lexer.Advance();
        if (!Accept(','))
        {
            throw new AsmException("Write a constant as .equ name, value");
        }
        ExprRange value = ParseExpression();
        if (isNew)
        {
            symbol.Expression = value;
            symbol.IsReal = _isReal;
        }
        else
        {
            unit.RepeatedConstants.Add((number, value, Here()));
        }
    }

    /// <summary>
    /// .type [repeat,] kind [, count] [, kind [, count]] ... says what stands at this place, for whoever looks at the memory. It changes
    /// nothing in the program, and wins over what the directives behind it would say.
    /// </summary>
    private void ParseType()
    {
        int repeat = 1;
        if (_lexer.Kind is not (TokenKind.Identifier or TokenKind.EndOfLine))
        {
            repeat = ParseCount();
            Accept(',');
        }
        List<TypeGroup> groups = [];
        long size = 0;
        bool goesOn;
        do
        {
            if (_lexer.Kind != TokenKind.Identifier || !DataKinds.TryParse(_lexer.Text, out DataKind kind))
            {
                string found = _lexer.Kind == TokenKind.Identifier ? $"There is no kind of data called {_lexer.Text}. " : "Name the kind of data. ";
                throw new AsmException($"{found}The kinds are {string.Join(", ", DataKinds.Names)}.");
            }
            _lexer.Advance();
            int count = 1;
            goesOn = Accept(',');
            if (goesOn && _lexer.Kind != TokenKind.Identifier)
            {
                count = ParseCount();
                goesOn = Accept(',');
            }
            groups.Add(new TypeGroup(kind, count));
            size += (long)repeat * count * kind.Size();
            if (size > Layout.SizeLimit)
            {
                throw new AsmException("This type is larger than all memory.");
            }
        }
        while (goesOn);
        AddItem(new Item { Kind = ItemKind.Type, Argument = unit.Types.Count });
        unit.Types.Add(new TypeRecord(0, repeat, groups));
    }

    private int ParseCount()
    {
        int count = ParseKnown("a kind of data or a number of values");
        if (_isReal || count is < 1 or > Layout.SizeLimit)
        {
            throw new AsmException($"The number of values goes from 1 to {Layout.SizeLimit}.");
        }
        return count;
    }

    /// <summary>Notes what the values mean that the present directive has stored.</summary>
    private void Mean(DataKind kind)
    {
        foreach (ref Item item in unit.Items(_section)[_statementItem..])
        {
            item.Data = kind;
        }
    }

    /// <summary>True when there was text among them.</summary>
    private bool ParseTrytes()
    {
        bool hasText = false;
        do
        {
            if (_lexer.Kind == TokenKind.String)
            {
                hasText = true;
                AddToPool(CollectionsMarshal.AsSpan(_lexer.StringTrytes));
                _lexer.Advance();
                continue;
            }
            ExprRange expression = ParseExpression();
            if (_isReal)
            {
                throw new AsmException("A number with a point takes a word. Use .float.");
            }
            if (TryKnown(expression, out int value))
            {
                if (value is < -T3.TryteMax or > T3.TryteMax)
                {
                    throw new AsmException($"{value} does not fit in a tryte (-{T3.TryteMax} to {T3.TryteMax}). Use .word for larger numbers.");
                }
                Forget(expression);
                AddToPool([(short)value]);
            }
            else
            {
                AddData(new Item { Kind = ItemKind.Tryte, First = expression });
            }
        }
        while (Accept(','));
        return hasText;
    }

    private void ParseWords()
    {
        do
        {
            if (_lexer.Kind == TokenKind.String)
            {
                throw new AsmException("Text goes into .tryte or .asciz, one tryte per character.");
            }
            ExprRange expression = ParseExpression();
            if (TryKnown(expression, out int value))
            {
                Forget(expression);
                AddToPool([(short)T3.Lo(value), (short)T3.Hi(value)]);
            }
            else
            {
                AddData(new Item { Kind = ItemKind.Word, First = expression });
            }
        }
        while (Accept(','));
    }

    /// <summary>Numbers of the type float of Tern C, one word each. A whole number is converted.</summary>
    private void ParseFloats()
    {
        do
        {
            int value = ParseKnown("a number such as 2.5");
            AddWord(_isReal ? value : TernaryFloat.FromInt(value));
        }
        while (Accept(','));
    }

    private void ParseCodedDecimals()
    {
        do
        {
            int value = ParseKnown("a whole number");
            if (_isReal)
            {
                throw new AsmException(".tcd stores whole numbers. For a price, store the cents.");
            }
            if (value is < -CodedDecimal.Max or > CodedDecimal.Max)
            {
                throw new AsmException($"A word holds six decimal digits, -{CodedDecimal.Max} to {CodedDecimal.Max}.");
            }
            AddWord(CodedDecimal.FromInt(value));
        }
        while (Accept(','));
    }

    /// <summary>
    /// .pack [repeat,] packing, "text", number, ... stores a text in one packing.
    /// .pack self, [repeat,] packing, "text", packing, "text" ... stores a text that names its packings itself.
    /// </summary>
    private DataKind ParsePacked()
    {
        _lexer.AllowsWide = true;
        bool isSelf = AcceptWord("self");
        bool isRepeat = AcceptWord("repeat");
        isSelf = isSelf || AcceptWord("self");
        List<PackedPart> parts = [];
        List<int> text = [];
        bool hasText = false;
        do
        {
            if (_lexer.Kind == TokenKind.Identifier && PackedText.TryParse(_lexer.Text.ToString(), out Packing packing))
            {
                if (parts.Count > 0 && !isSelf)
                {
                    throw new AsmException("Only a text that names its packings can change them. Write .pack self, and then the packings and texts.");
                }
                text = [];
                parts.Add(new PackedPart(packing, text));
                _lexer.Advance();
            }
            else if (parts.Count == 0)
            {
                string found = _lexer.Kind == TokenKind.Identifier ? $"There is no packing {_lexer.Text}. " : "";
                throw new AsmException($"{found}Write .pack, a packing and a text. The packings are {string.Join(", ", PackedText.Names)}.");
            }
            else if (_lexer.Kind == TokenKind.String)
            {
                hasText = true;
                text.AddRange(_lexer.StringPoints);
                _lexer.Advance();
            }
            else
            {
                hasText = true;
                text.Add(ParseKnown("a text or the number of a character"));
            }
        }
        while (Accept(','));
        if (!hasText)
        {
            throw new AsmException("Write a text after the packing: .pack ascii, \"hello\"");
        }
        try
        {
            AddToPool(isSelf ? PackedText.EncodeSelf(parts, isRepeat) : PackedText.Encode(parts[0].Text, parts[0].Packing, isRepeat));
        }
        catch (ArgumentException e)
        {
            throw new AsmException(e.Message);
        }
        return isSelf ? DataKind.Self : DataKinds.Of(parts[0].Packing);
    }

    /// <summary>Takes this word and the comma after it.</summary>
    private bool AcceptWord(string word)
    {
        if (_lexer.Kind != TokenKind.Identifier || !_lexer.Text.Equals(word, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        _lexer.Advance();
        if (!Accept(','))
        {
            throw new AsmException($"A comma was expected after {word}.");
        }
        return true;
    }

    /// <summary>A value that is needed now, because it is changed before it is stored.</summary>
    private int ParseKnown(string what)
    {
        if (_lexer.Kind is TokenKind.String or TokenKind.EndOfLine)
        {
            throw new AsmException($"Expected {what}, but found {_lexer.Describe()}.");
        }
        ExprRange expression = ParseExpression();
        if (!TryNow(expression, 0, out int value))
        {
            throw new AsmException($"The value must be known here: write {what}, not a name.");
        }
        Forget(expression);
        return value;
    }

    private void AddWord(int value)
    {
        AddToPool([(short)T3.Lo(value), (short)T3.Hi(value)]);
    }

    private void ParseAsciz()
    {
        if (_lexer.Kind != TokenKind.String)
        {
            throw new AsmException("Write the text between double quotes: .asciz \"hello\"");
        }
        _lexer.StringTrytes.Add(0);
        AddToPool(CollectionsMarshal.AsSpan(_lexer.StringTrytes));
        _lexer.Advance();
    }

    /// <summary>Adds known trytes, joined to the item before when it comes from the same line.</summary>
    private void AddToPool(ReadOnlySpan<short> trytes)
    {
        Span<Item> items = unit.Items(_section);
        int start = unit.Pool.Count;
        unit.Pool.AddRange(trytes);
        if (_location >= 0 && items.Length > 0)
        {
            ref Item last = ref items[^1];
            if (last.Kind == ItemKind.Pool && last.Location == _location && last.Second.Start + last.Second.Count == start)
            {
                last.Second = new ExprRange(last.Second.Start, last.Second.Count + trytes.Length);
                return;
            }
        }
        AddData(new Item { Kind = ItemKind.Pool, Second = new ExprRange(start, trytes.Length) });
    }

    private void AddData(Item item)
    {
        if (_section == SectionKind.Bss)
        {
            throw new AsmException("The .bss section holds no values, only .space. Put this in .data.");
        }
        AddItem(item);
    }

    private void ParseGlobal()
    {
        do
        {
            if (_lexer.Kind != TokenKind.Identifier)
            {
                throw new AsmException("Write the names after .global, separated by commas.");
            }
            _lexer.Advance();
        }
        while (Accept(','));
    }

    private void ParseLineMark()
    {
        if (_lexer.Kind != TokenKind.Number)
        {
            throw new AsmException("Write .line number \"file.c\"");
        }
        int line = _lexer.Number;
        _lexer.Advance();
        if (_lexer.Kind != TokenKind.String)
        {
            throw new AsmException("Write .line number \"file.c\"");
        }
        _lineOverride = (unit.FileNumber(StringValue()), line);
        _lexer.Advance();
    }

    /// <summary>.note "V count i p": a compiler tells the debugger something. It goes into the symbol file with the address of this place.</summary>
    private void ParseNote()
    {
        string text = _lexer.Kind == TokenKind.String ? StringValue() : "";
        if (text.Length == 0 || !NoteRecord.Kinds.Contains(text[0]) || (text.Length > 1 && text[1] != ' ') || text.AsSpan().ContainsAnyInRange('\0', '\x1f'))
        {
            throw new AsmException($"Write .note \"X text\" with one of the letters {NoteRecord.Kinds} for X. Compilers use it to tell the debugger about variables.");
        }
        _lexer.Advance();
        AddItem(new Item { Kind = ItemKind.Note, Argument = unit.Notes.Count });
        unit.Notes.Add(new NoteRecord(text[0], 0, text[1..].Trim()));
    }

    private void ParseInclude()
    {
        if (_lexer.Kind != TokenKind.String)
        {
            throw new AsmException("Write the file name between double quotes: .include \"file.asm\"");
        }
        string name = StringValue();
        _lexer.Advance();
        ExpectEndOfLine();
        if (_nesting >= NestingLimit)
        {
            throw new AsmException($"Includes are nested more than {NestingLimit} deep. Does {name} include itself?");
        }
        _includes++;
        if (_includes > Limits.Includes)
        {
            throw new AsmException($"More than {Limits.Includes:N0} files are included. Does {name} include itself?");
        }
        SourceText? source = options.Include?.Invoke(name, unit.Files[_file]);
        if (source is null)
        {
            IsIncomplete = true;
            throw new AsmException($"Cannot find the file \"{name}\".");
        }
        Spend(source.Text);
        (int File, int Line)? outerLine = _lineOverride;
        Location? outerUse = _macroUse;
        int outerNumber = _macroNumber;
        _lineOverride = null;
        _macroUse = null;
        _macroNumber = -1;
        ParseFile(source);
        _lineOverride = outerLine;
        _macroUse = outerUse;
        _macroNumber = outerNumber;
    }

    private string StringValue()
    {
        return string.Create(_lexer.StringTrytes.Count, _lexer.StringTrytes, static (span, trytes) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                span[i] = (char)trytes[i];
            }
        });
    }
}
