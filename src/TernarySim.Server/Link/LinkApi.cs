using TernarySim.Server.Web;

namespace TernarySim.Server.Link;

public static class LinkApi
{
    public static void Map(WebApplication app, SerialLink link)
    {
        app.MapGet("/api/link", async () => Answer.Json(await link.Describe(), LinkJson.Default.LinkStatus));
        app.MapPut("/api/link", async (HttpContext context) =>
        {
            link.Choose(await Answer.Read(context, LinkJson.Default.LinkChoice));
            return Answer.Json(await link.Describe(), LinkJson.Default.LinkStatus);
        });
        app.Map(LinkHandshake.Path, link.Accept);
    }
}
