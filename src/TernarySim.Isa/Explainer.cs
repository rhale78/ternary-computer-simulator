using TernarySim.Core;

namespace TernarySim.Isa;

/// <summary>An instruction in plain words.</summary>
/// <param name="Sentence">What it does, with its real operands.</param>
/// <param name="Flags">What the flags mean afterwards.</param>
/// <param name="Form">Its form and length.</param>
/// <param name="Note">Something to beware of, or null.</param>
public sealed record Explanation(string Sentence, string Flags, string Form, string? Note);

/// <summary>
/// Says in plain words what an instruction does. The one place that has these sentences; the tests hold them against
/// <see cref="Effects"/>, and those against the engine.
/// </summary>
public static class Explainer
{
    private const string Untouched = "Leaves the flags as they are.";
    private const string OfResult = "Sign: whether the result is negative (-), zero (0) or positive (+). Carry: always 0.";

    /// <param name="instruction">The instruction.</param>
    /// <param name="address">Its own address, for the targets of jumps.</param>
    /// <param name="symbols">The name of an address, or null where there is none.</param>
    /// <param name="ports">What a port is, for example "keyboard DATA".</param>
    public static Explanation Explain(Instruction instruction, int address, Func<int, string?>? symbols = null, Func<int, string>? ports = null)
    {
        Writer writer = new Writer(instruction, address, symbols, ports);
        return new Explanation(writer.Sentence(), writer.Flags(), FormOf(instruction), writer.Note());
    }

    private static string FormOf(Instruction i)
    {
        return i.Form switch
        {
            Form.R => "Form R, 1 tryte: form, operation and registers, no constant.",
            Form.I => "Form I, 2 trytes: the first holds form, operation and registers, the second a constant of 9 trits.",
            _ => i.Op == Op.Br3
                ? "Form L, 3 trytes: the first holds form and operation, the others one distance each."
                : "Form L, 3 trytes: the first holds form, operation and registers, the others a constant of 18 trits, low tryte first.",
        };
    }

    /// <summary>The words for one instruction.</summary>
    private sealed class Writer(Instruction i, int address, Func<int, string?>? symbols, Func<int, string>? ports)
    {
        private readonly bool _registerForm = i.Form == Form.R;
        private readonly bool _isTryte = InstructionSet.Find(i.Op)?.IsTryteAccess ?? false;
        private readonly string _rd = Disassembler.RegisterName(i.Rd);
        private readonly string _rs = Disassembler.RegisterName(i.Rs);
        private readonly int _next = T3.Wrap18((long)address + i.Length);

        private string Unit => _isTryte ? "tryte" : "word";

        private int Step => _isTryte ? 1 : 2;

        /// <summary>The first operand of the calculation.</summary>
        private string First => _registerForm ? _rd : _rs;

        /// <summary>The second operand of the calculation.</summary>
        private string Second => _registerForm ? _rs : Constant();

        /// <summary>The result goes to a register that is no operand, or to none that the sentence has made clear.</summary>
        private string Result => _registerForm || i.Rd == i.Rs ? "" : $", and puts the result into {_rd}";

        /// <summary>What a store sends: a register is a word.</summary>
        private string Stored => _isTryte ? $"the low tryte of {_rd}" : $"{_rd} as a word";

        public string Sentence()
        {
            if (!i.IsLegal)
            {
                return i.Op == Op.Ill && i.Form == Form.I && i.Rd == 0 && i.Rs == 0
                    ? "This is no instruction but empty memory: it traps to vector -1 of IVEC. Return address, flags and cause go to EPC, EFL and CAUSE."
                    : "This is no instruction: it traps to vector -1 of IVEC. Return address, flags and cause go to EPC, EFL and CAUSE.";
            }
            switch (InstructionSet.Get(i.Op).Shape)
            {
                case Shape.Alu:
                    return Calculation();
                case Shape.Pair:
                    return Pair();
                case Shape.Move:
                    return _registerForm ? i.Rd == i.Rs ? $"Copies {_rd} into itself, so nothing changes." : $"Copies {_rs} into {_rd}." : $"Puts {Constant()} into {_rd}.";
                case Shape.Compare:
                    return $"Compares {First} with {Second}: works out {Difference()} and keeps only the flags.";
                case Shape.Unary:
                    return OneOperand();
                case Shape.SetCond:
                    return i.Rs == (int)Cond.AL ? $"Puts 1 into {_rd}." : $"Puts 1 into {_rd} if {Condition()}, else 0.";
                case Shape.Jump:
                    return Jump();
                case Shape.Return:
                    return $"{(i.Rs == (int)Cond.AL ? "Returns" : $"If {Condition()}, returns")}: takes the return address from the stack at SP, adds 2 to SP and goes on there.";
                case Shape.ThreeWay:
                    return $"Goes one of three ways by the sign flag: at - to {At(Target(i.ImmLow))}, at + to {At(Target(i.ImmHigh))}, at 0 to the next instruction.";
                case Shape.CountLoop:
                    return $"Takes 1 from {_rd}. If {_rd} is then not 0, goes on at {At(Target(i.Imm))}, otherwise with the next instruction.";
                case Shape.Load:
                    return $"Loads the {Unit} at {Pointer()} into {_rd}{Filled}.";
                case Shape.Store:
                    return $"Stores {Stored} at {Pointer()}.";
                case Shape.Swap:
                    return $"Exchanges {_rd} and the word at {Pointer()} in one step: nobody else gets at the memory between reading and writing.";
                case Shape.LoadAbsolute:
                    return $"Loads the {Unit} at {At(i.Imm)} into {_rd}{Filled}.";
                case Shape.StoreAbsolute:
                    return $"Stores {Stored} at {At(i.Imm)}.";
                case Shape.LoadPostInc:
                    return Pop();
                case Shape.LoadPreDec:
                    return $"Takes {Step} from {_rs}, then loads the {Unit} at the address in {_rs} into {_rd}{(i.Rd == i.Rs ? ", which so loses its address" : Filled)}.";
                case Shape.StorePostInc:
                    return $"Stores {Stored} at the address in {_rs}, then adds {Step} to {_rs}.";
                case Shape.StorePreDec:
                    return Push();
                case Shape.PortIn:
                    return $"Reads {Port()} into {_rd}.";
                case Shape.PortOut:
                    return $"Sends {_rd} to {Port()}.";
                case Shape.Trap:
                    return $"Calls the system through vector {T3.Mask(i.Imm, 40)} of IVEC. The return address goes to EPC, the flags to EFL, the number to CAUSE.";
                case Shape.SetInterrupt:
                    return T3.GetTrit(i.Rs, 0) switch
                    {
                        > 0 => "Lets devices interrupt the program from now on.",
                        0 => "Sets the trit that lets devices interrupt to 0, which holds them off.",
                        _ => "Holds off all interrupts from now on.",
                    };
                case Shape.ReadSpecial:
                    return $"Copies {Special()} into {_rd}.";
                case Shape.WriteSpecial:
                    return WriteSpecial();
                default:
                    return i.Op switch
                    {
                        Op.Hlt => "Lets the processor sleep until an interrupt wakes it.",
                        Op.Reti => "Returns from a trap or an interrupt: goes on at the address in EPC with the flags from EFL.",
                        _ => "Does nothing and goes on with the next instruction.",
                    };
            }
        }

        public string Flags()
        {
            if (!i.IsLegal || i.Op == Op.Int)
            {
                return "Interrupts are held off (-) and the mode is that of the kernel (-).";
            }
            switch (InstructionSet.Get(i.Op).Shape)
            {
                case Shape.Compare:
                    return First == Second
                        ? $"Sign: 0, because {First} equals itself. Carry: 0."
                        : $"Sign: - when {First} is less than {Second}, 0 when they are equal, + when it is greater. Carry: not 0 when the difference did not fit.";
                case Shape.Unary:
                    return i.Op is Op.Daa or Op.Das ? "Sign: that of the decimal result. Carry: + or - when there is a seventh digit, else 0." : OfResult;
                case Shape.Alu when i.Op == Op.Dot:
                    return Untouched;
                case Shape.Pair:
                    return i.Op == Op.Mulw
                        ? "Sign: that of the high word. 0 means that the product fits into one word. Carry: always 0."
                        : "Sign: that of the remainder. 0 means that nothing is left over. Carry: always 0.";
                case Shape.Alu:
                    return i.Op switch
                    {
                        Op.Add or Op.Sub or Op.Adc or Op.Sbb =>
                            "Sign: whether the exact result is negative (-), zero (0) or positive (+). Carry: + or - when it did not fit into 18 trits, else 0.",
                        Op.Mul => "Sign: that of the exact product. Carry: the sign of the part above 18 trits, 0 when the product fits.",
                        _ => OfResult,
                    };
                case Shape.SetInterrupt:
                    return $"Interrupts: {(T3.GetTrit(i.Rs, 0) > 0 ? "on (+)" : T3.GetTrit(i.Rs, 0) < 0 ? "off (-)" : "off (0)")}. The others stay.";
                case Shape.WriteSpecial when (SpecialReg)i.Rs == SpecialReg.Flags:
                    return $"Sign, carry, interrupts and mode come from the lowest four trits of {_rd}.";
                default:
                    return i.Op == Op.Reti ? "Sign, carry, interrupts and mode are again what they were before the trap." : Untouched;
            }
        }

        public string? Note()
        {
            if (!i.IsLegal)
            {
                return null;
            }
            if (i.Op is Op.Div or Op.Mod)
            {
                return _registerForm ? $"If {_rs} is 0, this traps to vector -2 instead and changes no register." : i.Imm == 0 ? "The divisor is 0, so this traps to vector -2 instead." : null;
            }
            if (i.Op is Op.Hlt or Op.Reti or Op.Sei or Op.Mts or Op.In or Op.Out)
            {
                return "An ordinary program (mode +) may not do this: it would trap to vector -3.";
            }
            return i.Op == Op.Int ? "Only the lowest four trits of the constant count." : null;
        }

        private string Calculation()
        {
            string both = _registerForm && i.Rd == i.Rs ? $"{_rd} with itself" : $"{First} and {Second}";
            string into = $", and puts the result into {_rd}.";
            switch (i.Op)
            {
                case Op.Add:
                    return _registerForm && i.Rd == i.Rs ? $"Adds {_rd} to itself."
                        : _registerForm || i.Rd == i.Rs ? $"Adds {Second} to {_rd}." : $"Adds {Second} to {_rs}{into}";
                case Op.Adc:
                    return $"Adds {both} and the carry flag{into}";
                case Op.Sub:
                    return $"Works out {Difference()} and puts the result into {_rd}.";
                case Op.Sbb:
                    return $"Works out {Difference()} plus the carry flag and puts the result into {_rd}.";
                case Op.And:
                    return $"Compares {both} trit by trit, keeps the smaller one each time{into}";
                case Op.Or:
                    return $"Compares {both} trit by trit, keeps the greater one each time{into}";
                case Op.Xor:
                    return $"Adds {both} trit by trit without any carry (1 + 1 gives -1){into}";
                case Op.Cns:
                    return $"Compares {both} trit by trit, keeps those that agree, sets the others to 0{into}";
                case Op.Dot:
                    return $"Multiplies {both} trit by trit, adds up the 18 products{into}";
                case Op.Msk:
                    return $"Masks {First} with {Second}: where the mask has 1 the trit stays, 0 clears it, -1 turns its sign{(_registerForm ? $". The result goes into {_rd}." : into)}";
                case Op.Shl:
                case Op.Shr:
                case Op.Rol:
                    return Shift();
                case Op.Mul:
                    return $"Multiplies {both} and puts the low word of the product into {_rd}.";
                case Op.Mulh:
                    return $"Multiplies {both} and puts the high word of the product into {_rd}.";
                case Op.Div:
                    return $"Divides {First} by {Second}, cuts off what is behind the point{into}";
                default:
                    return $"Divides {First} by {Second} and puts the remainder into {_rd}. It has the sign of the number divided.";
            }
        }

        private string Pair()
        {
            string what = i.Op == Op.Mulw ? $"Multiplies {_rs} and {_rd}" : $"Divides {_rs} by {_rd}";
            (string first, string second) = i.Op == Op.Mulw ? ("low word", "high word") : ("quotient", "remainder");
            return i.Rd == i.Rs
                ? $"{what}. There is room for one of the two results only: the {first} goes into {_rd}."
                : $"{what} and keeps both results: the {first} goes into {_rd}, the {second} into {_rs}.";
        }

        private string Shift()
        {
            if (_registerForm)
            {
                string way = i.Op == Op.Shr ? "right" : "left";
                string other = i.Op == Op.Shr ? "left" : "right";
                return i.Op == Op.Rol
                    ? $"Rotates {_rd} left by the number in the lowest 3 trits of {_rs} (-13 to 13). What leaves at one end comes in at the other."
                    : $"Shifts {_rd} {way} by the number in the lowest 3 trits of {_rs} (-13 to 13). Negative numbers shift {other}.";
            }
            int count = T3.Mask(i.Imm, 13);
            count = i.Op == Op.Shr ? -count : count;
            if (count == 0)
            {
                return i.Rd == i.Rs ? $"Moves {_rs} by 0 trits, so its value stays." : $"Moves {_rs} by 0 trits, which copies it into {_rd}.";
            }
            int size = Math.Abs(count);
            string trits = size == 1 ? "1 trit" : $"{size} trits";
            string direction = count > 0 ? "left" : "right";
            if (i.Op == Op.Rol)
            {
                return $"Rotates {_rs} {direction} by {trits}{Result}. What leaves at one end comes in at the other.";
            }
            int factor = 1;
            for (int k = 0; k < size; k++)
            {
                factor *= 3;
            }
            string meaning = count > 0 ? $"multiplies it by {factor}" : $"divides it by {factor} and rounds to the nearest number";
            return $"Shifts {_rs} {direction} by {trits}, which {meaning}{Result}.";
        }

        private string OneOperand()
        {
            string into = $" and puts the result into {_rd}.";
            string from = i.Rd == i.Rs ? "" : $" of {_rs}";
            return i.Op switch
            {
                Op.Neg => i.Rd == i.Rs ? $"Turns the sign of {_rd} by inverting every trit." : $"Inverts every trit of {_rs}, which turns its sign,{into}",
                Op.Abs => i.Rd == i.Rs ? $"Makes {_rd} positive: a negative number turns its sign." : $"Puts the absolute value{from} into {_rd}.",
                Op.Sgn => i.Rd == i.Rs ? $"Replaces {_rd} by its sign: -1, 0 or 1." : $"Puts the sign{from} into {_rd}: -1, 0 or 1.",
                Op.Daa => $"After adding coded decimals, with the sign flag of that sum: takes 10 from every digit of {_rs} that is too large and carries 1 to the next{(i.Rd == i.Rs ? "." : "," + into)}",
                Op.Das => $"After subtracting coded decimals, with the sign flag of that difference: adds 10 to every digit of {_rs} with the wrong sign and borrows 1 from the next{(i.Rd == i.Rs ? "." : "," + into)}",
                Op.Nti => $"Turns every - of {_rs} into + and every other trit into -{(i.Rd == i.Rs ? "." : "," + into)}",
                _ => $"Turns every + of {_rs} into - and every other trit into +{(i.Rd == i.Rs ? "." : "," + into)}",
            };
        }

        private string Jump()
        {
            bool always = i.Rs == (int)Cond.AL;
            if (i.Op == Op.Jmp)
            {
                string target = _registerForm ? $"the address in {_rd}" : At(Target(i.Imm));
                return always ? $"Goes on at {target}." : $"If {Condition()}, goes on at {target}, otherwise with the next instruction.";
            }
            string start = always ? "Calls" : $"If {Condition()}, calls";
            if (!_registerForm)
            {
                return $"{start} {At(Target(i.Imm))}: takes 2 from SP, stores the address of the next instruction there, {_next}, and goes on at the target.";
            }
            string where = i.Rd == (int)Reg.SP ? "the address that was in SP" : $"the address in {_rd}";
            return $"{start} {where}: takes 2 from SP, stores the address of the next instruction there, {_next}, and goes on at the target.";
        }

        private string Pop()
        {
            if (i.Rd == i.Rs)
            {
                return $"Loads the {Unit} at the address in {_rs} into {_rd}. The step of {Step} is lost, because {_rd} keeps what was loaded.";
            }
            return i.Op == Op.Ldp && i.Rs == (int)Reg.SP
                ? $"Pops the top of the stack into {_rd}: loads the word at the address in SP, then adds 2 to SP."
                : $"Loads the {Unit} at the address in {_rs} into {_rd}{Filled}, then adds {Step} to {_rs}.";
        }

        private string Push()
        {
            string stored = i.Rd == i.Rs ? $"the old value of {(_isTryte ? $"{_rd}, its low tryte," : _rd)}" : Stored;
            return i.Op == Op.Stm && i.Rs == (int)Reg.SP
                ? $"Pushes {_rd} onto the stack: takes 2 from SP, then stores {stored} at the address in SP."
                : $"Takes {Step} from {_rs}, then stores {stored} at the address in {_rs}.";
        }

        private string WriteSpecial()
        {
            return (SpecialReg)i.Rs switch
            {
                SpecialReg.Flags => $"Copies the lowest four trits of {_rd} into the flags.",
                SpecialReg.Cyc => $"Keeps the lowest twelve trits of {_rd} as FRAME: the frame in memory that the next page entered into the page guard gets. CYC itself stays.",
                SpecialReg.Cause => $"Writes an entry of the page guard from {_rd}: a page and what a program may do there. CAUSE itself stays.",
                SpecialReg.Efl => $"Copies the lowest four trits of {_rd} into EFL, the flags for the next return from a trap.",
                SpecialReg.Epc => $"Copies {_rd} into EPC, the address for the next return from a trap.",
                SpecialReg.Ivec => $"Copies {_rd} into IVEC, where the vectors for traps and interrupts begin. Its lowest 6 trits become 0.",
                SpecialReg.Cfg => $"Copies the lowest seven trits of {_rd} into CFG, the switches of the processor. With + in trit 8 it also empties both caches.",
                _ => $"Copies {_rd} into {Disassembler.SpecialName(i.Rs)}, a spare place for the kernel.",
            };
        }

        private string Special()
        {
            string name = Disassembler.SpecialName(i.Rs);
            return (SpecialReg)i.Rs switch
            {
                SpecialReg.Flags => "the four flags",
                SpecialReg.Epc => $"{name}, the return address of the last trap,",
                SpecialReg.Efl => $"{name}, the flags at the last trap,",
                SpecialReg.Ivec => $"{name}, where the vectors begin,",
                SpecialReg.Cfg => $"{name}, the switches of the processor,",
                SpecialReg.Cyc => $"{name}, the number of clock cycles so far (its low word),",
                SpecialReg.Cause => $"{name}, the number of the last trap and the page of the last refused access,",
                _ => $"{name}, a spare place for the kernel,",
            };
        }

        private string Difference()
        {
            return !_registerForm && i.Imm < 0 ? $"{First} - ({Second})" : $"{First} - {Second}";
        }

        private string Condition()
        {
            return (Cond)i.Rs switch
            {
                Cond.LT => "the sign flag is - (less)",
                Cond.EQ => "the sign flag is 0 (equal)",
                Cond.GT => "the sign flag is + (greater)",
                Cond.GE => "the sign flag is not - (greater or equal)",
                Cond.NE => "the sign flag is not 0 (not equal)",
                Cond.LE => "the sign flag is not + (less or equal)",
                Cond.CS => "the carry flag is not 0",
                _ => "the carry flag is 0",
            };
        }

        /// <summary>A loaded tryte fills only the lower half of the register.</summary>
        private string Filled => _isTryte ? ", with zeros above it" : "";

        private string Pointer()
        {
            return _registerForm || i.Imm == 0 ? $"the address in {_rs}" : $"the address {_rs} {(i.Imm < 0 ? "-" : "+")} {Math.Abs(i.Imm)}";
        }

        private string Port()
        {
            return _registerForm ? $"the port whose number is in {_rs}" : ports is null ? $"port {i.Imm}" : $"port {i.Imm} ({ports(i.Imm)})";
        }

        private string Constant()
        {
            string? name = i.Form == Form.L ? symbols?.Invoke(i.Imm) : null;
            return name is null ? i.Imm.ToString() : $"{i.Imm} ({name})";
        }

        private string At(int place)
        {
            string? name = symbols?.Invoke(place);
            return name is null ? $"address {place}" : $"{name} (address {place})";
        }

        private int Target(int distance)
        {
            return T3.Wrap18((long)_next + distance);
        }
    }
}
