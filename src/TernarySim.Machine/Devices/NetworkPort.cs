using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// Everything the network chip remembers, register by register as it is in the gates (docs/spec/02-machine.md, k=12), so the two engines
/// can take over from each other in the middle of a frame.
/// </summary>
public record struct NetworkState
{
    public int Address { get; set; }

    /// <summary>Trytes to send, without the check.</summary>
    public int Length { get; set; }

    /// <summary>Hold the interrupt line while a frame waits.</summary>
    public bool Listen { get; set; }

    /// <summary>Hold the interrupt line while the sender is at rest.</summary>
    public bool Tell { get; set; }

    /// <summary>The number on the plug as it was one cycle ago.</summary>
    public int Station { get; set; }

    public bool Sending { get; set; }

    /// <summary>The tryte that is going out, counted from 0. The one after the last is the check.</summary>
    public int Sent { get; set; }

    /// <summary>Which trit of it is on the wire, -4 to 4.</summary>
    public int SendTrit { get; set; }

    public int SendCheck { get; set; }

    /// <summary>The incoming wire and its carrier as they were one cycle ago.</summary>
    public int Now { get; set; }

    public bool Carrier { get; set; }

    /// <summary>Complete trytes of the frame that is coming in.</summary>
    public int Got { get; set; }

    public int ReceiveTrit { get; set; }

    /// <summary>The last eight trits, the newest highest.</summary>
    public int Collected { get; set; }

    public int ReceiveCheck { get; set; }

    /// <summary>The frame that is coming in is for this station.</summary>
    public bool Mine { get; set; }

    /// <summary>There was a free place when it began.</summary>
    public bool Room { get; set; }

    /// <summary>Which places hold a frame, one bit for each: 1, 2 and 4 for the places -, 0 and +.</summary>
    public int Used { get; set; }

    /// <summary>The place that is filled next, as one trit.</summary>
    public int Fill { get; set; }

    /// <summary>The place with the oldest frame.</summary>
    public int Take { get; set; }

    public int DamagedFrames { get; set; }

    public int LostFrames { get; set; }
}

/// <summary>The part of the network chip that copies frames over the bus.</summary>
public sealed record NetworkCopy
{
    /// <summary>+ out of RAM, to be sent; - into RAM; 0 at rest.</summary>
    public int Direction { get; init; }

    /// <summary>Where in RAM the next move goes. It is the register ADDRESS.</summary>
    public int Address { get; init; }

    /// <summary>Moves that are done.</summary>
    public int Row { get; init; }

    /// <summary>Trytes that are still to be moved.</summary>
    public int Left { get; init; }

    public bool Wants { get; init; }

    public bool Owns { get; init; }

    /// <summary>-13 to 13: moves of this burst, or cycles of the pause after it.</summary>
    public int Beat { get; init; } = -BusMove.HalfBurst;

    /// <summary>The place in the chip. Not a register: it is here for a step back, after which the same trytes must move again.</summary>
    internal short[] Frame { get; init; } = [];

    /// <summary>Which order this is, for the same reason.</summary>
    internal long Number { get; init; }

    /// <summary>The place of a frame that is fetched, as one trit.</summary>
    internal int Place { get; init; }
}

/// <summary>
/// The network controller: sends frames of trytes from RAM and keeps up to three received ones until the program fetches them. Base port 108.
/// Holds line 6 while a frame waits or the sender rests, whichever the program has asked for. Agrees with the chip in the gates cycle by
/// cycle: a read takes effect before the <see cref="Advance"/> of its cycle, a write after it.
/// </summary>
public sealed class NetworkPort : IPortDevice
{
    public const int Base = 108;

    /// <summary>Trytes of the longest frame: two addresses and the data. The chip adds a check tryte, and 364 is the largest number of six trits.</summary>
    public const int MaxFrame = 363;

    /// <summary>Both error counters stop here.</summary>
    public const int MaxErrors = 13;

    /// <summary>Size of the chip and its wires in a snapshot.</summary>
    public const int SavedBytes = (4 * (22 + NetworkFrames.Places + 8)) + (2 * 6 * NetworkCable.MaxTrytes);

    /// <summary>Every check starts from here, so that a dead wire full of zeros is not a frame.</summary>
    internal const int CheckStart = 1;

    /// <summary>The value of a tryte's highest trit.</summary>
    private const int TopTrit = 6561;

    private readonly InterruptController _interrupts;
    private readonly CopyWork _copy;
    private NetworkState _state;

    /// <summary>The state in the last clock cycle, which is what an order of the program meets.</summary>
    private NetworkState _during;

    internal NetworkPort(MemorySystem memory, InterruptController interrupts, Func<int> waits, Action flushCaches)
    {
        _interrupts = interrupts;
        Frames = new NetworkFrames();
        _copy = new CopyWork(this, memory, waits, flushCaches);
    }

    /// <summary>What is plugged in, and the way to the outside.</summary>
    public NetworkCable Cable { get; } = new();

    /// <summary>The memory in the chip.</summary>
    public NetworkFrames Frames { get; }

    /// <summary>The level the chip gives to the outgoing wire.</summary>
    public int Line
    {
        get
        {
            if (!_state.Sending)
            {
                return 0;
            }
            if (_state.Sent == _state.Length)
            {
                return -T3.GetTrit(_state.SendCheck, 8);
            }
            return T3.GetTrit(_state.Sent == 1 ? _state.Station : Frames.Outgoing(_state.Sent), _state.SendTrit + 4);
        }
    }

    /// <summary>The interrupt wire.</summary>
    public bool Interrupt => (_state.Listen && IsUsed(_state, _state.Take)) || (_state.Tell && IsSenderFree);

    internal IBusMaster Master => _copy;

    /// <summary>The copy that is under way. The same object as long as nothing has changed. A transaction begins again when it is put back.</summary>
    public NetworkCopy Copy
    {
        get => _copy.State;
        internal set => _copy.State = value;
    }

    /// <summary>All registers at once, for the gate engine that takes over or gives back.</summary>
    public NetworkState State
    {
        get => _state;
        set
        {
            _state = value;
            _during = value;
            _copy.Forget();
            _interrupts.SetLevel(InterruptController.NetworkLine, Interrupt);
        }
    }

    /// <summary>The state of the chip in gates, with its copy.</summary>
    internal void Take(NetworkState state, NetworkCopy copy)
    {
        // The copy first: whether the sender is free depends on it.
        _state = state;
        Copy = copy with { Frame = Frames.PlaceOf(copy.Direction, state.Take), Number = _copy.NextNumber, Place = state.Take };
        State = state;
    }

    /// <summary>The gates know nothing of a copy that is made once more after a step back, so it ends here in one moment.</summary>
    internal void EndReplay()
    {
        while (_copy.IsReplay)
        {
            if (!_copy.Wants)
            {
                _copy.Advance(1, lent: false);
                continue;
            }
            if (!_copy.Owns)
            {
                _copy.Grant();
            }
            _copy.Advance(_copy.CyclesUntilRelease(), lent: true);
        }
    }

    /// <summary>True when nothing moves on the wires and nothing is about to. Then the chip does not notice how much time passes.</summary>
    public bool IsAtRest => IsQuiet && Cable.IsAtRest;

    /// <summary>
    /// Cycles until the interrupt line may rise, or long.MaxValue when it will not. Never later than it really does; it may be sooner,
    /// because nobody knows beforehand whether a frame is right. 1 when it has just risen: the interrupt controller sees it with the next cycle.
    /// </summary>
    public long CyclesUntilEvent
    {
        get
        {
            if (Interrupt)
            {
                return _interrupts.IsLatched(InterruptController.NetworkLine) ? long.MaxValue : 1;
            }
            long result = long.MaxValue;
            if (_state.Listen)
            {
                long silence = Cable.CyclesUntilSilence;
                result = _state.Carrier || _state.Got != 0 ? 1 : silence;
                if (_state.Carrier && Cable.Carrier)
                {
                    result = silence;
                }
            }
            if (_state.Tell && _copy.IsReplay)
            {
                return 1;
            }
            if (_state.Tell)
            {
                // While its frame is still being copied it takes even longer.
                long passed = _state.Sending ? (9L * _state.Sent) + _state.SendTrit + 4 : 0;
                result = Math.Min(result, Math.Max((9L * (_state.Length + 1)) - passed, 1));
            }
            return result;
        }
    }

    /// <summary>A frame that is still being copied is one that the sender has to do with.</summary>
    private bool IsSenderFree => !_state.Sending && _copy.Direction <= 0;

    private bool IsQuiet => !_state.Sending && !_state.Carrier && _state.Now == 0 && _state.Got == 0 && _state.ReceiveTrit == -4
        && _state.ReceiveCheck == CheckStart && _state.Station == Cable.Number;

    /// <summary>
    /// The check register after one more trit: a shift register of nine trits whose last one, added to the new trit, is fed back in two places.
    /// In the language of mathematics it is the remainder of a division by x^9 - x^4 + 1 with coefficients modulo 3.
    /// </summary>
    public static int NextCheck(int check, int trit)
    {
        int last = check > TopTrit / 2 ? 1 : check < -TopTrit / 2 ? -1 : 0;
        int back = AddTrits(last, trit);
        int moved = (check - (last * TopTrit)) * 3;
        if (back == 0)
        {
            return moved;
        }
        int fourth = T3.GetTrit(moved, 4);
        return moved - back + ((AddTrits(fourth, back) - fourth) * 81);
    }

    /// <summary>The check tryte that belongs behind these trytes.</summary>
    public static short CheckOf(ReadOnlySpan<short> trytes)
    {
        int check = CheckStart;
        foreach (short tryte in trytes)
        {
            for (int i = 0; i < 9; i++)
            {
                check = NextCheck(check, T3.GetTrit(tryte, i));
            }
        }
        int result = 0;
        for (int i = 0; i < 9; i++)
        {
            // The last trit of the register goes out first.
            result -= T3.GetTrit(check, 8 - i) * T3.Pow3(i);
        }
        return (short)result;
    }

    public int Read(int register)
    {
        switch (register)
        {
            case -2:
                return (_state.Listen ? 1 : 0) + (_state.Tell ? 3 : 0);
            case -1:
                return _state.Station;
            case 2:
                return IsUsed(_state, _state.Take) ? Frames.LengthOf(_state.Take) : 0;
            case 3:
                return int.PopCount(_state.Used) + (IsSenderFree ? 9 : -9) + (_copy.IsBusy ? 27 : 0);
            case 4:
                int errors = _state.DamagedFrames + (27 * _state.LostFrames);
                _state.DamagedFrames = 0;
                _state.LostFrames = 0;
                return errors;
            default:
                return 0;
        }
    }

    public void Write(int register, int value)
    {
        switch (register)
        {
            case -2:
                _state.Listen = T3.GetTrit(value, 0) > 0;
                _state.Tell = T3.GetTrit(value, 1) > 0;
                break;
            case 0:
                Obey(T3.GetTrit(value, 0));
                break;
            case 1:
                if (!_copy.IsBusy)
                {
                    _state.Address = value;
                    _copy.Forget();
                }
                break;
            case 2:
                if (!_during.Sending && !_copy.IsBusy)
                {
                    _state.Length = T3.Mask(value, 364);
                }
                break;
        }
        _during = _state;
    }

    /// <param name="cycles">Clock cycles that have passed.</param>
    /// <param name="lent">The processor did not have the bus.</param>
    internal void Advance(long cycles, bool lent = false)
    {
        while (cycles > 0)
        {
            // The latch of the interrupt controller takes the wire as it was before the clock edge, like every flip-flop.
            _interrupts.SetLevel(InterruptController.NetworkLine, Interrupt);
            bool isQuiet = IsQuiet && Cable.IsAtRest;
            if (isQuiet && !_copy.IsBusy)
            {
                _during = _state;
                break;
            }
            // The order that a copy has served is carried out at its end, so nothing is done in one go beyond that.
            long passed = !isQuiet ? 1 : _copy.Owns ? Math.Min(cycles, _copy.CyclesUntilRelease()) : cycles;
            if (isQuiet)
            {
                _during = _state;
            }
            else
            {
                Step();
            }
            _copy.Advance(passed, lent);
            cycles -= passed;
        }
    }

    internal void Reset()
    {
        Frames.Clear();
        Cable.Rest();
        _copy.State = new NetworkCopy();
        State = new NetworkState { SendTrit = -4, SendCheck = CheckStart, ReceiveTrit = -4, ReceiveCheck = CheckStart, Station = 0 };
    }

    internal void Save(BinaryWriter writer)
    {
        int[] values =
        [
            _state.Address, _state.Length, Trit(_state.Listen), Trit(_state.Tell), _state.Station,
            Trit(_state.Sending), _state.Sent, _state.SendTrit, _state.SendCheck,
            _state.Now, Trit(_state.Carrier), _state.Got, _state.ReceiveTrit, _state.Collected, _state.ReceiveCheck, Trit(_state.Mine), Trit(_state.Room),
            _state.Used, _state.Fill, _state.Take, _state.DamagedFrames, _state.LostFrames,
        ];
        foreach (int value in values)
        {
            writer.Write(value);
        }
        Frames.Save(writer);
        Cable.Save(writer);
    }

    internal void Load(BinaryReader reader)
    {
        // The interrupt controller has loaded its own latches.
        _state = new NetworkState
        {
            Address = T3.Wrap18(reader.ReadInt32()),
            Length = T3.Mask(reader.ReadInt32(), 364),
            Listen = reader.ReadInt32() > 0,
            Tell = reader.ReadInt32() > 0,
            Station = Math.Clamp(reader.ReadInt32(), 0, NetworkCable.MaxStation),
            Sending = reader.ReadInt32() > 0,
            Sent = T3.Mask(reader.ReadInt32(), 364),
            SendTrit = Math.Clamp(reader.ReadInt32(), -4, 4),
            SendCheck = T3.Lo(reader.ReadInt32()),
            Now = Math.Clamp(reader.ReadInt32(), -1, 1),
            Carrier = reader.ReadInt32() > 0,
            Got = T3.Mask(reader.ReadInt32(), 364),
            ReceiveTrit = Math.Clamp(reader.ReadInt32(), -4, 4),
            Collected = T3.Mask(reader.ReadInt32(), 3280),
            ReceiveCheck = T3.Lo(reader.ReadInt32()),
            Mine = reader.ReadInt32() > 0,
            Room = reader.ReadInt32() > 0,
            Used = reader.ReadInt32() & 7,
            Fill = Math.Clamp(reader.ReadInt32(), -1, 1),
            Take = Math.Clamp(reader.ReadInt32(), -1, 1),
            DamagedFrames = Math.Clamp(reader.ReadInt32(), 0, MaxErrors),
            LostFrames = Math.Clamp(reader.ReadInt32(), 0, MaxErrors),
        };
        _during = _state;
        _copy.State = new NetworkCopy { Address = _state.Address };
        Frames.Load(reader);
        Cable.Load(reader);
    }

    /// <summary>Since version 12 of the snapshot. ADDRESS is in the other part.</summary>
    internal void SaveCopy(BinaryWriter writer)
    {
        NetworkCopy copy = Copy;
        writer.Write((sbyte)copy.Direction);
        writer.Write((sbyte)(copy.Owns ? 2 : copy.Wants ? 1 : 0));
        writer.Write((sbyte)copy.Beat);
        writer.Write((short)copy.Row);
        writer.Write((short)copy.Left);
    }

    internal void LoadCopy(BinaryReader reader)
    {
        int direction = reader.ReadSByte();
        int bus = reader.ReadSByte();
        Copy = new NetworkCopy
        {
            Direction = direction,
            Address = _state.Address,
            Wants = bus > 0,
            Owns = bus > 1,
            Beat = reader.ReadSByte(),
            Row = reader.ReadInt16(),
            Left = reader.ReadInt16(),
            Frame = Frames.PlaceOf(direction, _state.Take),
            Number = _copy.NextNumber,
        };
    }

    /// <summary>What a copy has moved was taken back, so it has to move it again.</summary>
    internal void GoBack(NetworkCopy copy)
    {
        if (ReferenceEquals(Copy, copy))
        {
            return;
        }
        Copy = copy;
        if (_copy.IsReplay && copy.Direction < 0 && _state.Take == After(copy.Place) && !IsUsed(_state, copy.Place))
        {
            // Nothing has come into the place since, so the frame waits there again.
            _state.Take = copy.Place;
            _state.Used |= 1 << (copy.Place + 1);
            _during = _state;
            _copy.IsNew();
        }
    }

    /// <summary>For snapshots from before there was a network.</summary>
    internal void LoadNothing()
    {
        Reset();
        Advance(1);
    }

    private static int Trit(bool value)
    {
        return value ? 1 : -1;
    }

    private static int AddTrits(int a, int b)
    {
        int sum = a + b;
        return sum > 1 ? -1 : sum < -1 ? 1 : sum;
    }

    /// <summary>The place after this one: -, 0, + and then - again.</summary>
    private static int After(int place)
    {
        return place == 1 ? -1 : place + 1;
    }

    private static bool IsUsed(in NetworkState state, int place)
    {
        return (state.Used & (1 << (place + 1))) != 0;
    }

    private void Obey(int order)
    {
        if (_copy.IsBusy)
        {
            return;
        }
        if (order > 0 && !_during.Sending && _state.Length > 0)
        {
            _copy.Begin(1, _state.Length);
        }
        else if (order < 0 && IsUsed(_during, _during.Take))
        {
            _copy.Begin(-1, Frames.LengthOf(_state.Take));
        }
    }

    /// <summary>The last move of a copy is over.</summary>
    private void EndCopy(int direction)
    {
        if (direction > 0)
        {
            _state.Sending = true;
            _state.Sent = 0;
            _state.SendTrit = -4;
            _state.SendCheck = CheckStart;
        }
        else
        {
            _state.Used &= ~(1 << (_state.Take + 1));
            _state.Take = After(_state.Take);
        }
    }

    /// <summary>One clock cycle. Every part works with what the others held at its beginning, like flip-flops do.</summary>
    private void Step()
    {
        NetworkState old = _state;
        int line = Line;
        _during = old;
        if (old.Sending)
        {
            Send(in old, line);
        }
        Receive(in old);
        _state.Now = Cable.Level;
        _state.Carrier = Cable.Carrier;
        _state.Station = Cable.Number;
        Cable.Step(line, old.Sending);
    }

    private void Send(in NetworkState old, int line)
    {
        _state.SendCheck = NextCheck(old.SendCheck, line);
        _state.SendTrit = old.SendTrit == 4 ? -4 : old.SendTrit + 1;
        if (old.SendTrit == 4)
        {
            _state.Sent = Next(old.Sent);
            _state.Sending = old.Sent != old.Length;
        }
    }

    private void Receive(in NetworkState old)
    {
        if (!old.Carrier)
        {
            if (old.Got != 0 && old.Mine)
            {
                Judge(in old);
            }
            _state.Got = 0;
            _state.ReceiveTrit = -4;
            _state.ReceiveCheck = CheckStart;
            return;
        }
        _state.ReceiveCheck = NextCheck(old.ReceiveCheck, old.Now);
        _state.Collected = T3.Shr(old.Collected, 1) + (old.Now * 2187);
        _state.ReceiveTrit = old.ReceiveTrit == 4 ? -4 : old.ReceiveTrit + 1;
        if (old.ReceiveTrit < 4)
        {
            return;
        }
        int tryte = old.Collected + (old.Now * TopTrit);
        bool room = old.Room;
        if (old.Got == 0)
        {
            room = !IsUsed(old, old.Fill);
            _state.Room = room;
            _state.Mine = tryte == 0 || tryte == old.Station;
        }
        if (room)
        {
            Frames.Put(old.Fill, old.Got, tryte);
        }
        _state.Got = Next(old.Got);
    }

    /// <summary>The frame is over: what has become of it?</summary>
    private void Judge(in NetworkState old)
    {
        if (old.ReceiveCheck != 0 || old.ReceiveTrit != -4 || old.Got < 0)
        {
            _state.DamagedFrames = Math.Min(_state.DamagedFrames + 1, MaxErrors);
        }
        else if (!old.Room)
        {
            _state.LostFrames = Math.Min(_state.LostFrames + 1, MaxErrors);
        }
        else
        {
            Frames.Keep(old.Fill, old.Got);
            _state.Used |= 1 << (old.Fill + 1);
            _state.Fill = After(old.Fill);
        }
    }

    /// <summary>Six trits that count.</summary>
    private static int Next(int count)
    {
        return count == 364 ? -364 : count + 1;
    }

    /// <summary>2026-12-26: copies go over the bus like the transfers of U12 and U19. Until then they took no time.</summary>
    private sealed class CopyWork : BurstMaster
    {
        private readonly NetworkPort _port;
        private readonly MemorySystem _memory;
        private readonly Action _flushCaches;
        private NetworkCopy? _noted;
        private short[] _frame = [];
        private int _row;
        private int _left;
        private long _number;
        private long _orders;
        private long _finished;

        public CopyWork(NetworkPort port, MemorySystem memory, Func<int> waits, Action flushCaches)
            : base(waits)
        {
            _port = port;
            _memory = memory;
            _flushCaches = flushCaches;
        }

        public int Direction { get; private set; }

        public override bool IsBusy => Direction != 0;

        /// <summary>After a step back: the trytes move again, but the frame has been sent, or its place is free, already.</summary>
        public bool IsReplay => IsBusy && _number <= _finished;

        public long NextNumber => _orders + 1;

        /// <summary>Its end counts once more.</summary>
        public void IsNew()
        {
            _finished = _number - 1;
        }

        public NetworkCopy State
        {
            get => _noted ??= new NetworkCopy
            {
                Direction = Direction,
                Address = _port._state.Address,
                Row = _row,
                Left = _left,
                Wants = Wants,
                Owns = Owns,
                Beat = Beat,
                Frame = IsBusy ? _frame : [],
                Number = IsBusy ? _number : 0,
                Place = IsBusy ? _port._state.Take : 0,
            };
            set
            {
                Direction = value.Direction;
                _port._state.Address = value.Address;
                _port._during.Address = value.Address;
                _row = value.Row;
                _left = value.Left;
                _frame = value.Frame;
                _number = value.Number;
                _orders = Math.Max(_orders, value.Number);
                SetTurn(value.Wants, value.Owns, value.Beat);
                _noted = value;
            }
        }

        protected override int MovesLeft => (_left + 2) / 3;

        public void Forget()
        {
            _noted = null;
        }

        public void Begin(int direction, int length)
        {
            Direction = direction;
            _row = 0;
            _left = length;
            _frame = _port.Frames.PlaceOf(direction, _port._state.Take);
            _orders = Math.Max(_orders, _finished) + 1;
            _number = _orders;
            SetTurn(wants: true, owns: false, -BusMove.HalfBurst);
            _noted = null;
        }

        protected override void Move()
        {
            int size = Math.Min(_left, 3);
            int address = _port._state.Address;
            if (Direction > 0)
            {
                // Lanes without a tryte are 0 on the wires.
                BusMove.Split(BusMove.Load(_memory, address, size), _frame, 3 * _row);
            }
            else
            {
                BusMove.Store(_memory, address, BusMove.Join(_frame, 3 * _row), size);
                _flushCaches();
            }
            _port._state.Address = T3.Wrap18(address + 3L);
            _row++;
            _left -= size;
            if (_left == 0)
            {
                int direction = Direction;
                bool isReplay = IsReplay;
                Direction = 0;
                _finished = Math.Max(_finished, _number);
                if (!isReplay)
                {
                    _port.EndCopy(direction);
                }
            }
        }

        protected override void Changed()
        {
            _noted = null;
        }
    }
}
