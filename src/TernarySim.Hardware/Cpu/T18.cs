using System.Collections.Concurrent;
using TernarySim.Circuits;
using TernarySim.Core;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Datapath;

namespace TernarySim.Hardware;

/// <param name="FastAdder">Carry-select adders instead of ripple adders: more gates, shorter paths.</param>
/// <param name="LargeCache">Caches of 729 entries for each bank, which keep the upper RAM too. They are the standard since 2027-01-01; false: 243 entries, for the RAM only.</param>
/// <param name="EveryGate">Not the processor but the board around it: video controller and memory chips made of gates, with only the cell arrays left as parts.</param>
/// <param name="LargeGuard">A page guard with 81 entries in memory cells instead of 27 in flip-flops (wish of the owner, 2027-01-02).</param>
public sealed record CpuOptions(bool FastAdder = false, bool LargeCache = true, bool EveryGate = false, bool LargeGuard = false)
{
    /// <summary>What modules of the processor that contain such a part have behind their name.</summary>
    internal string Suffix => (FastAdder ? "Fast" : "") + (LargeCache ? "" : "Small") + (LargeGuard ? "Guard" : "");
}

/// <summary>The T18 processor as a chip.</summary>
public static class T18
{
    private static readonly ConcurrentDictionary<CpuOptions, ModuleDef> Modules = new();

    /// <summary>
    /// Architectural name -> register path inside the CPU, for <see cref="CircuitSimulator.ReadRegister"/> and WriteRegister.
    /// FLAGS holds S, C, I and the mode together; HALTED is + while the processor sleeps in HLT and - otherwise.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Registers { get; } = CreateMap();

    /// <summary>
    /// The chip. Inputs READY, IRQ, VEC(4), HOLD, STOP, CFLUSH, CDROP, CFG(5), CLK, RST; shared bus D(27);
    /// outputs A(18), RW, SIZE, SPACE, HLDA, STOPPED, LENT, HALTED, RETIRE, CODE.
    /// </summary>
    public static ModuleDef Build(CpuOptions options)
    {
        return Modules.GetOrAdd(options with { EveryGate = false }, Create);
    }

    /// <summary>The behaviour of the cache memories, or null for a part that does not belong to the CPU.</summary>
    public static IMacroBehavior? CreateMacro(InstanceNode node)
    {
        return node.Cell == Cache.Sram(false) ? new CacheSram(Cache.Entries(false)) : node.Cell == Cache.Sram(true) ? new CacheSram(Cache.Entries(true))
            : node.Cell == Cache.TagCopy(false) ? new CacheTagCopy(Cache.Entries(false)) : node.Cell == Cache.TagCopy(true) ? new CacheTagCopy(Cache.Entries(true))
            : node.Cell == PageGuard.Sram ? new GuardSram() : null;
    }

    /// <summary>
    /// Copies a complete architectural state into the gates. The pipeline must be empty: hold STOP at + until STOPPED is +.
    /// If memory was changed by anyone else in the meantime, give CFLUSH a cycle at + as well.
    /// </summary>
    /// <param name="simulator">The circuit.</param>
    /// <param name="cpuPath">Where the processor is in it.</param>
    /// <param name="state">What to copy.</param>
    /// <param name="guard">The three groups of the large page guard, in a processor that has it.</param>
    public static void Load(ICircuitSimulator simulator, string cpuPath, CpuState state, GuardSram[]? guard = null)
    {
        string prefix = cpuPath.Length == 0 ? "" : cpuPath + "/";
        void Put(string name, int value)
        {
            simulator.WriteRegister(prefix + Registers[name], value);
        }
        for (int i = 0; i < 9; i++)
        {
            Put(RegisterFile.RegisterNames[i].ToUpperInvariant(), state.Registers[i]);
        }
        for (int i = 0; i < CpuState.MostGuardEntries && guard is not null; i++)
        {
            guard[i / GuardSram.Rows][i % GuardSram.Rows] = (PageGuard.ToLargeStored(state.Guard[i]), state.Frames[i]);
        }
        for (int i = 0; i < CpuState.GuardEntries && guard is null; i++)
        {
            simulator.WriteRegister(prefix + GuardPath(i), PageGuard.ToStored(state.Guard[i]));
            simulator.WriteRegister(prefix + GuardPrefix + PageGuard.FrameOf(i), state.Frames[i]);
        }
        simulator.WriteRegister(prefix + GuardNextPath, state.GuardNext);
        simulator.WriteRegister(prefix + GuardPrefix + PageGuard.FramePath, state.Frame);
        Put("PC", state.Pc);
        simulator.WriteRegister(prefix + "core/translation/" + Translation.OtherPath, T3.Shr(state.Pc, 6));
        Put("FLAGS", state.Flags);
        Put("EPC", state.Epc);
        Put("EFL", state.Efl);
        Put("IVEC", state.Ivec);
        Put("CFG", state.Cfg);
        Put("CAUSE", state.Cause);
        Put("SCR0", state.Scratch0);
        Put("SCR1", state.Scratch1);
        Put("CYC", T3.Wrap18(state.Cycles));
        Put("HALTED", state.Halted ? 1 : -1);
        simulator.Settle();
    }

    /// <summary>
    /// Copies the architectural state out of the gates. The pipeline must be empty. Cycles and Instructions are left alone,
    /// because the chip only knows the low word of the first and nothing of the second.
    /// </summary>
    /// <param name="simulator">The circuit.</param>
    /// <param name="cpuPath">Where the processor is in it.</param>
    /// <param name="state">Where to copy it.</param>
    /// <param name="guard">The three groups of the large page guard, in a processor that has it.</param>
    public static void Store(ICircuitSimulator simulator, string cpuPath, CpuState state, GuardSram[]? guard = null)
    {
        string prefix = cpuPath.Length == 0 ? "" : cpuPath + "/";
        int Take(string name)
        {
            return simulator.ReadRegister(prefix + Registers[name]);
        }
        for (int i = 0; i < 9; i++)
        {
            state.Registers[i] = Take(RegisterFile.RegisterNames[i].ToUpperInvariant());
        }
        state.BuildGuard(guard is not null);
        for (int i = 0; i < CpuState.MostGuardEntries && guard is not null; i++)
        {
            (int entry, int frame) = guard[i / GuardSram.Rows][i % GuardSram.Rows];
            (state.Guard[i], state.Frames[i]) = (PageGuard.FromLargeStored(entry, i % GuardSram.Rows), frame);
        }
        for (int i = 0; i < CpuState.GuardEntries && guard is null; i++)
        {
            state.Guard[i] = PageGuard.FromStored(simulator.ReadRegister(prefix + GuardPath(i)), i);
            state.Frames[i] = simulator.ReadRegister(prefix + GuardPrefix + PageGuard.FrameOf(i));
        }
        state.GuardNext = simulator.ReadRegister(prefix + GuardNextPath);
        state.Frame = simulator.ReadRegister(prefix + GuardPrefix + PageGuard.FramePath);
        state.Pc = Take("PC");
        state.Flags = Take("FLAGS");
        state.Epc = Take("EPC");
        state.Efl = Take("EFL");
        state.Ivec = Take("IVEC");
        state.Cfg = Take("CFG");
        state.Cause = Take("CAUSE");
        state.Scratch0 = Take("SCR0");
        state.Scratch1 = Take("SCR1");
        state.Halted = Take("HALTED") > 0;
    }

    private const string GuardPrefix = "core/guard/";
    private const string GuardNextPath = GuardPrefix + PageGuard.NextPath;

    private static string GuardPath(int entry)
    {
        return "core/guard/" + PageGuard.PathOf(entry);
    }

    private static IReadOnlyDictionary<string, string> CreateMap()
    {
        Dictionary<string, string> map = new Dictionary<string, string>();
        foreach (string name in RegisterFile.RegisterNames)
        {
            map.Add(name.ToUpperInvariant(), "core/registers/" + name);
        }
        map.Add("PC", "core/fetch/pc");
        map.Add("FLAGS", "core/special/flags");
        map.Add("S", "core/special/flags/s");
        map.Add("CARRY", "core/special/flags/c");
        map.Add("I", "core/special/flags/i");
        map.Add("MODE", "core/special/flags/mode");
        map.Add("HALTED", "core/special/asleep");
        foreach (string name in new[] { "EPC", "EFL", "IVEC", "CFG", "CAUSE", "SCR0", "SCR1", "CYC" })
        {
            map.Add(name, "core/special/" + name.ToLowerInvariant());
        }
        return map;
    }

    private static ModuleDef Create(CpuOptions options)
    {
        ModuleBuilder b = new ModuleBuilder("T18" + options.Suffix)
        {
            PinDocs = PinTexts.Of("T18"),
            Title = "T18 processor",
            Summary = "A balanced-ternary processor with 18-trit words and a five-stage pipeline.",
            Doc = "Inside are four blocks: the core with its five stages, a cache for instructions, a cache for data, and the bus unit that shares the pins between them.\n\n"
                + "18 trits hold 387,420,489 different values, about as much as 28.5 bits. The control pins show why three levels are handy: one RW pin says read, idle or write, and one SIZE pin says tryte, word or three trytes.\n\n"
                + "While HLDA is + the pins A, RW, SIZE and D have let go of their wires, so that another chip can use memory. The program goes on meanwhile, until it needs something that the caches do not have. A listener reads along: what the other chip writes leaves the caches, everything else stays.\n\n"
                + "STOP is for the debug connector. STOPPED answers when the pipeline is empty and nothing moves any more.",
        };
        b.ShareClock();
        Sig ready = b.Input("READY", 1, NetRole.Control, true);
        Sig request = b.Input("IRQ", 1, NetRole.Control, true);
        Sig vector = b.Input("VEC", 4);
        Sig hold = b.Input("HOLD", 1, NetRole.Control, true);
        Sig stop = b.Input("STOP", 1, NetRole.Control, true);
        Sig flush = b.Input("CFLUSH", 1, NetRole.Control, true);
        Sig drop = b.Input("CDROP", 1, NetRole.Control, true);
        Sig switches = b.Input("CFG", 5, NetRole.Control);
        Sig data = b.InOut("D", 27);
        // 2026-12-31: outputs until now. The bus listener reads these wires while another chip drives them.
        Sig addressPins = b.InOut("A", 18, NetRole.Address);
        Sig sizePin = b.InOut("SIZE", 1, NetRole.Control);

        Sig instruction = b.Wire("instruction", 27);
        Sig instructionReady = b.Wire("instruction_ready", 1, NetRole.Control, true);
        Sig inFlight = b.Wire("fetch_in_flight", 1, NetRole.Control, true);
        Sig lent = b.Wire("bus_lent", 1, NetRole.Control, true);
        Sig load = b.Wire("load_data", 27);
        Sig dataReady = b.Wire("data_ready", 1, NetRole.Control, true);
        ModuleInstance core = b.Add(PipelineCore.Build(options.FastAdder, options.LargeGuard), "core",
            ("INSTR", instruction), ("INSTR_READY", instructionReady), ("IN_FLIGHT", inFlight), ("LOAD", load[0..18]), ("DATA_READY", dataReady),
            ("IRQ", request), ("VEC", vector), ("STOP", stop), ("LENT", lent), ("SWITCHES", switches));

        Sig clear = b.Or("clear_caches", core["CLEAR"], flush, b.Reset);
        Sig fetchDone = b.Wire("fetch_done", 1, NetRole.Control, true);
        Sig dataDone = b.Wire("data_done", 1, NetRole.Control, true);
        Sig busData = b.Wire("bus_data", 27);
        ModuleInstance listener = b.Add(BusListener.Build(options.LargeCache), "listener", ("DROP", drop), ("A", addressPins), ("SIZE", sizePin));
        (string Port, Sig Value)[] heard =
        [
            .. Enumerable.Range(0, 3).SelectMany((int i) => new[] { ("LOOK_INDEX" + i, listener["INDEX" + i]), ("LOOK_TAG" + i, listener["TAG" + i]), ("DROP" + i, listener["DROP" + i]) }),
        ];
        ModuleInstance icache = b.Add(Cache.Instructions(options.LargeCache), "icache",
        [
            ("ENABLE", core["ICACHE"]), ("READ", core["FETCH"]), ("ADDRESS", core["FETCH_ADDRESS"]), ("CLEAR", clear), ("BUS_DONE", fetchDone), ("BUS_DATA", busData), .. heard,
        ]);
        ModuleInstance dcache = b.Add(Cache.Data(options.LargeCache), "dcache",
        [
            ("ENABLE", core["DCACHE"]), ("ACCESS", core["ACCESS"]), ("MEMORY", core["MEMORY"]), ("SIZE", core["SIZE"]), ("STORE", core["STORE"]),
            ("ADDRESS", core["ADDRESS"]), ("CLEAR", clear), ("BUS_DONE", dataDone), ("BUS_DATA", busData), .. heard,
        ]);
        ModuleInstance bus = b.Add(BusUnit.Module.Value, "bus",
            ("FETCH", icache["BUS_READ"]), ("FETCH_ADDRESS", core["FETCH_ADDRESS"]),
            ("ACCESS", dcache["BUS_ACCESS"]), ("ALLOWED", core["ALLOWED"]), ("DATA_SIZE", core["SIZE"]), ("TRIPLE", dcache["MISS"]), ("MEMORY", core["MEMORY"]),
            ("DATA_ADDRESS", core["ADDRESS"]), ("STORE", core["STORE"]), ("READY", ready), ("HOLD", hold), ("STOP", stop), ("STOPPED", core["STOPPED"]), ("MEMORY_WAITS", core["MEMORY_WAITS"]), ("D", data),
            ("A", addressPins), ("SIZE", sizePin));
        b.Drive(instruction, icache["DATA"]);
        b.Drive(instructionReady, icache["READY"]);
        b.Drive(load, dcache["DATA"]);
        b.Drive(dataReady, dcache["READY"]);
        b.Drive(inFlight, bus["IN_FLIGHT"]);
        b.Drive(lent, bus["LENT"]);
        b.Drive(fetchDone, bus["FETCH_DONE"]);
        b.Drive(dataDone, bus["DATA_DONE"]);
        b.Drive(busData, bus["DATA"]);

        b.Output("RW", bus["RW"], NetRole.Control, triState: true);
        b.Output("SPACE", bus["SPACE"], NetRole.Control, true);
        b.Output("CODE", bus["CODE"], NetRole.Control, true);
        b.Output("HLDA", lent, NetRole.Control, true);
        b.Output("STOPPED", core["STOPPED"], NetRole.Control, true);
        b.Output("LENT", b.Or("not_mine", lent, core["STOPPED"]), NetRole.Control, true);
        b.Output("HALTED", core["HALTED"], NetRole.Control, true);
        b.Output("RETIRE", core["RETIRE"], NetRole.Control, true);
        return b.Build();
    }
}
