using System.Globalization;

namespace TernarySim.Server.Link;

/// <summary>
/// How one TernarySim introduces itself to another at /ws/link. A browser page can neither leave out Origin nor add a
/// header of its own to a WebSocket, so no page can pretend to be the other computer, not even our own.
/// </summary>
internal static class LinkHandshake
{
    public const string Path = "/ws/link";

    /// <summary>Carries the port at which the caller can be reached.</summary>
    public const string Header = "X-TernarySim-Link";

    /// <summary>The WebSocket subprotocol. It tells the caller in turn that it has reached a TernarySim.</summary>
    public const string Protocol = "ternarysim-link-1";

    /// <returns>The reason to refuse, or null.</returns>
    public static string? Check(HttpRequest request)
    {
        return Check(request, Header);
    }

    /// <summary>The same for any cable: every kind has a header of its own.</summary>
    public static string? Check(HttpRequest request, string header)
    {
        if (request.Headers.Origin.Count > 0)
        {
            return "Only another TernarySim can plug in a cable, not a web page.";
        }
        return PortOf(request, header) is null ? $"The caller did not identify itself with {header}." : null;
    }

    public static int? PortOf(HttpRequest request, string header = Header)
    {
        return int.TryParse(request.Headers[header].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out int port) && IsPort(port)
            ? port
            : null;
    }

    public static bool IsPort(int port)
    {
        return port is >= 1 and <= 65535;
    }
}
