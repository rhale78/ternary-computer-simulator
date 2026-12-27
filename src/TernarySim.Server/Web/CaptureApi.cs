using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

/// <summary>The logic analyser: how chosen wires change over some clock cycles of the running program.</summary>
public static class CaptureApi
{
    public static void Map(WebApplication app, Machine.MachineHost host)
    {
        CaptureService captures = new CaptureService(host);
        app.Lifetime.ApplicationStopped.Register(captures.Dispose);
        app.MapPost("/api/capture", async (HttpContext context) =>
        {
            CaptureRequest request = await Answer.Read(context, WireInput.Default.CaptureRequest);
            // The JSON reader leaves out what is missing without a word.
            if (request.Signals.Any((CaptureSignal? s) => s?.Path is null || s.Port is null))
            {
                throw ApiException.Bad("The list of signals has an empty entry: every signal needs a path and a port.");
            }
            CaptureOutcome outcome = await captures.Capture(request, context.RequestAborted);
            return outcome.Capture is CaptureDto capture
                ? Answer.Json(capture, WireJson.Default.CaptureDto)
                : Answer.Json(new CaptureMissedDto(outcome.Missed!), WireJson.Default.CaptureMissedDto);
        });
    }
}
