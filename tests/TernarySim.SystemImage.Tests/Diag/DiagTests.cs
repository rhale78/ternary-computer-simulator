using TernarySim.Core;
using TernarySim.Isa;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Diag;

/// <summary>DIAG at the prompt: a healthy machine passes, a broken one does not, and afterwards everything is as it was.</summary>
public sealed class DiagTests
{
    private const long Long = 4_000_000_000;

    private const int Tests = 41;

    [Fact]
    public void AHealthyMachinePassesEveryTest()
    {
        ShellSystem system = ShellSystem.Boot();
        string output = RunAll(system);
        Assert.Contains($"{Tests} tests, no errors", output);
        Assert.DoesNotContain("ERROR", output);
        // No folder for drive H, no wires on the header, and nobody who presses keys, clicks or listens: DIAG says so.
        Assert.Contains(", 4 left out", output);
    }

    /// <summary>A tick may come at any moment, also just before HLT. That is no fault of the timer.</summary>
    [Fact]
    public void TheTimerPassesWhereverTheTickFalls()
    {
        const int Starts = 60;
        ShellSystem system = ShellSystem.Boot();
        Computer computer = system.Session.Computer;
        List<string> wrong = [];
        List<int> seen = [];
        for (int i = 0; i < Starts; i++)
        {
            // The last pattern that the test writes into ENABLE: every second line. From here on the moment within the tick is ours to choose.
            system.Session.Type("cls\ndiag interrupts\n");
            Assert.True(StepUntil(system, c => c.Interrupts.Enabled == 0b0_1010_1010));
            int tick = computer.Timer.Reload;
            computer.WritePort(TimerDevice.Base + 1, 1 + (tick - 1) * i / Starts);
            computer.WritePort(TimerDevice.Base + 2, 1);
            computer.WritePort(TimerDevice.Base + 1, tick);
            Assert.True(StepUntil(system, c => c.Interrupts.Enabled == 1));
            seen.Add(computer.Timer.Count);
            Assert.True(system.Session.RunUntil(s => s.Screen.Contains("no errors") || s.Screen.Contains("ERROR")));
            if (system.Screen.Contains("ERROR"))
            {
                wrong.Add($"{i}, {seen[^1]} cycles before the tick");
            }
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong) + " of " + string.Join(' ', seen));
    }

    [Fact]
    public void ItLeavesTheMachineAsItWas()
    {
        ShellSystem system = ShellSystem.Boot();
        Computer computer = system.Session.Computer;
        string before = Describe(computer);
        TimeSpan difference = computer.Clock.Difference;
        short[] kernel = Kernel(computer);
        RunAll(system);
        Assert.Equal(before, Describe(computer));
        Assert.Equal(difference, computer.Clock.Difference);
        Assert.Equal(kernel, Kernel(computer));
        Assert.Contains("No problems found", system.Run("chkdsk"));
        Assert.DoesNotContain("DIAG", system.Run(@"dir c:\"));
    }

    [Theory]
    [InlineData(700_001)]
    [InlineData(-500_000)]
    [InlineData(797_161)]
    [InlineData(-797_161)]
    [InlineData(2_391_485)]
    [InlineData(5_000_001)]
    [InlineData(7_174_453)]
    public void ACellOfTheMemoryThatIsStuckIsFound(int address)
    {
        ShellSystem system = ShellSystem.Boot();
        short stuck = (short)system.Session.Computer.Memory.ReadTryte(address);
        string output = RunBroken(system, address > 2_000_000 ? "diag upper" : "diag every", c => c.Memory.WriteTryte(address, stuck),
            c => Array.Exists(c.Cpu.Registers, r => Math.Abs(r - address) < 15));
        Assert.Contains("ERROR", output);
        Assert.Contains("at address", output);
    }

    [Fact]
    public void TwoAddressesThatReachTheSameCellAreFound()
    {
        ShellSystem system = ShellSystem.Boot();
        string output = RunBroken(system, "diag addresses", c => c.Memory.WriteWord(400_000, c.Memory.ReadWord(400_729)), _ => false);
        Assert.Contains("ERROR", output);
    }

    [Fact]
    public void TwoAddressesOfTheUpperRamThatReachTheSameCellAreFound()
    {
        ShellSystem system = ShellSystem.Boot();
        string output = RunBroken(system, "diag upper", c => c.Memory.WriteTryte(4_782_969 + 6561, (short)c.Memory.ReadTryte(4_782_969)), _ => false);
        Assert.Contains("ERROR", output);
    }

    [Fact]
    public void AColourThatCannotBeSetIsFound()
    {
        string output = RunBroken(ShellSystem.Boot(), "diag video chip", c => c.Video.Palette[20] = 0, c => c.Interrupts.Enabled == 0 || c.Cpu.I < 1);
        Assert.Contains("ERROR", output);
    }

    [Fact]
    public void ASectorThatReadsWrongIsFound()
    {
        ShellSystem system = ShellSystem.Boot(_ => { }, disk => new BadDisk(disk, 15_000));
        Assert.Contains("ERROR", system.Run("diag disk", Long));
    }

    [Theory]
    [InlineData("ADD", "arithmetic")]
    [InlineData("CNS", "logic")]
    [InlineData("DAA", "decimal")]
    public void AnInstructionWithAWrongResultIsNamed(string instruction, string test)
    {
        // The processor cannot be broken here, so the table of right results is.
        ShellSystem system = ShellSystem.BootWithProgram(@"C:\BIN\DIAG.EXE", BuildWithWrongResult(instruction));
        string output = system.Run("diag " + test, Long);
        Assert.Contains("ERROR", output);
        Assert.Contains(instruction, output);
    }

    /// <summary>
    /// The list of the instructions is the one of the assembler. Each of them, in every form it has, must run alone between two pictures of the registers,
    /// and in a mode in which it is not refused. A new instruction without a test makes this fail.
    /// </summary>
    [Fact]
    public void EveryInstructionIsTestedInEveryForm()
    {
        AssemblyOutput program = Build();
        ShellSystem system = ShellSystem.BootWithProgram(@"C:\BIN\DIAG.EXE", program);
        HeadlessSession session = system.Session;
        Computer computer = session.Computer;
        int at = 0;
        computer.System.ProgramEvent += notice => at = notice.Kind == ProgramEventKind.Loaded && notice.Path.EndsWith("DIAG.EXE", StringComparison.OrdinalIgnoreCase) ? notice.LoadBase : at;
        HashSet<(Op, Form)> seen = [];
        session.Type("cls\ndiag /q\n");
        Assert.True(session.RunUntil(_ => at != 0));
        int step = at + program.Symbols!.Find("step_code")!.Value;
        session.Engine.Breakpoints.AddCode(step);
        for (long end = computer.Cpu.Cycles + Long; computer.Cpu.Cycles < end && !system.Screen.Contains(" left out\n", StringComparison.Ordinal);)
        {
            session.Engine.Run(20_000);
            if (computer.Cpu.Pc == step && computer.Cpu.Mode != 1)
            {
                MemorySystem memory = computer.Memory;
                Instruction first = Instruction.Decode((short)memory.ReadTryte(step), (short)memory.ReadTryte(step + 1), (short)memory.ReadTryte(step + 2));
                seen.Add((first.Op, first.Form));
                // Short instructions may follow each other in the room for one long one.
                for (int next = step + first.Length; first.IsLegal && next < step + 3; next++)
                {
                    Instruction more = Instruction.Decode((short)memory.ReadTryte(next), 0, 0);
                    seen.Add((more.Op, more.Form));
                }
            }
        }
        IEnumerable<string> missing = InstructionSet.All.Where(i => i.Op != Op.Ill)
            .SelectMany(i => Enum.GetValues<Form>().Where(i.Allows).Select(f => (i.Op, f))).Where(i => !seen.Contains(i)).Select(i => $"{i.Op} {i.f}");
        Assert.Empty(missing);
        Assert.Contains("no errors", system.Screen);
    }

    [Fact]
    public void TheQuickRunTakesAFewSeconds()
    {
        ShellSystem system = ShellSystem.Boot();
        long before = system.Session.Computer.Cpu.Cycles;
        system.Session.Type("cls\ndiag /q\n");
        system.Expect(" left out\nC:\\>", Long);
        string output = system.Screen;
        long seconds = (system.Session.Computer.Cpu.Cycles - before) / 5_000_000;
        Assert.Contains(" tests, no errors", output);
        Assert.DoesNotContain("ERROR", output);
        Assert.InRange(seconds, 0, 9);
    }

    [Fact]
    public void AnEndlessRunStopsWithAKeyAndShowsATable()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("cls\ndiag 0 /q jumps\n");
        system.Expect("Round 4", Long);
        system.Session.Type(" ");
        system.Expect(" left out\nC:\\>", Long);
        Assert.Matches(@"Jumps and conditions +\d+ ok", system.Screen);
    }

    [Fact]
    public void TheTableNamesWhatWentWrong()
    {
        ShellSystem system = ShellSystem.BootWithProgram(@"C:\BIN\DIAG.EXE", BuildWithWrongResult("ADD"));
        string output = system.Run("diag 2 arithmetic", Long);
        Assert.Matches(@"Arithmetic +0 ok, +2 ERROR", output);
        Assert.Contains("Arithmetic: ADD: ", output);
        Assert.Contains("2 tests, 2 with errors", output);
    }

    [Fact]
    public void TheListSaysWhatEachTestDoes()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Run(@"diag /l > c:\t\all.txt");
        system.Run(@"diag /l 1 > c:\t\one.txt");
        system.Run(@"diag /l 2 > c:\t\two.txt");
        Assert.Contains("DIAG /Q", system.Run("diag /?"));
        TfsVolume volume = system.CheckedVolume();
        string[] all = volume.ReadText(@"C:\T\ALL.TXT").Split('\n');
        Assert.Equal(Tests, all.Length);
        Assert.Equal(all, volume.ReadText(@"C:\T\ONE.TXT").Split('\n').Concat(volume.ReadText(@"C:\T\TWO.TXT").Split('\n')));
        Assert.Contains(all, line => line.Contains("Page map", StringComparison.Ordinal));
        Assert.All(all, line => Assert.InRange(line.Length, 40, 79));
    }

    [Theory]
    [InlineData("special")]
    [InlineData("map")]
    [InlineData("threads")]
    [InlineData("march")]
    [InlineData("second")]
    [InlineData("alarm")]
    [InlineData("orders")]
    [InlineData("together")]
    [InlineData("secret")]
    [InlineData("flip")]
    [InlineData("math")]
    [InlineData("binary")]
    [InlineData("copies")]
    public void EachNewTestPassesAlone(string word)
    {
        string output = ShellSystem.Boot().Run("diag " + word, Long);
        Assert.True(output.Contains("1 tests, no errors, 0 left out", StringComparison.Ordinal), output);
    }

    /// <summary>It writes to addresses all over the RAM for a moment. The code of a library, which other programs may not change, is among them.</summary>
    [Fact]
    public void ASharedLibraryInMemoryIsNoObstacle()
    {
        ShellSystem system = ShellSystem.Boot();
        Assert.StartsWith("decimal  2", system.Run("calc 1+1").Trim(), StringComparison.Ordinal);
        string output = system.Run("diag march", Long);
        Assert.True(output.Contains("1 tests, no errors, 0 left out", StringComparison.Ordinal), output);
        Assert.StartsWith("decimal  4", system.Run("calc 2+2").Trim(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("special", "SCR1")]
    [InlineData("map", "mapped")]
    [InlineData("march", "at address")]
    [InlineData("second", "ENABLE")]
    [InlineData("alarm", "minute")]
    [InlineData("flip", "picture")]
    public void AFaultThatWasBuiltInIsFound(string word, string text)
    {
        ShellSystem system = ShellSystem.Boot();
        int kernel = system.Session.Computer.Cpu.Ivec;
        string output = RunBroken(system, "diag " + word, c => Break(word, c, kernel), c => word != "march" && c.Cpu.I < 1);
        Assert.Contains("ERROR", output);
        Assert.Contains(text, output);
    }

    private static void Break(string part, Computer c, int kernel)
    {
        switch (part)
        {
            // Only while the vectors of the test are in force, or the kernel would not survive it.
            case "special" when c.Cpu.Ivec != kernel:
                c.Cpu.Scratch1 = T3.GetTrit(c.Cpu.Scratch1, 4) == 1 ? c.Cpu.Scratch1 - 81 : c.Cpu.Scratch1;
                break;
            case "map":
                c.Cpu.Frame = T3.GetTrit(c.Cpu.Frame, 0) == 1 ? c.Cpu.Frame - 1 : c.Cpu.Frame;
                break;
            case "march":
                c.Memory.WriteTryte(400_000, 5);
                break;
            case "second":
                c.MoreInterrupts.Write(1, (c.MoreInterrupts.Enabled & 2) == 0 ? c.MoreInterrupts.Read(1) : c.MoreInterrupts.Read(1) - 3);
                break;
            case "alarm":
                ClockState state = c.Clock.State;
                if (state.Time.Minute != 7)
                {
                    c.Clock.State = state with { Time = state.Time with { Minute = 7 } };
                }
                break;
            case "flip":
                c.Memory.WriteTryte(1_614_006, 77);
                break;
        }
    }

    [Fact]
    public void ASecretThatIsAlwaysTheSameIsFound()
    {
        // The port cannot be broken from outside, so the test looks at one behind which there is nothing.
        AssemblyOutput program = Build(change: (file, text) => file == "talk.c" ? text.Replace("PORT_SECRET   97", "PORT_SECRET   96", StringComparison.Ordinal) : text);
        string output = ShellSystem.BootWithProgram(@"C:\BIN\DIAG.EXE", program).Run("diag secret", Long);
        Assert.Contains("ERROR", output);
        Assert.Contains("In 1800 secret words", output);
    }

    [Fact]
    public void AnEmptySocketOfTheMathChipIsNoError()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Computer.HasMathChip = false;
        string output = system.Run("diag math", Long);
        Assert.Contains("not in its socket", output);
        Assert.Contains("1 tests, no errors, 1 left out", output);
    }

    [Theory]
    [InlineData("trit", "not")]
    [InlineData("line", "interrupt")]
    public void AMathChipWithAFaultIsFound(string fault, string text)
    {
        ShellSystem system = ShellSystem.Boot();
        string output = RunBroken(system, "diag math", c =>
        {
            if (fault == "line")
            {
                c.MoreInterrupts.Write(0, 9);
            }
            else if (T3.GetTrit(c.MathChip.State.A, 17) == 1)
            {
                // The highest trit of A never becomes +.
                c.MathChip.Write(1, c.MathChip.State.A - 129_140_163);
            }
        }, c => c.Cpu.I < 1);
        Assert.Contains("ERROR", output);
        Assert.Contains(text, output);
    }

    [Fact]
    public void ABinaryCoprocessorWithAFaultIsFound()
    {
        string output = RunBroken(ShellSystem.Boot(), "diag binary", c =>
        {
            // Bit 15 of A is always 0 when the chip has finished.
            if (!c.Binary.IsBusy)
            {
                c.Binary.Write(BinaryDevice.LowPort, T3.Mask(c.Binary.Read(BinaryDevice.LowPort), (T3.Pow3(15) - 1) / 2));
            }
        }, c => c.Cpu.I < 1);
        Assert.Contains("ERROR", output);
        Assert.Contains("not", output);
    }

    [Theory]
    [InlineData(false, "should be a copy")]
    [InlineData(true, "should be as before")]
    public void ADiskThatCopiesWrongIsFound(bool more, string text)
    {
        ShellSystem system = ShellSystem.Boot(_ => { }, disk => new SloppyDisk(disk, more));
        string output = system.Run("diag copies", Long);
        Assert.Contains("ERROR", output);
        Assert.Contains(text, output);
    }

    [Fact]
    public void ACopyThatShouldHaveBeenRefusedIsFound()
    {
        // The controller cannot be broken from outside, so the test asks for places that lie apart and calls them an overlap.
        AssemblyOutput program = Build(change: (file, text) => file == "chips.c" ? text.Replace("#define TOO_NEAR 2", "#define TOO_NEAR 3", StringComparison.Ordinal) : text);
        string output = ShellSystem.BootWithProgram(@"C:\BIN\DIAG.EXE", program).Run("diag copies", Long);
        Assert.Contains("ERROR", output);
        Assert.Contains("not refused", output);
    }

    [Theory]
    [InlineData("orders")]
    [InlineData("together")]
    public void ADiskThatWritesOrReadsWrongIsFound(string word)
    {
        ShellSystem system = ShellSystem.Boot(_ => { }, disk => new ForgetfulDisk(disk));
        Assert.Contains("ERROR", system.Run("diag " + word, Long));
    }

    [Fact]
    public void APersonIsAskedForKeysAndAClick()
    {
        ShellSystem system = ShellSystem.Boot();
        Computer computer = system.Session.Computer;
        system.Session.Type("cls\ndiag keys\n");
        system.Expect("Press the keys");
        system.Session.Type("abc");
        system.Expect("Click");
        computer.Mouse.Update(10, 5, 30, 30, 1);
        system.Session.RunFor(500_000);
        computer.Mouse.Update(10, 5, 30, 30, 0);
        system.Expect("1 tests, no errors, 0 left out", Long);
        // Nobody there: that is no error, and no success either.
        Assert.Contains("1 tests, no errors, 1 left out", system.Run("diag keys", Long));
    }

    [Theory]
    [InlineData("xy", "440 Hz were heard")]
    [InlineData("n", "nobody hears it")]
    public void APersonIsAskedForATone(string keys, string result)
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("cls\ndiag tone\n");
        system.Expect("Do you hear a tone?");
        system.Session.RunFor(100_000);
        Assert.Contains(system.Session.Computer.Sound.Voices, voice => voice.Frequency == 440);
        system.Session.Type(keys);
        system.Expect(" left out", Long);
        Assert.Contains(result, system.Screen);
        Assert.DoesNotContain(system.Session.Computer.Sound.Voices, voice => voice.Frequency == 440);
    }

    [Theory]
    [InlineData(0, "counter -1 counts what 0 gives")]
    [InlineData(4, "ERROR")]
    public void AWireBetweenTwoCountersIsFoundAndABadOneToo(int lost, string text)
    {
        int seen = 0;
        int last = 0;
        string output = RunBroken(ShellSystem.Boot(), "diag wires", c =>
        {
            int level = c.Counters.Out(1);       // the places are 0 to 2, for the counters -1 to 1
            seen += level == 1 && last != 1 ? 1 : 0;
            last = level;
            // A bad contact: some pulses do not get through.
            c.Header[PinHeader.Pins] = lost > 0 && seen % lost == 0 ? -1 : level;
        }, _ => false);
        Assert.True(output.Contains(text, StringComparison.Ordinal), output);
    }

    [Fact]
    public void AWireOnTheHeaderIsLookedFor()
    {
        Assert.Contains("left out: no wire", ShellSystem.Boot().Run("diag wires", Long));
        string output = RunBroken(ShellSystem.Boot(), "diag wires", c =>
        {
            // A wire from pin 3 to pin 5: whichever is the output gives its level to the other one.
            bool fromThree = T3.GetTrit(c.Pins.State.Direction, 3) == 1;
            bool fromFive = T3.GetTrit(c.Pins.State.Direction, 5) == 1;
            c.Header[5] = fromThree ? T3.GetTrit(c.Pins.State.Latch, 3) : null;
            c.Header[3] = fromFive ? T3.GetTrit(c.Pins.State.Latch, 5) : null;
        }, _ => false);
        Assert.True(output.Contains("1 wires, the first from pin 3 to 5", StringComparison.Ordinal), output);
    }

    [Fact]
    public void AWordChoosesTestsAndANumberTheRounds()
    {
        ShellSystem system = ShellSystem.Boot();
        string output = system.Run("diag 3 jumps", Long);
        Assert.Contains("Round 3", output);
        Assert.Contains("3 tests, no errors", output);
        Assert.Contains("There is no test", system.Run("diag nonsense"));
    }

    [Fact]
    public void PinsOfAnotherProgramAreLeftAlone()
    {
        const string Holder = """
            #include <pins.h>
            #include <dos.h>
            int main(void) { pin_output(3); pin_write(3, 1); counter_start(0, 5000, 100, 0); dos_sleep(100000); return 0; }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\BIN\HOLDER.EXE", Holder));
        system.Run("holder &");
        string output = system.Run("diag pins", Long);
        Assert.Contains("left out", output);
        Assert.Equal(1, T3.GetTrit(system.Session.Computer.Pins.Levels, 3));
        Assert.Contains("left out", system.Run("diag counters", Long));
    }

    /// <summary>The pictures of the test confuse <see cref="ShellSystem.Run"/>, so this waits for the last line.</summary>
    private static string RunAll(ShellSystem system)
    {
        system.Session.Type("diag\n");
        system.Expect($"{Tests} tests", Long);
        system.Expect("left out\nC:\\>");
        return system.Screen;
    }

    /// <summary>Runs a command while something in the machine is broken: `fault` is done again and again, cycle by cycle while `close`.</summary>
    private static string RunBroken(ShellSystem system, string command, Action<Computer> fault, Func<Computer, bool> close)
    {
        Computer computer = system.Session.Computer;
        system.Session.Type("cls\n" + command + "\n");
        for (long i = 0; i < 12_000_000; i++)
        {
            fault(computer);
            system.Session.RunFor(close(computer) ? 1 : 97);
            if (i % 5_000 == 0 && system.Screen.Contains(" left out", StringComparison.Ordinal))
            {
                return system.Screen;
            }
        }
        Assert.Fail("It does not end:\n" + system.Screen);
        return string.Empty;
    }

    private static bool StepUntil(ShellSystem system, Func<Computer, bool> condition)
    {
        for (int i = 0; i < 1_000_000 && !condition(system.Session.Computer); i++)
        {
            system.Session.RunFor(7);
        }
        return condition(system.Session.Computer);
    }

    private static string Describe(Computer c)
    {
        string palette = string.Join(',', c.Video.Palette);
        string voices = string.Join(',', c.Sound.Voices);
        // 2027-01-01: the page of the first screen slides while much is printed, and may be anywhere between these two.
        string start = c.Video.Start is >= 16_403 and <= 75_452 ? "text" : $"{c.Video.Start}";
        return $"enabled {c.Interrupts.Enabled}, timer {c.Timer.Reload} {c.Timer.Running}, mode {c.Video.Mode}, start {start}, "
            + $"shape {c.Video.Shape}, border {c.Video.Border}, palette {palette}, voices {voices}, pins {c.Pins.Levels} {c.Pins.State.Direction} {c.Pins.State.Enable}, "
            + $"more lines {c.MoreInterrupts.Enabled}, alarm {c.Clock.State.Alarm} {c.Clock.State.IsArmed} {c.Clock.State.ShowsAlarm} {c.Clock.State.IsHeld}, "
            + $"counters {c.Counters.IsAtRest}, features {c.Cpu.Cfg}, vectors {c.Cpu.Ivec}, serial {c.ReadPort(92)} {c.ReadPort(93)}";
    }

    /// <summary>The kernel from its vectors on, as far as there is only code. Its variables follow later.</summary>
    private static short[] Kernel(Computer c)
    {
        short[] part = new short[30_000];
        c.Memory.ReadBlock(-729_360, part);
        return part;
    }

    internal static AssemblyOutput BuildWithWrongResult(string instruction)
    {
        return Build(instruction);
    }

    private static AssemblyOutput Build(string? instruction = null, Func<string, string, string>? change = null)
    {
        string folder = Path.Combine(LibraryHost.OsFolder, "bin", "diag");
        List<SourceText> sources = [];
        foreach (string file in Directory.GetFiles(folder).Where(f => f.EndsWith(".c", StringComparison.Ordinal) || f.EndsWith(".asm", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            string text = File.ReadAllText(file);
            if (instruction is not null && Path.GetFileName(file) == "vectors.asm")
            {
                string[] lines = text.Split('\n');
                int at = Array.FindIndex(lines, l => l.Contains("; " + instruction, StringComparison.Ordinal));
                string[] parts = lines[at].Split(';');
                string[] numbers = parts[0].Split(',');
                numbers[4] = numbers[4].Trim() == "7" ? " 8" : " 7";
                lines[at] = string.Join(',', numbers) + " ;" + parts[1];
                text = string.Join('\n', lines);
            }
            sources.Add(new SourceText(Path.GetFileName(file), change is null ? text : change(Path.GetFileName(file), text)));
        }
        AssemblyOutput built = ProgramBuilder.Build(sources, Path.Combine(LibraryHost.OsFolder, "lib"),
            new AssemblerOptions { Include = (name, _) => File.Exists(Path.Combine(folder, name)) ? new SourceText(name, File.ReadAllText(Path.Combine(folder, name))) : null });
        Assert.True(built.Success, string.Join('\n', built.Diagnostics));
        return built;
    }

    private sealed class BadDisk(MemoryDisk disk, int bad) : ISectorStore
    {
        private int _reads;

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            disk.ReadSector(sector, destination);
            if (sector == bad)
            {
                destination[5] = (short)(_reads++ % 2);
            }
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            disk.WriteSector(sector, source);
        }
    }

    /// <summary>Copies of the disk controller are wrong: one tryte is, or the next sector gets the copy as well. What programs write is right.</summary>
    private sealed class SloppyDisk(MemoryDisk disk, bool more) : ISectorStore
    {
        private readonly short[] _last = new short[729];
        private int _from = -1;

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            disk.ReadSector(sector, destination);
            destination.CopyTo(_last);
            _from = sector;
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            disk.WriteSector(sector, source);
            if (_from >= 0 && _from != sector && source.SequenceEqual(_last))
            {
                short[] copy = source.ToArray();
                copy[5] += (short)(more ? 0 : 1);
                disk.WriteSector(more ? sector + 1 : sector, copy);
            }
            _from = -1;
        }
    }

    /// <summary>One tryte of every sector comes out wrong, always in the same way, but only in sectors with the pattern of the test.</summary>
    private sealed class ForgetfulDisk(MemoryDisk disk) : ISectorStore
    {
        private int _reads;

        public int SectorCount => disk.SectorCount;

        public void ReadSector(int sector, Span<short> destination)
        {
            disk.ReadSector(sector, destination);
            // Files of the system are nowhere near the end of the disk, so only the test sees this.
            if (_wrong.Contains(sector) || (sector > 18_000 && ++_reads % 50 == 0))
            {
                destination[7]++;
            }
        }

        public void WriteSector(int sector, ReadOnlySpan<short> source)
        {
            disk.WriteSector(sector, source);
            if (source[0] == 2187 && source[1] == -2187)
            {
                _wrong.Add(sector);
            }
        }

        private readonly HashSet<int> _wrong = [];
    }
}
