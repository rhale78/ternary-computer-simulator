using TernarySim.Core;
using TernarySim.Hardware.Chips;
using TernarySim.Hardware.Tests.Cpu;
using TernarySim.Isa;
using TernarySim.Machine;

namespace TernarySim.Hardware.Tests.Chips;

/// <summary>
/// A character or a frame arrives, or somebody pulls a cable or puts it back, between two clock cycles while the processor sleeps or divides.
/// Both engines must go on from there in the same way, although one of them lets many cycles pass in one go.
/// </summary>
public sealed class OutsideEventTests
{
    private const int Vectors = 72_900;
    private const int Log = 3000;
    private const int Incoming = 50_000;
    private const int Length = 30_000;

    /// <summary>What a handler saw: the cycle counter, its line, the status of the chip, the tryte or the length of the frame, the error counters,
    /// where it goes back to, and the cycle counter near its end.</summary>
    private sealed record Note(int Cycle, int Line, int Status, int Value, int Errors, int Return, int End)
    {
        public const int Size = 14;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_sleeping_processor_sees_it_in_the_same_cycle_on_both_engines(bool skips)
    {
        int trytes = 0;
        int frames = 0;
        int errors = 0;
        int cuts = 0;
        int slept = 0;
        Parallel.For(0, 48, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Pair pair = new Pair(seed, divides: false, skips);
            pair.Run();
            Assert.Equal(pair.Fast.Count, pair.Gates.Count);
            int free = 0;
            for (int i = 0; i < pair.Fast.Count; i++)
            {
                Note fast = pair.Fast[i];
                Note gates = pair.Gates[i];
                bool asleep = fast.Cycle > free;
                Assert.True(fast == gates, $"seed {seed}, interrupt {i}, {(asleep ? "asleep" : "at work")} until {free}: {fast}, on gates {gates}");
                free = fast.End;
                Interlocked.Add(ref slept, asleep ? 1 : 0);
            }
            Assert.Equal(pair.Fast.Where((Note n) => n.Line == 5).Select((Note n) => n.Value), pair.Gates.Where((Note n) => n.Line == 5).Select((Note n) => n.Value));
            Assert.Equal(pair.Fast.Where((Note n) => n.Line == 6).Select((Note n) => n.Value), pair.Gates.Where((Note n) => n.Line == 6).Select((Note n) => n.Value));
            Assert.Equal(pair.FastWires, pair.GateWires);
            Interlocked.Add(ref trytes, pair.Fast.Count((Note n) => n.Line == 5));
            Interlocked.Add(ref frames, pair.Fast.Count((Note n) => n.Line == 6));
            Interlocked.Add(ref errors, pair.Fast.Count((Note n) => n.Errors != 0));
            Interlocked.Add(ref cuts, pair.Cuts);
        });
        Assert.True(trytes > 300, $"Only {trytes} characters.");
        Assert.True(frames > 300, $"Only {frames} frames.");
        Assert.True(errors > 30, $"Only {errors} notes with errors.");
        Assert.True(slept > 1000, $"Only {slept} interrupts found the processor asleep.");
        Assert.True(cuts > 30, $"A cable was pulled only {cuts} times while something was on its way in.");
    }

    [Fact]
    public void A_dividing_processor_sees_the_same_on_both_engines()
    {
        int trytes = 0;
        int frames = 0;
        int cuts = 0;
        Parallel.For(100, 148, new ParallelOptions { MaxDegreeOfParallelism = 4 }, (int seed) =>
        {
            Pair pair = new Pair(seed, divides: true, skips: true);
            pair.Run();
            // Until 2026-12-25 up to 8 pairs were allowed to come apart: the fast engine did not know when an OUT empties the caches.
            for (int i = 0; i < Math.Min(pair.Fast.Count, pair.Gates.Count); i++)
            {
                Assert.True(pair.Fast[i] == pair.Gates[i], $"seed {seed}, interrupt {i}: {pair.Fast[i]}, on gates {pair.Gates[i]}");
            }
            Assert.Equal(pair.Fast.Count, pair.Gates.Count);
            Assert.Equal(pair.FastWires, pair.GateWires);
            Interlocked.Add(ref trytes, pair.Fast.Count((Note n) => n.Line == 5));
            Interlocked.Add(ref frames, pair.Fast.Count((Note n) => n.Line == 6));
            Interlocked.Add(ref cuts, pair.Cuts);
        });
        Assert.True(trytes > 300, $"Only {trytes} characters.");
        Assert.True(frames > 300, $"Only {frames} frames.");
        Assert.True(cuts > 30, $"A cable was pulled only {cuts} times while something was on its way in.");
    }

    /// <summary>Two computers with the same program, one for each engine. The same things happen to both in the same clock cycles.</summary>
    private sealed class Pair
    {
        private readonly Random _random;
        private readonly bool _divides;
        private readonly int _seed;
        private readonly Computer _fast;
        private readonly Computer _gates;
        private readonly FastEngine _fastEngine;
        private readonly GateEngine _gateEngine;
        private readonly SerialTransfer _serial;
        private readonly NetworkTransfer _network;

        public Pair(int seed, bool divides, bool skips)
        {
            _seed = seed;
            _divides = divides;
            _random = new Random(seed);
            int rate = _random.Next(5, 82);
            int features = T3.FromPlanes((uint)_random.Next(32), 0);
            int waits = _random.Next(6);
            TestMemory image = Program(divides, rate, _random.Next(1500, 5000));
            _fast = SerialShadow.Create(image, features, waits);
            _gates = SerialShadow.Create(image, features, waits);
            _fastEngine = new FastEngine(_fast);
            _gateEngine = new GateEngine(_gates, new CpuOptions()) { SkipIdleCycles = skips };
            _serial = new SerialTransfer(_gateEngine.Simulator, _gates.Serial);
            _network = new NetworkTransfer(_gateEngine.Simulator, _gates.Network);
        }

        public List<Note> Fast { get; private set; } = [];

        public List<Note> Gates { get; private set; } = [];

        /// <summary>How often a cable was pulled out while a character or a frame was on its way in.</summary>
        public int Cuts { get; private set; }

        /// <summary>What the cables have counted, and how many errors the chips have.</summary>
        public string FastWires { get; private set; } = "";

        public string GateWires { get; private set; } = "";

        public void Run()
        {
            Both((Computer computer) => computer.Serial.Cable.Plug = SerialPlug.Cable);
            while (_fast.Cpu.Cycles < Length)
            {
                // Often a few cycles, so that things also happen at the edges of a trit and close to each other.
                Pass(_random.Next(3) == 0 ? _random.Next(1, 12) : _random.Next(20, 1200));
                Meet();
                Happen();
            }
            while (!_fast.Serial.IsAtRest || !_fast.Network.IsAtRest)
            {
                Pass(500);
            }
            // One more tick, whose handler reads the last errors of the serial port.
            Pass(6000);
            Assert.True(_gateEngine.Store());
            Fast = Read(_fast);
            Gates = Read(_gates);
            FastWires = Wires(_fast, Fast);
            GateWires = Wires(_gates, Gates);
        }

        private static string Wires(Computer computer, List<Note> notes)
        {
            SerialCable serial = computer.Serial.Cable;
            NetworkCable network = computer.Network.Cable;
            return $"serial {serial.Sent} {serial.Received} {serial.Damaged}, network {network.Sent} {network.Received} {network.Damaged}, errors "
                + $"{notes.Where((Note n) => n.Line != 6).Sum((Note n) => n.Errors)} {notes.Where((Note n) => n.Line == 6).Sum((Note n) => n.Errors) + computer.ReadPort(112)}";
        }

        private static List<Note> Read(Computer computer)
        {
            List<Note> notes = [];
            for (int at = Log; computer.Memory.ReadWord(at) is int cycle and > 0; at += Note.Size)
            {
                notes.Add(new Note(cycle, computer.Memory.ReadWord(at + 2), computer.Memory.ReadWord(at + 4),
                    computer.Memory.ReadWord(at + 6), computer.Memory.ReadWord(at + 8), computer.Memory.ReadWord(at + 10), computer.Memory.ReadWord(at + 12) + 150));
            }
            return notes;
        }

        /// <summary>The fast engine stops behind an instruction, so it says where, and the gates follow to the same cycle.</summary>
        private void Pass(int cycles)
        {
            _fastEngine.Run(cycles);
            _gateEngine.Run(_fast.Cpu.Cycles - _gates.Cpu.Cycles);
            Assert.True(_fast.Cpu.Cycles == _gates.Cpu.Cycles, $"seed {_seed}: cycle {_fast.Cpu.Cycles}, on gates {_gates.Cpu.Cycles}");
        }

        /// <summary>
        /// Goes on until the chips of both computers hold the same. While a handler works they may be a few cycles apart, because the fast engine
        /// lets a port access end before it looks at the time. What came from outside then would reach its devices later than those of the gates.
        /// </summary>
        private void Meet()
        {
            int from = (int)_fast.Cpu.Cycles;
            while ((!_divides && !_fast.Cpu.Halted) || !_fast.DevicesAreLevel || !_gateEngine.IsLive || _fast.Serial.State != _serial.Read() || _fast.Network.State != _network.Read())
            {
                Assert.True(_fast.Cpu.Cycles < from + 5000, $"seed {_seed}: {_fast.Serial.State} {_fast.Network.State}, on gates {_serial.Read()} {_network.Read()}");
                Pass(1);
            }
        }

        private void Happen()
        {
            int value = _random.Next(-9000, 9000);
            switch (_random.Next(12))
            {
                case 0:
                    Cuts += _fast.Serial.State.ReceiveTrits > 0 && _fast.Serial.Cable.Plug == SerialPlug.Cable ? 1 : 0;
                    Both((Computer computer) => computer.Serial.Cable.Plug = SerialPlug.None);
                    break;
                case 2:
                    Both((Computer computer) => computer.Serial.Cable.ReceiveFrame(SerialCable.Frame(value) + 27));
                    break;
                case 3:
                    Cuts += _fast.Network.Cable.Carrier ? 1 : 0;
                    Both((Computer computer) => computer.Network.Cable.Station = 0);
                    break;
                case 4 or 5 or 6:
                    short[] frame = Enumerable.Range(0, _random.Next(3, 60)).Select((int i) => (short)(i == 0 ? 7 : value + i)).ToArray();
                    int wrong = _random.Next(5) == 0 ? 1 : 0;
                    Both((Computer computer) =>
                    {
                        computer.Network.Cable.Station = 7;
                        computer.Network.Cable.Receive([.. frame, (short)T3.Lo(NetworkPort.CheckOf(frame) + wrong)]);
                    });
                    break;
                default:
                    Both((Computer computer) =>
                    {
                        computer.Serial.Cable.Plug = SerialPlug.Cable;
                        computer.Serial.Cable.Receive(value);
                    });
                    break;
            }
        }

        private void Both(Action<Computer> what)
        {
            what(_fast);
            what(_gates);
        }

        private static TestMemory Program(bool divides, int rate, int period)
        {
            TestMemory image = new TestMemory();
            ProgramWriter w = new ProgramWriter(image);
            w.L(Op.Mov, Reg.SP, Reg.A, 60_000).L(Op.Mov, Reg.A, Reg.A, Vectors).Special(Op.Mts, Reg.A, SpecialReg.Ivec).Mov(Reg.X, Log);
            Out(w, 92, rate);
            Out(w, 93, 1);
            Out(w, 19, period);
            Out(w, 20, 1);
            w.L(Op.Mov, Reg.A, Reg.A, Incoming).I(Op.Out, Reg.A, Reg.A, 109);
            Out(w, 106, 1);
            Out(w, 10, 1 + 243 + 729);
            w.Mov(Reg.C, 7).R(Op.Sei, Reg.A, (Reg)1).Label("again");
            if (divides)
            {
                for (int i = 0; i < 6; i++)
                {
                    w.L(Op.Mov, Reg.D, Reg.A, 100_000_000).R(Op.Div, Reg.D, Reg.C);
                }
            }
            else
            {
                w.Halt();
            }
            w.To("again", Op.Jmp, Cond.AL, Form.L);
            foreach (int line in new[] { 0, 5, 6 })
            {
                w.Label("line" + line).Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).Mov(Reg.B, line).R(Op.Stp, Reg.B, Reg.X);
                w.I(Op.In, Reg.B, Reg.A, line == 6 ? 111 : 91).R(Op.Stp, Reg.B, Reg.X);
                w.Mov(Reg.B, 0);
                if (line == 5)
                {
                    w.I(Op.In, Reg.B, Reg.A, 90);
                    if (!divides)
                    {
                        // An answer, so that characters are also on their way out.
                        w.I(Op.Out, Reg.B, Reg.A, 90);
                    }
                }
                else if (line == 6)
                {
                    w.I(Op.In, Reg.B, Reg.A, 110);
                    Out(w, 108, -1);
                    if (!divides)
                    {
                        w.I(Op.Out, Reg.B, Reg.A, 110);
                        Out(w, 108, 1);
                    }
                }
                w.R(Op.Stp, Reg.B, Reg.X).I(Op.In, Reg.B, Reg.A, line == 6 ? 112 : 94).R(Op.Stp, Reg.B, Reg.X);
                w.Special(Op.Mfs, Reg.B, SpecialReg.Epc).R(Op.Stp, Reg.B, Reg.X);
                Out(w, 9, T3.Pow3(line));
                w.Special(Op.Mfs, Reg.B, SpecialReg.Cyc).R(Op.Stp, Reg.B, Reg.X).R(Op.Reti);
            }
            foreach (int line in new[] { 0, 5, 6 })
            {
                w.At(Vectors + (9 * (-10 - line))).To("line" + line, Op.Jmp, Cond.AL, Form.L);
            }
            w.Finish();
            return image;
        }

        private static void Out(ProgramWriter writer, int port, int value)
        {
            writer.Mov(Reg.A, value).I(Op.Out, Reg.A, Reg.A, port);
        }
    }
}
