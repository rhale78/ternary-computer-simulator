using TernarySim.Server.Link;
using TernarySim.Server.Network;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Web;

/// <summary>
/// Any website a user visits can send requests to localhost. This refuses the ones that could change something here or
/// make the server work, and requests under a foreign host name, which is how DNS rebinding would get around the origin check.
/// </summary>
public sealed class RequestGuard
{
    /// <summary>
    /// For every answer that is not on the list of <see cref="PageFiles"/>: opened as a page, it may do nothing. Whoever adds a new kind of
    /// answer gets this one without thinking of it.
    /// </summary>
    private const string NothingPolicy = "default-src 'none'; sandbox; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>
    /// For the app. The browser itself then blocks anything a page would load from or send to elsewhere: scripts, fonts, pictures, requests.
    /// Style attributes and the pictures and workers that the app makes itself are the exceptions.
    /// </summary>
    public const string AppPolicy =
        "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self' data:; media-src 'self' data: blob:; "
        + "worker-src 'self' blob:; connect-src 'self' ws://localhost:* ws://127.0.0.1:*; "
        + "object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>
    /// For the pages of the book, 2026-12-26. They are made of texts that strangers may propose, and they have the address of the page that
    /// controls the machine. So they may run only the script files beside them and may ask the server for nothing.
    /// </summary>
    public const string BookPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; font-src 'self'; connect-src 'none'; "
        + "object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>Of Vite, which passes orders on to a server. See web/vite.config.ts.</summary>
    public const int DevelopmentPort = 5173;

    /// <summary>Written by programs that pass on the requests of others.</summary>
    private static readonly string[] SignsOfAProxy = ["X-Forwarded-For", "X-Forwarded-Host", "X-Real-IP", "Forwarded"];

    private readonly HashSet<string> _origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        $"http://localhost:{DevelopmentPort}",
        $"http://127.0.0.1:{DevelopmentPort}",
    };

    private readonly bool _network;

    /// <param name="network">Other computers on the local network may watch, see <see cref="Watching"/>.</param>
    public RequestGuard(IEnumerable<string> extraOrigins, bool network = false)
    {
        _network = network;
        _origins.UnionWith(extraOrigins);
    }

    /// <returns>The reason to refuse, or null when the request is fine.</returns>
    public string? Check(HttpRequest request)
    {
        if (!Watching.IsThisComputer(request.HttpContext.Connection.RemoteIpAddress))
        {
            return _network ? Watching.Check(request) : "This server answers only to the computer it runs on.";
        }
        if (SignsOfAProxy.Any((string name) => request.Headers.ContainsKey(name)))
        {
            // Added 2026-12-26. Everybody who comes through a proxy or tunnel on this computer looks like this computer and would have control.
            return "This server does not answer through a proxy. Whoever comes from this computer controls the machine and its files.";
        }
        string host = request.Host.Host;
        if (!host.Equals("localhost", StringComparison.OrdinalIgnoreCase) && host != "127.0.0.1")
        {
            return $"This server answers only to localhost, not to '{host}'.";
        }
        if (request.Path.StartsWithSegments(LinkHandshake.Path))
        {
            return LinkHandshake.Check(request);
        }
        if (request.Path.StartsWithSegments(NetworkHandshake.Path))
        {
            return NetworkHandshake.Check(request);
        }
        bool canChangeSomething = !HttpMethods.IsGet(request.Method) || request.HttpContext.WebSockets.IsWebSocketRequest;
        // All browsers say with this header that another site wants something, also for a picture or a link, which have no Origin.
        bool isForeignRead = !canChangeSomething && request.Path.StartsWithSegments("/api")
            && request.Headers["Sec-Fetch-Site"].ToString().Equals("cross-site", StringComparison.OrdinalIgnoreCase);
        if (!canChangeSomething && !isForeignRead)
        {
            return null;
        }
        // Browsers always send Origin with orders. Without it the caller is a program on this computer.
        string origin = request.Headers.Origin.ToString();
        if (origin.Length == 0 && isForeignRead)
        {
            return "Another website cannot read anything here.";
        }
        if (origin.Length == 0 || _origins.Contains(origin) || IsOwn(origin, request))
        {
            return null;
        }
        return $"Orders from {origin} are not accepted.";
    }

    public async Task Invoke(HttpContext context, RequestDelegate next)
    {
        IHeaderDictionary headers = context.Response.Headers;
        headers.ContentSecurityPolicy = NothingPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers["Referrer-Policy"] = "no-referrer";
        string? refusal = Check(context.Request);
        if (refusal is null)
        {
            await next(context);
            return;
        }
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new ErrorDto(refusal), WireJson.Default.ErrorDto);
    }

    private static bool IsOwn(string origin, HttpRequest request)
    {
        int port = request.HttpContext.Connection.LocalPort;
        return origin.Equals($"http://localhost:{port}", StringComparison.OrdinalIgnoreCase)
            || origin.Equals($"http://127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase);
    }
}
