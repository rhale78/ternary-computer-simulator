using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>A slow interpreter written straight from docs/spec/01-isa.md, to compare the fast engine with.</summary>
internal static class ReferenceCpu
{
    public static void Step(Computer computer)
    {
        CpuState cpu = computer.Cpu;
        MemorySystem memory = computer.Memory;
        int pc = cpu.Pc;
        Instruction i = Instruction.Decode((short)memory.ReadTryte(pc), (short)memory.ReadTryte(pc + 1), (short)memory.ReadTryte(pc + 2));
        int next = T3.Wrap18(pc + i.Length);
        bool reg = i.Form == Form.R;
        int rd = Get(cpu, i.Rd);
        int rs = Get(cpu, i.Rs);
        cpu.Instructions++;
        cpu.Pc = next;
        if (!i.IsLegal)
        {
            Trap(cpu, -1, pc);
            return;
        }
        bool holds = Semantics.Holds((Cond)i.Rs, cpu.S, cpu.C);
        int target = reg ? rd : T3.Wrap18((long)next + i.Imm);
        int step = InstructionSet.Get(i.Op).IsTryteAccess ? 1 : 2;
        if (cpu.Mode > 0 && i.Op is Op.Hlt or Op.Reti or Op.Sei or Op.Mts or Op.In or Op.Out)
        {
            // An ordinary program.
            Trap(cpu, -3, pc);
            return;
        }
        switch (i.Op)
        {
            case Op.Nop:
                break;
            case Op.Hlt:
                cpu.Halted = true;
                break;
            case Op.Int:
                Trap(cpu, T3.Mask(i.Imm, 40), next);
                break;
            case Op.Reti:
                cpu.Pc = cpu.Epc;
                cpu.Flags = cpu.Efl;
                break;
            case Op.Sei:
                cpu.I = T3.GetTrit(i.Rs, 0);
                break;
            case Op.Mfs:
                Set(cpu, i.Rd, (SpecialReg)i.Rs switch
                {
                    SpecialReg.Flags => cpu.Flags,
                    SpecialReg.Epc => cpu.Epc,
                    SpecialReg.Efl => cpu.Efl,
                    SpecialReg.Ivec => cpu.Ivec,
                    SpecialReg.Cfg => cpu.Cfg,
                    SpecialReg.Cyc => T3.Wrap18(cpu.Cycles),
                    SpecialReg.Cause => cpu.Cause,
                    SpecialReg.Scr0 => cpu.Scratch0,
                    _ => cpu.Scratch1,
                });
                break;
            case Op.Mts:
                switch ((SpecialReg)i.Rs)
                {
                    case SpecialReg.Flags: cpu.Flags = rd; break;
                    case SpecialReg.Epc: cpu.Epc = rd; break;
                    case SpecialReg.Efl: cpu.Efl = T3.FromTrits(LowTrits(rd, 4)); break;
                    case SpecialReg.Ivec: cpu.Ivec = rd - T3.FromTrits(LowTrits(rd, 6)); break;
                    // 2026-12-26: seven trits instead of six, MAP is the last.
                    case SpecialReg.Cfg: cpu.Cfg = T3.FromTrits(LowTrits(rd, 7)); break;
                    case SpecialReg.Cyc: cpu.Frame = T3.FromTrits(LowTrits(rd, 12)); break;
                    case SpecialReg.Cause:
                        if (T3.GetTrit(rd, 0) < 0)
                        {
                            Array.Fill(cpu.Guard, CpuState.NoPage);
                        }
                        else
                        {
                            sbyte[] trits = LowTrits(rd, 18);
                            int entry = trits[6] + (3 * trits[7]) + (9 * cpu.GuardNext) + 13;
                            cpu.Frames[entry] = cpu.Frame;
                            cpu.Guard[entry] = rd - T3.FromTrits(LowTrits(rd, 6)) + trits[0];
                            cpu.GuardNext = T3.Mask(cpu.GuardNext + 1, 1);
                        }
                        break;
                    case SpecialReg.Scr0: cpu.Scratch0 = rd; break;
                    case SpecialReg.Scr1: cpu.Scratch1 = rd; break;
                }
                break;
            case Op.Set:
                Set(cpu, i.Rd, holds ? 1 : 0);
                break;
            case Op.Jmp:
                cpu.Pc = holds ? target : next;
                break;
            case Op.Call:
                if (holds)
                {
                    int sp = T3.Wrap18(cpu.Registers[0] - 2);
                    memory.WriteWord(sp, next);
                    cpu.Registers[0] = sp;
                    cpu.Pc = target;
                }
                break;
            case Op.Ret:
                if (holds)
                {
                    cpu.Pc = memory.ReadWord(cpu.Registers[0]);
                    cpu.Registers[0] = T3.Wrap18(cpu.Registers[0] + 2);
                }
                break;
            case Op.Br3:
                cpu.Pc = cpu.S == 0 ? next : T3.Wrap18((long)next + (cpu.S < 0 ? i.ImmLow : i.ImmHigh));
                break;
            case Op.Djnz:
                int left = T3.Wrap18(rd - 1);
                Set(cpu, i.Rd, left);
                cpu.Pc = left != 0 ? target : next;
                break;
            case Op.Ld:
                Set(cpu, i.Rd, memory.ReadWord(T3.Wrap18((long)rs + i.Imm)));
                break;
            case Op.Swp:
            {
                int address = T3.Wrap18((long)rs + i.Imm);
                Set(cpu, i.Rd, memory.ReadWord(address));
                memory.WriteWord(address, rd);
                break;
            }
            case Op.St:
                memory.WriteWord(T3.Wrap18((long)rs + i.Imm), rd);
                break;
            case Op.Ldt:
                Set(cpu, i.Rd, memory.ReadTryte(T3.Wrap18((long)rs + i.Imm)));
                break;
            case Op.Stt:
                memory.WriteTryte(T3.Wrap18((long)rs + i.Imm), T3.Lo(rd));
                break;
            case Op.Lda:
                Set(cpu, i.Rd, memory.ReadWord(i.Imm));
                break;
            case Op.Sta:
                memory.WriteWord(i.Imm, rd);
                break;
            case Op.Ldta:
                Set(cpu, i.Rd, memory.ReadTryte(i.Imm));
                break;
            case Op.Stta:
                memory.WriteTryte(i.Imm, T3.Lo(rd));
                break;
            case Op.Ldp:
            case Op.Ldtp:
            case Op.Ldm:
            case Op.Ldtm:
            {
                bool before = i.Op is Op.Ldm or Op.Ldtm;
                int address = before ? T3.Wrap18(rs - step) : rs;
                int value = step == 1 ? memory.ReadTryte(address) : memory.ReadWord(address);
                Set(cpu, i.Rs, before ? address : T3.Wrap18(rs + step));
                Set(cpu, i.Rd, value);
                break;
            }
            case Op.Stp:
            case Op.Sttp:
            case Op.Stm:
            case Op.Sttm:
            {
                bool before = i.Op is Op.Stm or Op.Sttm;
                int address = before ? T3.Wrap18(rs - step) : rs;
                if (step == 1)
                {
                    memory.WriteTryte(address, T3.Lo(rd));
                }
                else
                {
                    memory.WriteWord(address, rd);
                }
                Set(cpu, i.Rs, before ? address : T3.Wrap18(rs + step));
                break;
            }
            case Op.Mulw:
            case Op.Divm:
            {
                if (i.Op == Op.Divm && rd == 0)
                {
                    Trap(cpu, -2, pc);
                    break;
                }
                (long first, long second) = (rs, rd);
                int whole = i.Op == Op.Divm ? (int)(first / second) : T3.Wrap18(first * second);
                int rest = (int)(i.Op == Op.Divm ? first % second : ((first * second) - whole) / T3.WordMod);
                Set(cpu, i.Rs, rest);
                Set(cpu, i.Rd, whole);
                cpu.S = Math.Sign(rest);
                cpu.C = 0;
                break;
            }
            case Op.In:
                Set(cpu, i.Rd, computer.ReadPort(reg ? rs : i.Imm));
                break;
            case Op.Out:
                computer.WritePort(reg ? rs : i.Imm, rd);
                break;
            default:
                AluResult result = Semantics.Alu(i.Op, reg ? rd : rs, reg ? rs : i.Imm, cpu.S, cpu.C);
                if (result.DivideByZero)
                {
                    Trap(cpu, -2, pc);
                    break;
                }
                if (i.Op is not (Op.Mov or Op.Dot))
                {
                    cpu.S = result.S;
                    cpu.C = result.C;
                }
                if (i.Op != Op.Cmp)
                {
                    Set(cpu, i.Rd, result.Value);
                }
                break;
        }
    }

    private static void Trap(CpuState cpu, int vector, int returnAddress)
    {
        cpu.Epc = returnAddress;
        cpu.Efl = cpu.Flags;
        cpu.Cause = vector;
        cpu.I = -1;
        cpu.Mode = -1;
        cpu.Pc = T3.Wrap18(cpu.Ivec + (9L * vector));
    }

    private static sbyte[] LowTrits(int value, int count)
    {
        sbyte[] trits = new sbyte[count];
        T3.ToTrits(value, trits);
        return trits;
    }

    private static int Get(CpuState cpu, int field)
    {
        return cpu.Registers[field + 4];
    }

    private static void Set(CpuState cpu, int field, int value)
    {
        cpu.Registers[field + 4] = value;
    }
}
