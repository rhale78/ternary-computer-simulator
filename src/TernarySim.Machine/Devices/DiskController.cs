using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>What the disk controller looks at in the next cycle.</summary>
public enum DiskVerdict
{
    /// <summary>The drive was asked to read, or the order has just begun: has it failed?</summary>
    Loaded = -1,
    None = 0,

    /// <summary>A sector has been moved: was it the last one?</summary>
    Moved = 1,
}

/// <summary>All that the chip U12 and the buffer in the drive remember.</summary>
public sealed record DiskState
{
    /// <summary>The lowest two trits of the last order: 1 read, 2 write.</summary>
    public int Command { get; init; }

    public int Sector { get; init; }

    public int Address { get; init; }

    public int Count { get; init; }

    /// <summary>+ busy, 0 ready, - refused or failed.</summary>
    public int Status { get; init; }

    public bool Wants { get; init; }

    public bool Owns { get; init; }

    /// <summary>The processor slept when the present burst began, so the next one of the sector follows without a pause.</summary>
    public bool Stays { get; init; }

    /// <summary>-13 to 13: moves of this burst, or cycles of a pause.</summary>
    public int Beat { get; init; } = -BusMove.HalfBurst;

    /// <summary>-4 to 4: the burst within the sector.</summary>
    public int Burst { get; init; } = -DiskController.HalfSector;

    /// <summary>-1 to 1: counts the three pauses of 27 cycles before a burst. The chip asks for the bus when the one with number 1 is over.</summary>
    public int Round { get; init; } = -1;

    public DiskVerdict Verdict { get; init; }

    /// <summary>One sector on its way. The array changes while the sector is moved, but only in rows that have still to come.</summary>
    public short[] Buffer { get; init; } = [];

    /// <summary>The drive could not do what it was asked for last.</summary>
    public bool HasFailed { get; init; }
}

/// <summary>
/// Moves whole sectors between the disk and RAM over the bus, three trytes per transaction, or copies them on the disk without the bus, then pulses line 2. A request that cannot run fails at
/// once, also with a pulse. Base port 54.
/// </summary>
/// <remarks>2026-12-26: until then all trytes moved in one moment, 81 + 27 cycles per sector after the order. The chip is made of gates now.</remarks>
public sealed class DiskController : IPortDevice
{
    public const int Base = 54;
    public const int SectorSize = 729;
    public const int Ready = 0;
    public const int Busy = 1;
    public const int BadRequest = -1;
    public const int NoDisk = -2;

    /// <summary>Nine bursts make a sector.</summary>
    internal const int HalfSector = 4;

    /// <summary>COMMAND: copy sectors on the disk. ADDRESS is the first sector of the target then.</summary>
    internal const int Copy = 3;

    private const int CommandHalf = 4;

    private readonly MemorySystem _memory;
    private readonly InterruptController _interrupts;
    private readonly DiskWork _work;
    private DiskState? _state;

    internal DiskController(MemorySystem memory, InterruptController interrupts, ISectorStore? store, Func<int> waits)
    {
        _memory = memory;
        _interrupts = interrupts;
        _work = new DiskWork(this, waits);
        Store = store;
    }

    /// <summary>The disk in the drive, or null.</summary>
    public ISectorStore? Store { get; private set; }

    /// <summary>The next sector.</summary>
    public int Sector { get; private set; }

    /// <summary>Where in RAM the next move goes. In a copy: the next sector of the target.</summary>
    public int Address { get; private set; }

    /// <summary>Sectors that are still to be moved.</summary>
    public int Count { get; private set; }

    public int Status => StatusOf(_work.Status, Store is not null);

    public long SectorsRead { get; private set; }

    public long SectorsWritten { get; private set; }

    /// <summary>The COMMAND register: what was asked for last.</summary>
    public int Command { get; private set; }

    /// <summary>What the drive is doing: 1 reading, 2 writing, 3 copying, 0 idle.</summary>
    public int Activity => Status == Busy ? Command : 0;

    /// <summary>
    /// 1 when the next cycle may end the transfer, or long.MaxValue. The bursts before that are no events, see <see cref="Computer"/>. A copy has no bursts,
    /// so here is the time until the look at the drive after the present sector.
    /// </summary>
    public long CyclesUntilEvent => !_work.IsBusy ? long.MaxValue : _work.Verdict != DiskVerdict.None ? 1 : _work.Copies ? _work.CyclesOfSector + 1 : long.MaxValue;

    /// <summary>Is told the number of a sector just before it is overwritten, for somebody who still needs what it holds.</summary>
    public Action<int>? Overwriting { get; set; }

    internal IBusMaster Master => _work;

    /// <summary>Did the processor sleep in the cycle that ended so many cycles before the end of the time that is just passing?</summary>
    internal Func<long, bool> Sleeps { get; set; } = (long _) => false;

    /// <summary>The drive could not do what it was asked for last.</summary>
    internal bool HasFailed { get; private set; }

    /// <summary>The sector on its way.</summary>
    internal short[] Buffer { get; private set; } = new short[SectorSize];

    /// <summary>Everything in the chip. The same object as long as nothing has changed. A transaction that is under way begins again when it is put back.</summary>
    internal DiskState State
    {
        get => _state ??= new DiskState
        {
            Command = Command,
            Sector = Sector,
            Address = Address,
            Count = Count,
            Status = _work.Status,
            Wants = _work.Wants,
            Owns = _work.Owns,
            Stays = _work.Stays,
            Beat = _work.Beat,
            Burst = _work.Burst,
            Round = _work.Round,
            Verdict = _work.Verdict,
            Buffer = Buffer,
            HasFailed = HasFailed,
        };
        set
        {
            _state = value;
            Command = value.Command;
            Sector = value.Sector;
            Address = value.Address;
            Count = value.Count;
            Buffer = value.Buffer.Length == SectorSize ? value.Buffer : new short[SectorSize];
            HasFailed = value.HasFailed;
            _work.Set(value);
        }
    }

    /// <summary>What a program reads from STATUS.</summary>
    public static int StatusOf(int register, bool hasDisk)
    {
        return hasDisk ? register : NoDisk;
    }

    /// <summary>Changes the disk. A running transfer is dropped.</summary>
    public void Insert(ISectorStore? store)
    {
        Store = store;
        State = State with { Status = Ready, Wants = false, Owns = false, Stays = false, Beat = -BusMove.HalfBurst, Burst = -HalfSector, Round = -1, Verdict = DiskVerdict.None, HasFailed = false };
    }

    public int Read(int register)
    {
        return register switch
        {
            0 => Command,
            1 => Sector,
            2 => Address,
            3 => Count,
            4 => Status,
            -1 => Store?.SectorCount ?? 0,
            _ => 0,
        };
    }

    /// <summary>All registers are locked while a transfer runs.</summary>
    public void Write(int register, int value)
    {
        if (_work.IsBusy || _work.HasJustEnded)
        {
            return;
        }
        _state = null;
        switch (register)
        {
            case 0:
                Start(value);
                break;
            case 1:
                Sector = value;
                break;
            case 2:
                Address = value;
                break;
            case 3:
                Count = value;
                break;
        }
    }

    /// <summary>The drive reads a sector into the buffer.</summary>
    internal void LoadBuffer(int sector)
    {
        short[] buffer = new short[SectorSize];
        HasFailed = !Try(() => Store!.ReadSector(sector, buffer));
        SectorsRead += HasFailed ? 0 : 1;
        Buffer = buffer;
        _state = null;
    }

    /// <summary>The drive writes the buffer to a sector.</summary>
    internal void StoreBuffer(int sector)
    {
        Overwriting?.Invoke(sector);
        short[] buffer = Buffer;
        HasFailed = !Try(() => Store!.WriteSector(sector, buffer));
        SectorsWritten += HasFailed ? 0 : 1;
        // Somebody may still remember a moment in which the old one was filled.
        Buffer = new short[SectorSize];
        _state = null;
    }

    /// <summary>The drive has had nothing to do for a cycle.</summary>
    internal void ForgetFailure()
    {
        if (HasFailed)
        {
            HasFailed = false;
            _state = null;
        }
    }

    /// <summary>Ends a running transfer in one moment, for tests that take the time from somewhere else.</summary>
    internal void Complete()
    {
        while (_work.IsBusy)
        {
            if (_work.Wants && !_work.Owns)
            {
                _work.Grant();
            }
            _work.Advance(1, lent: false);
        }
    }

    internal void Reset()
    {
        State = new DiskState();
    }

    /// <summary>What it was until version 11. The rest is in <see cref="SaveWork"/>.</summary>
    internal void Save(BinaryWriter writer)
    {
        writer.Write(Command);
        writer.Write(0L);
        writer.Write(Sector);
        writer.Write(Address);
        writer.Write(Count);
        writer.Write(Status);
    }

    internal void Load(BinaryReader reader)
    {
        DiskState state = new DiskState { Command = T3.Mask(reader.ReadInt32(), CommandHalf) };
        reader.ReadInt64();
        state = state with { Sector = reader.ReadInt32(), Address = reader.ReadInt32(), Count = reader.ReadInt32() };
        int status = reader.ReadInt32();
        State = state with { Status = Store is null || status == NoDisk ? Ready : status };
    }

    internal void SaveWork(BinaryWriter writer)
    {
        writer.Write((sbyte)((_work.Owns ? 2 : _work.Wants ? 1 : 0) + (_work.Stays ? 3 : 0))); // 3 to 5 since 2027-01-01
        writer.Write((sbyte)_work.Beat);
        writer.Write((sbyte)_work.Burst);
        writer.Write((sbyte)_work.Round);
        writer.Write((sbyte)_work.Verdict);
        writer.Write(HasFailed);
        writer.Write(_work.IsBusy);
        if (_work.IsBusy)
        {
            foreach (short tryte in Buffer)
            {
                writer.Write(tryte);
            }
        }
    }

    /// <summary>Until 2027-01-01 the count went from -4 to 4 and stood at 4 while the chip had the bus or asked for it. Today it has gone back to -1 by then.</summary>
    private static int RoundOf(int saved, bool hasOrWantsBus)
    {
        return hasOrWantsBus ? -1 : Math.Clamp(saved, -1, 1);
    }

    /// <summary>Comes after <see cref="Load"/>.</summary>
    internal void LoadWork(BinaryReader reader)
    {
        int bus = reader.ReadSByte();
        bool stays = bus > 2;
        bus %= 3;
        DiskState state = State with
        {
            Wants = bus > 0,
            Owns = bus > 1,
            Stays = stays,
            Beat = reader.ReadSByte(),
            Burst = reader.ReadSByte(),
            Round = RoundOf(reader.ReadSByte(), bus > 0),
            Verdict = (DiskVerdict)reader.ReadSByte(),
            HasFailed = reader.ReadBoolean(),
        };
        short[] buffer = new short[SectorSize];
        if (reader.ReadBoolean())
        {
            for (int i = 0; i < buffer.Length; i++)
            {
                buffer[i] = reader.ReadInt16();
            }
        }
        // Without a disk the transfer has nowhere to go.
        State = state.Status == Busy ? state with { Buffer = buffer } : state with { Buffer = buffer, Wants = false, Owns = false, Round = -1, Verdict = DiskVerdict.None };
    }

    /// <summary>A snapshot from the time when a transfer was one moment at its end: one that was running begins now.</summary>
    internal void LoadNothing()
    {
        if (_work.Status == Busy)
        {
            State = State with { Status = Ready };
            _state = null;
            Begin();
        }
    }

    private static bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            return false;
        }
    }

    private void Start(int command)
    {
        Command = T3.Mask(command, CommandHalf);
        bool valid = Store is not null
            && command is 1 or 2 or Copy
            && Count > 0
            && Exists(Sector)
            && (command == Copy ? Exists(Address) && Math.Abs((long)Address - Sector) >= Count : IsMemory(Address, Address + ((long)Count * SectorSize) - 1));
        if (valid)
        {
            Begin();
        }
        else
        {
            Finish(Store is null ? Ready : BadRequest);
        }
    }

    private bool Exists(int first)
    {
        return first >= 0 && (long)first + Count <= Store!.SectorCount;
    }

    private void Begin()
    {
        _work.Begin();
        if (Command != 2)
        {
            LoadBuffer(Sector);
        }
        else
        {
            Buffer = new short[SectorSize];
        }
    }

    /// <summary>The transfer lies in one of the two blocks of RAM as a whole. The chip does not know whether the upper one is there.</summary>
    private static bool IsMemory(int first, long last)
    {
        return (first >= -MemorySystem.RamMax && last <= MemorySystem.RamMax) || (first >= MemorySystem.UpperMin && last <= MemorySystem.UpperMax);
    }

    private void Finish(int status)
    {
        _work.End(status);
        _state = null;
        _interrupts.Pulse(InterruptController.DiskLine);
    }

    /// <summary>The time of the chip: preparation, bursts, pauses, and the look at the drive after every sector.</summary>
    private sealed class DiskWork : BurstMaster
    {
        // Round counts pauses of 27 cycles up to LastRound: always three, while the disk gets ready and between two bursts.
        // 2026-12-26: between bursts it was one, and a program without caches had a quarter of the time while the disk worked. Then it was six, and two thirds.
        // 2027-01-01: three, and half of the time. A program that runs from its caches does not notice the disk any more, so the longer pause only made it slow.
        private const int FirstRound = -1;
        private const int LastRound = 1;

        private readonly DiskController _disk;

        public DiskWork(DiskController disk, Func<int> waits)
            : base(waits)
        {
            _disk = disk;
        }

        public int Status { get; private set; }

        public int Burst { get; private set; } = -HalfSector;

        public int Round { get; private set; } = FirstRound;

        public DiskVerdict Verdict { get; private set; }

        /// <summary>2027-01-01. Noted when a burst begins: then the engine knows for sure whether the processor sleeps. What it does during a burst comes later.</summary>
        public bool Stays { get; private set; }

        public override bool IsBusy => Status == Busy;

        protected override bool HasToDecide => Verdict != DiskVerdict.None;

        protected override bool WillEnd => (Verdict != DiskVerdict.None && _disk.HasFailed) || (Verdict == DiskVerdict.Moved && _disk.Count == 0);

        protected override bool NeverAsks => Copies;

        /// <summary>The ninth burst is always followed by a pause, in which the disk gets the next sector ready.</summary>
        protected override bool GoesOn => Stays && Burst != HalfSector;

        protected override void BeginBurst(long left)
        {
            Stays = _disk.Sleeps(left);
        }

        protected override int MorePauses => LastRound - Round;

        /// <summary>Sectors end where bursts end.</summary>
        protected override int MovesLeft => BusMove.Burst;

        /// <summary>The drive fills the buffer.</summary>
        private bool Loads => _disk.Command != 2;

        /// <summary>From sector to sector. The nine parts of a sector are 81 cycles each then, and the bus is not asked for.</summary>
        public bool Copies => _disk.Command == Copy;

        /// <summary>What a sector of a copy still takes if the processor has the bus all the time.</summary>
        public long CyclesOfSector => PartLeft + ((long)BusMove.Burst * (LastRound - FirstRound + 1) * (HalfSector - Burst));

        private long PartLeft => BusMove.HalfBurst + 1 - Beat + ((long)BusMove.Burst * MorePauses);

        public void Set(DiskState state)
        {
            Status = state.Status;
            Burst = state.Burst;
            Round = state.Round;
            Verdict = state.Verdict;
            Stays = state.Stays;
            SetTurn(state.Wants, state.Owns, state.Beat);
        }

        public void Begin()
        {
            Status = Busy;
            Round = FirstRound;
            Verdict = DiskVerdict.Loaded;
            SetTurn(wants: false, owns: false, -BusMove.HalfBurst);
        }

        public void End(int status)
        {
            Status = status;
            Verdict = DiskVerdict.None;
        }

        protected override bool EndPause()
        {
            if (Round < LastRound)
            {
                Round++;
                return false;
            }
            Round = FirstRound;
            if (!Copies)
            {
                return true;
            }
            EndPart();
            return false;
        }

        protected override void Move(long left)
        {
            _disk._memory.CyclesLeft = left;
            // The turn has gone on already, so this is the move before.
            int beat = Beat == -BusMove.HalfBurst ? BusMove.HalfBurst : Beat - 1;
            int place = 3 * (beat + BusMove.HalfBurst + (BusMove.Burst * (Burst + HalfSector)));
            if (Loads)
            {
                BusMove.Store(_disk._memory, _disk.Address, BusMove.Join(_disk.Buffer, place), 3);
            }
            else
            {
                BusMove.Split(BusMove.Load(_disk._memory, _disk.Address, 3), _disk.Buffer, place);
            }
            _disk.Address = T3.Wrap18(_disk.Address + 3L);
            if (beat != BusMove.HalfBurst)
            {
                return;
            }
            EndPart();
        }

        /// <summary>A burst is over, or a ninth of a sector that is copied.</summary>
        private void EndPart()
        {
            Burst = Burst == HalfSector ? -HalfSector : Burst + 1;
            if (Burst == -HalfSector)
            {
                if (Copies)
                {
                    _disk.StoreBuffer(_disk.Address);
                    _disk.Address++;
                }
                else if (!Loads)
                {
                    _disk.StoreBuffer(_disk.Sector);
                }
                _disk.Sector++;
                _disk.Count--;
                Verdict = DiskVerdict.Moved;
            }
        }

        protected override void Decide()
        {
            bool ends = WillEnd;
            bool failed = _disk.HasFailed;
            bool goesOn = Verdict == DiskVerdict.Moved && !ends;
            Verdict = DiskVerdict.None;
            _disk.ForgetFailure();
            if (ends)
            {
                _disk.Finish(failed ? BadRequest : Ready);
            }
            else if (goesOn && Loads)
            {
                _disk.LoadBuffer(_disk.Sector);
                Verdict = DiskVerdict.Loaded;
            }
            Changed();
        }

        protected override void Changed()
        {
            _disk._state = null;
        }
    }
}
