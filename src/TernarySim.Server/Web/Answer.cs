using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

/// <summary>Reading and writing JSON bodies.</summary>
internal static class Answer
{
    public static IResult Json<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        return Results.Json(value, typeInfo);
    }

    /// <summary>JSON that is already text.</summary>
    public static IResult Raw(string json)
    {
        return Results.Content(json, "application/json; charset=utf-8");
    }

    public static async Task<T> Read<T>(HttpContext context, JsonTypeInfo<T> typeInfo)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync(context.Request.Body, typeInfo, context.RequestAborted)
                ?? throw ApiException.Bad("The request has no content.");
        }
        catch (JsonException e)
        {
            throw ApiException.Bad("The request is not valid JSON of the expected shape: " + e.Message);
        }
    }

    /// <summary>Any JSON value, checked but kept as it is.</summary>
    public static async Task<string> ReadText(HttpContext context)
    {
        return (await Read(context, WireJson.Default.JsonElement)).GetRawText();
    }
}
