using Microsoft.AspNetCore.Http.Features;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Web;

/// <summary>Saved moments of the whole machine, and measurements on copies of it.</summary>
public static class SnapshotApi
{
    private const int MaxName = 200;
    private const int MaxCommand = 200;
    private const int MaxRuns = 12;

    /// <summary>The note of moments that were saved because another one was loaded.</summary>
    private const string AutomaticNote = "automatic";

    /// <summary>A second and a third load must not take away the way back from the first.</summary>
    private const int MaxAutomatic = 3;

    public static void Map(WebApplication app, Services services)
    {
        MachineHost host = services.Host;
        AppDatabase database = services.Database;
        app.MapGet("/api/snapshots", () =>
            Answer.Json(database.ListSnapshots().Select(Describe).ToArray(), WireJson.Default.SnapshotDtoArray));
        app.MapPost("/api/snapshots", async (HttpContext context) =>
        {
            SnapshotRequest request = await Answer.Read(context, WireInput.Default.SnapshotRequest);
            BufferedDisk disk = Disk(services);
            string name = string.IsNullOrWhiteSpace(request.Name) ? "Snapshot" : request.Name;
            long id = await Save(services, disk, name, "");
            return Answer.Json(Describe(database.GetSnapshot(id)!), WireJson.Default.SnapshotDto);
        });
        app.MapPut("/api/snapshots/{id:long}", async (HttpContext context, long id) =>
        {
            SnapshotRequest request = await Answer.Read(context, WireInput.Default.SnapshotRequest);
            string name = Short(request.Name);
            // A name of its own makes an automatic one the user's, so the next automatic one does not replace it.
            return database.UpdateSnapshot(id, name, "")
                ? Answer.Json(Describe(database.GetSnapshot(id)!), WireJson.Default.SnapshotDto)
                : throw ApiException.NotFound("This snapshot does not exist any more.");
        });
        // Two loads at the same time would each remove what the other has just kept.
        SemaphoreSlim oneLoad = new SemaphoreSlim(1);
        app.MapPost("/api/snapshots/{id:long}/load", async (HttpContext context, long id) =>
        {
            bool hasBody = context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? false;
            LoadRequest request = hasBody ? await Answer.Read(context, WireInput.Default.LoadRequest) : new LoadRequest(null, null);
            string? keep = request.Keep is null ? null : Short(request.Keep);
            BufferedDisk disk = Disk(services);
            long? kept = null;
            await oneLoad.WaitAsync(context.RequestAborted);
            try
            {
                byte[] data = database.GetSnapshotData(id) ?? throw ApiException.NotFound("This snapshot does not exist any more.");
                MachineSnapshot snapshot = await Task.Run(() => MachineSnapshot.Unpack(data));
                if (keep is not null)
                {
                    // Safely stored before anything changes, because this is the only way back.
                    kept = await Save(services, disk, keep, AutomaticNote);
                }
                SystemSetup.BuildAgainUnless(services.Options.DataFolder, snapshot.Notes.System);
                await host.Ask(() =>
                {
                    host.RestoreSnapshot(snapshot, disk, request.Run);
                    return true;
                });
                if (kept is null)
                {
                    return Results.NoContent();
                }
                // Only now, because the one that was loaded may be an older automatic one.
                database.KeepNewestSnapshots(AutomaticNote, MaxAutomatic);
                return Answer.Json(Describe(database.GetSnapshot(kept.Value)!), WireJson.Default.SnapshotDto);
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException)
            {
                if (kept is not null)
                {
                    database.DeleteSnapshot(kept.Value);
                }
                throw ApiException.Conflict(e.Message);
            }
            finally
            {
                oneLoad.Release();
            }
        });
        app.MapDelete("/api/snapshots/{id:long}", (long id) =>
            database.DeleteSnapshot(id) ? Results.NoContent() : throw ApiException.NotFound("This snapshot does not exist any more."));

        SemaphoreSlim oneAtATime = new SemaphoreSlim(1);
        app.MapPost("/api/bench", async (HttpContext context) =>
        {
            BenchRequest request = await Answer.Read(context, WireInput.Default.BenchRequest);
            string command = (request.Program ?? "").Trim();
            Features[] runs = request.Features ?? [];
            if (command.Length is 0 or > MaxCommand || command.Any(char.IsControl) || runs.Length is 0 or > MaxRuns || runs.Contains(null))
            {
                throw ApiException.Bad($"A measurement needs a program and 1 to {MaxRuns} settings.");
            }
            BufferedDisk disk = Disk(services);
            short[] rom = await host.Ask(() => (short[])host.Computer.Memory.Rom.Clone());
            using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, app.Lifetime.ApplicationStopping);
            CancellationToken stop = either.Token;
            await oneAtATime.WaitAsync(stop);
            try
            {
                short[] content = disk.Copy();
                BenchResult[] results = new BenchResult[runs.Length];
                // Leave processors for the machine on the screen and for the browser.
                ParallelOptions limits = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 3, 1, 4), CancellationToken = stop };
                await Task.Run(() => Parallel.For(0, runs.Length, limits, (int i) => results[i] = Bench.Run(rom, content, command, runs[i], stop)), stop);
                return Answer.Json(results, WireJson.Default.BenchResultArray);
            }
            catch (AggregateException e) when (e.InnerException is InvalidOperationException reason)
            {
                throw ApiException.Conflict(reason.Message);
            }
            finally
            {
                oneAtATime.Release();
            }
        });
    }

    private static async Task<long> Save(Services services, BufferedDisk disk, string name, string note)
    {
        (MachineSnapshot taken, string screen) = await Refusable(services.Host.Ask(() => services.Host.TakeSnapshot(disk)));
        MachineSnapshot snapshot = taken with { Notes = taken.Notes with { System = SystemSetup.StampOf(services.Options.DataFolder) } };
        return await Task.Run(() => services.Database.AddSnapshot(Short(name), note, snapshot.Pack(), null, screen));
    }

    private static string Short(string? name)
    {
        string trimmed = (name ?? "").Trim();
        return trimmed.Length > 0 ? trimmed[..Math.Min(trimmed.Length, MaxName)] : throw ApiException.Bad("A snapshot needs a name.");
    }

    private static BufferedDisk Disk(Services services)
    {
        return services.Drive.Disk ?? throw ApiException.Conflict("The system is still being prepared.");
    }

    private static async Task<T> Refusable<T>(Task<T> work)
    {
        try
        {
            return await work;
        }
        catch (InvalidOperationException e)
        {
            throw ApiException.Conflict(e.Message);
        }
    }

    private static SnapshotDto Describe(SnapshotInfo info)
    {
        return new SnapshotDto(info.Id, info.Name, info.Created.ToString("O"), info.Size, info.PreviewText ?? "", info.Note == AutomaticNote);
    }
}
