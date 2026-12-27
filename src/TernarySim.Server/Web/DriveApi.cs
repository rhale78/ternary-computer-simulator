using System.Globalization;
using Microsoft.AspNetCore.Http.Features;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Web;

/// <summary>Drive C as one file, to be kept somewhere else and to be brought back. The format is that of <c>tern disk</c>.</summary>
public static class DriveApi
{
    private const int SectorBytes = 2 * 729;

    /// <summary>So many replaced drives stay in the data folder.</summary>
    private const int MaxKept = 3;

    public static void Map(WebApplication app, Services services)
    {
        app.MapGet("/api/drive", () =>
        {
            byte[] image = MemoryDisk.ToBytes(Disk(services).Copy());
            return Results.File(image, "application/octet-stream", $"drive-c-{DateTime.Now:yyyy-MM-dd-HHmm}.tfs");
        });
        SemaphoreSlim oneAtATime = new SemaphoreSlim(1);
        app.MapPut("/api/drive", async (HttpContext context) =>
        {
            BufferedDisk disk = Disk(services);
            byte[] body = await Read(context, disk.SectorCount * SectorBytes);
            await oneAtATime.WaitAsync(context.RequestAborted);
            try
            {
                string folder = Path.Combine(services.Options.DataFolder, "backups");
                string kept = await Task.Run(() => Replace(services, disk, body, folder));
                return Answer.Json(new DriveRestored(kept), WireJson.Default.DriveRestored);
            }
            finally
            {
                oneAtATime.Release();
            }
        });
    }

    /// <returns>The name of the file that has the drive from before.</returns>
    private static string Replace(Services services, BufferedDisk disk, byte[] body, string folder)
    {
        MemoryDisk wanted = MemoryDisk.FromBytes(body);
        MemoryDisk present = MemoryDisk.FromBytes(MemoryDisk.ToBytes(disk.Copy()));
        try
        {
            TfsVolume.Open(wanted);
            SystemSetup.Modernise(present, wanted);
        }
        catch (TfsException e)
        {
            throw e.Code == TfsException.DiskFull
                ? ApiException.Conflict("This backup is from an older system, and there is no room on it for the files of the present one. Nothing was changed.")
                : ApiException.Bad($"This is not a sound backup of drive C. {e.Message} Nothing was changed.");
        }
        return services.Host.Ask(() =>
        {
            // Taken here, where the machine stands still, and stored before anything changes: it is the only way back.
            string kept = Keep(MemoryDisk.FromBytes(MemoryDisk.ToBytes(disk.Copy())), folder);
            services.Host.ChangeDisk(wanted, disk);
            SystemSetup.ForgetFiles(services.Options.DataFolder);
            return kept;
        }).GetAwaiter().GetResult();
    }

    private static string Keep(MemoryDisk disk, string folder)
    {
        Directory.CreateDirectory(folder);
        string name = string.Create(CultureInfo.InvariantCulture, $"drive-c-replaced-{DateTime.Now:yyyyMMdd-HHmmss-fff}.tfs");
        disk.Save(Path.Combine(folder, name));
        foreach (string old in Directory.GetFiles(folder, "drive-c-replaced-*.tfs").OrderDescending(StringComparer.Ordinal).Skip(MaxKept))
        {
            File.Delete(old);
        }
        return name;
    }

    private static async Task<byte[]> Read(HttpContext context, int size)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            // Read stops after one byte more than right, and the answer can say why.
            limit.MaxRequestBodySize = null;
        }
        string wrong = string.Create(CultureInfo.InvariantCulture, $"This is not a backup of drive C: a backup has {size:N0} bytes. Nothing was changed.");
        if (context.Request.ContentLength is long length && length != size)
        {
            throw ApiException.Bad(wrong);
        }
        byte[] body = new byte[size + 1];
        int read = await context.Request.Body.ReadAtLeastAsync(body, body.Length, throwOnEndOfStream: false, context.RequestAborted);
        return read == size ? body[..size] : throw ApiException.Bad(wrong);
    }

    private static BufferedDisk Disk(Services services)
    {
        return services.Drive.Disk ?? throw ApiException.Conflict("The system is still being prepared.");
    }
}
