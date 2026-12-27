using TernarySim.Server.Web;

namespace TernarySim.Server.Network;

public static class NetworkApi
{
    public static void Map(WebApplication app, VirtualNetwork network)
    {
        app.MapGet("/api/network", async () => Answer.Json(await network.Describe(), NetworkJson.Default.NetworkStatus));
        app.MapPut("/api/network", async (HttpContext context) =>
        {
            network.Choose(await Answer.Read(context, NetworkJson.Default.NetworkChoice));
            return Answer.Json(await network.Describe(), NetworkJson.Default.NetworkStatus);
        });
        app.Map(NetworkHandshake.Path, network.Accept);
    }
}
