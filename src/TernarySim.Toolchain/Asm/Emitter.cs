using System.Runtime.InteropServices;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Asm;

/// <summary>Writes the placed items as trytes, and collects relocations, line records and symbols on the way.</summary>
internal sealed class Emitter(AssemblyUnit unit, DiagnosticBag diagnostics, Evaluator evaluator, Layout layout, int baseAddress, IReadOnlyList<LibraryReference> libraries)
{
    private const int FirstVector = 1;
    private const int LastVector = 40;

    private readonly short[] _image = new short[layout.DataEnd - baseAddress];
    private readonly List<int> _relocations = [];
    private readonly List<int> _sharedAddresses = [];
    private readonly List<int> _ownAddresses = [];
    private readonly (List<int> Calls, List<int> Addresses, List<int> Variables)[] _imports = [.. libraries.Select(_ => (new List<int>(), new List<int>(), new List<int>()))];

    public ExecutableFile Emit(int entryOffset, int stackSize, bool isTrusted, bool hasWindows, bool isChecked)
    {
        foreach (SectionKind section in (ReadOnlySpan<SectionKind>)[SectionKind.Text, SectionKind.Data])
        {
            foreach (ref Item item in unit.Items(section))
            {
                try
                {
                    Write(item);
                }
                catch (AsmException error)
                {
                    diagnostics.Error(item.Location, error.Message);
                }
            }
        }
        return new ExecutableFile
        {
            Image = _image,
            EntryOffset = entryOffset,
            TextSize = layout.TextEnd - baseAddress,
            BssSize = layout.BssEnd - layout.DataEnd,
            StackSize = stackSize,
            IsTrusted = isTrusted,
            HasWindows = hasWindows,
            IsChecked = isChecked,
            Relocations = [.. _relocations],
            SharedAddresses = [.. _sharedAddresses],
            OwnAddresses = [.. _ownAddresses],
            Libraries = [.. Uses()],
        };
    }

    public SymbolFile DescribeSymbols()
    {
        List<string> files = [];
        Dictionary<int, int> fileNumbers = [];
        List<LineRecord> lines = [];
        (int File, int Line) last = (-1, 0);
        foreach (Item item in unit.Items(SectionKind.Text))
        {
            if (item.Size == 0 || item.Kind is ItemKind.Dropped or ItemKind.End)
            {
                continue;
            }
            Location location = unit.Locations[item.Location];
            if (last == (location.File, location.Line))
            {
                continue;
            }
            last = (location.File, location.Line);
            if (!fileNumbers.TryGetValue(location.File, out int file))
            {
                file = files.Count;
                files.Add(unit.Files[location.File]);
                fileNumbers.Add(location.File, file);
            }
            lines.Add(new LineRecord(item.Address - baseAddress, file, location.Line));
        }
        if (lines.Count > 0)
        {
            lines.Add(new LineRecord(layout.TextEnd - baseAddress, -1, 0));
        }
        List<SymbolRecord> symbols = [];
        foreach (Symbol symbol in unit.Symbols)
        {
            if (symbol is { Kind: SymbolKind.Label, IsLocal: false } && (symbol.Block < 0 || unit.Blocks[symbol.Block].Kept))
            {
                symbols.Add(new SymbolRecord(unit.Items(symbol.Section)[symbol.Item].Address - baseAddress, symbol.Name));
            }
        }
        return new SymbolFile(files, lines, symbols, DescribeTypes(), CollectNotes());
    }

    private List<NoteRecord> CollectNotes()
    {
        List<NoteRecord> notes = [];
        if (unit.Notes.Count == 0)
        {
            return notes;
        }
        foreach (SectionKind section in Enum.GetValues<SectionKind>())
        {
            foreach (Item item in unit.Items(section))
            {
                if (item.Kind == ItemKind.Note)
                {
                    notes.Add(unit.Notes[item.Argument] with { Offset = item.Address - baseAddress });
                }
            }
        }
        return notes;
    }

    /// <summary>What .type says, and where it says nothing, what the data directives say. Values of one kind in a row are one record.</summary>
    private List<TypeRecord> DescribeTypes()
    {
        List<TypeRecord> types = [];
        int told = int.MinValue;
        foreach (SectionKind section in Enum.GetValues<SectionKind>())
        {
            // The values that the next one may belong to.
            (DataKind Kind, int First, int End, int Block) run = default;
            void Close()
            {
                if (run.End > run.First)
                {
                    types.Add(new TypeRecord(run.First - baseAddress, 1, [new TypeGroup(run.Kind, (run.End - run.First) / run.Kind.Size())]));
                }
                run = default;
            }
            foreach (Item item in unit.Items(section))
            {
                if (item.Kind == ItemKind.Type)
                {
                    Close();
                    TypeRecord type = unit.Types[item.Argument] with { Offset = item.Address - baseAddress };
                    types.Add(type);
                    told = item.Address + type.Size;
                }
                else if (item.Data == DataKind.Tryte || item.Kind == ItemKind.Dropped || item.Address < told)
                {
                    Close();
                }
                else if (item.Data == run.Kind && item.Address == run.End && item.Block == run.Block)
                {
                    run.End += item.Size;
                }
                else
                {
                    Close();
                    run = (item.Data, item.Address, item.Address + item.Size, item.Block);
                }
            }
            Close();
        }
        return types;
    }

    private void Write(in Item item)
    {
        int offset = item.Address - baseAddress;
        switch (item.Kind)
        {
            case ItemKind.Instruction:
                WriteInstruction(item, offset);
                break;
            case ItemKind.Pool:
                CollectionsMarshal.AsSpan(unit.Pool).Slice(item.Second.Start, item.Second.Count).CopyTo(_image.AsSpan(offset));
                break;
            case ItemKind.Tryte:
            {
                Value value = evaluator.Evaluate(item.First);
                if (value.Bases != 0)
                {
                    throw new AsmException("An address takes a word. Use .word.");
                }
                CheckTryte(value.Number, ".tryte");
                _image[offset] = (short)value.Number;
                break;
            }
            case ItemKind.Word:
            {
                int number = Relocatable(item.First, offset);
                _image[offset] = (short)T3.Lo(number);
                _image[offset + 1] = (short)T3.Hi(number);
                break;
            }
        }
    }

    private void WriteInstruction(in Item item, int offset)
    {
        int constant = 0;
        if (item.Op == Op.Br3)
        {
            constant = T3.Join(ShortDistance(item, item.First), ShortDistance(item, item.Second));
        }
        else if (item.Op is Op.Jmp or Op.Call or Op.Djnz && item.Form != Form.R)
        {
            constant = item.Form == Form.L ? Distance(item, item.First) : ShortDistance(item, item.First);
        }
        else if (item.Form == Form.L)
        {
            constant = Relocatable(item.First, offset + 1);
        }
        else if (item.Form == Form.I)
        {
            constant = ShortConstant(item);
        }
        new Instruction(item.Op, item.Form, item.Rd, item.Rs, constant).Encode(_image.AsSpan(offset));
    }

    private int ShortConstant(in Item item)
    {
        string name = InstructionSet.Get(item.Op).Name;
        Value value = evaluator.Evaluate(item.First);
        if (value.Bases != 0)
        {
            throw new AsmException($"{name} cannot take an address here, because an address needs a whole word (form L).");
        }
        CheckTryte(value.Number, name);
        if (item.Op == Op.Int && value.Number is < FirstVector or > LastVector)
        {
            throw new AsmException($"INT takes a vector from {FirstVector} to {LastVector}, not {value.Number}.");
        }
        if (item.Op is Op.Shl or Op.Shr or Op.Rol && value.Number is < -13 or > 13)
        {
            diagnostics.Warning(item.Location, $"{name} only looks at the low three trits of the count, so {value.Number} means {T3.ShiftCount(value.Number)}.");
        }
        return value.Number;
    }

    private static void CheckTryte(int number, string name)
    {
        if (number is < -T3.TryteMax or > T3.TryteMax)
        {
            throw new AsmException($"{number} does not fit: {name} takes 9 trits here, -{T3.TryteMax} to {T3.TryteMax}.");
        }
    }

    private int Distance(in Item item, ExprRange target)
    {
        Value value = evaluator.Evaluate(target);
        if (value.Bases is not (0 or 1))
        {
            throw new AsmException("The target of a jump is a label, or a label plus or minus a constant.");
        }
        if (value.Space == Spaces.Own)
        {
            throw NoVariableInText(item.Address);
        }
        if (Spaces.IsLibrary(value.Space))
        {
            (int library, LibraryPart part) = Spaces.Parts(value.Space);
            if (part == LibraryPart.Own || item.Op == Op.Br3 || item.Form != Form.L)
            {
                throw new AsmException("The target is in another library. Only CALL, JMP, DJNZ and the jumps with a condition reach it, in the long form, and only code.");
            }
            _imports[library].Calls.Add(item.Address - baseAddress + 1);
        }
        return Layout.Distance(evaluator, item, target);
    }

    private int ShortDistance(in Item item, ExprRange target)
    {
        int distance = Distance(item, target);
        if (distance is < -T3.TryteMax or > T3.TryteMax)
        {
            string hint = item.Op == Op.Br3 ? "Use JLT and JGT, which reach everything." : "Leave out the suffix .I.";
            throw new AsmException($"The target is {distance} trytes away, but this form reaches {T3.TryteMax}. {hint}");
        }
        return distance;
    }

    /// <summary>A word value. When it is an address, the place where it goes is noted for the loader.</summary>
    private int Relocatable(ExprRange expression, int offset)
    {
        Value value = evaluator.Evaluate(expression);
        if (value.Bases == 1)
        {
            ListFor(value.Space, offset).Add(offset);
        }
        else if (value.Bases != 0)
        {
            throw new AsmException("Only label + constant, label - constant or label - label can be used, because the loader decides where the program goes.");
        }
        return value.Number;
    }

    /// <summary>What the loader has to add to a word decides the list.</summary>
    private List<int> ListFor(int space, int offset)
    {
        bool isVariable = space == Spaces.Own;
        bool isInVariables = evaluator.IsLibrary && offset >= layout.TextEnd;
        List<int> list;
        if (Spaces.IsLibrary(space))
        {
            (int library, LibraryPart part) = Spaces.Parts(space);
            isVariable = part == LibraryPart.Own;
            list = isVariable ? _imports[library].Variables : _imports[library].Addresses;
        }
        else
        {
            list = isVariable ? _ownAddresses : isInVariables ? _sharedAddresses : _relocations;
        }
        if (evaluator.IsLibrary && isVariable && !isInVariables)
        {
            throw NoVariableInText(offset);
        }
        return list;
    }

    private AsmException NoVariableInText(int address)
    {
        string where = "";
        int best = -1;
        foreach (Symbol symbol in unit.Symbols)
        {
            if (symbol is { Kind: SymbolKind.Label, IsLocal: false, Section: SectionKind.Text } && unit.Items(SectionKind.Text)[symbol.Item].Address is int at && at <= address && at > best)
            {
                (where, best) = ($" in {symbol.Name}", at);
            }
        }
        return new AsmException($"The code of a library is there once for all programs, so it cannot hold the address of a variable{where}. Load the base word and add the distance.");
    }

    private IEnumerable<LibraryUse> Uses()
    {
        HashSet<string> needed = [];
        for (int i = libraries.Count - 1; i >= 0; i--)          // each one stands behind those that it needs
        {
            (List<int> calls, List<int> addresses, List<int> variables) = _imports[i];
            if (calls.Count + addresses.Count + variables.Count > 0 || needed.Contains(libraries[i].Name))
            {
                needed.Add(libraries[i].Name);
                needed.UnionWith(libraries[i].Needs ?? []);
            }
        }
        for (int i = 0; i < libraries.Count; i++)
        {
            (List<int> calls, List<int> addresses, List<int> variables) = _imports[i];
            if (needed.Contains(libraries[i].Name))
            {
                LibraryReference library = libraries[i];
                yield return new LibraryUse
                {
                    Name = library.Name,
                    Version = library.Version,
                    Checksum = library.Checksum,
                    Digest = library.Digest ?? new byte[LibraryFile.DigestSize],
                    VariablesSize = library.VariablesSize,
                    Calls = [.. calls],
                    Addresses = [.. addresses],
                    Variables = [.. variables],
                };
            }
        }
    }
}
