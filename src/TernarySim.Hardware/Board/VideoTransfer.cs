using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>
/// Moves the state of the video controller between U8, where that is made of gates, and the computer object. The object is kept up to date all the
/// time, because the page paints its picture from it: <see cref="NoteWrite"/> before each clock edge and <see cref="PassOn"/> after it.
/// </summary>
internal sealed class VideoTransfer
{
    private const int NoWrite = int.MinValue;

    private readonly ICircuitSimulator _simulator;
    private readonly Computer _computer;
    private readonly string _path;
    private readonly int[][] _writes;
    private readonly int[] _written;
    private readonly PictureCountBehavior? _frames;
    private int _register = NoWrite;
    private int _value;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="computer">Its video device is the model of the same chip.</param>
    /// <param name="frames">What counts the pictures in the chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public VideoTransfer(ICircuitSimulator simulator, Computer computer, PictureCountBehavior? frames, string path = "u8")
    {
        _simulator = simulator;
        _computer = computer;
        _frames = frames;
        _path = path.Length == 0 ? "" : path + "/";
        string[] names = ["BORDER", "COLOUR", "INDEX", "MODE", "START", "CURSOR", "SHAPE"];
        _writes = names.Select((string name) => Nets("access", "WRITE_" + name)).ToArray();
        _written = Nets("registers", "D");
    }

    /// <summary>From the computer object into the chip: the registers, the counters of the beam, and the trytes that are on their way to the monitor.</summary>
    public void Load()
    {
        VideoDevice video = _computer.Video;
        Write("registers", "MODE", video.Mode);
        Write("registers", "START", video.Start);
        Write("registers", "CURSOR", video.Cursor);
        Write("registers", "SHAPE", video.Shape);
        Write("registers", "INDEX", video.PaletteIndex);
        WriteFlops("registers/border", video.Border, 0, 3);
        _register = NoWrite;
        _frames?.Forget();
        LoadBeam();
    }

    /// <summary>The place of the beam for the cycle that the computer object is in. Everything else in the chip stays as it is.</summary>
    public void LoadBeam()
    {
        long now = _computer.Cpu.Cycles;
        BeamPlace place = BeamPlace.At(now + VideoCounters.Lead);
        Write("beam/text", "DOT", place.Text);
        Write("beam/text", "REST", place.TextRest);
        Write("beam/fine", "DOT", place.Fine);
        Write("beam/fine", "REST", place.FineRest);
        Write("beam/block", "DOT", place.Block);
        Write("beam/block", "REST", place.BlockRest);
        Write("beam/lines", "LINE", place.Line);
        Write("beam/lines", "FRACTION", place.Fraction);
        Write("beam/lines", "GLYPH_ROW", place.GlyphRow);
        Write("beam/lines", "CELL_ROW", place.CellRow);
        WriteFlop("beam/new_line", place.NewLine ? 1 : -1);
        Write("beam/blink", "COUNT", place.Pictures);
        Write("beam/blink", "ON", place.BlinkOn ? 1 : -1);
        Write("beam/sync", "WAS_BELOW", place.WasBelow ? 1 : -1);

        // What the last cycles have fetched. The registers and the memory are taken as they are now.
        VideoWindow next = VideoWindow.At(_computer, now + 1);
        VideoWindow shown = VideoWindow.At(_computer, now);
        for (int i = 0; i < 3; i++)
        {
            WriteFlops("fetched", next.Trytes[i], 9 * i, 9);
            WriteFlops("window", i == 0 && _computer.Video.Mode == 0 ? shown.Next.Glyph : shown.Trytes[i], 9 * i, 9);
        }
        WriteFlops("fetched_place", next.Place, 0, 3);
        WriteFlops("fetched_seen", next.Seen, 0, 3);
        WriteFlop("fetched_sync", next.Sync);
        WriteFlop("fetched_cursor", next.AtCursor ? 1 : -1);
        WriteFlops("window_place", shown.Place, 0, 3);
        WriteFlops("window_seen", shown.Seen, 0, 3);
        WriteFlop("window_sync", shown.Sync);
        VideoCell cell = shown.Present;
        WriteFlops("cell", cell.Glyph, 0, 9);
        WriteFlops("cell", cell.Attribute, 9, 6);
        WriteFlops("cell", T3.GetTrit(cell.Attribute, 8), 15, 1);
        WriteFlops("cell", cell.IsSeen ? 1 : -1, 16, 1);
    }

    /// <summary>To be called while the circuit has settled, before the clock rises.</summary>
    public void NoteWrite()
    {
        _register = NoWrite;
        for (int i = 0; i < _writes.Length; i++)
        {
            if (_simulator.Read(_writes[i]) > 0)
            {
                _register = i - 3;
                _value = _simulator.Read(_written);
            }
        }
    }

    /// <summary>After the clock edge: the computer object does the same write.</summary>
    public void PassOn()
    {
        if (_register != NoWrite)
        {
            _computer.Video.Write(_register, _value);
            _register = NoWrite;
        }
    }

    private void Write(string module, string port, int value)
    {
        _simulator.Write(Nets(module, port), value);
    }

    private void WriteFlop(string register, int trit)
    {
        WriteFlops(register, trit, 0, 1);
    }

    private void WriteFlops(string register, int value, int from, int width)
    {
        _simulator.Write(Nets(register, "Q").AsSpan(from, width), value);
    }

    private int[] Nets(string module, string port)
    {
        return _simulator.Design.Find(_path + module).PortNets(port).ToArray();
    }
}

/// <param name="Glyph">Nine dots after hiding, thickening, lines and turning over.</param>
/// <param name="Attribute">The second tryte of the character.</param>
/// <param name="IsSeen">False beside the picture.</param>
internal readonly record struct VideoCell(int Glyph, int Attribute, bool IsSeen);

/// <summary>What the registers behind the video memory hold for the dots of one clock cycle, worked out from the computer object.</summary>
/// <param name="Trytes">The three that were fetched. In text the first two are the character after the present one.</param>
/// <param name="Place">Where the first dot is in the character or tryte, as LOW in PictureEdges.</param>
/// <param name="Seen">+ or - for each tryte.</param>
/// <param name="AtCursor">The cursor is on the fetched character.</param>
/// <param name="Next">In text the fetched character, ready to be shown.</param>
/// <param name="Present">In text the character under the beam.</param>
internal sealed record VideoWindow(int[] Trytes, int Place, int Seen, int Sync, bool AtCursor, VideoCell Next, VideoCell Present)
{
    private const int CharacterRows = 16;

    public static VideoWindow At(Computer computer, long cycle)
    {
        VideoDevice video = computer.Video;
        BeamPlace place = BeamPlace.At(cycle);
        BeamMoment beam = VideoBeam.At(video, computer.Memory, cycle);
        bool isBelow = place.Line > 121;
        int third = T3.Sum(T3.GetTrit(place.Text, 2), T3.GetTrit(place.Text, 6));
        if (video.Mode == 0)
        {
            int column = (place.Text + 364) / 9;
            // Left of the picture the division rounds the wrong way, but nobody sees that.
            int cell = ((place.CellRow + 13) * VideoDevice.Columns) + column;
            int first = video.Start + (2 * cell);
            int[] character = Enumerable.Range(first, 3).Select((int address) => Read(computer, address)).ToArray();
            bool isSeen = place.Text >= -364 && column < VideoDevice.Columns && !isBelow;
            VideoCell present = Decode(computer, place, cell - 1, column >= 1 && place.Text >= -364 && !isBelow);
            return new VideoWindow(character, T3.Mask(place.Text, 4) + (9 * third), isSeen ? 1 : -1, beam.Sync, cell == video.Cursor, Decode(computer, place, cell, isSeen), present);
        }
        bool isFine = video.Mode == 2;
        int line = place.Line + 364;
        int tryte = isFine ? T3.Shr(place.Fine, 1) : place.Block;
        int address = video.Start + tryte + 121 + (isFine ? line * VideoDevice.FineRowTrytes : line / 3 * VideoDevice.PixelWidth);
        int last = isFine ? 94 : 121;
        int seen = Enumerable.Range(0, 3).Sum((int i) => (Math.Abs(tryte + i) <= 121 && tryte + i <= last && !isBelow ? 1 : -1) * T3.Pow3(i));
        return new VideoWindow(Enumerable.Range(address, 3).Select((int a) => Read(computer, a)).ToArray(), (isFine ? T3.GetTrit(place.Fine, 0) : 0) + (9 * third), seen, beam.Sync, false, default, default);
    }

    private static VideoCell Decode(Computer computer, BeamPlace place, int cell, bool isSeen)
    {
        VideoDevice video = computer.Video;
        int character = Read(computer, video.Start + (2 * cell));
        int attribute = Read(computer, video.Start + (2 * cell) + 1);
        bool hasCursor = cell == video.Cursor && place.BlinkOn;
        bool isHidden = T3.GetTrit(attribute, 7) > 0 && !place.BlinkOn;
        bool isLine = place.GlyphRow is 0 or 1 && ((hasCursor && video.Shape == 0) || (place.GlyphRow == 1 && T3.GetTrit(attribute, 6) > 0));
        bool isStruck = place.GlyphRow == 8 - 13 && T3.GetTrit(attribute, 6) < 0;
        int dots = isHidden ? -T3.TryteMax : CharacterRom.Row(character, Math.Min(place.GlyphRow + 13, CharacterRows - 1));
        if (T3.GetTrit(attribute, 7) < 0)
        {
            dots = VideoBeam.Lean(dots, place.GlyphRow + 13);
        }
        if (T3.GetTrit(attribute, 8) > 0)
        {
            // The leftmost dot has no neighbour, and the lowest trit of what is shifted out is lost.
            dots = T3.Max(dots, T3.Shr(dots, 1) - (T3.Pow3(8)));
        }
        dots = isLine || isStruck ? T3.TryteMax : dots;
        return new VideoCell(hasCursor && video.Shape > 0 ? -dots : dots, attribute, isSeen);
    }

    /// <summary>The chip has eleven address trits: past the end of its memory comes the other end.</summary>
    private static int Read(Computer computer, int address)
    {
        return computer.Memory.Vram[T3.Mask(T3.Wrap18(address), MemorySystem.VramMax) + MemorySystem.VramMax];
    }
}
