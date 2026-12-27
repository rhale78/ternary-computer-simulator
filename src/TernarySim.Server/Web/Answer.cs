using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

/// <summary>A refusal with a reason the user can read.</summary>
public sealed class ApiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;

    public static ApiException NotFound(string message)
    {
        return new ApiException(StatusCodes.Status404NotFound, message);
    }

    public static ApiException Bad(string message)
    {
        return new ApiException(StatusCodes.Status400BadRequest, message);
    }

    public static ApiException Conflict(string message)
    {
        return new ApiException(StatusCodes.Status409Conflict, message);
    }

    /// <summary>The request is fine, but its content is damaged or cannot be written in the form that was asked for.</summary>
    public static ApiException Unfit(string message)
    {
        return new ApiException(StatusCodes.Status422UnprocessableEntity, message);
    }

    public static ApiException TooLarge(string message)
    {
        return new ApiException(StatusCodes.Status413PayloadTooLarge, message);
    }
}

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
