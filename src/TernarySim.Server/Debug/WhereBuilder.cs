using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Debug;

/// <summary>Describes the present instruction at every level: source, symbol, CPU part, numbers and bus.</summary>
public sealed class WhereBuilder(Computer computer, DebugInfo debug, SourceStore sources, Action sourceLoaded)
{
    /// <summary>
    /// Part of the CPU that does the main work, as search paths below the CPU. The first one that the design has is
    /// taken, so a circuit with another structure still shows the nearest thing.
    /// </summary>
    private static readonly Dictionary<CpuPart, string[]> Places = new Dictionary<CpuPart, string[]>
    {
        [CpuPart.Adder] = ["execute/alu/adder", "execute/alu", "execute"],
        [CpuPart.Decimal] = ["execute/alu/decimal", "execute/alu", "execute"],
        [CpuPart.Logic] = ["execute/alu/logic", "execute/alu", "execute"],
        [CpuPart.Shifter] = ["execute/alu/shifter", "execute/alu", "execute"],
        [CpuPart.MulDiv] = ["execute/muldiv", "execute"],
        [CpuPart.Conditions] = ["execute/condition", "execute"],
        [CpuPart.Target] = ["execute/branch", "execute"],
        [CpuPart.Registers] = ["registers", "decode"],
        [CpuPart.Special] = ["special", "execute"],
        [CpuPart.Trap] = ["execute/trap", "execute"],
        [CpuPart.Bus] = ["memory", "bus"],
        [CpuPart.Control] = ["decode/control", "decode"],
        [CpuPart.Fetch] = ["fetch"],
    };

    private readonly Dictionary<CpuPart, string> _paths = new Dictionary<CpuPart, string>();
    private Design? _design;

    private enum CpuPart
    {
        Adder,
        Logic,
        Decimal,
        Shifter,
        MulDiv,
        Conditions,
        Target,
        Registers,
        Special,
        Trap,
        Bus,
        Control,
        Fetch,
    }

    /// <summary>For the fast engine, which does one whole instruction after the other.</summary>
    /// <param name="cpu">Registers to work out the numbers with.</param>
    /// <param name="design">The circuit the paths must exist in.</param>
    /// <param name="cpuPath">Where the CPU sits in it.</param>
    public WhereInfo Describe(CpuState cpu, Design design, string cpuPath)
    {
        WhereInfo where = Describe(debug.Decode(cpu.Pc), cpu, design, cpuPath);
        return cpu.Halted ? Asleep(where, design, cpuPath) : where;
    }

    /// <summary>For circuits that run: what the instruction does in this clock cycle, and what is on the bus meanwhile.</summary>
    public WhereInfo Describe(CircuitMoment moment, Design design, string cpuPath)
    {
        // Fetch does not know its instruction before the code has arrived. The user may.
        Instruction instruction = moment.Stage == MomentStage.Fetch ? debug.Decode(moment.State.Pc) : moment.Instruction;
        WhereInfo whole = Describe(instruction, moment.State, design, cpuPath);
        // In the cycle in which an interrupt wakes it, the CPU still counts as asleep.
        if (moment.State.Halted && !moment.Pipeline.Execute.Interrupt)
        {
            return Asleep(whole, design, cpuPath);
        }
        (CpuPart part, string text) = moment.Stage switch
        {
            MomentStage.Execute => InExecute(instruction, moment),
            MomentStage.Memory => (CpuPart.Bus, InMemory(instruction, moment)),
            MomentStage.Writeback => (CpuPart.Registers, InWriteback(moment)),
            MomentStage.Decode => (CpuPart.Control, moment.Pipeline.HazardStall
                ? "waits for a register that an older instruction has yet to deliver"
                : $"sets the control lines for {(instruction.IsLegal ? whole.Text.Split(' ')[0] : "an illegal code")}"),
            _ => (CpuPart.Fetch, InFetch(moment)),
        };
        return whole with
        {
            Unit = PathOf(part, design, cpuPath),
            UnitText = text,
            BusText = OnTheBus(moment.Bus),
            BusNote = moment.Bus.Direction != 0 ? "" : WhyQuiet(moment.Pipeline),
            Stage = moment.Stage.ToString().ToLowerInvariant(),
        };
    }

    /// <summary>The address is the one behind HLT, but nothing of that instruction is done while the CPU sleeps.</summary>
    private WhereInfo Asleep(WhereInfo where, Design design, string cpuPath)
    {
        return where with { Unit = PathOf(CpuPart.Control, design, cpuPath), UnitText = "waiting for an interrupt", BusText = "" };
    }

    private WhereInfo Describe(Instruction instruction, CpuState cpu, Design design, string cpuPath)
    {
        int address = cpu.Pc;
        ProgramImage? image = debug.At(address);
        (string Name, int Offset)? symbol = image?.SymbolAt(address);
        (string File, int Line)? line = image?.LineAt(address);
        string? source = line is null ? null : sources.TryLine(image!.Path, line.Value.File, line.Value.Line, sourceLoaded);
        (CpuPart part, string unitText, string? busText) = Explain(instruction, address, cpu);
        return new WhereInfo
        {
            Address = address,
            Text = debug.Disassemble(instruction, address),
            Symbol = symbol?.Name,
            Offset = symbol is null ? 0 : address - image!.Base - symbol.Value.Offset,
            File = line?.File,
            Line = line?.Line,
            Source = source,
            Unit = PathOf(part, design, cpuPath),
            UnitText = unitText,
            BusText = busText ?? $"fetches {(instruction.IsLegal ? Trytes(instruction.Length) : Trytes(1))} at {address} from {Region(address)}",
        };
    }

    /// <summary>What Execute does with an instruction. Loads and stores only get their address there.</summary>
    private (CpuPart Part, string Text) InExecute(Instruction i, CircuitMoment moment)
    {
        CpuState cpu = moment.State;
        if (moment.Pipeline.PageFault)
        {
            return (CpuPart.Trap, "given up: the instruction before it traps");
        }
        if (moment.Pipeline.Execute.Interrupt)
        {
            return (CpuPart.Trap, "an interrupt takes the place of this instruction");
        }
        (CpuPart part, string text, string? _) = Explain(i, cpu.Pc, cpu);
        if (!i.IsLegal || part is not (CpuPart.Bus or CpuPart.Registers))
        {
            // It starts when the last operand has come from memory. A division by zero ends before it has begun.
            bool works = moment.Pipeline.MulDivBusy && !moment.Pipeline.MemoryWaits && (i.Op is Op.Mul or Op.Mulw || (i.Op == Op.Divm ? cpu.Registers[i.Rd + 4] : i.Form == Form.R ? cpu.Registers[i.Rs + 4] : i.Imm) != 0);
            return (part, works ? text + ", one trit per clock cycle" : text);
        }
        // Copies, constants and addresses go through the adder too, if need be with 0 as the other number.
        bool register = i.Form == Form.R;
        int stack = cpu.Registers[(int)Reg.SP + 4];
        int source = cpu.Registers[i.Rs + 4];
        int second = register ? 0 : i.Imm;
        string sum = $"{source} {Signed(second)} = {T3.Wrap18((long)source + second)}";
        string alone = $"0 {Signed(register ? source : i.Imm)} = {(register ? source : i.Imm)}";
        return (CpuPart.Adder, InstructionSet.Get(i.Op).Shape switch
        {
            Shape.Move => $"{alone} for {Disassembler.RegisterName(i.Rd)}",
            Shape.Return => $"SP: {stack} + 2 = {T3.Wrap18(stack + 2L)}",
            Shape.Load or Shape.Store or Shape.Swap => "address " + sum,
            Shape.LoadAbsolute or Shape.StoreAbsolute => alone + ", the address",
            Shape.PortIn or Shape.PortOut => register ? "port " + sum : alone + ", the port",
            _ => text,
        });
    }

    private static string InMemory(Instruction i, CircuitMoment moment)
    {
        if (moment.Pipeline.PageFault)
        {
            return moment.Pipeline.Trap == -5 ? "the page guard refuses it, because the page is only for reading: trap -5"
                : "the page guard refuses it, because it does not know the page: trap -4";
        }
        if (!moment.Accesses)
        {
            return InstructionSet.Get(i.Op).Shape == Shape.Pair ? "nothing to load or store, both results pass through" : "nothing to load or store, the result passes through";
        }
        if (moment.Pipeline.MemoryWaits)
        {
            return moment.Bus.IsCode && moment.Bus.Direction != 0 ? "waits until Fetch has finished with the bus" : "waits for the answer";
        }
        OpInfo info = InstructionSet.Get(i.Op);
        string size = info.IsTryteAccess ? "tryte" : "word";
        return info.Shape switch
        {
            Shape.Swap => $"{moment.Data} is taken, and the old word goes to {Disassembler.RegisterName(i.Rd)}",
            Shape.Load or Shape.LoadAbsolute or Shape.LoadPostInc or Shape.LoadPreDec => $"{size} {moment.Data} has arrived",
            Shape.PortIn => $"{moment.Data} has arrived from the port",
            Shape.PortOut => $"{moment.Data} is taken by the port",
            Shape.Return => $"the return address {moment.Data} has arrived",
            Shape.Jump => $"the return address {moment.Data} is taken",
            _ => $"{size} {(info.IsTryteAccess ? T3.Lo(moment.Data) : moment.Data)} is taken",
        };
    }

    private static string InWriteback(CircuitMoment moment)
    {
        return moment.Writes.Length == 0 ? "no register to write" : string.Join(", ", moment.Writes.Select(((string Register, int Value) w) => $"{w.Register} becomes {w.Value}"));
    }

    private static string InFetch(CircuitMoment moment)
    {
        PipelineSnapshot now = moment.Pipeline;
        int address = moment.State.Pc;
        return now.FetchIsStale ? "waits for the end of a fetch that is no longer wanted"
            : now.FetchWaits ? $"waits for the code at {address}"
            : now.InstructionCache == CacheActivity.Hit ? $"the instruction cache has the code at {address}"
            : now.Fetch.Valid ? $"the code at {address} has arrived" : $"about to ask for the code at {address}";
    }

    private string OnTheBus(BusCycle bus)
    {
        if (bus.Direction == 0)
        {
            return "";
        }
        string wait = bus.IsReady ? "" : ", waits for the answer";
        if (bus.IsCode)
        {
            return $"reads {Trytes(bus.Trytes)} of code at {bus.Address} from {Region(bus.Address)}{wait}";
        }
        // Until the answer is there, the data wires carry nothing that belongs to this address.
        string value = bus.Direction > 0 && !bus.IsReady ? "" : $" {bus.Value}";
        if (bus.IsPort)
        {
            return bus.Direction > 0 ? $"reads{value}{(value.Length > 0 ? " from" : "")} port {bus.Address}, {PortNames.Describe(bus.Address)}{wait}"
                : $"writes{value} to port {bus.Address}, {PortNames.Describe(bus.Address)}{wait}";
        }
        string size = bus.Trytes == 1 ? "tryte" : "word";
        return bus.Direction > 0 ? $"reads {size}{value} at {bus.Address} from {Region(bus.Address)}{wait}"
            : $"writes {size}{value} at {bus.Address} to {Region(bus.Address)}{wait}";
    }

    private static string WhyQuiet(PipelineSnapshot now)
    {
        return now.DataCache == CacheActivity.Hit ? "the data cache has the answer"
            : now.InstructionCache == CacheActivity.Hit ? "the code comes from the instruction cache" : "";
    }

    private (CpuPart Part, string Unit, string? Bus) Explain(Instruction i, int address, CpuState cpu)
    {
        if (!i.IsLegal)
        {
            return (CpuPart.Trap, "not an instruction: traps to vector -1", null);
        }
        if (cpu.Mode > 0 && i.Op is (Op.Hlt or Op.Reti or Op.Sei or Op.Mts or Op.In or Op.Out))
        {
            return (CpuPart.Trap, "not for ordinary programs: traps to vector -3", null);
        }
        int rd = cpu.Registers[i.Rd + 4];
        int rs = cpu.Registers[i.Rs + 4];
        string rdName = Disassembler.RegisterName(i.Rd);
        string rsName = Disassembler.RegisterName(i.Rs);
        bool registers = i.Form == Form.R;
        int next = T3.Wrap18((long)address + i.Length);
        OpInfo info = InstructionSet.Get(i.Op);
        switch (info.Shape)
        {
            case Shape.Move:
                return (CpuPart.Registers, $"{rdName} becomes {(registers ? rs : i.Imm)}", null);
            case Shape.Alu:
            case Shape.Compare:
            case Shape.Unary:
                return ExplainAlu(i, registers ? rd : rs, registers ? rs : i.Imm, cpu.S, cpu.C);
            case Shape.SetCond:
            {
                bool holds = Semantics.Holds((Cond)i.Rs, cpu.S, cpu.C);
                return (CpuPart.Conditions, $"{Condition((Cond)i.Rs, cpu)}, so {rdName} becomes {(holds ? 1 : 0)}", null);
            }
            case Shape.Jump:
            {
                Cond cond = (Cond)i.Rs;
                bool holds = Semantics.Holds(cond, cpu.S, cpu.C);
                int target = registers ? rd : T3.Wrap18((long)next + i.Imm);
                string sum = registers ? $"target {target} from {rdName}" : $"{next} {Signed(i.Imm)} = {target}";
                if (cond != Cond.AL)
                {
                    sum = holds ? $"{Condition(cond, cpu)}: jumps, {sum}" : $"{Condition(cond, cpu)}: does not jump";
                }
                string? push = i.Op == Op.Call && holds
                    ? $"writes the return address {next} at {T3.Wrap18(cpu.Registers[(int)Reg.SP + 4] - 2L)} to {Region(cpu.Registers[(int)Reg.SP + 4] - 2)}"
                    : null;
                return (cond == Cond.AL ? CpuPart.Target : CpuPart.Conditions, sum, push);
            }
            case Shape.Return:
            {
                bool holds = Semantics.Holds((Cond)i.Rs, cpu.S, cpu.C);
                int stack = cpu.Registers[(int)Reg.SP + 4];
                return holds
                    ? (CpuPart.Bus, $"returns to {computer.Memory.ReadWord(stack)}", Reads(stack, false))
                    : (CpuPart.Conditions, $"{Condition((Cond)i.Rs, cpu)}: does not return", null);
            }
            case Shape.ThreeWay:
            {
                string way = cpu.S < 0 ? $"S is -: goes to {T3.Wrap18((long)next + i.ImmLow)}"
                    : cpu.S > 0 ? $"S is +: goes to {T3.Wrap18((long)next + i.ImmHigh)}" : "S is 0: goes on with the next instruction";
                return (CpuPart.Conditions, way, null);
            }
            case Shape.CountLoop:
            {
                int left = T3.Wrap18(rd - 1L);
                string then = left == 0 ? "the loop ends" : $"jumps to {T3.Wrap18((long)next + i.Imm)}";
                return (CpuPart.Adder, $"{rd} - 1 = {left}: {then}", null);
            }
            case Shape.Load:
            {
                int from = registers ? rs : T3.Wrap18((long)rs + i.Imm);
                return (CpuPart.Bus, Address(rsName, rs, registers ? 0 : i.Imm, from), Reads(from, info.IsTryteAccess));
            }
            case Shape.Swap:
            {
                int place = registers ? rs : T3.Wrap18((long)rs + i.Imm);
                return (CpuPart.Bus, Address(rsName, rs, registers ? 0 : i.Imm, place), $"{Reads(place, false)}, then {Writes(place, rd, false)}");
            }
            case Shape.Store:
            {
                int to = registers ? rs : T3.Wrap18((long)rs + i.Imm);
                return (CpuPart.Bus, Address(rsName, rs, registers ? 0 : i.Imm, to), Writes(to, rd, info.IsTryteAccess));
            }
            case Shape.LoadAbsolute:
                return (CpuPart.Bus, $"address {i.Imm}", Reads(i.Imm, info.IsTryteAccess));
            case Shape.StoreAbsolute:
                return (CpuPart.Bus, $"address {i.Imm}", Writes(i.Imm, rd, info.IsTryteAccess));
            case Shape.LoadPostInc:
                return (CpuPart.Bus, $"{rsName}: {rs} + {Step(info)} = {T3.Wrap18((long)rs + Step(info))}", Reads(rs, info.IsTryteAccess));
            case Shape.StorePostInc:
                return (CpuPart.Bus, $"{rsName}: {rs} + {Step(info)} = {T3.Wrap18((long)rs + Step(info))}", Writes(rs, rd, info.IsTryteAccess));
            case Shape.LoadPreDec:
            {
                int from = T3.Wrap18((long)rs - Step(info));
                return (CpuPart.Bus, $"{rsName}: {rs} - {Step(info)} = {from}", Reads(from, info.IsTryteAccess));
            }
            case Shape.StorePreDec:
            {
                int to = T3.Wrap18((long)rs - Step(info));
                return (CpuPart.Bus, $"{rsName}: {rs} - {Step(info)} = {to}", Writes(to, rd, info.IsTryteAccess));
            }
            case Shape.PortIn:
            {
                int port = registers ? rs : i.Imm;
                return (CpuPart.Bus, $"port {port}", $"reads port {port}, {PortNames.Describe(port)}");
            }
            case Shape.PortOut:
            {
                int port = registers ? rs : i.Imm;
                return (CpuPart.Bus, $"port {port}", $"writes {rd} to port {port}, {PortNames.Describe(port)}");
            }
            case Shape.Trap:
            {
                // A vector number has four trits.
                int number = T3.Mask(i.Imm, 40);
                return (CpuPart.Trap, $"{cpu.Ivec} + 9 × {number} = {T3.Wrap18(cpu.Ivec + (9L * number))}", null);
            }
            case Shape.Pair:
            {
                (int first, AluResult second) = Semantics.Pair(i.Op, rs, rd);
                string both = second.DivideByZero ? $"{rs} / 0: traps to vector -2"
                    : i.Op == Op.Mulw ? $"{rs} × {Bracket(rd)}: low word {first}, high word {second.Value}" : $"{rs} / {Bracket(rd)} = {first} and leaves {second.Value}";
                return (CpuPart.MulDiv, both, null);
            }
            case Shape.SetInterrupt:
                return (CpuPart.Special, T3.GetTrit(i.Rs, 0) > 0 ? "interrupts on" : "interrupts off", null);
            case Shape.ReadSpecial:
                return (CpuPart.Special, $"copies {Disassembler.SpecialName(i.Rs)} into {rdName}", null);
            case Shape.WriteSpecial:
                return (CpuPart.Special, $"copies {rdName} = {rd} into {Disassembler.SpecialName(i.Rs)}", null);
            default:
                return i.Op switch
                {
                    Op.Hlt => (CpuPart.Control, "will wait for an interrupt", null),
                    Op.Reti => (CpuPart.Special, $"returns to {cpu.Epc}", null),
                    _ => (CpuPart.Control, "does nothing", null),
                };
        }
    }

    private static (CpuPart Part, string Unit, string? Bus) ExplainAlu(Instruction i, int a, int b, int sign, int carry)
    {
        AluResult result = Semantics.Alu(i.Op, a, b, sign, carry);
        if (result.DivideByZero)
        {
            return (CpuPart.MulDiv, $"{a} / 0: traps to vector -2", null);
        }
        int y = result.Value;
        string overflow = result.C != 0 ? $", carry {(result.C > 0 ? "+" : "-")}" : "";
        string order = result.S < 0 ? "less" : result.S > 0 ? "greater" : "equal";
        return i.Op switch
        {
            Op.Add => (CpuPart.Adder, $"{a} {Signed(b)} = {y}{overflow}", null),
            Op.Sub => (CpuPart.Adder, $"{a} - {Bracket(b)} = {y}{overflow}", null),
            Op.Adc => (CpuPart.Adder, $"{a} {Signed(b)} with carry {carry} = {y}{overflow}", null),
            Op.Sbb => (CpuPart.Adder, $"{a} - {Bracket(b)} with borrow {carry} = {y}{overflow}", null),
            Op.Cmp => (CpuPart.Adder, $"{a} compared with {b}: {order}", null),
            Op.Neg => (CpuPart.Adder, $"0 - {Bracket(b)} = {y}, every trit inverted", null),
            Op.Abs => (CpuPart.Logic, $"absolute value of {b} = {y}", null),
            Op.Sgn => (CpuPart.Logic, $"sign of {b} = {y}", null),
            Op.And when a == b => (CpuPart.Logic, $"tests {a}: {(a < 0 ? "negative" : a > 0 ? "positive" : "zero")}", null),
            Op.And => (CpuPart.Logic, $"minimum of {a} and {b}, trit by trit = {y}", null),
            Op.Or => (CpuPart.Logic, $"maximum of {a} and {b}, trit by trit = {y}", null),
            Op.Xor => (CpuPart.Logic, $"{a} and {b} added without carries = {y}", null),
            Op.Msk => (CpuPart.Logic, $"{a} masked with {b} = {y}", null),
            Op.Dot => (CpuPart.Logic, $"sum of the 18 products of {a} and {b}, trit by trit = {y}", null),
            Op.Cns => (CpuPart.Logic, $"trits where {a} and {b} agree = {y}", null),
            Op.Daa => (CpuPart.Decimal, $"digits of {b} after an addition put right = {y}{overflow}", null),
            Op.Das => (CpuPart.Decimal, $"digits of {b} after a subtraction put right = {y}{overflow}", null),
            Op.Nti or Op.Pti => (CpuPart.Logic, $"{i.Op.ToString().ToUpperInvariant()} of {b} = {y}", null),
            Op.Shl => (CpuPart.Shifter, $"{a} shifted left by {T3.ShiftCount(b)} = {y}", null),
            Op.Shr => (CpuPart.Shifter, $"{a} shifted right by {T3.ShiftCount(b)} = {y}", null),
            Op.Rol => (CpuPart.Shifter, $"{a} rotated left by {T3.ShiftCount(b)} = {y}", null),
            Op.Mul => (CpuPart.MulDiv, $"{a} × {Bracket(b)} = {y}{(result.C != 0 ? " (low word)" : "")}", null),
            Op.Mulh => (CpuPart.MulDiv, $"high word of {a} × {Bracket(b)} = {y}", null),
            Op.Div => (CpuPart.MulDiv, $"{a} / {Bracket(b)} = {y}", null),
            _ => (CpuPart.MulDiv, $"{a} / {Bracket(b)} leaves {y}", null),
        };
    }

    private string PathOf(CpuPart part, Design design, string cpuPath)
    {
        if (!ReferenceEquals(design, _design))
        {
            _design = design;
            _paths.Clear();
        }
        if (_paths.TryGetValue(part, out string? known))
        {
            return known;
        }
        string prefix = cpuPath.Length == 0 ? "" : cpuPath + "/";
        string found = cpuPath;
        foreach (string place in Places[part])
        {
            // The CPU may keep its stages one level down, in a part called core.
            string? path = ((string[])[prefix + place, prefix + "core/" + place]).FirstOrDefault((string p) => design.TryFind(p) is not null);
            if (path is not null)
            {
                found = path;
                break;
            }
        }
        _paths[part] = found;
        return found;
    }

    private string Reads(int address, bool tryte)
    {
        int value = tryte ? computer.Memory.ReadTryte(address) : computer.Memory.ReadWord(address);
        return $"reads {(tryte ? "tryte" : "word")} {value} at {address} from {Region(address)}";
    }

    private string Writes(int address, int value, bool tryte)
    {
        return $"writes {(tryte ? "tryte" : "word")} {(tryte ? T3.Lo(value) : value)} at {address} to {Region(address)}";
    }

    private string Region(int address)
    {
        if (address is >= -MemorySystem.RamMax and <= MemorySystem.RamMax)
        {
            return "RAM";
        }
        if (address is >= MemorySystem.UpperMin and <= MemorySystem.UpperMax)
        {
            return computer.Memory.HasUpper ? "upper RAM" : "nowhere";
        }
        if (Math.Abs((long)address - MemorySystem.RomCentre) <= MemorySystem.RomMax)
        {
            return "ROM";
        }
        return Math.Abs((long)address - MemorySystem.VramCentre) <= MemorySystem.VramMax ? "video memory" : "nowhere";
    }

    private static string Address(string register, int value, int offset, int result)
    {
        return offset == 0 ? $"address {result} from {register}" : $"address {value} {Signed(offset)} = {result}";
    }

    private static string Condition(Cond cond, CpuState cpu)
    {
        string s = cpu.S < 0 ? "-" : cpu.S > 0 ? "+" : "0";
        return cond is Cond.CS or Cond.CC ? $"C is {(cpu.C < 0 ? "-" : cpu.C > 0 ? "+" : "0")}" : $"S is {s}";
    }

    private static int Step(OpInfo info)
    {
        return info.IsTryteAccess ? 1 : 2;
    }

    private static string Signed(int value)
    {
        return value < 0 ? $"- {-(long)value}" : $"+ {value}";
    }

    private static string Bracket(int value)
    {
        return value < 0 ? $"({value})" : value.ToString();
    }

    private static string Trytes(int count)
    {
        return count == 1 ? "1 tryte" : $"{count} trytes";
    }
}
