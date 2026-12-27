namespace TernarySim.Server.Network.Gateway;

/// <summary>The addresses that do not belong to a computer in the public Internet (RFC 6890 and the registry of IANA for special addresses).</summary>
internal static class AddressRanges
{
    private static readonly Range[] Special =
    [
        new Range(0x00000000, 8, "an address of nobody"),
        new Range(0x0A000000, 8, "a private address"),
        new Range(0x64400000, 10, "an address inside the network of a provider"),
        new Range(0x7F000000, 8, "this computer itself"),
        new Range(0xA9FE0000, 16, "a link-local address"),
        new Range(0xAC100000, 12, "a private address"),
        new Range(0xC0000000, 24, "a reserved address"),
        new Range(0xC0000200, 24, "a reserved address"),
        new Range(0xC0586300, 24, "a reserved address"),
        new Range(0xC0A80000, 16, "a private address"),
        new Range(0xC6120000, 15, "a reserved address"),
        new Range(0xC6336400, 24, "a reserved address"),
        new Range(0xCB007100, 24, "a reserved address"),
        new Range(0xE0000000, 4, "an address of a group of computers"),
        new Range(0xF0000000, 4, "a reserved address"),
    ];

    /// <returns>What the address is instead of a public one, or null for a public one.</returns>
    public static string? KindOf(uint address)
    {
        foreach (Range range in Special)
        {
            if (address >> (32 - range.Bits) == range.First >> (32 - range.Bits))
            {
                return range.Kind;
            }
        }
        return null;
    }

    public static bool IsLoopback(uint address)
    {
        return address >> 24 == 127;
    }

    /// <summary>Not even an entry in the list opens these: they are nobody, everybody, or a machine that is reached without the gateway.</summary>
    public static bool IsNoTarget(uint address)
    {
        return address is 0 or 0xFFFFFFFF || Ip4.IsSimulated(address);
    }

    private readonly record struct Range(uint First, int Bits, string Kind);
}
