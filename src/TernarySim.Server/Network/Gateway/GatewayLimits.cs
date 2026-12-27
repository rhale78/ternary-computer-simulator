namespace TernarySim.Server.Network.Gateway;

/// <summary>What programs in the machine can use up at most, all machines on the switch together. From docs/spec/13-internet.md; the panel shows them.</summary>
internal static class GatewayLimits
{
    public const int Connections = 32;

    /// <summary>Of these for one station, so that one machine cannot take the way out from all others.</summary>
    public const int ConnectionsOfOne = 16;

    /// <summary>Pairs of ports that exchange UDP.</summary>
    public const int Flows = 32;

    /// <summary>Of these for one station.</summary>
    public const int FlowsOfOne = 16;

    /// <summary>Connections and UDP flows that may begin in a second, and at once after a pause.</summary>
    public const int NewPerSecond = 8;
    public const int NewBurst = 16;
    public const int PingsPerSecond = 10;

    /// <summary>Questions for names in a second. They leave the computer too, as questions of the host to its name server.</summary>
    public const int NamesPerSecond = 20;

    /// <summary>In each direction.</summary>
    public const int BytesPerSecond = 512 * 1024;

    /// <summary>Bytes that wait for a slow receiver, for each connection and direction.</summary>
    public const int Waiting = 64 * 1024;

    public static readonly TimeSpan Silence = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan UdpSilence = TimeSpan.FromSeconds(60);
}
