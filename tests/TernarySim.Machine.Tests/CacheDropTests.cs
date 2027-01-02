using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>
/// The caches read along while U12, U16 or U19 writes, and drop the trytes that change. Until 2026-12-31 every such write emptied both caches.
/// </summary>
public sealed class CacheDropTests
{
    private const int Control = -9;
    private const int Destination = -7;
    private const int Count = -6;
    private const int Value = -10;
    private const int Fill = 4;

    /// <summary>Loads from the places, fills a block, and halts when that is done.</summary>
    private static (Computer Computer, FastEngine Engine) Filled(int to, int count, bool large, params int[] loads)
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures);
        computer.LargeCache = large;
        Asm a = new Asm(computer.Memory, 1000);
        foreach (int place in loads)
        {
            a.L(Op.Ldta, Asm.B, 0, place);
        }
        a.L(Op.Mov, Asm.A, 0, to).I(Op.Out, Asm.A, 0, Destination).L(Op.Mov, Asm.A, 0, count).I(Op.Out, Asm.A, 0, Count);
        a.I(Op.Mov, Asm.A, 0, 77).I(Op.Out, Asm.A, 0, Value).I(Op.Mov, Asm.A, 0, Fill).I(Op.Out, Asm.A, 0, Control);
        int wait = a.Here;
        a.I(Op.In, Asm.A, 0, Control).I(Op.Cmp, Asm.A, Asm.A, 0).Jump(Op.Jmp, Cond.NE, wait).R(Op.Hlt);
        FastEngine engine = new FastEngine(computer);
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        Assert.Equal(77, computer.Memory.ReadTryte(to + count - 1));
        return (computer, engine);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_what_was_written_leaves_the_caches(bool large)
    {
        Computer fresh = Asm.NewComputer();
        fresh.LargeCache = large;
        (Computer computer, FastEngine engine) = Filled(5100, 20, large, 5000, 5099, 5119, 5200);
        int[] data = [.. engine.CachedAddresses(true).Order()];
        // Each load brings three trytes. 5100 to 5119 were written.
        Assert.Equal([5000, 5001, 5002, 5099, 5120, 5121, 5200, 5201, 5202], data);
        Assert.Contains(1000, engine.CachedAddresses(false));
        Assert.Equal(fresh.CacheFlushes, computer.CacheFlushes);
    }

    /// <summary>Another address in the same place of the cache is no reason to drop anything.</summary>
    [Theory]
    [InlineData(false, 729)]
    [InlineData(true, 2187)]
    public void The_same_place_with_another_tag_stays(bool large, int places)
    {
        (_, FastEngine engine) = Filled(5100 + places, 9, large, 5100);
        Assert.Equal([5100, 5101, 5102], engine.CachedAddresses(true).Order());
    }

    /// <summary>Code that a chip writes is read anew without MTS CFG, as it was when everything was emptied.</summary>
    [Fact]
    public void New_code_comes_from_memory()
    {
        Computer computer = Asm.NewComputer(Computer.AllFeatures);
        new Asm(computer.Memory, 3000).I(Op.Mov, Asm.C, 0, 1).R(Op.Ret);
        new Asm(computer.Memory, 4000).I(Op.Mov, Asm.C, 0, 2).R(Op.Ret);
        Asm a = new Asm(computer.Memory, 1000);
        a.L(Op.Call, 0, 0, 3000 - a.Here - 3);
        a.R(Op.Mov, Asm.D, Asm.C);
        foreach ((int port, int value) in new[] { (-8, 4000), (Destination, 3000), (Count, 3), (Control, 1) })
        {
            a.L(Op.Mov, Asm.A, 0, value).I(Op.Out, Asm.A, 0, port);
        }
        int wait = a.Here;
        a.I(Op.In, Asm.A, 0, Control).I(Op.Cmp, Asm.A, Asm.A, 0).Jump(Op.Jmp, Cond.NE, wait);
        a.L(Op.Call, 0, 0, 3000 - a.Here - 3).R(Op.Hlt);
        FastEngine engine = new FastEngine(computer);
        Assert.Equal(StopReason.Halted, engine.Run(1_000_000));
        Assert.Equal((1, 2), (computer.Cpu.Registers[Asm.D + 4], computer.Cpu.Registers[Asm.C + 4]));
    }
}
