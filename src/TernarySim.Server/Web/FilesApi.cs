using System.Text;
using TernarySim.Core.Binary;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

public static class FilesApi
{
    public static void Map(WebApplication app, FileStore files)
    {
        app.MapGet("/api/files", async (string? path) => Answer.Json(await files.List(path ?? ""), WireJson.Default.FileEntryDtoArray));
        app.MapGet("/api/file", (HttpContext context, string? path, int? download, string? form) =>
        {
            string wanted = Required(path);
            TransferForm asked = FileForms.Parse(form);
            if (download is not null and not 0)
            {
                string name = wanted[(wanted.LastIndexOfAny(['\\', '/', ':']) + 1)..];
                if (asked == TransferForm.ByName && FileStore.IsHost(wanted))
                {
                    return Results.File(files.Open(wanted), "application/octet-stream", name);
                }
                FileBytes file = files.Read(wanted, asked, false);
                // Whoever stores the answer has to know when it is not what the name says.
                context.Response.Headers["X-File-Form"] = file.Form;
                return Results.File(file.Bytes, "application/octet-stream", file.Form == "trits" && !TritFile.IsFor(name) ? name + TritFile.Extension : name);
            }
            FileBytes shown = files.Read(wanted, asked, true);
            bool text = shown.Form == "text";
            return Answer.Json(
                new FileContentDto(
                    wanted, shown.Bytes.Length, text ? Encoding.UTF8.GetString(shown.Bytes) : null, text ? null : Convert.ToBase64String(shown.Bytes), shown.Form),
                WireJson.Default.FileContentDto);
        });
        app.MapPut("/api/file", async (HttpContext context, string? path, string? form) =>
        {
            string wanted = Required(path);
            TransferForm given = FileForms.Parse(form);
            byte[] bytes;
            if (context.Request.HasJsonContentType())
            {
                FileWriteRequest request = await Answer.Read(context, WireInput.Default.FileWriteRequest);
                bytes = request.Base64 is not null ? Decode(request.Base64)
                    : request.Text is not null ? Encoding.UTF8.GetBytes(request.Text)
                    : throw ApiException.Bad("The content is missing: neither text nor base64 is there.");
            }
            else
            {
                using MemoryStream body = new MemoryStream();
                await context.Request.Body.CopyToAsync(body, context.RequestAborted);
                bytes = body.ToArray();
            }
            await files.Write(wanted, bytes, given);
            return Results.NoContent();
        });
        app.MapPost("/api/folder", async (string? path) =>
        {
            await files.MakeFolder(Required(path));
            return Results.NoContent();
        });
        app.MapDelete("/api/file", async (string? path) =>
        {
            await files.Delete(Required(path));
            return Results.NoContent();
        });
    }

    private static string Required(string? path)
    {
        return string.IsNullOrWhiteSpace(path) ? throw ApiException.Bad("The path is missing.") : path;
    }

    private static byte[] Decode(string base64)
    {
        try
        {
            return Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw ApiException.Bad("The content is not valid Base64.");
        }
    }
}
