using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>The registers of the display. The picture itself is in VRAM. Base port 45.</summary>
public sealed class VideoDevice : IPortDevice
{
    public const int Base = 45;
    public const int Columns = 80;
    public const int Rows = 25;
    public const int PixelWidth = 243;
    public const int PixelHeight = 162;
    public const int FineWidth = 648;
    public const int FineHeight = 486;
    public const int FineRowTrytes = 216;
    public const int FinePixelsPerTryte = 3;
    public const int Colours = 27;

    private readonly ClockDevice _clock;

    internal VideoDevice(ClockDevice clock)
    {
        _clock = clock;
        Reset();
    }

    /// <summary>0 text, 1 graphics, 2 fine graphics.</summary>
    public int Mode { get; private set; }

    /// <summary>Told when the pixels of the picture get another size; true for fine graphics. A loaded snapshot does not count.</summary>
    internal Action<bool>? PixelsChanged { get; set; }

    /// <summary>Offset in trytes from the VRAM centre to the first visible cell or pixel.</summary>
    public int Start { get; private set; }

    /// <summary>Cell index 0..1999.</summary>
    public int Cursor { get; private set; }

    /// <summary>-1 hidden, 0 underline, 1 block.</summary>
    public int Shape { get; private set; }

    public int Border { get; private set; }

    public int PaletteIndex { get; private set; }

    /// <summary>27 colours, index = colour + 13. Each is 729·red + 27·green + blue with parts from -13 to 13.</summary>
    public short[] Palette { get; } = new short[Colours];

    /// <summary>Goes up with every register write, so a viewer can tell when to look again.</summary>
    public long Version { get; private set; }

    /// <summary>60 per second since power on.</summary>
    public int Frame => T3.Wrap18(_clock.ElapsedMilliseconds * 60 / 1000);

    public int Read(int register)
    {
        return register switch
        {
            0 => Mode,
            1 => Start,
            2 => Cursor,
            3 => Shape,
            4 => Frame,
            -1 => PaletteIndex,
            -2 => Palette[PaletteIndex + 13],
            -3 => Border,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        Version++;
        switch (register)
        {
            case 0:
                SetMode(value is 1 or 2 ? value : 0);
                break;
            case 1:
                Start = value;
                break;
            case 2:
                Cursor = value;
                break;
            case 3:
                Shape = T3.GetTrit(value, 0);
                break;
            case -1:
                PaletteIndex = T3.ShiftCount(value);
                break;
            case -2:
                Palette[PaletteIndex + 13] = (short)T3.Lo(value);
                break;
            case -3:
                Border = T3.ShiftCount(value);
                break;
        }
    }

    /// <summary>Trytes of the picture that a mode shows, from START on.</summary>
    public static int PictureTrytes(int mode)
    {
        return mode switch
        {
            1 => PixelWidth * PixelHeight,
            2 => FineRowTrytes * FineHeight,
            _ => 2 * Columns * Rows,
        };
    }

    private void SetMode(int mode)
    {
        bool wasFine = Mode == 2;
        Mode = mode;
        if (wasFine != (mode == 2))
        {
            PixelsChanged?.Invoke(mode == 2);
        }
    }

    internal void Reset()
    {
        Version++;
        SetMode(0);
        Start = 0;
        Cursor = 0;
        Shape = 0;
        Border = -13;
        PaletteIndex = 0;
        for (int red = -1; red <= 1; red++)
        {
            for (int green = -1; green <= 1; green++)
            {
                for (int blue = -1; blue <= 1; blue++)
                {
                    Palette[(9 * red) + (3 * green) + blue + 13] = (short)(13 * ((729 * red) + (27 * green) + blue));
                }
            }
        }
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Mode);
        writer.Write(Start);
        writer.Write(Cursor);
        writer.Write(Shape);
        writer.Write(Border);
        writer.Write(PaletteIndex);
        foreach (short colour in Palette)
        {
            writer.Write(colour);
        }
    }

    internal void Load(BinaryReader reader)
    {
        Version++;
        Mode = reader.ReadInt32();
        Start = reader.ReadInt32();
        Cursor = reader.ReadInt32();
        Shape = reader.ReadInt32();
        Border = reader.ReadInt32();
        PaletteIndex = T3.ShiftCount(reader.ReadInt32());
        for (int i = 0; i < Palette.Length; i++)
        {
            Palette[i] = reader.ReadInt16();
        }
    }
}
