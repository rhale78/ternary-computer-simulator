using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>What the instruction card says an instruction reads and writes is held against what the engine really does.</summary>
public sealed class EffectsTests
{
    private const int Place0 = 1000;
    private const int Rounds = 6;

    private readonly Random _random = new(2512);
    private readonly Computer _computer = Asm.NewComputer(cfg: 121);

    /// <summary>All operations with all registers, except the ports, whose devices would answer differently each time.</summary>
    private static IEnumerable<(OpInfo Info, Form Form)> Operations()
    {
        return InstructionSet.All.SelectMany((OpInfo info) => Enum.GetValues<Form>().Where(info.Allows).Select((Form form) => (info, form)))
            .Where(((OpInfo Info, Form) o) => o.Info.Op is not (Op.In or Op.Out));
    }

    [Fact]
    public void NothingIsWrittenThatIsNotNamed()
    {
        FastEngine engine = new(_computer);
        int cases = 0;
        foreach ((OpInfo info, Form form) in Operations())
        {
            for (int rd = -4; rd <= 4; rd++)
            {
                for (int rs = -4; rs <= 4; rs++)
                {
                    for (int round = 0; round < Rounds; round++)
                    {
                        Instruction i = Prepare(info, form, rd, rs);
                        CpuState before = Copy(_computer.Cpu);
                        Place[] expected = Effects.WritesNow(i, before.Registers, before.S, before.C);
                        int[] memory = expected.Select((Place p) => Read(p, before)).ToArray();
                        short[]? ram = round == 0 && rd == rs ? (short[])_computer.Memory.Ram.Clone() : null;
                        engine.Step();
                        List<Place> changed = Changed(before, _computer.Cpu, i);
                        for (int k = 0; k < expected.Length; k++)
                        {
                            if (expected[k].Kind == PlaceKind.Memory && Read(expected[k], before) != memory[k])
                            {
                                changed.Add(expected[k]);
                            }
                        }
                        Assert.True(changed.All(expected.Contains), $"{Disassembler.Format(i, Place0)} changed {string.Join(", ", changed.Except(expected))}");
                        if (ram is not null)
                        {
                            CheckRam(ram, expected, before, i);
                        }
                        cases++;
                    }
                }
            }
        }
        Assert.True(cases > 20_000);
    }

    [Fact]
    public void EveryNamedPlaceChangesForSomeState()
    {
        FastEngine engine = new(_computer);
        foreach ((OpInfo info, Form form) in Operations())
        {
            for (int rs = -4; rs <= 4; rs++)
            {
                int rd = rs == 4 ? -4 : rs + 1;
                HashSet<Place> changed = [];
                Instruction any = new(info.Op, form, rd, rs, 0);
                HashSet<Place> wanted = [];
                for (int round = 0; round < 60; round++)
                {
                    Instruction i = Prepare(info, form, rd, rs);
                    CpuState before = Copy(_computer.Cpu);
                    Place[] expected = Effects.WritesNow(i, before.Registers, before.S, before.C);
                    int[] memory = expected.Select((Place p) => Read(p, before)).ToArray();
                    engine.Step();
                    changed.UnionWith(Changed(before, _computer.Cpu, i).Select(WithoutAddress));
                    changed.UnionWith(expected.Where((Place p, int k) => p.Kind == PlaceKind.Memory && Read(p, before) != memory[k]).Select(WithoutAddress));
                    wanted.UnionWith(expected.Where(IsSettled).Select(WithoutAddress));
                }
                Assert.True(wanted.SetEquals(changed), $"{info.Name} {form} {rd} {rs}: {string.Join(", ", wanted.Except(changed))}");
                Assert.Equal(Effects.Writes(any).Count(IsSettled), wanted.Count);
            }
        }
    }

    [Fact]
    public void OnlyWhatIsNamedAsReadHasAnyInfluence()
    {
        FastEngine engine = new(_computer);
        foreach ((OpInfo info, Form form) in Operations())
        {
            for (int rs = -4; rs <= 4; rs++)
            {
                int rd = rs == 4 ? -4 : rs + 1;
                if (info.Op == Op.Mfs && (SpecialReg)rs == SpecialReg.Cyc)
                {
                    // The cycle counter is another one each time.
                    continue;
                }
                HashSet<Place> missing = [.. Effects.Reads(new Instruction(info.Op, form, rd, rs, 0)).Select(WithoutAddress)];
                for (int round = 0; round < 60; round++)
                {
                    Instruction i = Prepare(info, form, rd, rs);
                    CpuState start = Copy(_computer.Cpu);
                    Place[] reads = Effects.Reads(i);
                    int[] one = Outcome(engine, i, start, start);

                    // Everything else gets another value.
                    CpuState other = Copy(start);
                    Randomize(other, i);
                    foreach (Place read in reads)
                    {
                        Set(other, read, Get(start, read));
                    }
                    other.Pc = Place0;
                    int[] two = Outcome(engine, i, other, start);
                    Assert.True(one.SequenceEqual(two), $"{Disassembler.Format(i, Place0)}: something that is not named has an influence");

                    foreach (Place read in reads.Where((Place p) => p.Kind != PlaceKind.Memory && missing.Contains(p)).ToArray())
                    {
                        CpuState third = Copy(start);
                        CpuState fresh = Copy(start);
                        Randomize(fresh, i);
                        Set(third, read, Get(fresh, read));
                        if (Get(third, read) != Get(start, read) && !Outcome(engine, i, third, start).SequenceEqual(one))
                        {
                            missing.Remove(read);
                        }
                    }
                }
                missing.RemoveWhere((Place p) => p.Kind == PlaceKind.Memory || p is { Kind: PlaceKind.Special, Number: (int)SpecialReg.Cyc });
                Assert.True(missing.Count == 0, $"{info.Name} {form} rd {rd} rs {rs}: {string.Join(", ", missing)} has no influence");
            }
        }
    }

    [Fact]
    public void TheMemoryNamedAsReadIsWhatIsLoaded()
    {
        FastEngine engine = new(_computer);
        foreach ((OpInfo info, Form form) in Operations())
        {
            for (int round = 0; round < 20; round++)
            {
                Instruction i = Prepare(info, form, 1, -1);
                if (info.Op == Op.Ret)
                {
                    i = i with { Rs = 0 };
                    new Asm(_computer.Memory, Place0).Put(i);
                }
                Place? memory = Effects.Reads(i).Cast<Place?>().FirstOrDefault((Place? p) => p!.Value.Kind == PlaceKind.Memory);
                if (memory is null)
                {
                    continue;
                }
                CpuState before = Copy(_computer.Cpu);
                int value = _random.Next(-9000, 9000);
                int address = memory.Value.AddressWith(before.Registers);
                if (memory.Value.IsTryte)
                {
                    _computer.Memory.WriteTryte(address, value);
                }
                else
                {
                    value *= 1000;
                    _computer.Memory.WriteWord(address, value);
                }
                engine.Step();
                Assert.Equal(value, info.Op == Op.Ret ? _computer.Cpu.Pc : _computer.Cpu.Registers[1 + 4]);
            }
        }
    }

    private Instruction Prepare(OpInfo info, Form form, int rd, int rs)
    {
        int imm = form == Form.R ? 0 : _random.Next(-300, 301);
        if (info.Shape is Shape.LoadAbsolute or Shape.StoreAbsolute)
        {
            imm = _random.Next(5000, 300_000);
        }
        if (info.Op == Op.Br3)
        {
            imm = T3.Join(_random.Next(-3000, 3001), _random.Next(-3000, 3001));
        }
        if (info.Op == Op.Int)
        {
            imm = _random.Next(1, 41);
        }
        if (info.Op is Op.Div or Op.Mod or Op.Mul && imm == 0)
        {
            imm = 7;
        }
        Instruction i = new(info.Op, form, rd, rs, imm);
        Randomize(_computer.Cpu, i);
        for (int address = -4; address <= 4; address++)
        {
            foreach (int register in (int[])[rd, rs, -4])
            {
                _computer.Memory.WriteTryte(_computer.Cpu.Registers[register + 4] + imm + address, _random.Next(-9841, 9842));
                _computer.Memory.WriteTryte(_computer.Cpu.Registers[register + 4] + address, _random.Next(-9841, 9842));
            }
            if (info.Shape is Shape.LoadAbsolute or Shape.StoreAbsolute)
            {
                _computer.Memory.WriteTryte(imm + address, _random.Next(-9841, 9842));
            }
        }
        new Asm(_computer.Memory, Place0).Put(i);
        return i;
    }

    /// <summary>Addresses stay in RAM and far from the program. For arithmetic the whole range counts.</summary>
    private void Randomize(CpuState cpu, Instruction i)
    {
        bool wide = InstructionSet.Get(i.Op).Shape is Shape.Alu or Shape.Compare or Shape.Unary;
        for (int r = 0; r < 9; r++)
        {
            int value = wide && _random.Next(2) == 0 ? _random.Next(-T3.WordMax, T3.WordMax + 1) : _random.Next(5000, 300_000);
            cpu.Registers[r] = wide && _random.Next(4) == 0 ? _random.Next(1, 14) : value;
        }
        if (i.Op is Op.Daa or Op.Das && _random.Next(4) == 0)
        {
            // Only a word of 0 lets them change S, which a program has set right before.
            cpu.Registers[i.Rs + 4] = 0;
        }
        cpu.S = _random.Next(-1, 2);
        cpu.C = _random.Next(-1, 2);
        cpu.I = _random.Next(-1, 2);
        cpu.Mode = _random.Next(-1, 1);
        cpu.Epc = _random.Next(5000, 300_000);
        cpu.Efl = _random.Next(-40, 41);
        cpu.Cause = _random.Next(-9, -5);
        cpu.Ivec = 729 * _random.Next(-900, -100);
        cpu.Scratch0 = _random.Next(5000, 300_000);
        cpu.Scratch1 = _random.Next(5000, 300_000);
        // Without the guard, which would refuse, and with the switches in any position.
        cpu.Cfg = _random.Next(-121, 122);
        cpu.Pc = Place0;
        cpu.Halted = false;
    }

    /// <summary>The values that the instruction leaves in the places it writes, and where it goes.</summary>
    private int[] Outcome(FastEngine engine, Instruction i, CpuState state, CpuState addresses)
    {
        state.CopyTo(_computer.Cpu);
        foreach (Place p in Effects.Writes(i).Where((Place p) => p.Kind == PlaceKind.Memory))
        {
            _computer.Memory.WriteWord(p.AddressWith(addresses.Registers), 0);
        }
        engine.Step();
        CpuState after = _computer.Cpu;
        return [.. Effects.Writes(i).Select((Place p) => p.Kind == PlaceKind.Memory ? Read(p, addresses) : Get(after, p)), after.Pc, after.GuardNext, after.Frame, .. after.Guard];
    }

    private void CheckRam(short[] before, Place[] expected, CpuState state, Instruction i)
    {
        HashSet<int> allowed = [];
        foreach (Place p in expected.Where((Place p) => p.Kind == PlaceKind.Memory))
        {
            int address = p.AddressWith(state.Registers);
            allowed.Add(address);
            if (!p.IsTryte)
            {
                allowed.Add(address + 1);
            }
        }
        short[] now = _computer.Memory.Ram;
        int from = 0;
        while (from < now.Length)
        {
            int same = now.AsSpan(from).CommonPrefixLength(before.AsSpan(from));
            from += same;
            if (from < now.Length)
            {
                Assert.True(allowed.Contains(from - MemorySystem.RamMax), $"{Disassembler.Format(i, Place0)} wrote to {from - MemorySystem.RamMax}");
                from++;
            }
        }
    }

    /// <summary>The page guard has no value to compare here, and what is written to memory is looked at separately.</summary>
    private static bool IsSettled(Place p)
    {
        return p.Kind is not PlaceKind.Guard;
    }

    private static Place WithoutAddress(Place p)
    {
        return p.Kind == PlaceKind.Memory ? new Place(PlaceKind.Memory, 0) : p;
    }

    private int Read(Place p, CpuState state)
    {
        if (p.Kind != PlaceKind.Memory)
        {
            return 0;
        }
        int address = p.AddressWith(state.Registers);
        return p.IsTryte ? _computer.Memory.ReadTryte(address) : _computer.Memory.ReadWord(address);
    }

    private static List<Place> Changed(CpuState before, CpuState after, Instruction i)
    {
        List<Place> places = [];
        for (int r = -4; r <= 4; r++)
        {
            places.Add(new Place(PlaceKind.Register, r));
            if (r != (int)SpecialReg.Cyc && r != (int)SpecialReg.Flags)
            {
                places.Add(new Place(PlaceKind.Special, r));
            }
        }
        for (int f = 0; f < 4; f++)
        {
            places.Add(new Place(PlaceKind.Flag, f));
        }
        List<Place> changed = places.Where((Place p) => Get(before, p) != Get(after, p)).ToList();
        if (after.Pc != Place0 + i.Length)
        {
            changed.Add(Place.Pc);
        }
        return changed;
    }

    private static int Get(CpuState cpu, Place p)
    {
        return (p.Kind, p.Number) switch
        {
            (PlaceKind.Register, int r) => cpu.Registers[r + 4],
            (PlaceKind.Flag, 0) => cpu.S,
            (PlaceKind.Flag, 1) => cpu.C,
            (PlaceKind.Flag, 2) => cpu.I,
            (PlaceKind.Flag, 3) => cpu.Mode,
            (PlaceKind.Special, (int)SpecialReg.Epc) => cpu.Epc,
            (PlaceKind.Special, (int)SpecialReg.Efl) => cpu.Efl,
            (PlaceKind.Special, (int)SpecialReg.Ivec) => cpu.Ivec,
            (PlaceKind.Special, (int)SpecialReg.Cfg) => cpu.Cfg,
            (PlaceKind.Special, (int)SpecialReg.Cause) => cpu.Cause,
            (PlaceKind.Special, (int)SpecialReg.Scr0) => cpu.Scratch0,
            (PlaceKind.Special, (int)SpecialReg.Scr1) => cpu.Scratch1,
            _ => 0,
        };
    }

    private static void Set(CpuState cpu, Place p, int value)
    {
        switch (p.Kind, p.Number)
        {
            case (PlaceKind.Register, int r): cpu.Registers[r + 4] = value; break;
            case (PlaceKind.Flag, 0): cpu.S = value; break;
            case (PlaceKind.Flag, 1): cpu.C = value; break;
            case (PlaceKind.Flag, 2): cpu.I = value; break;
            case (PlaceKind.Flag, 3): cpu.Mode = value; break;
            case (PlaceKind.Special, (int)SpecialReg.Epc): cpu.Epc = value; break;
            case (PlaceKind.Special, (int)SpecialReg.Efl): cpu.Efl = value; break;
            case (PlaceKind.Special, (int)SpecialReg.Ivec): cpu.Ivec = value; break;
            case (PlaceKind.Special, (int)SpecialReg.Cfg): cpu.Cfg = value; break;
            case (PlaceKind.Special, (int)SpecialReg.Cause): cpu.Cause = value; break;
            case (PlaceKind.Special, (int)SpecialReg.Scr0): cpu.Scratch0 = value; break;
            case (PlaceKind.Special, (int)SpecialReg.Scr1): cpu.Scratch1 = value; break;
        }
    }

    private static CpuState Copy(CpuState cpu)
    {
        CpuState copy = new();
        cpu.CopyTo(copy);
        return copy;
    }
}
