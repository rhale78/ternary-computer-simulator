namespace TernarySim.Server.Web;

/// <summary>A refusal with a reason the user can read. The status is one of HTTP, also in the page that has no server.</summary>
public sealed class ApiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;

    public static ApiException NotFound(string message)
    {
        return new ApiException(404, message);
    }

    public static ApiException Bad(string message)
    {
        return new ApiException(400, message);
    }

    public static ApiException Conflict(string message)
    {
        return new ApiException(409, message);
    }

    /// <summary>The request is fine, but its content is damaged or cannot be written in the form that was asked for.</summary>
    public static ApiException Unfit(string message)
    {
        return new ApiException(422, message);
    }

    public static ApiException TooLarge(string message)
    {
        return new ApiException(413, message);
    }
}
