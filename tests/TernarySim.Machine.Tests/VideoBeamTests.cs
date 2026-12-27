using System.Runtime.CompilerServices;
using System.Text.Json;
using TernarySim.Core;

namespace TernarySim.Machine.Tests;

/// <summary>The beam of docs/spec/02-machine.md: where it is, what it carries, and that it sends the picture that the page paints.</summary>
public sealed class VideoBeamTests
{
    private const int Black = -9841;
    private const int White = 9841;

    private static readonly JsonElement Shared = JsonDocument.Parse(File.ReadAllText(RepositoryFile("tests/shared/beam.json"))).RootElement;

    public static TheoryData<string, string> Scenes()
    {
        TheoryData<string, string> data = new TheoryData<string, string>();
        foreach (JsonElement scene in Shared.GetProperty("scenes").EnumerateArray())
        {
            data.Add(scene.GetProperty("name").GetString()!, scene.GetRawText());
        }
        return data;
    }

    /// <summary>web/src/signals/beam.test.ts holds the painter of the page to the same numbers.</summary>
    [Theory]
    [MemberData(nameof(Scenes))]
    public void EveryDotIsTheOneThatThePagePaints(string name, string json)
    {
        JsonElement scene = JsonDocument.Parse(json).RootElement;
        Computer computer = Asm.NewComputer();
        Prepare(computer, scene);
        bool blinkOn = scene.GetProperty("blinkOn").GetBoolean();
        int width = VideoBeam.DotsPerLine(computer.Video.Mode);
        int height = new[] { 400, 162, 486 }[computer.Video.Mode];
        Assert.Equal(new[] { 720, 243, 648 }[computer.Video.Mode], width);
        uint checksum = 2166136261;
        int painted = -1;
        int[] rows = new int[height];
        for (int line = 0; line < 486; line++)
        {
            int row = line * height / 486;
            rows[row]++;
            uint before = checksum;
            for (int x = 0; x < width; x++)
            {
                checksum = unchecked((checksum ^ (uint)(VideoBeam.Dot(computer.Video, computer.Memory, line, x, blinkOn) - Black)) * 16777619);
            }
            // The picture has fewer rows than the beam has lines. Then some rows are drawn twice or three times.
            checksum = row == painted ? before : checksum;
            painted = row;
        }
        Assert.All(rows, (int times) => Assert.InRange(times, 1, 3));
        Assert.True(scene.GetProperty("checksum").GetUInt32() == checksum, $"{name}: {checksum}");
    }

    [Fact]
    public void TheCharactersAreThoseOfThePage()
    {
        string page = File.ReadAllText(RepositoryFile("web/src/screen/font.ts")).ReplaceLineEndings("\n");
        int from = page.IndexOf('`') + 1;
        string font = page[from..page.IndexOf('`', from)].Trim();
        Assert.True(font.Length > 30_000);
        Assert.Equal(font, CharacterRom.Font.ReplaceLineEndings("\n").Trim());
    }

    [Fact]
    public void AFrameHas525LinesAnd83349Cycles()
    {
        Computer computer = Asm.NewComputer();
        int[] cyclesOfLine = new int[525];
        double last = -1;
        for (int cycle = 0; cycle < 83_349; cycle++)
        {
            BeamMoment beam = At(computer, cycle);
            cyclesOfLine[beam.Line]++;
            // It never goes back.
            Assert.True(beam.Line + beam.Along > last);
            last = beam.Line + beam.Along;
            Assert.Equal(cycle * 525.0 / 83_349, last, 9);
        }
        // 158.76 cycles
        Assert.All(cyclesOfLine, (int cycles) => Assert.InRange(cycles, 158, 159));
        Assert.Equal((0, 0.0), (At(computer, 0).Line, At(computer, 0).Along));
        Assert.Equal((0, 0.0), (At(computer, 83_349).Line, At(computer, 83_349).Along));
        Assert.Equal(At(computer, 40_000), At(computer, 40_000 + (32L * 83_349 * 1_000_000)));
    }

    [Fact]
    public void SyncIsMinusAfterEveryLineAndPlusAfterEveryFrame()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(VideoDevice.Base - 3, 13);
        for (int i = -13; i <= 13; i++)
        {
            // Everything is white, the background too, so that a dark wire can only be a pause.
            computer.WritePort(VideoDevice.Base - 1, i);
            computer.WritePort(VideoDevice.Base - 2, White);
        }
        int pulses = 0;
        int before = 0;
        for (int cycle = 0; cycle < 83_349; cycle++)
        {
            BeamMoment beam = At(computer, cycle);
            int sync = beam.Line >= 486 ? 1 : beam.Along >= 0.8 ? -1 : 0;
            Assert.Equal(sync, beam.Sync);
            Assert.Equal(sync == 0 ? White : Black, beam.Colour);
            pulses += sync == -1 && before != -1 ? 1 : 0;
            before = sync;
        }
        Assert.Equal(486, pulses);
    }

    [Fact]
    public void ACursorBlinksWithTheFrames()
    {
        Computer computer = Asm.NewComputer();
        Assert.Equal(0, computer.Video.Cursor);
        // Row 13 of the cell, where the cursor is a line: the beam draws it in line 16.
        const long Cycle = (16 * 83_349 / 525) + 1;
        computer.Memory.WriteTryte(MemorySystem.VramCentre + 1, 13 - (27 * 13));
        for (int frame = 0; frame < 70; frame++)
        {
            Assert.Equal(frame / 16 % 2 == 0 ? White : Black, At(computer, Cycle + (frame * 83_349L)).Colour);
        }
    }

    [Fact]
    public void AResetBeginsAFrameAnew_AndASnapshotGoesOnWhereItWas()
    {
        Computer computer = Asm.NewComputer();
        computer.Cpu.Cycles = 1_234_567;
        BeamMoment before = At(computer, computer.Cpu.Cycles);
        Assert.Equal(1_234_567 % 83_349 * 525 / 83_349, before.Line);
        byte[] saved = Snapshot.Save(computer);
        computer.Reset();
        Assert.Equal((0, 0.0), (At(computer, computer.Cpu.Cycles).Line, At(computer, computer.Cpu.Cycles).Along));
        Snapshot.Restore(computer, saved);
        Assert.Equal(before, At(computer, computer.Cpu.Cycles));
    }

    [Fact]
    public void APictureThatRunsOutOfTheVideoMemoryGoesOnAsThePageShowsIt()
    {
        Computer computer = Asm.NewComputer();
        computer.WritePort(VideoDevice.Base, 1);
        computer.WritePort(VideoDevice.Base + 1, MemorySystem.VramMax - 1);
        computer.Memory.WriteTryte(MemorySystem.VramCentre + MemorySystem.VramMax - 1, 5);
        computer.Memory.WriteTryte(MemorySystem.VramCentre + MemorySystem.VramMax, 6);
        Assert.Equal([5, 6, 0, 0], Enumerable.Range(0, 4).Select((int x) => VideoBeam.Dot(computer.Video, computer.Memory, 0, x, true)));
    }

    private static BeamMoment At(Computer computer, long cycle)
    {
        return VideoBeam.At(computer.Video, computer.Memory, cycle);
    }

    /// <summary>The generator that beam.json describes.</summary>
    private static void Prepare(Computer computer, JsonElement scene)
    {
        uint x = scene.GetProperty("seed").GetUInt32();
        int Next()
        {
            x = unchecked((x * 1103515245) + 12345) & 0x7fffffff;
            return (int)((x >> 8) % T3.TryteMod) - T3.TryteMax;
        }
        int mode = scene.GetProperty("mode").GetInt32();
        int start = scene.GetProperty("start").GetInt32();
        computer.WritePort(VideoDevice.Base, mode);
        computer.WritePort(VideoDevice.Base + 1, start);
        computer.WritePort(VideoDevice.Base + 2, scene.GetProperty("cursor").GetInt32());
        computer.WritePort(VideoDevice.Base + 3, scene.GetProperty("shape").GetInt32());
        if (scene.GetProperty("randomPalette").GetBoolean())
        {
            for (int i = -13; i <= 13; i++)
            {
                computer.WritePort(VideoDevice.Base - 1, i);
                computer.WritePort(VideoDevice.Base - 2, Next());
            }
        }
        int length = VideoDevice.PictureTrytes(mode);
        for (int i = 0; i < length; i++)
        {
            int value = Next();
            int above = value + T3.TryteMax;
            bool isCharacter = mode == 0 && i % 2 == 0 && above % 10 != 0;
            computer.Memory.WriteTryte(MemorySystem.VramCentre + start + i, isCharacter ? 32 + (above % 95) : value);
        }
    }

    private static string RepositoryFile(string path, [CallerFilePath] string here = "")
    {
        return Path.Combine(Path.GetDirectoryName(here)!, "..", "..", path);
    }
}
