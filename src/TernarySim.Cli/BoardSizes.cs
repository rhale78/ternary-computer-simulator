using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using TernarySim.Circuits;
using TernarySim.Hardware;
using TernarySim.Hardware.Chips;
using TernarySim.Circuits.Transistors;

namespace TernarySim.Cli;

/// <summary>tern bench --sizes: counts what docs/hardware says about the boards, so that the texts can follow the circuits.</summary>
internal static class BoardSizes
{
    /// <summary>Writes what was counted into the file that tools/numbers.mjs reads. The other half of the file, what was measured, stays as it is.</summary>
    public static int Write(string file)
    {
        JsonObject all = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file))!.AsObject() : [];
        JsonObject counted = [];
        foreach ((string name, string number) in NumbersForTexts.Count())
        {
            counted[name] = number;
        }
        all["counted"] = counted;
        all["measured"] ??= new JsonObject();
        File.WriteAllText(file, all.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).ReplaceLineEndings("\n") + "\n");
        return counted.Count;
    }

    public static void Print(TextWriter output)
    {
        CpuOptions[] boards = [.. from every in new[] { false, true } from large in new[] { true, false } from fast in new[] { false, true } select new CpuOptions(fast, large, every),
            new CpuOptions(LargeGuard: true), new CpuOptions(true, LargeGuard: true)];
        BoardCount[] all = [.. boards.AsParallel().AsOrdered().Select(BoardCount.Of)];
        output.WriteLine($"{"board",-28}{"gates",8}{"+drivers",9}{"flops",7}{"macros",7}{"others",7}{"transistors",12}{"depth",6}{"nets",8}{"ns",8}{"MHz",7}{"arrival",9}{"setup",7}{"skew",6}  ends at");
        foreach (BoardCount board in all)
        {
            TimingReport timing = board.Timing;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{board.Design.Top.Name,-28}{board.Design.GateCount,8:N0}{board.Size.Gates,9:N0}{board.Size.Flops,7:N0}{board.Size.Macros,7}{board.Size.Others,7}{board.Size.Transistors,12:N0}{board.Design.Depth,6}{board.Design.NetCount,8:N0}{timing.MinimumPeriodNs,8:F1}{timing.MaximumFrequencyHz / 1e6,7:F2}{timing.CriticalPath[^1].ArrivalNs,9:F1}{timing.SetupNs,7:F1}{timing.LaunchNs - timing.CaptureNs,6:F1}  {timing.EndsAt}"));
        }
        output.WriteLine();
        output.WriteLine("The parts of the first board: gates with drivers / flip-flops / transistors (and of the same with fast adders, where it differs)");
        foreach ((InstanceNode slow, InstanceNode fast) in NumbersForTexts.PartsOf(all[0].Design).Zip(NumbersForTexts.PartsOf(all[1].Design)))
        {
            (PartCount size, PartCount other) = (PartCount.Of(slow), PartCount.Of(fast));
            if (size.Transistors > 0)
            {
                output.WriteLine($"  {slow.Path,-32}{size}{(size == other ? "" : $"   fast {other}")}");
            }
        }
        foreach (BoardCount board in all[..2])
        {
            output.WriteLine();
            output.WriteLine($"The longest path of {board.Design.Top.Name}");
            foreach (IGrouping<string, TimingStep> part in Together(board.Timing.CriticalPath))
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  to {part.Last().ArrivalNs,6:F1} ns  {part.Count(),3} cells  {part.Key[(part.Key.IndexOf(' ', StringComparison.Ordinal) + 1)..]}"));
            }
        }
    }

    /// <summary>Neighbours in the same part of a chip, two names deep.</summary>
    private static IEnumerable<IGrouping<string, TimingStep>> Together(IReadOnlyList<TimingStep> path)
    {
        int run = 0;
        string last = "";
        return path.Select((TimingStep step) =>
        {
            string place = string.Join('/', step.Node.Path.Split('/').Take(step.Node.Path.StartsWith("u1/core", StringComparison.Ordinal) ? 4 : 2));
            run += place == last ? 0 : 1;
            last = place;
            return ($"{run} {place}", step);
        }).GroupBy(((string Key, TimingStep Step) p) => p.Key, ((string Key, TimingStep Step) p) => p.Step).ToList();
    }
}
