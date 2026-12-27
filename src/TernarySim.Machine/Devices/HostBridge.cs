using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>Runs file requests on the real computer through <see cref="IHostFiles"/>. Base port 63.</summary>
public sealed class HostBridge : IPortDevice
{
    public const int Base = 63;

    private const int EntrySize = 27;
    private const int MaxPath = 729;

    private readonly MemorySystem _memory;
    private readonly InterruptController _interrupts;
    private readonly Action _flushCaches;

    internal HostBridge(MemorySystem memory, InterruptController interrupts, IHostFiles? files, Action flushCaches)
    {
        _memory = memory;
        _interrupts = interrupts;
        _flushCaches = flushCaches;
        Files = files;
    }

    /// <summary>The shared folder. Without one every request fails.</summary>
    public IHostFiles? Files { get; set; }

    /// <summary>Address of the request block.</summary>
    public int Request { get; internal set; }

    /// <summary>Number of the request that ran last, for a viewer. 0 when none has since the reset.</summary>
    public int LastOperation { get; private set; }

    /// <summary>What that request answered.</summary>
    public int LastResult { get; private set; }

    public int Read(int register)
    {
        return register == 1 ? Request : 0;
    }

    public void Write(int register, int value)
    {
        if (register == 1)
        {
            Request = value;
        }
        else if (register == 0 && value == 1)
        {
            Run();
        }
        // Until 2026-12-26 any other word written to register 0 emptied the caches. The chip in gates looks at the word first.
    }

    internal void Reset()
    {
        Request = 0;
        LastOperation = 0;
        LastResult = 0;
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(Request);
    }

    internal void Load(BinaryReader reader)
    {
        Request = reader.ReadInt32();
        // Not in the snapshot: no program can see it.
        LastOperation = 0;
        LastResult = 0;
    }

    private void Run()
    {
        int op = Field(0);
        int handle = Field(2);
        int p1 = Field(4);
        int n = Field(6);
        int p2 = Field(8);
        int result = HostError.Failed;
        if (Files is not null)
        {
            try
            {
                result = Execute(Files, op, handle, p1, n, p2);
            }
            catch (Exception e) when (e is IOException or ArgumentException or NotSupportedException)
            {
                result = HostError.Failed;
            }
            catch (UnauthorizedAccessException)
            {
                result = HostError.Denied;
            }
        }
        LastOperation = op;
        LastResult = result;
        _memory.WriteBlock(Request + 10, [(short)T3.Lo(result), (short)T3.Hi(result)]);
        // The bridge writes memory behind the CPU's back, just like the disk.
        _flushCaches();
        _interrupts.Pulse(InterruptController.HostLine);
    }

    private int Execute(IHostFiles files, int op, int handle, int p1, int n, int p2)
    {
        switch (op)
        {
            case 1:
                // Changed 2026-12-25, for the forms that a program can ask for:
                // bool binary = n >= 9;
                // return files.Open(_memory.ReadText(p1, MaxPath), binary ? n - 9 : n, binary);
                if (n < 0)
                {
                    return HostError.Failed;
                }
                return n < 18
                    ? files.Open(_memory.ReadText(p1, MaxPath), n % 9, n >= 9)
                    : files.Open(_memory.ReadText(p1, MaxPath), n % 9, (HostForm)(n / 9));
            case 2:
                return files.Close(handle);
            case 3:
            {
                if (n is < 0 or > MemorySystem.UpperSize)
                {
                    return HostError.Failed;
                }
                short[] buffer = new short[n];
                int count = files.Read(handle, buffer);
                if (count > 0)
                {
                    _memory.WriteBlock(p1, buffer.AsSpan(0, count));
                }
                return count;
            }
            case 4:
            {
                if (n is < 0 or > MemorySystem.UpperSize)
                {
                    return HostError.Failed;
                }
                short[] buffer = new short[n];
                _memory.ReadBlock(p1, buffer);
                return files.Write(handle, buffer);
            }
            case 5:
                return files.Seek(handle, n);
            case 6:
            case 7:
            {
                short[] entry = new short[EntrySize];
                string path = _memory.ReadText(p1, MaxPath);
                int result = op == 6 ? files.Stat(path, entry) : files.List(path, n, entry);
                bool filled = op == 6 ? result >= 0 : result > 0;
                if (filled)
                {
                    _memory.WriteBlock(p2, entry);
                }
                return result;
            }
            case 8:
                return files.Delete(_memory.ReadText(p1, MaxPath));
            case 9:
                return files.MakeDirectory(_memory.ReadText(p1, MaxPath));
            case 10:
                return files.RemoveDirectory(_memory.ReadText(p1, MaxPath));
            case 11:
                return files.Rename(_memory.ReadText(p1, MaxPath), _memory.ReadText(p2, MaxPath));
            case 12:
                return files.Replace(_memory.ReadText(p1, MaxPath), _memory.ReadText(p2, MaxPath));
            case 13:
                return files.SetAttributes(_memory.ReadText(p1, MaxPath), n);
            case 14:
                return files.Discard(handle, n == 1);
            case 15:
                return files.Form(handle);
            default:
                return HostError.Failed;
        }
    }

    private int Field(int offset)
    {
        return _memory.ReadWord(Request + offset);
    }
}
