namespace TernarySim.Machine;

/// <summary>Pointer position and buttons. Holds line 3 from a change until EVENTS is read. Base port 36.</summary>
public sealed class MouseDevice : IPortDevice
{
    public const int Base = 36;

    private readonly InterruptController _interrupts;
    private readonly VideoDevice _video;
    private int _wheel;
    private int _events;
    private readonly Queue<MouseArrival> _arrivals = new();

    /// <summary>Where the mouse will be when the circuits have taken in everything.</summary>
    private MouseArrival _latest;

    internal MouseDevice(InterruptController interrupts, VideoDevice video)
    {
        _interrupts = interrupts;
        _video = video;
        video.PixelsChanged = Rescale;
    }

    public int Column { get; private set; }

    public int Row { get; private set; }

    /// <summary>In pixels of the video mode in force: 0..242, or 0..647 in mode 2.</summary>
    public int PixelX { get; private set; }

    /// <summary>In pixels of the video mode in force: 0..161, or 0..485 in mode 2.</summary>
    public int PixelY { get; private set; }

    /// <summary>Left 1, right 3, middle 9.</summary>
    public int Buttons { get; private set; }

    /// <summary>Movement of the wheel since the program read it. Looking at it does not clear it.</summary>
    public int Wheel => _wheel;

    /// <summary>Changes since the program read EVENTS. Looking at them does not clear them or drop the line.</summary>
    public int Events => _events;

    /// <param name="px">Pixel of the video mode in force, like <paramref name="py"/>.</param>
    /// <param name="wheel">Movement since the last update; it adds up until the program reads it.</param>
    public void Update(int col, int row, int px, int py, int buttons, int wheel = 0)
    {
        col = Math.Clamp(col, 0, VideoDevice.Columns - 1);
        row = Math.Clamp(row, 0, VideoDevice.Rows - 1);
        bool isFine = _video.Mode == 2;
        px = Math.Clamp(px, 0, (isFine ? VideoDevice.FineWidth : VideoDevice.PixelWidth) - 1);
        py = Math.Clamp(py, 0, (isFine ? VideoDevice.FineHeight : VideoDevice.PixelHeight) - 1);
        buttons = Math.Clamp(buttons, 0, 13);
        MouseArrival before = HasArrivals ? _latest : new MouseArrival(Column, Row, PixelX, PixelY, Buttons, 0);
        MouseArrival arrival = new MouseArrival(col, row, px, py, buttons, Math.Clamp(wheel, -MostCounted, MostCounted));
        if (arrival == before with { Wheel = 0 })
        {
            return;
        }
        if (IsOnGates)
        {
            _arrivals.Enqueue(arrival);
            _latest = arrival;
        }
        else
        {
            TakeIn(arrival);
        }
    }

    /// <summary>WHEEL and EVENTS stop there, at the largest number of nine trits.</summary>
    internal const int MostCounted = 9841;

    /// <summary>U11 made of gates is at work. What happens to the mouse waits here until the chip takes it at a clock edge, one change at a time.</summary>
    internal bool IsOnGates { get; private set; }

    internal bool HasArrivals => _arrivals.Count > 0;

    internal MouseArrival Arrival => _arrivals.Peek();

    /// <summary>Goes up when the place is told in other pixels because of a new video mode.</summary>
    internal int Rescales { get; private set; }

    /// <summary>From now on the counters are those of the chip. The chip must have been given what this object holds.</summary>
    internal void BeginGates()
    {
        IsOnGates = true;
    }

    /// <summary>The circuits have stopped. What the chip has not taken yet comes in now.</summary>
    /// <param name="wheel">WHEEL in the chip.</param>
    /// <param name="events">EVENTS in the chip.</param>
    internal void EndGates(int wheel, int events)
    {
        IsOnGates = false;
        _wheel = wheel;
        _events = events;
        while (_arrivals.TryDequeue(out MouseArrival arrival))
        {
            TakeIn(arrival);
        }
        _interrupts.SetLevel(InterruptController.MouseLine, _events > 0);
    }

    /// <summary>The chip has taken the arrival that comes first. It does the counting itself.</summary>
    internal void Arrived()
    {
        Place(_arrivals.Dequeue());
    }

    /// <summary>The same place and the same things on their way as for another mouse, for a board that goes on where another one is.</summary>
    internal void CopyFrom(MouseDevice other)
    {
        Place(new MouseArrival(other.Column, other.Row, other.PixelX, other.PixelY, other.Buttons, 0));
        _latest = other._latest;
        IsOnGates = other.IsOnGates;
        _arrivals.Clear();
        foreach (MouseArrival arrival in other._arrivals)
        {
            _arrivals.Enqueue(arrival);
        }
    }

    private void TakeIn(MouseArrival arrival)
    {
        Place(arrival);
        _wheel = Math.Clamp(_wheel + arrival.Wheel, -MostCounted, MostCounted);
        _events = Math.Min(_events + 1, MostCounted);
        _interrupts.SetLevel(InterruptController.MouseLine, true);
    }

    private void Place(MouseArrival arrival)
    {
        Column = arrival.Column;
        Row = arrival.Row;
        PixelX = arrival.X;
        PixelY = arrival.Y;
        Buttons = arrival.Buttons;
    }

    /// <summary>
    /// The mouse lies still when a program changes the mode, so its place is told in the new pixels from then on. That is no event.
    /// The middle of the old pixel counts, therefore the way to fine pixels and back ends where it began.
    /// </summary>
    private void Rescale(bool toFine)
    {
        (PixelX, PixelY) = Rescaled(PixelX, PixelY, toFine);
        Rescales++;
        for (int i = _arrivals.Count; i > 0; i--)
        {
            MouseArrival arrival = _arrivals.Dequeue();
            (int x, int y) = Rescaled(arrival.X, arrival.Y, toFine);
            _latest = arrival with { X = x, Y = y };
            _arrivals.Enqueue(_latest);
        }
    }

    private static (int X, int Y) Rescaled(int x, int y, bool toFine)
    {
        (int from, int to) = toFine ? (VideoDevice.PixelWidth, VideoDevice.FineWidth) : (VideoDevice.FineWidth, VideoDevice.PixelWidth);
        x = ((2 * x) + 1) * to / (2 * from);
        // 486 / 162 is 3, unlike 648 / 243, so the pixels of mode 1 are not square and each direction has its own factor.
        (from, to) = toFine ? (VideoDevice.PixelHeight, VideoDevice.FineHeight) : (VideoDevice.FineHeight, VideoDevice.PixelHeight);
        return (x, ((2 * y) + 1) * to / (2 * from));
    }

    public int Read(int register)
    {
        switch (register)
        {
            case -2:
                return PixelY;
            case -1:
                return PixelX;
            case 0:
                return Column;
            case 1:
                return Row;
            case 2:
                return Buttons;
            case 3:
                int wheel = _wheel;
                _wheel = 0;
                return wheel;
            case 4:
                int events = _events;
                _events = 0;
                _interrupts.SetLevel(InterruptController.MouseLine, false);
                return events;
            default:
                return 0;
        }
    }

    public void Write(int register, int value)
    {
    }

    internal void Reset()
    {
        Forget();
        _wheel = 0;
        _events = 0;
    }

    /// <summary>The computer has a new state. If circuits were at work, their state is out of date.</summary>
    private void Forget()
    {
        IsOnGates = false;
        // The mouse is where it is, whatever happens to the machine.
        while (_arrivals.TryDequeue(out MouseArrival arrival))
        {
            Place(arrival);
        }
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Column);
        writer.Write(Row);
        writer.Write(PixelX);
        writer.Write(PixelY);
        writer.Write(Buttons);
        writer.Write(_wheel);
        writer.Write(_events);
    }

    internal void Load(BinaryReader reader)
    {
        Forget();
        Column = reader.ReadInt32();
        Row = reader.ReadInt32();
        PixelX = reader.ReadInt32();
        PixelY = reader.ReadInt32();
        Buttons = reader.ReadInt32();
        _wheel = reader.ReadInt32();
        _events = reader.ReadInt32();
    }
}

/// <summary>A change that the mouse tells: its place in letters and pixels, its buttons, and how far the wheel has turned.</summary>
internal readonly record struct MouseArrival(int Column, int Row, int X, int Y, int Buttons, int Wheel);
