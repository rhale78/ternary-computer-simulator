namespace TernarySim.Server.Network.Gateway;

/// <summary>What the user allows programs in the machine to reach.</summary>
/// <param name="On">The gateway works at all.</param>
/// <param name="AnyPublic">Every public address may be reached, not only those in the list.</param>
public sealed record GatewayRules(bool On, bool AnyPublic, IReadOnlyList<GatewayEntry> Entries)
{
    /// <summary>After the installation: off, and nothing listed.</summary>
    public static GatewayRules Default { get; } = new GatewayRules(false, false, []);
}

/// <summary>One line of the list.</summary>
/// <param name="Host">A host name (example.org), all names below one (*.example.org), or an address (93.184.216.34).</param>
/// <param name="Ports">Null for all ports except those for sending mail.</param>
public sealed record GatewayEntry(string Host, IReadOnlyList<int>? Ports);
