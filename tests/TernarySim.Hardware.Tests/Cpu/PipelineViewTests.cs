using TernarySim.Isa;

namespace TernarySim.Hardware.Tests.Cpu;

public sealed class PipelineViewTests
{
    private const int Start = -1594323;

    [Fact]
    public void AnInstruction_CanBeFollowedThroughAllStages()
    {
        List<PipelineSnapshot> film = Film(CpuBench.AllFeatures, 0, (ProgramWriter p) => p.Mov(Reg.A, 42).R(Op.Nop).R(Op.Nop).R(Op.Nop).R(Op.Nop));
        int first = film.FindIndex((PipelineSnapshot s) => s.Fetch.Valid);
        for (int stage = 0; stage < 5; stage++)
        {
            StageView view = film[first + stage].Stages[stage];
            Assert.True(view.Valid, view.Name);
            Assert.Equal((Start, Op.Mov, 42), (view.Address, view.Instruction.Op, view.Instruction.Imm));
        }
        Assert.True(film[first + 4].Retires);
        Assert.False(film[first + 3].Retires);
    }

    [Fact]
    public void ForwardingAndStalls_AreReported()
    {
        List<PipelineSnapshot> film = Film(CpuBench.AllFeatures, 0, (ProgramWriter p) =>
            p.Mov(Reg.A, 1000).Mov(Reg.B, 3).R(Op.Add, Reg.A, Reg.B).R(Op.Ld, Reg.C, Reg.A).R(Op.Add, Reg.C, Reg.C));
        PipelineSnapshot add = film.First((PipelineSnapshot s) => InExecute(s, Op.Add));
        Assert.Equal((ForwardSource.Writeback, ForwardSource.Memory), (add.ForwardA, add.ForwardB));
        PipelineSnapshot stall = Assert.Single(film, (PipelineSnapshot s) => s.HazardStall);
        Assert.Equal((Op.Ld, Op.Add), (stall.Execute.Instruction.Op, stall.Decode.Instruction.Op));
        PipelineSnapshot after = film[film.IndexOf(stall) + 1];
        Assert.False(after.Execute.Valid);
        PipelineSnapshot use = film[film.IndexOf(stall) + 2];
        Assert.Equal((ForwardSource.Writeback, ForwardSource.Writeback), (use.ForwardA, use.ForwardB));
    }

    [Fact]
    public void Guesses_AreCountedAsRightOrWrong()
    {
        List<PipelineSnapshot> film = Film(CpuBench.AllFeatures, 0, (ProgramWriter p) => p.Mov(Reg.A, 5).Label("loop").R(Op.Nop).To("loop", Op.Djnz, Cond.AL, Form.I, Reg.A));
        Assert.Equal(5, film.Count((PipelineSnapshot s) => s.PredictsTaken));
        PipelineSnapshot wrong = Assert.Single(film, (PipelineSnapshot s) => s.WrongPath);
        Assert.False(wrong.JumpTaken);
        Assert.True(wrong.Redirects);
        Assert.Equal(0, film.First((PipelineSnapshot s) => s.PredictsTaken).HistoryCounter);
        Assert.Equal(1, film.Last((PipelineSnapshot s) => s.PredictsTaken).HistoryCounter);
    }

    [Fact]
    public void CachesAndBus_ShowWhatTheyAreDoing()
    {
        List<PipelineSnapshot> film = Film(CpuBench.AllFeatures, 2, (ProgramWriter p) =>
            p.Mov(Reg.X, 1000).Mov(Reg.A, 2).Label("loop").R(Op.Ld, Reg.B, Reg.X).I(Op.Out, Reg.B, Reg.A, 9).To("loop", Op.Djnz, Cond.AL, Form.I, Reg.A));
        List<PipelineSnapshot> loads = film.Where((PipelineSnapshot s) => s.Memory.Valid && s.Memory.Instruction.Op == Op.Ld).ToList();
        Assert.Equal(CacheActivity.Miss, loads[0].DataCache);
        Assert.Equal((CacheActivity.Hit, false), (loads[^1].DataCache, loads[^1].MemoryWaits));
        Assert.Contains(film, (PipelineSnapshot s) => s.Bus == BusUse.Port);
        Assert.Contains(film, (PipelineSnapshot s) => s.Bus == BusUse.Data);
        Assert.Contains(film, (PipelineSnapshot s) => s.Bus == BusUse.Fetch && s.InstructionCache == CacheActivity.Miss && s.FetchWaits);
        Assert.Contains(film, (PipelineSnapshot s) => s.InstructionCache == CacheActivity.Hit);
    }

    [Fact]
    public void Traps_ShowTheirVector()
    {
        List<PipelineSnapshot> film = Film(0, 0, (ProgramWriter p) =>
        {
            p.I(Op.Int, Reg.A, Reg.A, 7).To("end");
            int here = p.Here;
            p.At(63).R(Op.Reti).At(here).Label("end");
        });
        PipelineSnapshot trap = Assert.Single(film, (PipelineSnapshot s) => s.Trap.HasValue);
        Assert.Equal((7, 63), (trap.Trap!.Value, trap.RedirectTarget));
    }

    [Fact]
    public void ADivisionByZero_TrapsInItsSecondCycle()
    {
        List<PipelineSnapshot> film = Film(CpuBench.AllFeatures, 0, (ProgramWriter p) =>
        {
            p.L(Op.Div, Reg.A, Reg.A, 0).Label("end");
            int here = p.Here;
            p.At(-18).To("end", Op.Jmp, Cond.AL, Form.L).At(here);
        });
        List<PipelineSnapshot> divides = film.Where((PipelineSnapshot s) => InExecute(s, Op.Div)).ToList();
        Assert.Equal([null, -2], divides.Select((PipelineSnapshot s) => s.Trap));
    }

    private static bool InExecute(PipelineSnapshot snapshot, Op op)
    {
        return snapshot.Execute.Valid && snapshot.Execute.Instruction.Op == op;
    }

    private static List<PipelineSnapshot> Film(int configuration, int waitStates, Action<ProgramWriter> write)
    {
        TestMemory memory = new TestMemory();
        ProgramWriter p = new ProgramWriter(memory);
        write(p);
        p.Halt();
        p.Finish();
        CpuBench bench = new CpuBench(memory, configuration, waitStates);
        List<PipelineSnapshot> film = new List<PipelineSnapshot>();
        while (film.Count < 500 && !bench.View.Read().Halted)
        {
            film.Add(bench.Step());
        }
        return film;
    }
}
