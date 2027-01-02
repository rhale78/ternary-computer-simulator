using TernarySim.Core;

namespace TernarySim.Machine;

/// <param name="Line">0 to 524; the first 486 are seen.</param>
/// <param name="Along">Part of the line that is over, 0 to 1. The picture ends at 0.8.</param>
/// <param name="Colour">What RED, GREEN and BLUE carry: 729·red + 27·green + blue with parts from -13 to 13.</param>
/// <param name="Sync">0 while the picture is drawn, - in the pause at the end of a line, + in the pause at the end of a frame.</param>
public readonly record struct BeamMoment(int Line, double Along, int Colour, int Sync);

/// <summary>
/// What the four monitor wires carry, see "Beam" in docs/spec/02-machine.md. There is no beam state to keep: the place follows from the cycle
/// count, and the colour from the registers and the video memory at this moment. So a snapshot has it without storing it, and a reset, which sets
/// the cycle count to 0, begins a new frame at its first dot.
/// </summary>
public static class VideoBeam
{
    /// <summary>1/60 s at 5 MHz, and a multiple of three: 3 · 27,783.</summary>
    public const int CyclesPerFrame = 83_349;

    public const int Lines = 525;

    /// <summary>Lines that carry the picture. The pause at the end of the frame takes the others.</summary>
    public const int PictureLines = 486;

    /// <summary>The cursor and blinking characters are seen for so many frames and then hidden for as many.</summary>
    public const int BlinkFrames = 16;

    private const int Black = -T3.TryteMax;
    private const int UnderlineRow = 14;
    private const int StrikeRow = 8;
    private const int CursorRow = 13;

    // A line lasts 83,349 / 525 = 3969 / 25 cycles, so in units of 1/3969 of a line every place is a whole number.
    private const int CycleParts = 25;
    private const int LineParts = 3969;

    /// <summary>The wires at the start of a clock cycle.</summary>
    public static BeamMoment At(VideoDevice video, MemorySystem memory, long cycle)
    {
        int parts = (int)(cycle % CyclesPerFrame) * CycleParts;
        int line = parts / LineParts;
        int along = parts - (line * LineParts);
        if (line >= PictureLines)
        {
            return new BeamMoment(line, (double)along / LineParts, Black, 1);
        }
        // Four fifths of a line belong to the picture.
        int seen = along * 5;
        if (seen >= LineParts * 4)
        {
            return new BeamMoment(line, (double)along / LineParts, Black, -1);
        }
        int x = seen * DotsPerLine(video.Mode) / (LineParts * 4);
        return new BeamMoment(line, (double)along / LineParts, Dot(video, memory, line, x, BlinkIsOn(cycle)), 0);
    }

    public static bool BlinkIsOn(long cycle)
    {
        return cycle / CyclesPerFrame / BlinkFrames % 2 == 0;
    }

    public static int DotsPerLine(int mode)
    {
        return mode switch
        {
            1 => VideoDevice.PixelWidth,
            2 => VideoDevice.FineWidth,
            _ => VideoDevice.Columns * CharacterRom.Width,
        };
    }

    /// <summary>
    /// Colour of one dot. The page paints the same picture by the same rules (web/src/screen/picture.ts); tests/shared/beam.json holds the two together.
    /// </summary>
    /// <param name="line">Line of the beam, 0 to 485.</param>
    /// <param name="x">0 to <see cref="DotsPerLine"/> - 1.</param>
    public static int Dot(VideoDevice video, MemorySystem memory, int line, int x, bool blinkOn)
    {
        int first = MemorySystem.VramCentre + video.Start;
        switch (video.Mode)
        {
            case 1:
                int row = line * VideoDevice.PixelHeight / PictureLines;
                return memory.ReadTryte(first + (row * VideoDevice.PixelWidth) + x);
            case 2:
                int tryte = memory.ReadTryte(first + (line * VideoDevice.FineRowTrytes) + (x / VideoDevice.FinePixelsPerTryte));
                return video.Palette[T3.ShiftCount(T3.Shr(tryte, 3 * (x % VideoDevice.FinePixelsPerTryte))) + 13];
            default:
                return TextDot(video, memory, first, line * VideoDevice.Rows * CharacterRom.Height / PictureLines, x, blinkOn);
        }
    }

    private static int TextDot(VideoDevice video, MemorySystem memory, int first, int y, int x, bool blinkOn)
    {
        int cell = (y / CharacterRom.Height * VideoDevice.Columns) + (x / CharacterRom.Width);
        int row = y % CharacterRom.Height;
        int column = x % CharacterRom.Width;
        int character = memory.ReadTryte(first + (2 * cell));
        int attribute = memory.ReadTryte(first + (2 * cell) + 1);
        int front = video.Palette[T3.ShiftCount(attribute) + 13];
        int back = video.Palette[T3.ShiftCount(T3.Shr(attribute, 3)) + 13];
        int lineRow = T3.GetTrit(attribute, 6) switch { > 0 => UnderlineRow, < 0 => StrikeRow, _ => -1 };
        bool isHidden = !blinkOn && T3.GetTrit(attribute, 7) > 0;
        int weight = T3.GetTrit(attribute, 8);
        if (weight < 0)
        {
            front = Halfway(front, back);
        }
        bool hasCursor = blinkOn && cell == video.Cursor;
        if (hasCursor && video.Shape > 0)
        {
            (front, back) = (back, front);
        }
        bool isCursorLine = hasCursor && video.Shape == 0 && (row == CursorRow || row == UnderlineRow);
        if (isCursorLine || row == lineRow)
        {
            return front;
        }
        int glyph = CharacterRom.Row(isHidden ? ' ' : character, row);
        if (T3.GetTrit(attribute, 7) < 0)
        {
            glyph = Lean(glyph, row);
        }
        int level = T3.GetTrit(glyph, CharacterRom.Width - 1 - column);
        if (weight > 0 && column > 0)
        {
            // Bold: every dot also colours its right neighbour.
            level = Math.Max(level, T3.GetTrit(glyph, CharacterRom.Width - column));
        }
        return level switch
        {
            < 0 => back,
            0 => Halfway(back, front),
            _ => front,
        };
    }

    /// <summary>Italic: the upper rows of a letter one dot to the right, the lower ones one to the left. The leftmost dot is in the highest trit.</summary>
    public static int Lean(int dots, int row)
    {
        int highest = T3.Pow3(CharacterRom.Width - 1);
        return row switch
        {
            // What comes in at the edge is dark, and what goes out is lost.
            < 6 => ((dots - T3.GetTrit(dots, 0)) / 3) - highest,
            < 9 => dots,
            _ => T3.Lo((3 * dots) - 1),
        };
    }

    /// <summary>The step in the middle, for each part of the colour; the darker one of two that are equally near.</summary>
    private static int Halfway(int a, int b)
    {
        int blue = T3.ShiftCount(a) + T3.ShiftCount(b);
        int green = T3.ShiftCount(T3.Shr(a, 3)) + T3.ShiftCount(T3.Shr(b, 3));
        int red = T3.Shr(a, 6) + T3.Shr(b, 6);
        return (729 * (red >> 1)) + (27 * (green >> 1)) + (blue >> 1);
    }
}
