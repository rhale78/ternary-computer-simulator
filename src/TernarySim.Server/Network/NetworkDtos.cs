using System.Text.Json.Serialization;

namespace TernarySim.Server.Network;

/// <summary>What the user wants in the network socket.</summary>
/// <param name="Kind">"none", "switch" or "plug".</param>
/// <param name="Port">For a plug: the port of the TernarySim on this computer that is the switch.</param>
public sealed record NetworkChoice(string Kind, int? Port = null)
{
    public const string None = "none";
    public const string Switch = "switch";
    public const string Plug = "plug";
}

/// <summary>What is in the network socket now.</summary>
/// <param name="Kind">The choice of the user here.</param>
/// <param name="Port">The port the user chose.</param>
/// <param name="State">"none", "switch", "connecting" or "connected".</param>
/// <param name="Station">The station number of this machine, 0 while it is not on the network.</param>
/// <param name="OwnPort">What to enter on the others when this one is the switch.</param>
/// <param name="Others">Who has plugged in here. Only the switch knows.</param>
/// <param name="Sent">Frames that left the machine since the server started.</param>
/// <param name="Received">Frames that reached the machine.</param>
/// <param name="Errors">Frames that got lost on the way, because somebody took them too slowly.</param>
/// <param name="Note">A sentence about why there is no connection, or null.</param>
public sealed record NetworkStatus(
    string Kind, int? Port, string State, int Station, int OwnPort, IReadOnlyList<NetworkStation> Others, long Sent, long Received, long Errors, string? Note);

/// <param name="Port">Where its page can be found.</param>
public sealed record NetworkStation(int Station, int Port);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(NetworkChoice))]
[JsonSerializable(typeof(NetworkStatus))]
internal sealed partial class NetworkJson : JsonSerializerContext
{
}
