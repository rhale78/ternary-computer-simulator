using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine;

/// <summary>Virtual addresses, for everybody who needs to know what one means: the engine, the debugger and tests. See "Virtual memory" in docs/spec/01-isa.md.</summary>
public static class Map
{
    private const int PageSize = 729;
    private const int Ways = 3;
    private const int Sets = 9;

    /// <summary>The running program uses virtual addresses.</summary>
    public static bool IsOn(CpuState cpu)
    {
        // 2026-12-26: no longer asks for GUARD too. Without it the addresses of a mapped program would have reached memory as they are.
        return cpu.Mode >= 0 && T3.GetTrit(cpu.Cfg, 6) > 0;
    }

    public static int PageOf(int address)
    {
        return T3.Shr(address, 6);
    }

    /// <summary>-364 to 364.</summary>
    public static int OffsetOf(int address)
    {
        return T3.Mask(address, PageSize / 2);
    }

    /// <summary>Asks the page guard. When the page stands there twice, the entry of the last group gives the frame and the wider right counts.</summary>
    /// <param name="cpu">Whose guard.</param>
    /// <param name="address">Virtual.</param>
    /// <param name="physical">Where that is in memory.</param>
    /// <param name="right">0 to read, 1 to write as well.</param>
    public static bool TryFind(CpuState cpu, int address, out int physical, out int right)
    {
        int page = PageOf(address);
        int set = T3.Mask(page, 4) + 4;
        physical = 0;
        right = -1;
        for (int way = 0; way < Ways; way++)
        {
            int place = (Sets * way) + set;
            int entry = cpu.Guard[place];
            if (entry != CpuState.NoPage && PageOf(entry) == page)
            {
                physical = (PageSize * cpu.Frames[place]) + OffsetOf(address);
                right = Math.Max(right, T3.GetTrit(entry, 0));
            }
        }
        return right >= 0;
    }

    /// <summary>False when the instruction at PC, or the end of it, lies in a page that the guard does not know. Then no instruction comes next but trap -6.</summary>
    public static bool CanFetch(CpuState cpu, MemorySystem memory)
    {
        if (!IsOn(cpu))
        {
            return true;
        }
        if (!TryFind(cpu, cpu.Pc, out int first, out int _))
        {
            return false;
        }
        int length = Instruction.Decode((short)memory.ReadTryte(first), 0, 0).Length;
        return OffsetOf(cpu.Pc) + length - 1 <= PageSize / 2 || TryFind(cpu, T3.Wrap18(cpu.Pc + length - 1L), out int _, out int _);
    }
}
