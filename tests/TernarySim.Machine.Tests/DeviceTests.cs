using TernarySim.Core;

namespace TernarySim.Machine.Tests;

/// <summary>Port sequences written from docs/spec/02-machine.md.</summary>
public sealed class DeviceTests
{
    [Fact]
    public void Memory_FollowsTheMap()
    {
        MemorySystem memory = new();
        memory.WriteWord(MemorySystem.RamMax, 12345678);
        Assert.Equal(T3.Lo(12345678), memory.ReadWord(MemorySystem.RamMax));
        memory.WriteWord(-MemorySystem.RamMax - 1, T3.Join(5, 6));
        Assert.Equal(T3.Join(0, 6), memory.ReadWord(-MemorySystem.RamMax - 1));
        memory.WriteTryte(MemorySystem.RomCentre, 9);
        Assert.Equal(0, memory.ReadTryte(MemorySystem.RomCentre));
        memory.WriteTryte(MemorySystem.VramCentre + MemorySystem.VramMax, -7);
        Assert.Equal(-7, memory.Vram[^1]);
        memory.WriteTryte(MemorySystem.VramCentre + MemorySystem.VramMax + 1, 3);
        Assert.Equal(0, memory.ReadTryte(MemorySystem.VramCentre + MemorySystem.VramMax + 1));
        Assert.Equal(0, memory.ReadWord(T3.WordMax));
        memory.WriteWord(7, -T3.WordMax);
        Assert.Equal(-T3.WordMax, memory.ReadWord(7));
        Assert.Throws<ArgumentException>(() => memory.LoadRom(new short[19684]));
    }

    [Fact]
    public void Ports_AreCentredOnMultiplesOfNine_AndUnknownOnesReadZero()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(19, 500);
        Assert.Equal(500, computer.ReadPort(19));
        foreach (int port in new[] { 0, 4, 86, 95, 104, 5000, -1, -13, -14, T3.WordMax, -T3.WordMax })
        {
            computer.WritePort(port, 1);
            Assert.Equal(0, computer.ReadPort(port));
        }
    }

    [Fact]
    public void InterruptController_LatchesEnablesAndPrioritises()
    {
        Computer computer = Asm.NewComputer();
        computer.Interrupts.Pulse(2);
        computer.Interrupts.Pulse(0);
        Assert.Equal(1 + 9, computer.ReadPort(9));
        Assert.Equal(-1, computer.ReadPort(11));
        Assert.False(computer.InterruptPending);
        computer.WritePort(10, 9);
        Assert.Equal(2, computer.ReadPort(11));
        Assert.Equal(-12, computer.InterruptVector);
        computer.WritePort(10, 13);
        Assert.Equal(-10, computer.InterruptVector);
        // Only + trits acknowledge.
        computer.WritePort(9, 1 - 9);
        Assert.Equal(9, computer.ReadPort(9));
        computer.WritePort(9, 9);
        Assert.False(computer.InterruptPending);
    }

    [Fact]
    public void LevelLine_LatchesAgainWhileTheDeviceHoldsIt()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(10, 3);
        computer.Keyboard.Press(65, 'a');
        computer.WritePort(9, 3);
        Assert.True(computer.InterruptPending);
        computer.ReadPort(27);
        Assert.True(computer.InterruptPending);
        computer.WritePort(9, 3);
        Assert.False(computer.InterruptPending);
    }

    [Fact]
    public void Timer_CountsReloadsAndPulses()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(19, 100);
        computer.Advance(1000);
        Assert.Equal(0, computer.ReadPort(9));
        computer.WritePort(20, 1);
        Assert.Equal(100, computer.ReadPort(18));
        Assert.Equal(100, computer.CyclesUntilNextEvent);
        computer.Advance(99);
        Assert.Equal(1, computer.ReadPort(18));
        Assert.Equal(0, computer.ReadPort(9));
        computer.Advance(1);
        Assert.Equal(100, computer.ReadPort(18));
        Assert.Equal(1, computer.ReadPort(9));
        computer.Advance(250);
        Assert.Equal(50, computer.ReadPort(18));
        computer.WritePort(20, 0);
        Assert.Equal(long.MaxValue, computer.CyclesUntilNextEvent);
    }

    [Fact]
    public void Keyboard_QueuesEventsInOrder()
    {
        Computer computer = Asm.NewComputer();
        computer.Keyboard.Press(65, 'A', shift: true);
        computer.Keyboard.Release(65, 'A');
        computer.Keyboard.Press(96, ctrl: true, alt: true);
        Assert.Equal(3, computer.ReadPort(28));
        Assert.Equal(3 + 9, computer.ReadPort(29));
        Assert.Equal(T3.Join('A', 65 + 243), computer.ReadPort(27));
        Assert.Equal(T3.Join('A', 65 + 6561), computer.ReadPort(27));
        Assert.Equal(T3.Join(0, 96 + 729 + 2187), computer.ReadPort(27));
        Assert.Equal(0, computer.ReadPort(27));
        for (int i = 0; i < KeyboardDevice.Capacity; i++)
        {
            Assert.True(computer.Keyboard.Press(66, 'b'));
        }
        Assert.False(computer.Keyboard.Press(67, 'c'));
        Assert.True(computer.ReadPort(28) >= 81);
    }

    [Fact]
    public void Mouse_ReportsPositionAndDropsItsLineWhenEventsIsRead()
    {
        Computer computer = Asm.NewComputer();
        computer.Mouse.Update(79, 24, 242, 161, 1 + 9, 2);
        computer.Mouse.Update(79, 24, 242, 161, 1 + 9, -5);
        computer.Mouse.Update(79, 24, 242, 161, 1 + 9);
        Assert.Equal([79, 24, 10, -3, 0], new[] { 36, 37, 38, 39, 39 }.Select(computer.ReadPort));
        Assert.Equal([242, 161], new[] { 35, 34 }.Select(computer.ReadPort));
        computer.WritePort(9, 27);
        Assert.Equal(27, computer.ReadPort(9));
        Assert.Equal(2, computer.ReadPort(40));
        Assert.Equal(0, computer.ReadPort(40));
        computer.WritePort(9, 27);
        Assert.Equal(0, computer.ReadPort(9));
    }

    [Fact]
    public void Mouse_AnswersInPixelsOfTheModeInForce()
    {
        Computer computer = Asm.NewComputer();
        int[] Place() => [computer.ReadPort(35), computer.ReadPort(34)];
        computer.Mouse.Update(0, 0, 700, 700, 0);
        Assert.Equal([242, 161], Place());
        computer.WritePort(45, 2);
        Assert.InRange(Place()[0], 645, 647);
        Assert.InRange(Place()[1], 483, 485);
        computer.Mouse.Update(0, 0, 700, 700, 0);
        Assert.Equal([647, 485], Place());
        computer.Mouse.Update(0, 0, 500, 300, 0);
        Assert.Equal([500, 300], Place());

        // The place is part of a snapshot, in the pixels of that moment.
        Computer copy = Asm.NewComputer();
        Snapshot.Copy(computer, copy);
        Assert.Equal((2, 500, 300), (copy.Video.Mode, copy.ReadPort(35), copy.ReadPort(34)));

        // The mouse lies still while programs change the mode, and does not wander off by that.
        computer.WritePort(45, 0);
        Assert.Equal([187, 100], Place());
        for (int x = 0; x < 243; x++)
        {
            computer.Mouse.Update(0, 0, x, x % 162, 0);
            computer.WritePort(45, 2);
            computer.WritePort(45, 1);
            Assert.Equal([x, x % 162], Place());
        }
    }

    [Fact]
    public void Video_HasThreeModes()
    {
        Computer computer = Asm.NewComputer();
        int[] modes = [.. new[] { 1, 2, 3, 0, 2, -1, 2 }.Select((int mode) =>
        {
            computer.WritePort(45, mode);
            return computer.ReadPort(45);
        })];
        Assert.Equal([1, 2, 0, 0, 2, 0, 2], modes);
        Assert.Equal((4000, 39_366, 104_976), (VideoDevice.PictureTrytes(0), VideoDevice.PictureTrytes(1), VideoDevice.PictureTrytes(2)));
        computer.Reset();
        Assert.Equal(0, computer.ReadPort(45));
    }

    [Fact]
    public void Video_KeepsItsRegistersAndPalette()
    {
        FakeTime time = new();
        Computer computer = Asm.NewComputer(time: time);
        Assert.Equal(-13 * (729 + 27 + 1), computer.Video.Palette[0]);
        Assert.Equal(0, computer.Video.Palette[13]);
        Assert.Equal(9841, computer.Video.Palette[26]);
        computer.WritePort(45, 1);
        computer.WritePort(46, 4374);
        computer.WritePort(47, 1999);
        computer.WritePort(48, -1);
        computer.WritePort(44, -13);
        computer.WritePort(43, 4000);
        computer.WritePort(42, 5);
        Assert.Equal((1, 4374, 1999, -1, 5), (computer.Video.Mode, computer.Video.Start, computer.Video.Cursor, computer.Video.Shape, computer.Video.Border));
        Assert.Equal(4000, computer.Video.Palette[0]);
        Assert.Equal(4000, computer.ReadPort(43));
        time.Now += TimeSpan.FromSeconds(2);
        Assert.Equal(120, computer.ReadPort(49));
    }

    [Theory]
    [InlineData(1, 99, 0, 2)]
    [InlineData(1, -1, 0, 1)]
    [InlineData(1, 0, 0, 0)]
    [InlineData(2, 0, MemorySystem.RamMax - 727, 1)]
    [InlineData(1, 0, -MemorySystem.RamMax - 1, 1)]
    [InlineData(7, 0, 0, 1)]
    [InlineData(1, 0, 0, T3.WordMax)]
    public void Disk_RefusesBadRequestsAtOnce(int command, int sector, int address, int count)
    {
        Computer computer = Asm.NewComputer(disk: new TestDisk(100));
        computer.WritePort(55, sector);
        computer.WritePort(56, address);
        computer.WritePort(57, count);
        computer.WritePort(54, command);
        Assert.Equal(-1, computer.ReadPort(58));
        Assert.Equal(9, computer.ReadPort(9));
    }

    [Fact]
    public void Disk_ReportsAnEmptyDrive()
    {
        Computer computer = Asm.NewComputer();
        Assert.Equal(-2, computer.ReadPort(58));
        Assert.Equal(0, computer.ReadPort(53));
        computer.WritePort(54, 1);
        Assert.Equal(-2, computer.ReadPort(58));
    }

    [Fact]
    public void HostBridge_RunsARequestBlock()
    {
        TestFiles files = new();
        Computer computer = Asm.NewComputer(files: files);
        MemorySystem memory = computer.Memory;
        memory.WriteBlock(500, "a.txt\0"u8.ToArray().Select((byte b) => (short)b).ToArray());
        memory.WriteBlock(600, "b.txt\0"u8.ToArray().Select((byte b) => (short)b).ToArray());
        Assert.Equal(5, Request(computer, op: 1, p1: 500, n: 9 + 2));
        Assert.Equal("open a.txt 2 True", files.Last);
        Assert.Equal(5, Request(computer, op: 1, p1: 500, n: 1));
        Assert.Equal("open a.txt 1 False", files.Last);
        Assert.Equal(6, Request(computer, op: 1, p1: 500, n: 36 + 1));
        Assert.Equal("open a.txt 1 Trits", files.Last);
        Assert.Equal(-1, Request(computer, op: 1, p1: 500, n: -1));
        Assert.Equal(4, Request(computer, op: 15, handle: 6));
        Assert.Equal(3, Request(computer, op: 3, handle: 5, p1: 700, n: 10));
        Assert.Equal([1, 2, 3, 0], Enumerable.Range(700, 4).Select(memory.ReadTryte));
        Assert.Equal(2, Request(computer, op: 4, handle: 5, p1: 701, n: 2));
        Assert.Equal("write 5 2,3", files.Last);
        Assert.Equal(8, Request(computer, op: 5, handle: 5, n: 8));
        Assert.Equal(0, Request(computer, op: 6, p1: 500, p2: 800));
        Assert.Equal(77, memory.ReadTryte(826));
        Assert.Equal(0, Request(computer, op: 7, p1: 500, n: 4, p2: 900));
        Assert.Equal(0, memory.ReadTryte(926));
        Assert.Equal(0, Request(computer, op: 11, p1: 500, p2: 600));
        Assert.Equal("rename a.txt b.txt", files.Last);
        Assert.Equal(0, Request(computer, op: 12, p1: 500, p2: 600));
        Assert.Equal("replace a.txt b.txt", files.Last);
        Assert.Equal(0, Request(computer, op: 13, p1: 500, n: 27));
        Assert.Equal("attributes a.txt 27", files.Last);
        Assert.Equal(0, Request(computer, op: 14, handle: 5, n: 1));
        Assert.Equal("discard 5 True", files.Last);
        Assert.Equal(0, Request(computer, op: 14, handle: 5));
        Assert.Equal("discard 5 False", files.Last);
        Assert.Equal(HostError.Denied, Request(computer, op: 8, p1: 500));
        Assert.Equal(HostError.Failed, Request(computer, op: 99));
        Assert.Equal(HostError.Failed, Request(computer, op: 3, handle: 5, p1: 700, n: -1));
        computer.Host.Files = null;
        Assert.Equal(HostError.Failed, Request(computer, op: 1, p1: 500));
        Assert.Equal(81, computer.ReadPort(9));
    }

    [Fact]
    public void Clock_ReadsTheTimeProvider()
    {
        FakeTime time = new();
        Computer computer = Asm.NewComputer(time: time);
        time.Now += TimeSpan.FromMilliseconds(1500);
        Assert.Equal([1500, 10, 5, 13, 24, 12, 2026, 4], new[] { 72, 73, 74, 75, 76, 71, 70, 69 }.Select(computer.ReadPort));
    }

    [Fact]
    public void Sound_KeepsThreeVoices()
    {
        Computer computer = Asm.NewComputer();
        List<string> heard = [];
        computer.Sound.Changed += (int voice, VoiceState state) => heard.Add($"{voice}:{state.Frequency}/{state.Volume}/{state.Wave}");
        computer.WritePort(81, -1);
        computer.WritePort(82, 440);
        computer.WritePort(83, 99);
        computer.WritePort(84, -1);
        computer.WritePort(81, 1);
        Assert.Equal(0, computer.ReadPort(82));
        computer.WritePort(81, -1);
        Assert.Equal([440, 13, -1], new[] { 82, 83, 84 }.Select(computer.ReadPort));
        Assert.Equal(["-1:440/13/0", "-1:440/13/-1"], heard);
    }

    /// <summary>Louder, louder, stay, softer: the volume follows the row of trits by itself, a step every 3 to the power of 7 cycles at the highest speed.</summary>
    [Fact]
    public void AnEnvelopeMovesTheVolume()
    {
        Computer computer = Asm.NewComputer();
        List<int> heard = [];
        computer.WritePort(83, 5);
        computer.Sound.Changed += (int _, VoiceState state) => heard.Add(state.Volume);
        computer.WritePort(80, (1 + 3 + 0 - 27) - (4 * T3.Pow3(16)));
        const int step = 2187;
        int[] volumes = new int[6];
        for (int i = 0; i < 6; i++)
        {
            computer.Advance(i == 0 ? step - 1 : step);
            volumes[i] = computer.ReadPort(83);
        }
        Assert.Equal([5, 6, 7, 7, 6, 6], volumes);
        // What is left: no steps, only the speed. The program has written once.
        Assert.Equal(-4 * T3.Pow3(16), computer.ReadPort(80));
        Assert.Equal([5], heard);
        Assert.False(computer.Sound.IsBusy);
    }

    [Fact]
    public void AnEnvelopeStopsAtBothEnds_AndEachVoiceHasItsOwn()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(81, -1);
        computer.WritePort(83, 2);
        computer.WritePort(80, -1 - 3 - 9 - 27 + 81);
        computer.WritePort(81, 1);
        computer.WritePort(80, 1 + T3.Pow3(16));
        computer.Advance(4 * T3.Pow3(11));
        Assert.Equal((0, 13, 13), (computer.Sound.Voices[0].Volume, computer.Sound.Voices[1].Volume, computer.Sound.Voices[2].Volume));
        computer.Advance(T3.Pow3(11));
        Assert.Equal(1, computer.Sound.Voices[0].Volume);
        Assert.True(computer.Sound.Voices[2].Row == 0);
    }

    [Fact]
    public void ASnapshotKeepsAnEnvelopeInTheMiddle_AndAnOldOneHasNone()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(82, 440);
        computer.WritePort(85, -1);
        computer.WritePort(80, -1 - 3 - 9 - (2 * T3.Pow3(16)));
        computer.Advance(T3.Pow3(9) + 100);
        byte[] saved = Snapshot.Save(computer);
        Computer other = Asm.NewComputer();
        Snapshot.Restore(other, saved);
        Assert.Equal(new VoiceState(440, 12, 0, -1, -1 - 3 - (2 * T3.Pow3(16)), 100), other.Sound.Voices[1]);
        other.Advance(T3.Pow3(9) - 100);
        Assert.Equal(11, other.Sound.Voices[1].Volume);
        Snapshot.Restore(other, DmaTests.Pack(OldSnapshots.Version14(saved), 14));
        Assert.Equal(new VoiceState(440, 12, 0), other.Sound.Voices[1]);
        Assert.False(other.Sound.IsBusy);
    }

    [Fact]
    public void TheSameNoteTwiceIsPlayedTwice()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(80, -1);
        int number = computer.Sound.Played[1].Number;
        computer.WritePort(80, -1);
        Assert.Equal(number + 1, computer.Sound.Played[1].Number);
        computer.WritePort(85, 5);
        Assert.Equal(-1, computer.ReadPort(85));
        Assert.Equal(-1, computer.Sound.Played[1].State.Side);
    }

    /// <summary>Whoever makes the sound hears where a note is now, not how it began: after a pause, and after steps back.</summary>
    [Fact]
    public void ANoteGoesOnWhereItWas()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(82, 440);
        computer.WritePort(80, -(T3.Pow3(16) - 1) / 2);
        PlayedVoice begun = computer.Sound.Played[1];
        PlayedVoice other = computer.Sound.Played[0];
        computer.Sound.PlayFrom(computer.Sound.State);
        Assert.Equal(begun, computer.Sound.Played[1]);
        ClockedNote early = computer.NoteClocked();
        computer.Advance(5L * T3.Pow3(11));
        Assert.Equal(begun, computer.Sound.Played[1]);
        computer.Sound.PlayFrom(computer.Sound.State);
        Assert.Equal((8, begun.Number + 1), (computer.Sound.Played[1].State.Volume, computer.Sound.Played[1].Number));
        Assert.Equal(computer.Sound.Voices[1], computer.Sound.Played[1].State);

        List<int> heard = [];
        computer.Sound.Changed += (int voice, VoiceState state) => heard.Add(state.Volume);
        computer.GoBack(early, 0);
        Assert.Equal((13, begun.Number + 2), (computer.Sound.Played[1].State.Volume, computer.Sound.Played[1].Number));
        Assert.Equal([13], heard);
        Assert.Equal(other, computer.Sound.Played[0]);
        computer.Reset();
        Assert.Equal(0, computer.Sound.Played[1].State.Frequency);
    }

    [Fact]
    public void System_ReportsTextProgramsAndPower()
    {
        Computer computer = Asm.NewComputer();
        string text = string.Empty;
        ProgramNotice? notice = null;
        computer.System.DebugText += (string s) => text += s;
        computer.System.ProgramEvent += (ProgramNotice n) => notice = n;
        computer.WritePort(99, 'H');
        computer.WritePort(99, 0x2550);
        Assert.Equal("H\u2550", text);
        computer.WritePort(100, 7);
        Assert.Equal(7, computer.System.PostCode);
        Assert.Equal(5000, computer.ReadPort(103));
        Assert.NotEqual(computer.ReadPort(101), computer.ReadPort(101));
        int[] block = [1, 4, 20000, 300, 5555];
        for (int i = 0; i < block.Length; i++)
        {
            computer.Memory.WriteWord(200 + (2 * i), block[i]);
        }
        computer.Memory.WriteBlock(300, [(short)'X', 0]);
        computer.WritePort(98, 200);
        Assert.Equal(new ProgramNotice(ProgramEventKind.Loaded, 4, 20000, "X", 5555), notice);
        computer.WritePort(102, 2);
        Assert.Equal(PowerRequest.Reset, computer.System.PowerRequest);
        computer.Reset();
        Assert.Equal(PowerRequest.None, computer.System.PowerRequest);
    }

    [Fact]
    public void Reset_PutsTheCpuAtTheCentreOfRom()
    {
        Computer computer = new(new ComputerOptions { Rom = [1, 2, 3], Switches = 13 });
        Assert.Equal(-1594323, computer.Cpu.Pc);
        Assert.Equal((13, -1, 0), (computer.Cpu.Cfg, computer.Cpu.I, computer.Cpu.Ivec));
        Assert.Equal(1, computer.Memory.ReadTryte(-1594323 - 9841));
    }

    private static int Request(Computer computer, int op, int handle = 0, int p1 = 0, int n = 0, int p2 = 0)
    {
        int[] fields = [op, handle, p1, n, p2, 999];
        for (int i = 0; i < fields.Length; i++)
        {
            computer.Memory.WriteWord(400 + (2 * i), fields[i]);
        }
        computer.WritePort(64, 400);
        computer.WritePort(63, 1);
        return computer.Memory.ReadWord(410);
    }

    private sealed class TestFiles : IHostFiles
    {
        public string Last { get; private set; } = string.Empty;

        public int Open(string path, int mode, bool binary)
        {
            Last = $"open {path} {mode} {binary}";
            return 5;
        }

        public int Open(string path, int mode, HostForm form)
        {
            Last = $"open {path} {mode} {form}";
            return 6;
        }

        public int Form(int handle) => handle == 6 ? (int)HostForm.Trits : HostError.BadHandle;

        public int Close(int handle) => 0;

        public int Discard(int handle, bool alsoNew)
        {
            Last = $"discard {handle} {alsoNew}";
            return 0;
        }

        public int Read(int handle, Span<short> destination)
        {
            destination[0] = 1;
            destination[1] = 2;
            destination[2] = 3;
            return 3;
        }

        public int Write(int handle, ReadOnlySpan<short> source)
        {
            Last = $"write {handle} {string.Join(',', source.ToArray())}";
            return source.Length;
        }

        public int Seek(int handle, int position) => position;

        public int Stat(string path, Span<short> entry)
        {
            entry[26] = 77;
            return 0;
        }

        public int List(string path, int index, Span<short> entry)
        {
            entry[26] = 5;
            return 0;
        }

        public int Delete(string path) => throw new UnauthorizedAccessException();

        public int MakeDirectory(string path) => 0;

        public int RemoveDirectory(string path) => 0;

        public int Rename(string from, string to)
        {
            Last = $"rename {from} {to}";
            return 0;
        }

        public int Replace(string from, string to)
        {
            Last = $"replace {from} {to}";
            return 0;
        }

        public int SetAttributes(string path, int attributes)
        {
            Last = $"attributes {path} {attributes}";
            return 0;
        }
    }
}

internal sealed class TestDisk(int sectors) : ISectorStore
{
    public short[] Data { get; } = new short[sectors * 729];

    public int SectorCount => sectors;

    public void ReadSector(int sector, Span<short> destination)
    {
        Data.AsSpan(sector * 729, 729).CopyTo(destination);
    }

    public void WriteSector(int sector, ReadOnlySpan<short> source)
    {
        source.CopyTo(Data.AsSpan(sector * 729, 729));
    }
}
