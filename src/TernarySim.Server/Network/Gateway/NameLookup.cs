namespace TernarySim.Server.Network.Gateway;

internal enum NameResult
{
    Found,
    Refused,
    NotFound,
    Failed,
}

/// <summary>The way from a name to addresses that may be used: asks the policy, then the host, then the policy about what the host has found.</summary>
internal sealed class NameLookup(IHostNetwork host, GatewayPolicy policy, GatewayLog log)
{
    /// <returns>With <see cref="NameResult.Found"/> at least one address; otherwise a sentence for the machine that says why there is none.</returns>
    public async Task<(NameResult Result, IReadOnlyList<uint> Addresses, string? Reason)> Find(int station, string name, CancellationToken stop)
    {
        if (policy.MayAsk(name) is string refusal)
        {
            return Refused(refusal);
        }
        string clean = HostName.TryClean(name, out string plain) ? plain : name;
        IReadOnlyList<uint> found;
        try
        {
            found = await host.Resolve(clean, stop);
        }
        catch (IOException e)
        {
            log.Again(station, "dns", clean, 0, 0);
            return (NameResult.Failed, [], e.Message);
        }
        if (found.Count == 0)
        {
            log.Again(station, "dns", clean, 0, 0);
            return (NameResult.NotFound, [], "There is no such name.");
        }
        IReadOnlyList<uint> usable = policy.Accept(clean, found);
        if (usable.Count == 0)
        {
            // Only the log says where: what the network at home looks like is no business of a program in the machine.
            Refused($"It leads to {Ip4.Text(found[0])}, which is not public and needs an entry of its own.");
            return (NameResult.Refused, [], "The name leads to an address that is not public.");
        }
        log.Again(station, "dns", clean, usable[0], 0);
        return (NameResult.Found, usable, null);

        (NameResult, IReadOnlyList<uint>, string?) Refused(string reason)
        {
            log.Refused(station, "dns", name, 0, 0, reason);
            return (NameResult.Refused, [], reason);
        }
    }
}
