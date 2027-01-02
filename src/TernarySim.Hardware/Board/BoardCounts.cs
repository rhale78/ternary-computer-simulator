using System.Globalization;
using TernarySim.Circuits;
using TernarySim.Circuits.Transistors;
using TernarySim.Hardware.Cpu;

namespace TernarySim.Hardware.Chips;

/// <summary>What a part of the board is made of. The cells of the flip-flops are not among the gates, and the drivers are.</summary>
public readonly record struct PartCount(int Gates, int Flops, int Macros, int Others, int Transistors)
{
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Gates:N0} / {Flops:N0} / {Transistors:N0}");
    }

    public static PartCount Of(InstanceNode node)
    {
        TransistorTotals totals = TransistorTotals.Under(node);
        int flops = 0;
        int macros = 0;
        int leaves = 0;
        Stack<InstanceNode> open = new([node]);
        while (open.TryPop(out InstanceNode? next))
        {
            foreach (InstanceNode child in next.Children)
            {
                open.Push(child);
            }
            if (next.Children.Count == 0)
            {
                leaves++;
                flops += next.Cell is FlopDef ? 1 : 0;
                macros += next.Cell is MacroDef ? 1 : 0;
            }
        }
        int cells = totals.Cells.Sum((CellTransistors cell) => cell.Instances);
        return new PartCount(cells - flops, flops, macros, leaves - cells, totals.Devices);
    }
}

/// <summary>One of the boards, counted.</summary>
public sealed record BoardCount(Design Design, PartCount Size, TimingReport Timing)
{
    public static BoardCount Of(CpuOptions options)
    {
        Design design = Board.Elaborate(options);
        return new BoardCount(design, PartCount.Of(design.Root), TimingAnalysis.Run(design));
    }
}

/// <summary>
/// The numbers of the circuits that the texts mention, each with a name: <c>board.gates</c>, <c>fast.ns</c>, <c>u27.transistors</c>, <c>u1/core/guard.flops</c>.
/// <c>u27.bare</c> are its gates without the drivers of the bus.
/// docs/numbers.json keeps them, and tools/numbers.mjs writes them into the texts.
/// </summary>
public static class NumbersForTexts
{
    /// <summary>The boards as they are called in the names.</summary>
    private static readonly (string Name, CpuOptions Options)[] Boards =
    [
        ("board", new CpuOptions()), ("fast", new CpuOptions(FastAdder: true)),
        ("all", new CpuOptions(EveryGate: true)), ("fastall", new CpuOptions(FastAdder: true, EveryGate: true)),
        ("small", new CpuOptions(LargeCache: false)), ("fastsmall", new CpuOptions(FastAdder: true, LargeCache: false)),
        ("guard", new CpuOptions(LargeGuard: true)), ("fastguard", new CpuOptions(FastAdder: true, LargeGuard: true)),
    ];

    public static SortedDictionary<string, string> Count()
    {
        SortedDictionary<string, string> numbers = new(StringComparer.Ordinal);
        BoardCount[] counted = [.. Boards.AsParallel().AsOrdered().Select(board => BoardCount.Of(board.Options))];
        foreach (((string name, CpuOptions _), BoardCount board) in Boards.Zip(counted))
        {
            numbers[name + ".gates"] = Text(board.Design.GateCount);
            numbers[name + ".drivers"] = Text(board.Size.Gates);
            numbers[name + ".flops"] = Text(board.Size.Flops);
            numbers[name + ".transistors"] = Text(board.Size.Transistors);
            numbers[name + ".depth"] = Text(board.Design.Depth);
            numbers[name + ".nets"] = Text(board.Design.NetCount);
            numbers[name + ".ns"] = board.Timing.MinimumPeriodNs.ToString("F1", CultureInfo.InvariantCulture);
            numbers[name + ".mhz"] = (board.Timing.MaximumFrequencyHz / 1e6).ToString("F2", CultureInfo.InvariantCulture);
        }
        // The book counts the gates of a chip without the drivers of the bus.
        foreach ((string ending, BoardCount board) in new[] { (".bare", counted[0]), (".fast.bare", counted[1]) })
        {
            foreach (IGrouping<string, InstanceNode> chip in board.Design.Gates.GroupBy((InstanceNode gate) => gate.Path.Split('/')[0]).Where(chip => ending == ".bare" || chip.Key == "u1"))
            {
                numbers[chip.Key + ending] = Text(chip.Count());
            }
        }
        foreach ((InstanceNode part, InstanceNode fast) in PartsOf(counted[0].Design).Zip(PartsOf(counted[1].Design)))
        {
            PartCount size = PartCount.Of(part);
            PartCount other = PartCount.Of(fast);
            if (size.Transistors == 0)
            {
                continue;
            }
            Put(part.Path, size);
            if (other != size)
            {
                Put(part.Path + ".fast", other);
            }
        }
        // The cells of the large page guard are not among the transistors of the board, as those of the caches are not.
        BoardCount large = counted[Array.FindIndex(Boards, board => board.Name == "guard")];
        int cells = 3 * GuardSram.Rows * PageGuard.Sram.Ports.Where(port => port.Direction == PortDirection.Out).Sum(port => port.Width);
        int inCells = cells * TransistorLibrary.For(MemoryCell.Def).Devices.Count;
        Put("largeguard", PartCount.Of(large.Design.Find("u1/core/guard")));
        numbers["largeguard.cells"] = Text(cells);
        numbers["largeguard.incells"] = Text(inCells);
        numbers["guard.all"] = Text(large.Size.Transistors + inCells);
        return numbers;

        void Put(string name, PartCount size)
        {
            numbers[name + ".gates"] = Text(size.Gates);
            numbers[name + ".flops"] = Text(size.Flops);
            numbers[name + ".transistors"] = Text(size.Transistors);
        }
    }

    /// <summary>The chips, and what the largest of them are made of.</summary>
    public static IReadOnlyList<InstanceNode> PartsOf(Design design)
    {
        return
        [
            .. design.Root.Children, .. design.Find("u1").Children, .. design.Find("u1/core").Children, .. design.Find("u1/core/execute").Children,
            .. design.Find("u12").Children, .. design.Find("u14").Children, .. design.Find("u14/sound").Children,
        ];
    }

    private static string Text(int number)
    {
        return number.ToString("N0", CultureInfo.InvariantCulture);
    }
}
