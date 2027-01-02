using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Hardware.Chips;

/// <summary>Moves the registers of the binary coprocessor between U27 and the computer object. Both do the same in every cycle, so this is possible at any time.</summary>
internal sealed class BinaryTransfer : IDeviceTransfer
{
    // As many bits as a ternary number of the simulator takes at once.
    private const int Piece = 16;

    private readonly ICircuitSimulator _simulator;
    private readonly BinaryDevice _device;
    private readonly int[] _a;
    private readonly int[] _b;
    private readonly int[] _upper;
    private readonly int[] _number;
    private readonly int[] _count;
    private readonly int[] _phase;
    private readonly int[] _job;
    private readonly int[] _carry;
    private readonly int[] _overflow;
    private readonly int[] _finished;

    /// <param name="simulator">A running board or chip.</param>
    /// <param name="device">The model of the same chip.</param>
    /// <param name="path">Where the chip is in the design.</param>
    public BinaryTransfer(ICircuitSimulator simulator, BinaryDevice device, string path = "u27")
    {
        _simulator = simulator;
        _device = device;
        int[] Register(string name)
        {
            return simulator.Design.Find($"{path}/{name}").PortNets("Q").ToArray();
        }
        _a = [.. Register("main/low"), .. Register("main/high")];
        _b = Register("second/b");
        _upper = Register("upper/upper");
        _number = Register("number/n");
        _count = Register("sequencer/counter/count");
        _phase = Register("sequencer/phase");
        _job = Register("sequencer/job");
        _carry = Register("answer/flags/carry");
        _overflow = Register("answer/flags/overflow");
        _finished = Register("answer/flags/finished");
    }

    /// <summary>The chip has no wire to the interrupt controllers.</summary>
    public int Line => InterruptController.MathLine;

    public bool Asks => false;

    public bool WillAsk => false;

    public bool IsBusy => _simulator.Read(_phase) != 0;

    public long CyclesUntilEvent => long.MaxValue;

    public void Load()
    {
        BinaryState state = _device.State;
        WriteBits(_a, state.A);
        WriteBits(_b, state.B);
        WriteBits(_upper, state.High);
        _simulator.Write(_number, state.Number);
        WriteBits(_count, (uint)state.Count);
        _simulator.Write(_phase, (int)state.Phase);
        _simulator.Write(_job, state.Job);
        _simulator.Write(_carry, state.Carry ? 1 : -1);
        _simulator.Write(_overflow, state.Overflow ? 1 : -1);
        _simulator.Write(_finished, state.Finished ? 1 : -1);
    }

    /// <summary>What the chip holds now.</summary>
    public BinaryState Read()
    {
        return new BinaryState
        {
            A = ReadBits(_a),
            B = ReadBits(_b),
            High = ReadBits(_upper),
            Number = _simulator.Read(_number),
            Count = (int)ReadBits(_count),
            Phase = (BinaryPhase)_simulator.Read(_phase),
            Job = _simulator.Read(_job),
            Carry = _simulator.Read(_carry) > 0,
            Overflow = _simulator.Read(_overflow) > 0,
            Finished = _simulator.Read(_finished) > 0,
        };
    }

    public void Store()
    {
        _device.State = Read();
    }

    public void Skip(long cycles)
    {
        _device.Advance(cycles);
        Load();
    }

    private uint ReadBits(int[] nets)
    {
        uint bits = 0;
        for (int start = 0; start < nets.Length; start += Piece)
        {
            int width = Math.Min(Piece, nets.Length - start);
            int word = _simulator.Read(nets.AsSpan(start, width));
            for (int i = 0; i < width; i++)
            {
                bits |= T3.GetTrit(word, i) > 0 ? 1u << (start + i) : 0;
            }
        }
        return bits;
    }

    private void WriteBits(int[] nets, uint bits)
    {
        for (int start = 0; start < nets.Length; start += Piece)
        {
            int width = Math.Min(Piece, nets.Length - start);
            int word = 0;
            for (int i = width - 1; i >= 0; i--)
            {
                word = (3 * word) + (((bits >> (start + i)) & 1) > 0 ? 1 : -1);
            }
            _simulator.Write(nets.AsSpan(start, width), word);
        }
    }
}
