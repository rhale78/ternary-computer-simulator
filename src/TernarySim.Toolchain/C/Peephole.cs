using TernarySim.Isa;

namespace TernarySim.Toolchain.C;

/// <summary>Phase 10: small repairs that are only visible once the real instructions stand next to each other.</summary>
internal sealed class Peephole
{
    private const int MaxRounds = 10;

    private readonly List<CodeLine> _lines;

    /// <summary>Labels that a jump table refers to.</summary>
    private readonly HashSet<int> _inTables = [];
    private readonly HashSet<int> _wanted = [];
    private readonly Dictionary<int, int> _places = [];

    private Peephole(IrFunction function, List<CodeLine> lines)
    {
        _lines = lines;
        foreach (Block block in function.Blocks)
        {
            if (block.End is { Op: IrOp.JumpTable } end)
            {
                _inTables.UnionWith(end.Table!);
            }
        }
    }

    public static void Run(IrFunction function, List<CodeLine> lines)
    {
        Peephole peephole = new(function, lines);
        for (int round = 0; round < MaxRounds; round++)
        {
            peephole.DropUnusedLabels();
            bool changed = peephole.Jumps();
            changed |= peephole.Tests();
            if (!function.HasAssembly)
            {
                changed |= peephole.FrameAddresses();
                changed |= peephole.Reloads();
            }
            if (!changed)
            {
                break;
            }
        }
    }

    private void DropUnusedLabels()
    {
        _wanted.Clear();
        _wanted.UnionWith(_inTables);
        foreach (CodeLine line in _lines)
        {
            if (line.Kind == LineKind.Instruction)
            {
                _wanted.Add(line.Target);
                _wanted.Add(line.Target2);
            }
        }
        for (int i = 0; i + 1 < _lines.Count; i++)
        {
            if (_lines[i].Before is not null && _lines[i].Kind == LineKind.Label && !_wanted.Contains(_lines[i].Target))
            {
                _lines[i + 1].Before = Marks.Join(_lines[i].Before, _lines[i + 1].Before);
            }
        }
        _lines.RemoveAll(line => line.Kind == LineKind.Label && !_wanted.Contains(line.Target));
        FindPlaces();
    }

    private void FindPlaces()
    {
        _places.Clear();
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i].Kind == LineKind.Label)
            {
                _places[_lines[i].Target] = i;
            }
        }
    }

    // ---- jumps ----

    /// <summary>The first instruction at or after a line; null when assembly text or the end comes first.</summary>
    private CodeLine? InstructionAt(int index)
    {
        while (index < _lines.Count && _lines[index].Kind is LineKind.Label or LineKind.Comment)
        {
            index++;
        }
        return index < _lines.Count && _lines[index].Kind == LineKind.Instruction ? _lines[index] : null;
    }

    private static bool Leaves(CodeLine line)
    {
        return line.Kind == LineKind.Instruction && line.Op is Op.Jmp or Op.Ret && line.Cond == Cond.AL;
    }

    /// <summary>Whether only labels stand between a line and the label.</summary>
    private bool IsNext(int index, int label)
    {
        for (int i = index + 1; i < _lines.Count && _lines[i].Kind == LineKind.Label; i++)
        {
            if (_lines[i].Target == label)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Follows jumps that only lead to other jumps. What happened to variables on that way is added to passed.</summary>
    private int FinalTarget(int label, ref Mark[]? passed)
    {
        for (int hops = 0; hops < 8; hops++)
        {
            if (!_places.TryGetValue(label, out int place) || InstructionAt(place) is not { Op: Op.Jmp, Cond: Cond.AL, Target: >= 0 } next || next.Target == label)
            {
                break;
            }
            label = next.Target;
            passed = Marks.Join(passed, Marks.Join(next.Before, next.After));
        }
        return label;
    }

    private bool Jumps()
    {
        bool changed = false;
        for (int i = 0; i < _lines.Count; i++)
        {
            CodeLine line = _lines[i];
            if (line.Kind != LineKind.Instruction)
            {
                continue;
            }
            Mark[]? passed = null;
            if (line.Target >= 0 && FinalTarget(line.Target, ref passed) is int final && final != line.Target)
            {
                line.Target = final;
                changed = true;
            }
            if (line.Target2 >= 0 && FinalTarget(line.Target2, ref passed) is int final2 && final2 != line.Target2)
            {
                line.Target2 = final2;
                changed = true;
            }
            if (passed is not null)
            {
                line.After = Marks.Join(line.After, Leaves(line) ? passed : Marks.AsLost(passed));
            }
            if (Leaves(line))
            {
                int end = i + 1;
                while (end < _lines.Count && _lines[end].Kind == LineKind.Instruction)
                {
                    end++;
                }
                if (end > i + 1)
                {
                    _lines.RemoveRange(i + 1, end - i - 1);
                    FindPlaces();
                    changed = true;
                }
            }
            if (!line.IsJump || line.Target < 0)
            {
                continue;
            }
            if (IsNext(i, line.Target))
            {
                Marks.RemoveAt(_lines, i);
                FindPlaces();
                changed = true;
                i--;
                continue;
            }
            // Jcc over an unconditional JMP or RET: turn the condition round and drop one of the two.
            if (line.Cond != Cond.AL && i + 1 < _lines.Count && Leaves(_lines[i + 1]) && IsNext(i + 1, line.Target)
                && (_lines[i + 1].Op == Op.Ret || _lines[i + 1].Target >= 0))
            {
                CodeLine second = _lines[i + 1];
                line.Cond = CodeEmitter.Opposite(line.Cond);
                line.Op = second.Op;
                line.Target = second.Target;
                // Both ways out get these marks now, and only one had them.
                line.After = Marks.Join(line.After, Marks.AsLost(Marks.Join(second.Before, ReferenceEquals(line.After, second.After) ? null : second.After)));
                _lines.RemoveAt(i + 1);
                FindPlaces();
                changed = true;
                continue;
            }
            if (_places.TryGetValue(line.Target, out int place) && InstructionAt(place) is { Op: Op.Ret, Cond: Cond.AL } ret)
            {
                if (line.Cond == Cond.AL)
                {
                    line.Before = Marks.Join(line.Before, Marks.Join(line.After, ret.Before));
                    line.After = null;
                }
                line.Op = Op.Ret;
                line.Target = -1;
                changed = true;
            }
        }
        return changed;
    }

    // ---- flags ----

    /// <summary>
    /// Operations whose S flag is always the sign of the register they leave. ADD, SUB and MUL are not among them: after an
    /// overflow their S is the sign of the exact result.
    /// </summary>
    private static bool FlagsShowResult(Op op)
    {
        return op is Op.Neg or Op.Abs or Op.Sgn or Op.And or Op.Or or Op.Xor or Op.Msk or Op.Cns or Op.Shl or Op.Shr
            or Op.Nti or Op.Pti or Op.Mulh or Op.Div or Op.Mod;
    }

    private static bool KeepsFlags(Op op)
    {
        return op is Op.Mov or Op.Dot or Op.Ld or Op.Lda or Op.Ldp or Op.Ldm or Op.Ldt or Op.Ldta or Op.Ldtp or Op.Ldtm
            or Op.St or Op.Sta or Op.Stp or Op.Stm or Op.Stt or Op.Stta or Op.Sttp or Op.Sttm or Op.Swp;
    }

    /// <summary>Removes TST r when the flags already tell about r.</summary>
    private bool Tests()
    {
        bool changed = false;
        for (int i = 1; i < _lines.Count; i++)
        {
            if (_lines[i] is not { Kind: LineKind.Instruction, Op: Op.And, HasImm: false } test || test.Rd != test.Rs)
            {
                continue;
            }
            Reg register = test.Rd;
            for (int k = i - 1; k >= 0 && _lines[k].Kind == LineKind.Instruction; k--)
            {
                CodeLine line = _lines[k];
                if (FlagsShowResult(line.Op) && line.Rd == register)
                {
                    Marks.RemoveAt(_lines, i);
                    i--;
                    changed = true;
                    break;
                }
                if (line.Op == Op.Mov && !line.HasImm && line.Rd == register)
                {
                    register = line.Rs;
                    continue;
                }
                // DJNZ is left out: it changes its register. A jump that was not taken changes nothing.
                bool passes = KeepsFlags(line.Op) || line is { Op: Op.Jmp or Op.Ret or Op.Br3 };
                if (!passes || Written(line).Contains(register))
                {
                    break;
                }
            }
        }
        if (changed)
        {
            FindPlaces();
        }
        return changed;
    }

    // ---- registers ----

    /// <summary>The other way round from <see cref="CodeEmitter.RegOf(int)"/>.</summary>
    internal static int NumberOf(Reg register)
    {
        return register switch
        {
            Reg.X => Machine.X,
            Reg.Y => Machine.Y,
            _ => (int)register,
        };
    }

    internal static ReadOnlySpan<Reg> Written(CodeLine line)
    {
        return line.Op switch
        {
            Op.Ldp or Op.Ldm or Op.Ldtp or Op.Ldtm or Op.Mulw or Op.Divm => new Reg[] { line.Rd, line.Rs },
            Op.Stp or Op.Stm or Op.Sttp or Op.Sttm => new Reg[] { line.Rs },
            // TST: a register combined with itself stays what it is.
            Op.And when !line.HasImm && line.Rd == line.Rs => [],
            Op.St or Op.Sta or Op.Stt or Op.Stta or Op.Cmp or Op.Jmp or Op.Br3 or Op.Ret or Op.Out => [],
            Op.Call => new Reg[] { Reg.A, Reg.B, Reg.C, Reg.D, Reg.E },
            Op.Int => new Reg[] { Reg.A },
            _ => new Reg[] { line.Rd },
        };
    }

    internal static bool Reads(CodeLine line, Reg register)
    {
        switch (line.Op)
        {
            case Op.Mov or Op.Neg or Op.Abs or Op.Sgn or Op.Nti or Op.Pti or Op.In:
                return !line.HasImm && line.Rs == register;
            case Op.Ld or Op.Ldt or Op.Ldp or Op.Ldm or Op.Ldtp or Op.Ldtm:
                return line.Rs == register;
            case Op.Lda or Op.Ldta or Op.Set or Op.Mfs or Op.Br3:
                return false;
            case Op.Sta or Op.Stta or Op.Djnz:
                return line.Rd == register;
            case Op.Cmp:
                return line.Rs == register || (!line.HasImm && line.Rd == register);
            case Op.Jmp:
                return line.Target < 0 && !line.HasImm && line.Rd == register;
            case Op.Call:
                return !line.HasImm && line.Rd == register;
            case Op.Int:
                return register <= Reg.E && register >= Reg.A;
            case Op.Ret:
                return register is Reg.A or Reg.X or Reg.Y or Reg.FP or Reg.SP;
            case Op.St or Op.Stt or Op.Swp or Op.Stp or Op.Stm or Op.Sttp or Op.Sttm or Op.Out:
                return line.Rd == register || (line.Rs == register && !(line.Op == Op.Out && line.HasImm));
            default:
                return line.HasImm ? line.Rs == register : line.Rd == register || line.Rs == register;
        }
    }

    /// <summary>Whether nobody reads the register after the line before it is written again. Gives up after a while.</summary>
    private bool IsDead(Reg register, int from)
    {
        int budget = 60;
        HashSet<int> seen = [];
        Stack<int> waiting = new();
        waiting.Push(from);
        while (waiting.TryPop(out int i))
        {
            for (; i < _lines.Count; i++)
            {
                CodeLine line = _lines[i];
                if (line.Kind != LineKind.Instruction)
                {
                    if (line.Kind == LineKind.Label && !seen.Add(line.Target))
                    {
                        break;
                    }
                    continue;
                }
                if (--budget < 0 || Reads(line, register) || (line.Op == Op.Jmp && line.Target < 0))
                {
                    return false;
                }
                if (Written(line).Contains(register))
                {
                    break;
                }
                foreach (int target in (ReadOnlySpan<int>)[line.Target, line.Target2])
                {
                    if (target >= 0)
                    {
                        waiting.Push(_places[target]);
                    }
                }
                if (Leaves(line))
                {
                    break;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// ADD C, FP, -16 / ADD A, C / LD A, [A] becomes ADD A, FP / LD A, [A-16]: an element of an array in the frame needs no
    /// register for the start of the array.
    /// </summary>
    private bool FrameAddresses()
    {
        bool changed = false;
        for (int i = 0; i < _lines.Count; i++)
        {
            CodeLine start = _lines[i];
            if (start is not { Kind: LineKind.Instruction, Op: Op.Add, HasImm: true, Symbol: null } || start.Rs is not (Reg.FP or Reg.SP))
            {
                continue;
            }
            Reg address = start.Rd;
            if (address is Reg.FP or Reg.SP || FindSum(i + 1, address, start.Rs) is not int sum)
            {
                continue;
            }
            Reg pointer = _lines[sum].Rd;
            if (FindAccess(sum + 1, pointer, address, out bool addressGone) is not int access)
            {
                continue;
            }
            CodeLine use = _lines[access];
            bool overwrites = use.Op is Op.Ld or Op.Ldt && use.Rd == pointer;
            bool frameMoves = start.Rs == Reg.SP && _lines.GetRange(i, access - i).Exists(line => Written(line).Contains(Reg.SP));
            if (frameMoves || !(addressGone || IsDead(address, access + 1)) || !(overwrites || IsDead(pointer, access + 1)))
            {
                continue;
            }
            _lines[sum].Rs = start.Rs;
            _lines[sum].Before = Marks.Join(_lines[sum].Before, Marks.Forget(_lines[sum].Makes));
            _lines[sum].Makes = null;
            use.Imm = (use.HasImm ? use.Imm : 0) + start.Imm;
            use.HasImm = true;
            Marks.RemoveAt(_lines, i);
            FindPlaces();
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// A value of the stack frame that is still in a register needs no second load. Follows the code downwards, and into a
    /// label that only one jump leads to.
    /// </summary>
    private bool Reloads()
    {
        Dictionary<int, int> references = [];
        foreach (CodeLine line in _lines)
        {
            if (line.Kind == LineKind.Instruction)
            {
                references[line.Target] = references.GetValueOrDefault(line.Target) + 1;
                references[line.Target2] = references.GetValueOrDefault(line.Target2) + 1;
            }
        }
        bool changed = false;
        Dictionary<int, Dictionary<int, Reg>> atJumps = [];
        // Offset from FP to the register that holds the same word.
        Dictionary<int, Reg> held = [];
        for (int i = 0; i < _lines.Count; i++)
        {
            CodeLine line = _lines[i];
            if (line.Kind != LineKind.Instruction)
            {
                bool onlyFromJump = i > 0 && Leaves(_lines[i - 1]) && !_inTables.Contains(line.Target)
                    && references.GetValueOrDefault(line.Target) == 1 && atJumps.ContainsKey(line.Target);
                held = onlyFromJump ? atJumps[line.Target] : [];
                continue;
            }
            bool isFrameWord = line is { Op: Op.Ld or Op.St, Rs: Reg.FP, HasImm: true, Symbol: null, Volatile: false };
            if (isFrameWord && line.Op == Op.Ld && held.TryGetValue(line.Imm, out Reg known))
            {
                changed = true;
                if (known == line.Rd)
                {
                    if (line.Makes is not null)
                    {
                        line.After = Marks.Join([.. line.Makes.Select(assignment => new Mark(MarkKind.Holds, NumberOf(known), assignment))], line.After);
                        line.Makes = null;
                    }
                    Marks.RemoveAt(_lines, i--);
                    continue;
                }
                _lines[i] = line = new CodeLine
                {
                    Op = Op.Mov, Rd = line.Rd, Rs = known, Line = line.Line, File = line.File, Before = line.Before, After = line.After, Makes = line.Makes,
                };
                isFrameWord = false;
            }
            bool isStore = line.Op is Op.St or Op.Sta or Op.Stp or Op.Stt or Op.Stta or Op.Sttp or Op.Sttm || (line.Op == Op.Stm && line.Rs != Reg.SP);
            if (line.Op is Op.Call or Op.Int or Op.Out or Op.In or Op.Swp || (isStore && !(line.Rs == Reg.FP && line is { HasImm: true, Symbol: null })))
            {
                held.Clear();
            }
            else if (isStore)
            {
                held.Remove(line.Imm - 1);
                held.Remove(line.Imm);
                held.Remove(line.Imm + 1);
            }
            foreach (Reg written in Written(line))
            {
                foreach (int offset in held.Where(item => item.Value == written).Select(item => item.Key).ToArray())
                {
                    held.Remove(offset);
                }
                if (written == Reg.FP)
                {
                    held.Clear();
                }
            }
            if (isFrameWord)
            {
                held[line.Imm] = line.Rd;
            }
            foreach (int target in (ReadOnlySpan<int>)[line.Target, line.Target2])
            {
                if (target >= 0)
                {
                    atJumps[target] = new Dictionary<int, Reg>(held);
                }
            }
        }
        if (changed)
        {
            FindPlaces();
        }
        return changed;
    }

    private int? FindSum(int index, Reg address, Reg frame)
    {
        for (; index < _lines.Count && _lines[index].Kind == LineKind.Instruction; index++)
        {
            CodeLine line = _lines[index];
            if (line is { Op: Op.Add, HasImm: false } && line.Rs == address && line.Rd != address && line.Rd != frame)
            {
                return index;
            }
            if (EndsSearch(line) || Reads(line, address) || Written(line).Contains(address))
            {
                return null;
            }
        }
        return null;
    }

    private int? FindAccess(int index, Reg pointer, Reg address, out bool addressGone)
    {
        addressGone = false;
        for (; index < _lines.Count && _lines[index].Kind == LineKind.Instruction; index++)
        {
            CodeLine line = _lines[index];
            bool isLoad = line.Op is Op.Ld or Op.Ldt;
            bool isStore = line.Op is Op.St or Op.Stt && line.Rd != pointer && (addressGone || line.Rd != address);
            if ((isLoad || isStore) && line.Rs == pointer && line.Symbol is null)
            {
                return index;
            }
            if (EndsSearch(line) || Reads(line, pointer) || (!addressGone && Reads(line, address)) || Written(line).Contains(pointer))
            {
                return null;
            }
            addressGone |= Written(line).Contains(address);
        }
        return null;
    }

    private static bool EndsSearch(CodeLine line)
    {
        return line.Op is Op.Jmp or Op.Br3 or Op.Djnz or Op.Ret or Op.Call or Op.Int;
    }
}
