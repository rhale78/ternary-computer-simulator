using System.Security.Cryptography;
using TernarySim.Core;

namespace TernarySim.Machine;

public enum PowerRequest
{
    None,
    Off,
    Reset,
}

public enum ProgramEventKind
{
    Loaded = 1,
    Ended = 2,
    Running = 3,
}

/// <summary>What the kernel reports about its processes, for the debugger.</summary>
public sealed record ProgramNotice(ProgramEventKind Kind, int Pid, int LoadBase, string Path, int ImageSize);

/// <summary>Host log, power-on codes, random numbers, secret random numbers for keys, power switch and debugger events. Base port 99.</summary>
public sealed class SystemPort : IPortDevice
{
    public const int Base = 99;
    public const int DefaultClockKilohertz = 5000;

    /// <summary>So many secrets come again after steps back. Older ones are replaced by new ones.</summary>
    private const int SecretsKept = 4096;

    private readonly MemorySystem _memory;
    private readonly CpuState _cpu;
    private readonly uint _seed;
    private readonly List<(long Instruction, int Pc, int Word)> _secrets = [];
    private int _nextSecret;
    private uint _random;

    internal SystemPort(MemorySystem memory, CpuState cpu, int? seed)
    {
        _memory = memory;
        _cpu = cpu;
        _seed = seed.HasValue ? (uint)seed.Value * 2654435761u : (uint)Random.Shared.Next();
        Reset();
    }

    /// <summary>One character written to DEBUG.</summary>
    public event Action<string>? DebugText;

    public event Action<ProgramNotice>? ProgramEvent;

    /// <summary>Raised with each power-on progress code.</summary>
    public event Action<int>? PostCodeChanged;

    public int PostCode { get; private set; }

    /// <summary>The random number that was handed out last. The next one is computed when a program asks for it.</summary>
    public int LastRandom => T3.Wrap18(_random);

    /// <summary>What the program asked for. An engine stops for it; <see cref="Computer.Reset"/> clears it.</summary>
    public PowerRequest PowerRequest { get; private set; }

    /// <summary>The nominal clock that programs read. The host sets it to the speed the user chose.</summary>
    public int ClockKilohertz { get; set; } = DefaultClockKilohertz;

    public int Read(int register)
    {
        return register switch
        {
            -2 => NextSecret(),
            1 => PostCode,
            2 => NextRandom(),
            3 => (int)PowerRequest,
            4 => ClockKilohertz,
            _ => 0,
        };
    }

    public void Write(int register, int value)
    {
        switch (register)
        {
            case 0:
                int character = T3.Lo(value);
                if (character > 0)
                {
                    DebugText?.Invoke(((char)character).ToString());
                }
                break;
            case 1:
                PostCode = value;
                PostCodeChanged?.Invoke(value);
                break;
            case 3:
                PowerRequest = value switch
                {
                    1 => PowerRequest.Off,
                    2 => PowerRequest.Reset,
                    _ => PowerRequest,
                };
                break;
            case -1:
                ReportProgram(value);
                break;
        }
    }

    internal void Reset()
    {
        PostCode = 0;
        PowerRequest = PowerRequest.None;
        ForgetSecrets();
        _random = _seed == 0 ? 2463534242u : _seed;
    }

    internal void Save(BinaryWriter writer)
    {
        writer.Write(PostCode);
        writer.Write((int)PowerRequest);
        writer.Write(_random);
    }

    internal void Load(BinaryReader reader)
    {
        PostCode = reader.ReadInt32();
        PowerRequest = (PowerRequest)reader.ReadInt32();
        _random = reader.ReadUInt32();
        ForgetSecrets();
    }

    /// <summary>After a step back: what was handed out after this moment comes again, or the step forward would not be the same.</summary>
    internal void StepBack()
    {
        while (_nextSecret > 0 && _secrets[_nextSecret - 1].Instruction >= _cpu.Instructions)
        {
            _nextSecret--;
        }
    }

    /// <summary>
    /// A word nobody can guess, from the random numbers of the host. It is in no saved moment, and loading one never brings
    /// an old one back, or two keys could be the same.
    /// </summary>
    private int NextSecret()
    {
        if (_nextSecret < _secrets.Count)
        {
            // Not the cycle: after a step back the pipeline begins empty, and the same instruction may come a little earlier or later.
            if (_secrets[_nextSecret].Instruction == _cpu.Instructions && _secrets[_nextSecret].Pc == _cpu.Pc)
            {
                return _secrets[_nextSecret++].Word;
            }
            _secrets.RemoveRange(_nextSecret, _secrets.Count - _nextSecret);       // the program goes another way now
        }
        if (_secrets.Count == SecretsKept)
        {
            _secrets.RemoveRange(0, SecretsKept / 2);
        }
        int word = RandomNumberGenerator.GetInt32(T3.WordMod) - T3.WordMax;
        _secrets.Add((_cpu.Instructions, _cpu.Pc, word));
        _nextSecret = _secrets.Count;
        return word;
    }

    private void ForgetSecrets()
    {
        _secrets.Clear();
        _nextSecret = 0;
    }

    private int NextRandom()
    {
        _random ^= _random << 13;
        _random ^= _random >> 17;
        _random ^= _random << 5;
        return T3.Wrap18(_random);
    }

    private void ReportProgram(int block)
    {
        int kind = _memory.ReadWord(block);
        if (ProgramEvent is null || kind is < 1 or > 3)
        {
            return;
        }
        int pathAddress = _memory.ReadWord(block + 6);
        ProgramEvent.Invoke(new ProgramNotice(
            (ProgramEventKind)kind,
            _memory.ReadWord(block + 2),
            _memory.ReadWord(block + 4),
            pathAddress == 0 ? string.Empty : _memory.ReadText(pathAddress),
            _memory.ReadWord(block + 8)));
    }
}
