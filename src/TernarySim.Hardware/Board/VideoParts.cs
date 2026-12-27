using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>What stays a part inside the video controller of gates: the drawings of the characters, the palette, and the count of pictures from outside.</summary>
internal static class VideoParts
{
    public static IMacroBehavior Create(InstanceNode node, Computer computer)
    {
        return node.Cell.Name switch
        {
            "PictureCount" => new PictureCountBehavior(computer.Video),
            "CharacterRom" => new CharacterRomBehavior(),
            _ => new PaletteBehavior(computer.Video),
        };
    }
}

internal sealed class PictureCountBehavior : IMacroBehavior
{
    private readonly VideoDevice _video;
    private MacroPort _count = null!;
    private int _frame;

    public PictureCountBehavior(VideoDevice video)
    {
        _video = video;
    }

    public void Bind(MacroPins pins)
    {
        _count = pins["COUNT"];
        Forget();
    }

    /// <summary>The circuit has been loaded with a new state.</summary>
    public void Forget()
    {
        _frame = _video.Frame;
    }

    public void CopyFrom(PictureCountBehavior other)
    {
        _frame = other._frame;
    }

    public void Evaluate()
    {
        _count.Drive(_frame);
    }

    /// <summary>The count changes only here, so that it stands still while the circuit settles.</summary>
    public void ClockEdge()
    {
        _frame = _video.Frame;
    }
}

internal sealed class CharacterRomBehavior : IMacroBehavior
{
    private MacroPort _character = null!;
    private MacroPort _row = null!;
    private MacroPort _dots = null!;

    public void Bind(MacroPins pins)
    {
        _character = pins["CHARACTER"];
        _row = pins["ROW"];
        _dots = pins["DOTS"];
    }

    public void Evaluate()
    {
        // The rows 3 to 13 do not exist; the counter never shows them.
        int row = Math.Min(_row.Read() + 13, CharacterRom.Height - 1);
        _dots.Drive(CharacterRom.Row(_character.Read(), row));
    }

    public void ClockEdge()
    {
    }
}

internal sealed class PaletteBehavior : IMacroBehavior
{
    private readonly VideoDevice _video;
    private MacroPort _index = null!;
    private MacroPort _write = null!;
    private MacroPort _data = null!;
    private MacroPort _answer = null!;
    private MacroPort _front = null!;
    private MacroPort _frontColour = null!;
    private MacroPort _back = null!;
    private MacroPort _backColour = null!;

    public PaletteBehavior(VideoDevice video)
    {
        _video = video;
    }

    public void Bind(MacroPins pins)
    {
        _index = pins["INDEX"];
        _write = pins["WRITE"];
        _data = pins["D"];
        _answer = pins["Q"];
        _front = pins["FRONT"];
        _frontColour = pins["FRONT_COLOUR"];
        _back = pins["BACK"];
        _backColour = pins["BACK_COLOUR"];
    }

    public void Evaluate()
    {
        _answer.Drive(_video.Palette[_index.Read() + 13]);
        _frontColour.Drive(_video.Palette[_front.Read() + 13]);
        _backColour.Drive(_video.Palette[_back.Read() + 13]);
    }

    public void ClockEdge()
    {
        if (_write.Read() > 0)
        {
            _video.Palette[_index.Read() + 13] = (short)_data.Read();
        }
    }
}
