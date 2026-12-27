using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>A code breakpoint lets the machine pass once, for the visit it has reported. Whoever comes back to it is stopped again.</summary>
public sealed class BreakpointReturnTests
{
    private const int Store = 1005;
    private const int Handler = -729000 - 90;

    private readonly Computer _computer = Asm.NewComputer(121);
    private readonly FastEngine _engine;

    public BreakpointReturnTests()
    {
        // A counts up in memory word 5000: load at 1000, add at 1003, store at 1005, jump at 1008.
        new Asm(_computer.Memory, 1000).L(Op.Lda, Asm.A, 0, 5000).I(Op.Add, Asm.A, Asm.A, 1).L(Op.Sta, Asm.A, 0, 5000).Jump(Op.Jmp, Cond.AL, 1000);
        _engine = new FastEngine(_computer) { Recording = true };
    }

    private void AssertStopsAtStore(long instructions, int a)
    {
        Assert.Equal(StopReason.Breakpoint, _engine.Run(10_000));
        Assert.Equal((instructions, Store, a), (_computer.Cpu.Instructions, _computer.Cpu.Pc, _computer.Cpu.Registers[4]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AfterStepsBack_TheMachineStopsThereAgain(int steps)
    {
        Breakpoint point = _engine.Breakpoints.AddCode(Store);
        AssertStopsAtStore(2, 1);
        AssertStopsAtStore(6, 2);
        for (int i = 0; i < steps; i++)
        {
            Assert.True(_engine.StepBack());
        }
        AssertStopsAtStore(6, 2);
        Assert.Equal(3, point.HitCount);

        // Reported once more, so now it goes on.
        AssertStopsAtStore(10, 3);
    }

    [Fact]
    public void AfterAStepBackAndAStepForward_TheRunReportsTheBreakpoint()
    {
        _engine.Breakpoints.AddCode(Store);
        AssertStopsAtStore(2, 1);
        Assert.True(_engine.StepBack());
        Assert.Equal(StopReason.Budget, _engine.Step());
        Assert.Equal(Store, _computer.Cpu.Pc);
        AssertStopsAtStore(2, 1);
        AssertStopsAtStore(6, 2);
    }

    [Fact]
    public void SteppingBackOntoTheBreakpoint_IsANewVisit()
    {
        _engine.Breakpoints.AddCode(Store);
        AssertStopsAtStore(2, 1);
        _engine.Step();
        _engine.Step();
        Assert.True(_engine.StepBack());
        Assert.True(_engine.StepBack());
        AssertStopsAtStore(2, 1);
        AssertStopsAtStore(6, 2);
    }

    /// <summary>Accepting an interrupt is a step of its own that does not count as an instruction.</summary>
    [Fact]
    public void AfterAnInterruptIsTakenBack_ItsHandlerStopsAgain()
    {
        new Asm(_computer.Memory, Handler).R(Op.Sei, 0, -1).R(Op.Hlt);
        _engine.Breakpoints.AddCode(Handler);
        _computer.WritePort(10, 1);
        _computer.Cpu.I = 1;
        _computer.Interrupts.Pulse(InterruptController.TimerLine);
        Assert.Equal(StopReason.Breakpoint, _engine.Run(10_000));
        Assert.Equal((0, Handler), (_computer.Cpu.Instructions, _computer.Cpu.Pc));
        Assert.True(_engine.StepBack());
        Assert.Equal((0, 1000), (_computer.Cpu.Instructions, _computer.Cpu.Pc));
        Assert.Equal(StopReason.Breakpoint, _engine.Run(10_000));
        Assert.Equal((0, Handler), (_computer.Cpu.Instructions, _computer.Cpu.Pc));
        Assert.Equal(StopReason.Halted, _engine.Run(10_000));
    }

    /// <summary>A handler starts with interrupts off, so only an edit by hand lets the next one in at the same count.</summary>
    [Fact]
    public void AfterInterruptsAreAllowedByHand_TheHandlerStopsAgain()
    {
        new Asm(_computer.Memory, Handler).R(Op.Sei, 0, -1).R(Op.Hlt);
        Breakpoint point = _engine.Breakpoints.AddCode(Handler);
        _computer.WritePort(10, 1);
        _computer.Cpu.I = 1;
        _computer.Interrupts.Pulse(InterruptController.TimerLine);
        Assert.Equal(StopReason.Breakpoint, _engine.Run(10_000));
        _computer.Cpu.I = 1;
        Assert.Equal(StopReason.Breakpoint, _engine.Run(10_000));
        Assert.Equal((0, Handler, Handler), (_computer.Cpu.Instructions, _computer.Cpu.Pc, _computer.Cpu.Epc));
        Assert.Equal(2, point.HitCount);
        Assert.Equal(StopReason.Halted, _engine.Run(10_000));
    }

    [Fact]
    public void AStepBackThatFails_DoesNotRepeatTheStop()
    {
        _engine.Recording = false;
        _engine.Breakpoints.AddCode(Store);
        AssertStopsAtStore(2, 1);
        Assert.False(_engine.StepBack());
        AssertStopsAtStore(6, 2);
    }

    [Fact]
    public void AfterASnapshotFromBeforeTheStop_TheMachineStopsThereAgain()
    {
        _engine.Breakpoints.AddCode(Store);
        _engine.Step();
        byte[] before = Snapshot.Save(_computer);
        AssertStopsAtStore(2, 1);
        byte[] there = Snapshot.Save(_computer);
        Snapshot.Restore(_computer, before);
        AssertStopsAtStore(2, 1);
        Snapshot.Restore(_computer, there);
        AssertStopsAtStore(2, 1);
        AssertStopsAtStore(6, 2);
    }

    [Fact]
    public void ChangingRegistersAtTheStop_RepeatsNothingAndHidesNothing()
    {
        _engine.Breakpoints.AddCode(Store);
        AssertStopsAtStore(2, 1);
        _computer.Cpu.Registers[4] = 50;
        AssertStopsAtStore(6, 51);
        _computer.Cpu.Pc = 1003;
        AssertStopsAtStore(7, 52);
        _computer.Cpu.Pc = 1000;
        AssertStopsAtStore(9, 51);
    }
}
