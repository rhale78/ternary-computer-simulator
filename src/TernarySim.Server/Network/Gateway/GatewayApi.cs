using System.Text.Json.Serialization;
using TernarySim.Server.Web;

namespace TernarySim.Server.Network.Gateway;

/// <summary>
/// The addresses under /api/gateway. Who may use them is decided in <see cref="RequestGuard"/>: the page of this computer. Computers that only
/// watch get neither the settings nor the log, because <see cref="Watching"/> does not name these addresses.
/// </summary>
internal static class GatewayApi
{
    public static void Map(WebApplication app, GatewayControl gateway)
    {
        app.MapGet("/api/gateway", () => Answer.Json(gateway.Describe(), GatewayJson.Default.GatewayStatus));
        app.MapPut("/api/gateway", async (HttpContext context) =>
        {
            gateway.Choose(await Answer.Read(context, GatewayJson.Default.GatewayRules));
            return Answer.Json(gateway.Describe(), GatewayJson.Default.GatewayStatus);
        });
        app.MapGet("/api/gateway/log", () => Answer.Json(gateway.ReadLog(), GatewayJson.Default.IReadOnlyListGatewayLogEntry));
    }
}

/// <summary>What the page shows of the gateway.</summary>
/// <param name="Works">It is on and has an effect. At a plug it has none: there the gateway of the switch counts.</param>
/// <param name="Locked">Started with --no-internet: it cannot be switched on.</param>
/// <param name="Connections">TCP connections that are open now.</param>
/// <param name="Flows">Pairs of ports that exchange UDP now.</param>
internal sealed record GatewayStatus(
    bool On, bool AnyPublic, IReadOnlyList<GatewayEntry> Entries, bool Works, bool Locked, int Connections, int Flows, GatewayBounds Limits);

/// <summary>The numbers of <see cref="GatewayLimits"/> for the page.</summary>
internal sealed record GatewayBounds(int Connections, int Flows, int NewPerSecond, int NewBurst, int PingsPerSecond, int BytesPerSecond, int SilenceSeconds);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(GatewayRules))]
[JsonSerializable(typeof(GatewayStatus))]
[JsonSerializable(typeof(IReadOnlyList<GatewayLogEntry>))]
internal sealed partial class GatewayJson : JsonSerializerContext
{
}
