using System.Text;
using System.Text.Json;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Web;

/// <summary>Things the browser wants to keep: settings, lesson progress, saved circuits and, with consent, diagnostics.</summary>
public static class StoreApi
{
    /// <summary>Not reachable through /api/settings, whose keys cannot contain a slash.</summary>
    private const string LabKey = "lab/circuits";
    private const int MaxKey = 100;
    private const int MaxDiagnosticBytes = 16_384;

    public static void Map(WebApplication app, AppDatabase database)
    {
        app.MapGet("/api/settings/{key}", (string key) => Answer.Raw(database.GetSetting(Checked(key)) ?? "null"));
        app.MapPut("/api/settings/{key}", async (HttpContext context, string key) =>
        {
            database.SetSetting(Checked(key), await Answer.ReadText(context));
            return Results.NoContent();
        });
        app.MapGet("/api/lab", () => Answer.Raw(database.GetSetting(LabKey) ?? "null"));
        app.MapPut("/api/lab", async (HttpContext context) =>
        {
            database.SetSetting(LabKey, await Answer.ReadText(context));
            return Results.NoContent();
        });
        app.MapGet("/api/progress", () =>
        {
            Dictionary<string, LessonProgress> progress = new Dictionary<string, LessonProgress>();
            foreach (KeyValuePair<string, string> entry in database.ListProgress())
            {
                if (JsonSerializer.Deserialize(entry.Value, WireJson.Default.LessonProgress) is LessonProgress lesson)
                {
                    progress.Add(entry.Key, lesson);
                }
            }
            return Answer.Json(progress, WireJson.Default.DictionaryStringLessonProgress);
        });
        app.MapPut("/api/progress", async (HttpContext context) =>
        {
            Dictionary<string, LessonProgress> progress = await Answer.Read(context, WireJson.Default.DictionaryStringLessonProgress);
            database.ClearProgress();
            foreach (KeyValuePair<string, LessonProgress> entry in progress)
            {
                database.SetProgress(entry.Key, JsonSerializer.Serialize(entry.Value, WireJson.Default.LessonProgress));
            }
            return Results.NoContent();
        });
        app.MapPost("/api/diagnostics", async (HttpContext context) =>
        {
            // The browser says that its user does not want to be measured. That beats whatever the page thinks.
            if (context.Request.Headers["Sec-GPC"].ToString().Trim() == "1")
            {
                return Results.NoContent();
            }
            JsonElement report = await Answer.Read(context, WireJson.Default.JsonElement);
            string text = report.GetRawText();
            if (Encoding.UTF8.GetByteCount(text) > MaxDiagnosticBytes)
            {
                throw new ApiException(StatusCodes.Status413PayloadTooLarge, "The report is too long.");
            }
            string kind = report.ValueKind == JsonValueKind.Object && report.TryGetProperty("kind", out JsonElement k) && k.ValueKind == JsonValueKind.String
                ? k.GetString()! : "other";
            database.AddDiagnostics([new DiagnosticEntry(DateTimeOffset.UtcNow, kind[..Math.Min(kind.Length, MaxKey)], text)]);
            return Results.NoContent();
        });
    }

    private static string Checked(string key)
    {
        return key.Length <= MaxKey && key.All((char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')
            ? key
            : throw ApiException.Bad("A settings key has at most 100 letters, digits, dots, dashes and underscores.");
    }
}
