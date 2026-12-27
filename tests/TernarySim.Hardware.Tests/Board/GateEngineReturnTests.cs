using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>Steps back belong to the fast engine, but the gates go on from where they lead and share its breakpoints.</summary>
public sealed class GateEngineReturnTests
{
    private const int Top = MemorySystem.RomCentre + 2;

    private readonly Computer _computer = new Computer(new ComputerOptions { Time = new FixedTime(), RandomSeed = 7 });
    private readonly FastEngine _fast;
    private readonly GateEngine _gates;

    public GateEngineReturnTests()
    {
        // A counts the rounds: add at Top, no operation, jump to Top.
        TestMemory image = new TestMemory();
        ProgramWriter writer = new ProgramWriter(image);
        writer.Mov(Reg.A, 0).Label("top").I(Op.Add, Reg.A, Reg.A, 1).R(Op.Nop).To("top");
        writer.Finish();
        Assert.Equal(Top, writer.AddressOf("top"));
        Lockstep.Image(image)(_computer.Memory);
        _fast = new FastEngine(_computer) { Recording = true };
        _gates = new GateEngine(_computer, new CpuOptions()) { Breakpoints = _fast.Breakpoints };
        _fast.Breakpoints.AddCode(Top);
    }

    private void AssertStopsAtTop(bool onGates, int round)
    {
        Assert.Equal(StopReason.Breakpoint, onGates ? _gates.Run(1000) : _fast.Run(1000));
        Assert.True(_gates.Store());
        Assert.Equal((Top, round, 1 + (3 * round)), (_computer.Cpu.Pc, _computer.Cpu.Registers[4], (int)_computer.Cpu.Instructions));
    }

    private void StepBack(int steps)
    {
        for (int i = 0; i < steps; i++)
        {
            Assert.True(_fast.StepBack());
        }
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 1)]
    [InlineData(5, 1)]
    public void The_gates_stop_again_at_a_breakpoint_that_was_stepped_back_over(int steps, int round)
    {
        AssertStopsAtTop(false, 0);
        AssertStopsAtTop(false, 1);
        AssertStopsAtTop(false, 2);
        StepBack(steps);
        AssertStopsAtTop(true, round);
    }

    [Fact]
    public void The_gates_report_a_breakpoint_that_was_stepped_back_onto()
    {
        AssertStopsAtTop(false, 0);
        AssertStopsAtTop(false, 1);
        _fast.Step();
        _fast.Step();
        StepBack(2);
        AssertStopsAtTop(true, 1);
        AssertStopsAtTop(true, 2);
    }

    [Fact]
    public void The_fast_engine_stops_again_where_the_gates_have_stopped()
    {
        AssertStopsAtTop(true, 0);
        AssertStopsAtTop(true, 1);
        _fast.Step();
        StepBack(1);
        AssertStopsAtTop(false, 1);
        AssertStopsAtTop(true, 2);
    }
}
