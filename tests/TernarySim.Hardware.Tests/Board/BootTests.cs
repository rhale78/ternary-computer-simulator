using System.Diagnostics;
using System.Text;
using TernarySim.Machine;
using TernarySim.SystemImage;
using Xunit.Abstractions;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>The real ROM and the real operating system on the gates.</summary>
[Trait("Kind", "Long")]
public sealed class BootTests
{
    private const string Prompt = @"C:\>";

    private static readonly Lazy<SystemBuildResult> Image = new(() =>
    {
        SystemBuildResult result = SystemBuilder.Build(Path.Combine(Root(), "os"));
        Assert.True(result.Bootable, result.ErrorText);
        return result;
    });

    private readonly ITestOutputHelper _output;

    public BootTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>
    /// From the reset button to the prompt on gates alone, and then a typed command. No other engine runs a single instruction.
    /// </summary>
    [Fact]
    public void The_system_starts_and_answers_a_command_on_gates_alone()
    {
        Computer computer = Create();
        GateEngine gates = new GateEngine(computer, new CpuOptions());
        gates.Reset();
        Stopwatch watch = Stopwatch.StartNew();
        while (!Screen(computer).TrimEnd().EndsWith(Prompt, StringComparison.Ordinal))
        {
            Assert.True(computer.Cpu.Cycles < 20_000_000, Screen(computer));
            StopReason reason = gates.Run(50_000);
            Assert.True(reason is StopReason.Budget or StopReason.Halted, reason.ToString());
        }
        _output.WriteLine($"{computer.Cpu.Cycles:N0} cycles, {computer.Cpu.Instructions:N0} instructions, {gates.Interrupts} interrupts, "
            + $"{computer.Disk.SectorsRead} sectors, POST {computer.System.PostCode}, {watch.Elapsed.TotalSeconds:F1} s");
        // The timing model alone, for the same number of cycles.
        Computer other = Create();
        FastEngine fast = new FastEngine(other);
        fast.Run(computer.Cpu.Cycles);
        _output.WriteLine($"fast engine: {other.Cpu.Cycles:N0} cycles, {other.Cpu.Instructions:N0} instructions, {fast.Statistics.Interrupts} interrupts");

        long simulated = gates.SimulatedCycles;
        foreach (char key in "echo gates\r")
        {
            computer.Keyboard.Press(char.IsLetter(key) ? char.ToUpperInvariant(key) : key, key == '\r' ? 10 : key);
            gates.Run(150_000);
        }
        for (int i = 0; i < 100 && !Screen(computer).Contains("\ngates\n", StringComparison.Ordinal); i++)
        {
            gates.Run(50_000);
        }
        _output.WriteLine($"{gates.SimulatedCycles - simulated:N0} cycles computed for the command");
        _output.WriteLine(Screen(computer));
        Assert.Contains("\ngates\n", Screen(computer));
    }

    /// <summary>At several points of the start the gates take over and are compared after every instruction for 100,000 cycles.</summary>
    [Fact]
    public void Every_part_of_the_start_runs_the_same_on_both_engines()
    {
        Computer computer = Create();
        FastEngine fast = new FastEngine(computer);
        List<(long At, Lockstep Run)> runs = new List<(long At, Lockstep Run)>();
        long last = 0;
        while (!Screen(computer).TrimEnd().EndsWith(Prompt, StringComparison.Ordinal))
        {
            Assert.True(last < 400_000_000, Screen(computer));
            fast.Run(50_000);
            last += 50_000;
        }
        _output.WriteLine($"The fast engine needs {computer.Cpu.Cycles:N0} cycles to the prompt.");
        long total = computer.Cpu.Cycles;

        computer = Create();
        fast = new FastEngine(computer);
        // Most of the time goes into the memory test; the interesting things happen in the last eighth.
        long[] targets = [0, total / 4, total / 2, .. Enumerable.Range(0, 12).Select((int i) => (total * 7 / 8) + (total * i / 88))];
        foreach (long target in targets)
        {
            while (computer.Cpu.Cycles < target)
            {
                fast.Run(target - computer.Cpu.Cycles);
            }
            // Not while the disk has three trytes in its hands or changes to the next sector: the comparison follows whole moves only.
            for (int i = 0; i < 1000 && (computer.Disk.State is { Wants: true } or { Owns: true } || computer.Disk.State.Verdict != DiskVerdict.None); i++)
            {
                fast.Run(1);
            }
            runs.Add((computer.Cpu.Cycles, new Lockstep($"boot at {computer.Cpu.Cycles}", computer)));
        }
        Parallel.ForEach(runs, new ParallelOptions { MaxDegreeOfParallelism = 4 }, ((long At, Lockstep Run) run) =>
        {
            run.Run.Run(100_000);
            run.Run.HandBack();
        });
        foreach ((long at, Lockstep run) in runs)
        {
            _output.WriteLine($"from cycle {at,12:N0}: {run.Instructions,7:N0} instructions, {run.Interrupts} interrupts, {run.Computer.Disk.SectorsRead} sectors read");
        }
        Assert.True(runs.Sum(((long At, Lockstep Run) r) => r.Run.Instructions) > 100_000);
    }

    /// <summary>
    /// The self test of TernDOS on the gates. The fast engine only starts the system and the program; as soon as the name of
    /// the test is on the screen, the gates do the rest.
    /// </summary>
    [Fact]
    public void The_self_test_finds_nothing_wrong_with_the_gates()
    {
        RunSelfTest(["arithmetic", "logic", "decimal", "jumps", "loads", "traps", "counters", "pins", "mover", "serial"]);
    }

    /// <summary>
    /// The other parts of the quick run. Drive C is left out: it reads 243 sectors twice, which the parts "orders" and "together" do with a few.
    /// </summary>
    [Theory]
    [Trait("Kind", "Long")]
    [InlineData("exchange pipeline addresses march")]
    [InlineData("special map upper rom interrupts second")]
    [InlineData("orders copies together setting secret keyboard sound network math")]
    [InlineData("video random")]
    public void The_rest_of_the_quick_self_test_finds_nothing_wrong_with_the_gates(string words)
    {
        RunSelfTest(words.Split(' '));
    }

    private void RunSelfTest(string[] tests)
    {
        System.Collections.Concurrent.ConcurrentBag<string> results = [];
        Parallel.ForEach(tests, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (string test) =>
        {
            // The frame counter and the milliseconds follow the time of the host, and these two wait for them.
            MachineTime? time = test is "video" or "random" ? new MachineTime() : null;
            Computer computer = Create(time);
            if (time is not null)
            {
                time.Computer = computer;
            }
            FastEngine fast = new FastEngine(computer);
            for (int i = 0; i < 1000 && !Screen(computer).TrimEnd().EndsWith(Prompt, StringComparison.Ordinal); i++)
            {
                fast.Run(50_000);
            }
            foreach (char key in $"diag /q {test}")
            {
                computer.Keyboard.Press(key == ' ' ? key : char.ToUpperInvariant(key), key);
                fast.Run(150_000);
            }
            computer.Keyboard.Press(13, 10);
            for (int i = 0; i < 20_000 && Screen(computer).TrimEnd().EndsWith($"diag /q {test}", StringComparison.Ordinal); i++)
            {
                fast.Run(1_000);
            }
            string begun = Screen(computer).Split("diag /q " + test)[^1].Trim();
            Assert.False(begun.Contains(" ok ", StringComparison.Ordinal) || begun.Contains("ERROR", StringComparison.Ordinal), "The test is over before the gates begin: " + begun);
            GateEngine gates = new GateEngine(computer, new CpuOptions());
            long before = computer.Cpu.Cycles;
            for (int i = 0; i < 100 && !Screen(computer).Contains(" left out\n", StringComparison.Ordinal); i++)
            {
                gates.Run(50_000);
            }
            results.Add($"{test}: {computer.Cpu.Cycles - before:N0} cycles, {gates.SimulatedCycles:N0} of them computed\n{Screen(computer).Split("diag /q " + test)[^1].Trim()}");
        });
        foreach (string result in results)
        {
            _output.WriteLine(result);
        }
        Assert.All(results, (string result) => Assert.Contains("1 tests, no errors, 0 left out", result));
    }

    private static Computer Create(TimeProvider? time = null)
    {
        SystemBuildResult image = Image.Value;
        return new Computer(new ComputerOptions { Rom = image.Rom, Disk = new TestDisk(image.Disk), Time = time ?? new FixedTime(), RandomSeed = 7 });
    }

    private static string Screen(Computer computer)
    {
        StringBuilder text = new StringBuilder();
        for (int row = 0; row < VideoDevice.Rows; row++)
        {
            StringBuilder line = new StringBuilder();
            for (int column = 0; column < VideoDevice.Columns; column++)
            {
                int character = computer.Memory.ReadTryte(MemorySystem.VramCentre + computer.Video.Start + (2 * ((row * VideoDevice.Columns) + column)));
                line.Append(character >= 32 ? (char)character : ' ');
            }
            text.Append(line.ToString().TrimEnd()).Append('\n');
        }
        return text.ToString();
    }

    private static string Root()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !Directory.Exists(Path.Combine(folder, "os", "kernel")))
        {
            folder = Path.GetDirectoryName(folder);
        }
        return folder ?? throw new DirectoryNotFoundException("The os folder is missing.");
    }

    /// <summary>A host whose time passes with the cycles of the machine.</summary>
    private sealed class MachineTime : TimeProvider
    {
        public Computer? Computer { get; set; }

        public override long TimestampFrequency => 5_000_000;

        public override long GetTimestamp()
        {
            return Computer?.Cpu.Cycles ?? 0;
        }

        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero) + TimeSpan.FromSeconds(GetTimestamp() / 5_000_000.0);
        }
    }
}
