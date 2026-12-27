namespace TernarySim.Machine;

/// <summary>Counts CPU cycles down and pulses line 0 at zero. Base port 18.</summary>
public sealed class TimerDevice : IPortDevice
{
    public const int Base = 18;

    private readonly InterruptController _interrupts;

    internal TimerDevice(InterruptController interrupts)
    {
        _interrupts = interrupts;
    }

    /// <summary>Cycles left.</summary>
    public int Count { get; private set; }

    public int Reload { get; private set; }

    public bool Running { get; private set; }

    /// <summary>Cycles until the next pulse, or long.MaxValue when none will come.</summary>
    /// <remarks>Never 0: a timer whose period came after its start still needs a cycle to notice.</remarks>
    public long CyclesUntilEvent => Running && Reload > 0 ? Math.Max(Count, 1) : long.MaxValue;

    public int Read(int register)
    {
        return register switch
        {
            0 => Count,
            1 => Reload,
            2 => Running ? 1 : 0,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        if (register == 1)
        {
            Reload = value;
        }
        else if (register == 2)
        {
            Running = value > 0;
            if (Running)
            {
                Count = Math.Max(Reload, 0);
            }
        }
    }

    public void Advance(long cycles)
    {
        if (!Running || Reload <= 0)
        {
            return;
        }
        if (cycles < Count)
        {
            Count -= (int)cycles;
            return;
        }
        // A count of 0 also takes one cycle: the chip looks for the end while it counts.
        long past = cycles - Math.Max(Count, 1);
        Count = Reload - (int)(past % Reload);
        _interrupts.Pulse(InterruptController.TimerLine);
    }

    /// <summary>Puts the next pulse off, for a CPU whose counter is behind the devices.</summary>
    internal void Delay(int cycles)
    {
        if (Running && Reload > 0)
        {
            Count += cycles;
        }
    }

    internal (int Count, int Reload, bool Running) Note => (Count, Reload, Running);

    internal void GoBack((int Count, int Reload, bool Running) note)
    {
        (Count, Reload, Running) = note;
    }

    internal void Reset()
    {
        Count = 0;
        Reload = 0;
        Running = false;
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Count);
        writer.Write(Reload);
        writer.Write(Running);
    }

    internal void Load(BinaryReader reader)
    {
        Count = reader.ReadInt32();
        Reload = reader.ReadInt32();
        Running = reader.ReadBoolean();
    }
}
