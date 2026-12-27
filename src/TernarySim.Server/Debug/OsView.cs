using TernarySim.Machine;
using TernarySim.Server.Protocol;
using TernarySim.SystemImage;

namespace TernarySim.Server.Debug;

/// <summary>
/// Reads the kernel's tables straight from memory, with the layouts of docs/spec/04-os.md, "Kernel tables for the
/// debugger". The machine does not notice.
/// </summary>
public sealed class OsView(Computer computer, DebugInfo debug)
{
    private const int ProcessCount = 27;
    private const int ProcessSize = 306;

    /// <summary>Of a kernel that wrote an address on the stack of a thread into its mutexes, from before 2026-12-25, 16:00.</summary>
    private const int SizeWithoutNames = 302;

    /// <summary>Of a kernel without threads. It can still come from an old snapshot, which brings its own symbols.</summary>
    private const int OldProcessSize = 278;
    private const int LockCount = 9;
    private const int LockSize = 27;
    private const int ConsoleCount = 3;
    private const int TicksPerSecond = 100;
    private const int UserLow = 365;
    private const int UserHigh = 797161;
    private const int UpperLow = MemorySystem.UpperMin;
    private const int UpperHigh = MemorySystem.UpperMax;
    private const int BlockHeader = 8;
    private const int MaxBlocks = 2000;

    private const int StateReady = 1;
    private const int StateRunning = 2;
    private const int StateSleeping = 3;
    private const int StateWaiting = 4;
    private const int StateEnded = 5;

    private const int ThreadCountField = 280;
    private const int MainThread = 1;
    private const int WaitsForMutex = 1;
    private const int WaitsForSemaphore = 2;
    private const int WaitsForCondition = 3;
    private const int WaitsForShared = 6;

    /// <summary>The table `shared` of mutexes with a name.</summary>
    private const int SharedCount = 27;
    private const int SharedSize = 26;

    /// <param name="At">Address of its line in the table.</param>
    /// <param name="Leader">Address of the line of its program, the same one for the main thread.</param>
    /// <param name="Waits">Kind of the thing in the memory of the program that it waits for, or 0.</param>
    private sealed record Row(
        int Pid, int Parent, int State, int Console, int Base, int Size, int Ticks, string Name, int Channel, int Lock, int WakeAt, bool Background,
        int At, int Leader, int StackFloor, int StackTop, int Waits, int WaitsAt, bool IsEnding, int Turn)
    {
        public bool IsThread => Leader != At;

        public bool IsAsleep => State is StateSleeping or StateWaiting;

        /// <summary>The main thread after thread_exit(): it waits for the others and never goes back to its own work.</summary>
        public bool HasLeft => !IsThread && IsAsleep && Channel == At + ThreadCountField;
    }

    public OsBlock Read()
    {
        ProgramImage? kernel = debug.Find(DebugInfo.KernelId);
        int? table = AddressOf(kernel, "proctab");
        int? locks = AddressOf(kernel, "locktab");
        // Until the kernel has set up its tables the first two lines are not yet the idle and the system process.
        if (table is null || locks is null || Word(table.Value + 4) is < 1 or > 5 || Word(table.Value + SizeOfProcess(kernel)) != 1)
        {
            return OsBlock.NotReady;
        }
        List<Row> rows = ReadRows(table.Value, SizeOfProcess(kernel));
        int ticks = AddressOf(kernel, "ticks") is int address ? Word(address) : 0;
        OsLock[] lockList = ReadLocks(locks.Value, rows);
        OsProcess[] processes = rows.Select((Row r) => new OsProcess(
            r.Pid, r.Parent, r.Name, StateName(r.State), Waits(r, rows, lockList, table.Value, kernel!, ticks), r.Console, r.Base, r.Size, r.Ticks,
            r.IsThread ? Word(r.Leader) : null)).ToArray();
        int[][] deadlocks = Deadlocks(rows);
        return new OsBlock(true, ticks * 1000L / TicksPerSecond, processes, lockList, ReadMemory(kernel), ReadConsoles(rows), deadlocks, Standstills(rows, deadlocks),
            ReadMutexes(kernel, rows));
    }

    /// <summary>The number of the thread that has the CPU, or null when the kernel is not there. A process with one thread has its pid.</summary>
    public int? CurrentThread()
    {
        return AddressOf(debug.Find(DebugInfo.KernelId), "current") is int current ? Word(Word(current)) : null;
    }

    public bool HasThread(int number)
    {
        ProgramImage? kernel = debug.Find(DebugInfo.KernelId);
        return AddressOf(kernel, "proctab") is int table && ReadRows(table, SizeOfProcess(kernel)).Exists((Row r) => r.Pid == number && r.State != StateEnded);
    }

    /// <summary>Console 0 to 2 of a process, or 0 when it is not known.</summary>
    public int ConsoleOf(int pid)
    {
        ProgramImage? kernel = debug.Find(DebugInfo.KernelId);
        if (AddressOf(kernel, "proctab") is int table)
        {
            int size = SizeOfProcess(kernel);
            for (int i = 0; i < ProcessCount; i++)
            {
                if (Word(table + (i * size)) == pid)
                {
                    return Math.Clamp(Word(table + (i * size) + 6), 0, ConsoleCount - 1);
                }
            }
        }
        return 0;
    }

    private static int SizeOfProcess(ProgramImage? kernel)
    {
        return kernel?.Symbols?.Find("thread_info") is null ? OldProcessSize : kernel.Symbols.Find("thread_leaves") is null ? SizeWithoutNames : ProcessSize;
    }

    private List<Row> ReadRows(int table, int size)
    {
        List<Row> rows = new List<Row>();
        bool hasThreads = size != OldProcessSize;
        for (int i = 0; i < ProcessCount; i++)
        {
            int at = table + (i * size);
            int state = Word(at + 4);
            if (state is < 1 or > 5)
            {
                continue;
            }
            string name = computer.Memory.ReadText(at + 42, 18);
            rows.Add(new Row(
                Word(at), Word(at + 2), state, Word(at + 6), Word(at + 8), Word(at + 10), Word(at + 12),
                name.Length > 0 ? name : i == 0 ? "idle" : "?", Word(at + 16), Word(at + 18), Word(at + 20), Word(at + 26) != 0,
                at, hasThreads ? Word(at + 278) : at, Word(at + 34), hasThreads ? Word(at + 284) : 0, hasThreads ? Word(at + 286) : 0,
                hasThreads ? Word(at + 288) : 0, Word(at + 24) != 0 || (hasThreads && Word(at + 282) != 0), hasThreads ? Word(at + 290) : 0));
        }
        return rows;
    }

    private OsLock[] ReadLocks(int table, List<Row> rows)
    {
        OsLock[] result = new OsLock[LockCount];
        for (int i = 0; i < LockCount; i++)
        {
            int at = table + (i * LockSize);
            bool held = computer.Memory.ReadTryte(at + 26) != 0;
            int number = i + 1;
            int[] waiters = rows.Where((Row r) => r.Lock == number).Select((Row r) => r.Pid).ToArray();
            result[i] = new OsLock(computer.Memory.ReadText(at, 16), held ? Word(at + 16) : null, waiters, Word(at + 20), Word(at + 22));
        }
        return result;
    }

    private OsMutex[] ReadMutexes(ProgramImage? kernel, List<Row> rows)
    {
        List<OsMutex> found = new List<OsMutex>();
        // A kernel from an old snapshot does not have them.
        for (int i = 0; AddressOf(kernel, "shared") is int table && i < SharedCount; i++)
        {
            int at = table + (i * SharedSize);
            int owner = Word(at);
            int opened = Word(at + 2);
            if (owner != 0 || opened != 0)
            {
                int[] waiters = rows.Where((Row r) => r.IsAsleep && r.Waits == WaitsForShared && r.WaitsAt == at).OrderBy((Row r) => r.Turn).Select((Row r) => r.Pid).ToArray();
                found.Add(new OsMutex(computer.Memory.ReadText(at + 10, 16), owner == 0 ? null : owner, waiters, opened, Word(at + 4) != 0));
            }
        }
        return found.ToArray();
    }

    /// <summary>
    /// The thread that has to do something before this one can go on, where that is certain: it has the mutex, or its end is waited for.
    /// The word of a mutex is the number of whoever has it, 1 for the main thread, negative while others wait. Programs compiled before
    /// 2026-12-25, 16:00, write an address on the stack of the thread instead.
    /// </summary>
    private Row? WaitsFor(Row row, List<Row> rows)
    {
        if (!row.IsAsleep)
        {
            return null;
        }
        if (row.Waits == WaitsForMutex)
        {
            int word = Math.Abs(Word(row.WaitsAt));
            return rows.Find((Row r) => r.Leader == row.Leader && r.State != StateEnded && !r.HasLeft
                && (word == (r.IsThread ? r.Pid : MainThread) || (word >= r.StackFloor && word <= r.StackTop)));
        }
        if (row.Waits == WaitsForShared)
        {
            // A wait that ends by itself holds nobody up for ever.
            int owner = Word(row.WaitsAt);
            return row.WakeAt == 0 && owner > 0 ? rows.Find((Row r) => r.Pid == owner && r.State != StateEnded) : null;
        }
        return row.Waits == 0 ? rows.Find((Row r) => r.IsThread && r.At == row.Channel && r.Leader == row.Leader && r != row) : null;
    }

    /// <summary>Follows who waits for whom. Where that leads back to the first one, none of them will ever go on.</summary>
    private int[][] Deadlocks(List<Row> rows)
    {
        List<int[]> found = new List<int[]>();
        foreach (Row first in rows)
        {
            List<int> ring = new List<int>();
            Row? next = first;
            while (next is not null && !ring.Contains(next.Pid))
            {
                ring.Add(next.Pid);
                next = WaitsFor(next, rows);
            }
            // Each ring is found from each of its threads, and counts for the one that is first in the table.
            if (next == first && !found.Exists((int[] old) => old.Contains(first.Pid)))
            {
                found.Add(ring.ToArray());
            }
        }
        return found.ToArray();
    }

    /// <summary>
    /// Nobody can say who should give back a place of a semaphore. But when all threads of a program wait for each other in some way, nobody
    /// is left who could.
    /// </summary>
    private int[] Standstills(List<Row> rows, int[][] deadlocks)
    {
        return rows.Where((Row r) => !r.IsThread && r.Base != 0 && r.State != StateEnded)
            .Where((Row program) => rows.Where((Row r) => r.Leader == program.At && r.State != StateEnded)
                .All((Row r) => r.IsAsleep && !r.IsEnding && (r.Waits is not 0 and not WaitsForShared || r.HasLeft || WaitsFor(r, rows)?.Leader == program.At)
                    && !deadlocks.Any((int[] ring) => ring.Contains(r.Pid))))
            .Select((Row r) => r.Pid).ToArray();
    }

    private string? Waits(Row row, List<Row> rows, OsLock[] locks, int table, ProgramImage kernel, int ticks)
    {
        if (!row.IsAsleep)
        {
            return null;
        }
        switch (row.Waits)
        {
            case WaitsForMutex:
                return WaitsFor(row, rows) is Row holder ? $"the mutex of thread {holder.Pid}" : "a mutex of a thread that has ended";
            case WaitsForSemaphore:
                return "a semaphore";
            case WaitsForCondition:
                return "a condition";
            case WaitsForShared:
                string mutex = $"the mutex '{computer.Memory.ReadText(row.WaitsAt + 10, 16)}'";
                return Word(row.WaitsAt) is int owner and > 0 ? $"{mutex} of thread {owner}" : $"{mutex}, whose owner has ended";
        }
        if (row.Channel == row.At + ThreadCountField)
        {
            return "its other threads to end";
        }
        if (WaitsFor(row, rows) is Row other)
        {
            return $"thread {other.Pid} to end";
        }
        if (row.Lock >= 1 && row.Lock <= locks.Length)
        {
            OsLock wanted = locks[row.Lock - 1];
            return wanted.Owner is int owner ? $"lock '{wanted.Name}', held by process {owner}" : $"lock '{wanted.Name}'";
        }
        if (row.WakeAt != 0)
        {
            return $"time: {Math.Max(0, row.WakeAt - ticks) * 1000 / TicksPerSecond} ms left";
        }
        int size = SizeOfProcess(kernel);
        if (row.Channel >= table && row.Channel < table + (ProcessCount * size))
        {
            int pid = Word(table + ((row.Channel - table) / size * size));
            return pid == Word(row.Leader) ? "one of its children to end" : $"process {pid} to end";
        }
        // The console table shares its address with the end of the boot stack, so a search by address may name that instead.
        string? symbol = !kernel.Contains(row.Channel) ? null
            : kernel.SymbolAt(row.Channel) is (string name, int offset) && kernel.Symbols?.Find("consoles") == offset ? "consoles"
            : kernel.SymbolAt(row.Channel)?.Name;
        return symbol switch
        {
            null => row.Channel == 0 ? "a wake-up" : "data in a pipe",
            "consoles" => "a key",
            "locktab" => "the disk",
            _ => symbol.Contains("disk") ? "the disk" : symbol,
        };
    }

    private OsMemory ReadMemory(ProgramImage? kernel)
    {
        List<OsMemoryBlock> blocks = new List<OsMemoryBlock>();
        int total = UserHigh - UserLow + 1;
        int free = AddBlocks(blocks, AddressOf(kernel, "user_heap"), UserLow, UserHigh);
        // Kernels before 2026-12-26 knew no upper RAM, and a small machine has none: the list is empty then.
        int before = blocks.Count;
        free += AddBlocks(blocks, AddressOf(kernel, "upper_heap"), UpperLow, UpperHigh);
        total += blocks.Count > before ? UpperHigh - UpperLow + 1 : 0;
        return new OsMemory(total, free, blocks.ToArray());
    }

    /// <summary>Follows the labels of one arena and returns how much of it is free.</summary>
    private int AddBlocks(List<OsMemoryBlock> blocks, int? arena, int low, int high)
    {
        int free = 0;
        int next = arena is int heap ? Word(heap) : 0;
        int most = blocks.Count + MaxBlocks;
        while (next >= low && next <= high && blocks.Count < most)
        {
            int size = Word(next);
            int owner = Word(next + 2);
            blocks.Add(new OsMemoryBlock(next, size, owner == 0 ? null : owner));
            free += owner == 0 ? Math.Max(0, size - BlockHeader) : 0;
            int following = Word(next + 4);
            if (following <= next)
            {
                break;
            }
            next = following;
        }
        return free;
    }

    private OsConsole[] ReadConsoles(List<Row> rows)
    {
        OsConsole[] consoles = new OsConsole[ConsoleCount];
        for (int i = 0; i < ConsoleCount; i++)
        {
            // The foreground program is the end of the chain shell, program, child of the program.
            Row[] here = rows.Where((Row r) => r.Console == i && !r.IsThread && r.Base != 0 && !r.Background && r.State != StateEnded).ToArray();
            Row? front = null;
            foreach (Row candidate in here)
            {
                if (!here.Any((Row child) => child.Parent == candidate.Pid && child.Pid != candidate.Pid))
                {
                    front = candidate;
                }
            }
            bool visible = computer.Video.Mode == 0 && computer.Video.Start == HeadlessSession.TextPages + (HeadlessSession.TextPageSize * i);
            consoles[i] = new OsConsole(i, front?.Pid, visible);
        }
        return consoles;
    }

    private static string StateName(int state)
    {
        return state switch
        {
            StateReady => "ready",
            StateRunning => "running",
            StateSleeping => "sleeping",
            StateWaiting => "waiting",
            _ => "ended",
        };
    }

    private static int? AddressOf(ProgramImage? kernel, string symbol)
    {
        return kernel?.Symbols?.Find(symbol) is int offset ? kernel.Base + offset : null;
    }

    private int Word(int address)
    {
        return computer.Memory.ReadWord(address);
    }
}
