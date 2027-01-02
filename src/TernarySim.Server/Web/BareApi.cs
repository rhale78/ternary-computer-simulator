using System.Text;
using TernarySim.Core;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.SystemImage.Bare;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Server.Web;

/// <summary>Machine code without an operating system: load it, and go back to TernDOS.</summary>
public static class BareApi
{
    public static void Map(WebApplication app, Services services, FileStore files)
    {
        MachineHost host = services.Host;
        app.MapGet("/api/bare/samples", () => Answer.Json(BareWork.Samples(services.Options.OsFolder), WireJson.Default.BareSampleArray));
        app.MapPost("/api/bare", async (HttpContext context) =>
        {
            BareRequest request = await Answer.Read(context, WireInput.Default.BareRequest);
            if (services.Drive.Disk is null)
            {
                throw ApiException.Conflict("The system is still being prepared. Nothing was changed.");
            }
            return Answer.Json(await BareWork.Load(request, host, files, services.Sources, services.Options.OsFolder, context.RequestAborted), WireJson.Default.BareResult);
        });
        app.MapPost("/api/bare/leave", async () =>
        {
            await host.Ask(() =>
            {
                host.LeaveBare();
                return true;
            });
            return Results.NoContent();
        });
    }
}
