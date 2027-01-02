using TernarySim.Isa;

namespace TernarySim.Toolchain.Asm;

internal sealed partial class Parser
{
    private enum MemoryMode
    {
        /// <summary>[X]</summary>
        Register,

        /// <summary>[X+4]</summary>
        Offset,

        /// <summary>[label]</summary>
        Absolute,

        /// <summary>[X]+</summary>
        StepUp,

        /// <summary>-[X]</summary>
        StepDown,
    }

    private readonly record struct MemoryOperand(MemoryMode Mode, sbyte Register, ExprRange Offset);

    /// <summary>Set while operands are read, so that messages can show how the instruction is written.</summary>
    private Mnemonic _mnemonic = new("NOP", Op.Nop, Shape.None);

    /// <summary>The form a suffix asked for.</summary>
    private Form? _forced;

    private void ParseInstruction()
    {
        ReadOnlySpan<char> name = _lexer.Text;
        Mnemonic? mnemonic = Mnemonics.Find(name);
        _forced = null;
        if (mnemonic is null && name.Length > 2 && name[^2] == '.' && (char)(name[^1] | 0x20) is 'i' or 'l')
        {
            _forced = (name[^1] | 0x20) == 'i' ? Form.I : Form.L;
            mnemonic = Mnemonics.Find(name[..^2]);
        }
        if (mnemonic is null)
        {
            string text = name.ToString();
            if (!_macros.TryGetValue(text, out Macro? macro))
            {
                throw new AsmException(UnknownInstruction(text));
            }
            UseMacro(macro);
            return;
        }
        if (_section == SectionKind.Bss)
        {
            throw new AsmException("Instructions cannot stand in .bss. Write .text before them.");
        }
        _mnemonic = mnemonic;
        _lexer.Advance();
        Item item = ParseOperands(mnemonic);
        if (_lexer.Kind != TokenKind.EndOfLine)
        {
            throw Usage($"found {_lexer.Describe()} after the last operand");
        }
        ChooseSizing(ref item);
        AddItem(item);
    }

    private string UnknownInstruction(string name)
    {
        string? foreign = Mnemonics.FindForeign(name);
        if (foreign is not null)
        {
            return $"Unknown instruction {name}. Here it is {foreign}.";
        }
        string? near = Suggestions.Nearest(name, Mnemonics.Names.Concat(_macros.Values.Select(macro => macro.Name)));
        return near is null
            ? $"Unknown instruction {name}. If it is a label, put a colon after it."
            : $"Unknown instruction {name}. Did you mean {near}?";
    }

    private AsmException Usage(string problem)
    {
        return new AsmException($"{_mnemonic.Name}: {problem}. Write {_mnemonic.Usage}.");
    }

    /// <summary>Reads the operands. The form is R unless there is a constant; then it is I until sizing says otherwise.</summary>
    private Item ParseOperands(Mnemonic mnemonic)
    {
        Item item = new() { Kind = ItemKind.Instruction, Op = mnemonic.Op, Form = Form.R, Rs = (sbyte)mnemonic.Rs };
        switch (mnemonic.Alias)
        {
            case Alias.Push:
            case Alias.Pop:
                item.Rd = ParseRegister();
                return item;
            case Alias.Test:
                item.Rd = ParseRegister();
                item.Rs = item.Rd;
                return item;
        }
        switch (mnemonic.Shape)
        {
            case Shape.Alu:
                ParseAlu(ref item);
                break;
            case Shape.Pair:
                item.Rd = ParseRegister();
                Comma();
                item.Rs = ParseRegister();
                break;
            case Shape.Move:
                item.Rd = ParseRegister();
                Comma();
                ParseRegisterOrConstant(ref item, ref item.Rs);
                break;
            case Shape.Compare:
            {
                sbyte left = ParseRegister();
                Comma();
                ParseRegisterOrConstant(ref item, ref item.Rs);
                // The left side is rd in form R and rs in the forms with a constant.
                if (item.Form == Form.R)
                {
                    item.Rd = left;
                }
                else
                {
                    item.Rs = left;
                }
                break;
            }
            case Shape.Unary:
                item.Rd = ParseRegister();
                item.Rs = Accept(',') ? ParseRegister() : item.Rd;
                break;
            case Shape.SetCond:
                item.Rd = ParseRegister();
                break;
            case Shape.Jump:
                if (Accept('['))
                {
                    item.Rd = ParseRegister();
                    Close();
                }
                else if (_lexer.Kind == TokenKind.Identifier && Mnemonics.TryRegister(_lexer.Text, out _))
                {
                    throw new AsmException($"To jump to the address in a register write {mnemonic.Name} [{_lexer.Text}]; for a symbol with this name write {mnemonic.Name} @{_lexer.Text}.");
                }
                else
                {
                    ParseConstant(ref item);
                }
                break;
            case Shape.ThreeWay:
                ParseConstant(ref item);
                Comma();
                item.Second = ParseExpression();
                item.Form = Form.L;
                break;
            case Shape.CountLoop:
                item.Rd = ParseRegister();
                Comma();
                ParseConstant(ref item);
                break;
            case Shape.Swap:
            case Shape.Load:
            case Shape.LoadAbsolute:
            case Shape.LoadPostInc:
            case Shape.LoadPreDec:
                item.Rd = ParseRegister();
                Comma();
                ApplyMemory(ref item, ParseMemory(), true);
                break;
            case Shape.Store:
            case Shape.StoreAbsolute:
            case Shape.StorePostInc:
            case Shape.StorePreDec:
                ApplyMemory(ref item, ParseMemory(), false);
                Comma();
                item.Rd = ParseRegister();
                break;
            case Shape.PortIn:
                item.Rd = ParseRegister();
                Comma();
                ParsePort(ref item);
                break;
            case Shape.PortOut:
                ParsePort(ref item);
                Comma();
                item.Rd = ParseRegister();
                break;
            case Shape.Trap:
                ParseConstant(ref item);
                break;
            case Shape.ReadSpecial:
                item.Rd = ParseRegister();
                Comma();
                item.Rs = ParseSpecial();
                break;
            case Shape.WriteSpecial:
                item.Rs = ParseSpecial();
                Comma();
                item.Rd = ParseRegister();
                break;
        }
        return item;
    }

    private void ParseAlu(ref Item item)
    {
        item.Rd = ParseRegister();
        Comma();
        ParseRegisterOrConstant(ref item, ref item.Rs);
        if (item.Form != Form.R)
        {
            item.Rs = item.Rd;
        }
        else if (Accept(','))
        {
            if (AtRegister())
            {
                throw new AsmException($"{_mnemonic.Name} with three operands needs a constant as the last one. For three registers write MOV first: MOV A, B then {_mnemonic.Name} A, C.");
            }
            ParseConstant(ref item);
        }
    }

    // ---- operands

    private bool AtRegister()
    {
        return _lexer.Kind == TokenKind.Identifier && Mnemonics.TryRegister(_lexer.Text, out _);
    }

    private sbyte ParseRegister()
    {
        if (_lexer.Kind == TokenKind.Identifier && Mnemonics.TryRegister(_lexer.Text, out sbyte field))
        {
            _lexer.Advance();
            return field;
        }
        throw Usage($"a register (A B C D E X Y FP SP) was expected, but found {_lexer.Describe()}");
    }

    private void ParseRegisterOrConstant(ref Item item, ref sbyte register)
    {
        if (!AtRegister())
        {
            if (_lexer.Is('['))
            {
                throw Usage("memory is only reached with LD, LDT, ST and STT");
            }
            ParseConstant(ref item);
            return;
        }
        string name = _lexer.Text.ToString();
        register = ParseRegister();
        if (_lexer.Kind == TokenKind.Mark && _lexer.Mark is '+' or '-' or '*' or '/' or '%')
        {
            throw new AsmException($"{name.ToUpperInvariant()} is a register and cannot be part of a constant. For a symbol with this name write @{name}.");
        }
    }

    private void ParseConstant(ref Item item)
    {
        if (_lexer.Kind == TokenKind.EndOfLine)
        {
            throw Usage("an operand is missing");
        }
        item.First = ParseExpression();
        item.Form = Form.I;
    }

    private sbyte ParseSpecial()
    {
        if (_lexer.Kind == TokenKind.Identifier && Mnemonics.TrySpecial(_lexer.Text, out sbyte field))
        {
            _lexer.Advance();
            return field;
        }
        throw Usage($"a special register (FLAGS EPC EFL IVEC CFG CYC CAUSE SCR0 SCR1) was expected, but found {_lexer.Describe()}");
    }

    private void ParsePort(ref Item item)
    {
        if (Accept('['))
        {
            item.Rs = ParseRegister();
            Close();
            return;
        }
        if (AtRegister())
        {
            throw Usage("a register that holds the port number goes in brackets");
        }
        ParseConstant(ref item);
    }

    private MemoryOperand ParseMemory()
    {
        bool stepDown = Accept('-');
        if (!Accept('['))
        {
            throw Usage($"an address in [ ] was expected, but found {_lexer.Describe()}");
        }
        if (!AtRegister())
        {
            ExprRange address = ParseExpression();
            if (AtRegister())
            {
                throw Usage("inside [ ] the register comes first");
            }
            Close();
            if (stepDown || _lexer.Is('+'))
            {
                throw Usage("only a register can step up or down");
            }
            return new MemoryOperand(MemoryMode.Absolute, 0, address);
        }
        sbyte register = ParseRegister();
        if (_lexer.Is('+') || _lexer.Is('-'))
        {
            ExprRange offset = ParseOffset();
            Close();
            if (stepDown || _lexer.Is('+'))
            {
                throw Usage("stepping works with a plain register, without an offset");
            }
            return new MemoryOperand(MemoryMode.Offset, register, offset);
        }
        Close();
        if (stepDown)
        {
            return new MemoryOperand(MemoryMode.StepDown, register, default);
        }
        return new MemoryOperand(Accept('+') ? MemoryMode.StepUp : MemoryMode.Register, register, default);
    }

    private void ApplyMemory(ref Item item, MemoryOperand memory, bool isLoad)
    {
        bool isTryte = InstructionSet.Get(item.Op).IsTryteAccess;
        item.Rs = memory.Register;
        MemoryMode mode = memory.Mode;
        // The written-out names (LDP, STM, LDA ...) fix the way of addressing.
        MemoryMode? fixedMode = _mnemonic.Shape switch
        {
            Shape.LoadAbsolute or Shape.StoreAbsolute => MemoryMode.Absolute,
            Shape.LoadPostInc or Shape.StorePostInc => MemoryMode.StepUp,
            Shape.LoadPreDec or Shape.StorePreDec => MemoryMode.StepDown,
            _ => null,
        };
        if (fixedMode is MemoryMode wanted)
        {
            if (mode != wanted && !(mode == MemoryMode.Register && wanted is MemoryMode.StepUp or MemoryMode.StepDown))
            {
                throw Usage("this instruction has one fixed way to give the address");
            }
            mode = wanted;
        }
        if (_mnemonic.Shape == Shape.Swap && mode is not (MemoryMode.Register or MemoryMode.Offset))
        {
            throw Usage("SWP needs a register in the brackets");
        }
        switch (mode)
        {
            case MemoryMode.Register:
                break;
            case MemoryMode.Offset:
                item.First = memory.Offset;
                item.Form = Form.I;
                break;
            case MemoryMode.Absolute:
                item.First = memory.Offset;
                item.Form = Form.L;
                item.Op = isLoad ? (isTryte ? Op.Ldta : Op.Lda) : (isTryte ? Op.Stta : Op.Sta);
                break;
            case MemoryMode.StepUp:
                item.Op = isLoad ? (isTryte ? Op.Ldtp : Op.Ldp) : (isTryte ? Op.Sttp : Op.Stp);
                break;
            case MemoryMode.StepDown:
                item.Op = isLoad ? (isTryte ? Op.Ldtm : Op.Ldm) : (isTryte ? Op.Sttm : Op.Stm);
                break;
        }
    }

    private void Comma()
    {
        if (!Accept(','))
        {
            throw Usage($"a comma was expected, but found {_lexer.Describe()}");
        }
    }

    private void Close()
    {
        if (!Accept(']'))
        {
            throw Usage($"a closing ] was expected, but found {_lexer.Describe()}");
        }
    }

    private void ChooseSizing(ref Item item)
    {
        if (_forced is Form forced)
        {
            if (item.Form == Form.R)
            {
                throw new AsmException($"The suffix .{forced} is for instructions with a constant.");
            }
            if (!InstructionSet.IsLegal(item.Op, forced))
            {
                throw new AsmException($"{_mnemonic.Name} has no form {forced} here.");
            }
            item.Form = forced;
            item.Sizing = Sizing.Fixed;
            return;
        }
        if (item.Form == Form.I && InstructionSet.IsLegal(item.Op, Form.L))
        {
            item.Sizing = item.Op is Op.Jmp or Op.Call or Op.Djnz ? Sizing.Relaxed : Sizing.Shortest;
        }
    }
}
