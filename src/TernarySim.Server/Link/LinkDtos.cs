using System.Text.Json.Serialization;

namespace TernarySim.Server.Link;

/// <summary>What the user wants in the serial socket.</summary>
/// <param name="Kind">"none", "loopback" or "cable".</param>
/// <param name="Port">For a cable: the port of the other TernarySim on this computer.</param>
public sealed record LinkChoice(string Kind, int? Port = null)
{
    public const string None = "none";
    public const string Loopback = "loopback";
    public const string Cable = "cable";
}

/// <summary>What is in the serial socket now.</summary>
/// <param name="Kind">The choice of the user here.</param>
/// <param name="Port">The port the user chose.</param>
/// <param name="State">"none", "loopback", "connecting" or "connected". The cable may have been plugged in on the other side.</param>
/// <param name="Partner">The port at the other end, when connected.</param>
/// <param name="OwnPort">What to enter on the other side to reach this one.</param>
/// <param name="Sent">Characters that left the machine since the server started.</param>
/// <param name="Received">Characters that reached the machine.</param>
/// <param name="Errors">Characters lost or damaged on the way.</param>
/// <param name="Note">A sentence about why there is no connection, or null.</param>
public sealed record LinkStatus(
    string Kind, int? Port, string State, int? Partner, int OwnPort, long Sent, long Received, long Errors, string? Note);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(LinkChoice))]
[JsonSerializable(typeof(LinkStatus))]
internal sealed partial class LinkJson : JsonSerializerContext
{
}
