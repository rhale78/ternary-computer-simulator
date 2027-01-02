using TernarySim.Core;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Debug;

/// <summary>Texts in the memory of the machine, for the page.</summary>
internal static class StringQuery
{
    private const int MaxStrings = 500;
    private const int MaxText = 300;

    public static async Task<StringsDto> Run(Machine.MachineHost host, int from, int count, Packing? packing, int least)
    {
        // The machine only waits for the copy.
        (short[] memory, HashSet<int> labels) = await host.Inspect((DebugInfo debug) =>
        {
            short[] copy = new short[count];
            host.Computer.Memory.ReadBlock(T3.Wrap18(from), copy);
            return (copy, debug.Labels());
        });
        List<FoundString> found = await Task.Run(() => StringFinder.Find(memory, from, packing, least, labels.Contains));
        FoundString[] first = found.Take(MaxStrings).ToArray();
        string?[] names = await host.Inspect((DebugInfo debug) => first.Select((FoundString f) => debug.At(f.Address) is null ? null : debug.NameWithOffset(f.Address)).ToArray());
        StringDto[] strings = first.Select((FoundString f, int i) => new StringDto(
            f.Address, f.Length, f.Packing is Packing named ? PackedText.Names[(int)named] : "self", Clip(f.Text), names[i])).ToArray();
        return new StringsDto(strings, found.Count, count);
    }

    private static string Clip(string text)
    {
        return text.Length <= MaxText ? text : text[..(char.IsHighSurrogate(text[MaxText - 1]) ? MaxText - 1 : MaxText)];
    }
}
