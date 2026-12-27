using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TernarySim.Server.Web;

/// <summary>
/// What other computers on the local network may do when the server was started with --network: look. There is no password, so the
/// limit is the kind of access, not the person. Everything that is not named here is refused, also what is added to the server later.
/// </summary>
internal static class Watching
{
    private static readonly Lazy<HashSet<string>> OwnNames = new Lazy<HashSet<string>>(FindOwnNames);

    public const string Refusal = "From another computer the machine can only be watched. It is controlled on the computer it runs on.";

    /// <summary>Reads that show the machine and its circuits. Files, drives, saved moments and settings are not among them.</summary>
    private static readonly PathString[] Readable =
    [
        "/api/design", "/api/cells", "/api/find", "/api/disassembly", "/api/explain", "/api/trace", "/api/images", "/api/stack", "/api/variable",
        "/api/evaluate", "/api/source", "/api/breakpoints",
    ];

    /// <summary>What to answer when something went wrong.</summary>
    public static string TextOf(Exception? error, IPAddress? asking)
    {
        return IsThisComputer(asking) && error is not null ? error.Message : "Something went wrong.";
    }

    public static bool IsThisComputer(IPAddress? address)
    {
        return address is not null && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);
    }

    /// <summary>Private and link-local addresses: the home or office network, never the internet.</summary>
    public static bool IsNearby(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }
        IPAddress plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (plain.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return plain.IsIPv6LinkLocal || plain.IsIPv6UniqueLocal;
        }
        byte[] part = plain.GetAddressBytes();
        return part[0] == 10
            || (part[0] == 172 && part[1] is >= 16 and <= 31)
            || (part[0] == 192 && part[1] == 168)
            || (part[0] == 169 && part[1] == 254);
    }

    /// <returns>The reason to refuse a request from another computer, or null when it only looks.</returns>
    public static string? Check(HttpRequest request)
    {
        ConnectionInfo connection = request.HttpContext.Connection;
        if (!IsNearby(connection.RemoteIpAddress))
        {
            return "This server answers only to its own computer and the local network.";
        }
        if (!IsOwnName(request.Host.Host, connection.LocalIpAddress))
        {
            return $"This server answers to its address in the local network, not to '{request.Host.Host}'.";
        }
        string origin = request.Headers.Origin.ToString();
        bool isForeign = request.Headers["Sec-Fetch-Site"].ToString().Equals("cross-site", StringComparison.OrdinalIgnoreCase);
        bool isPage = !request.Path.StartsWithSegments("/api") && !request.Path.StartsWithSegments("/ws");
        if ((origin.Length > 0 && !origin.Equals($"http://{request.Host.Value}", StringComparison.OrdinalIgnoreCase)) || (isForeign && !isPage))
        {
            return "Requests from other websites are not accepted.";
        }
        if (request.Path.Equals("/api/diagnostics", StringComparison.OrdinalIgnoreCase) && HttpMethods.IsPost(request.Method))
        {
            // The page sends it only after its user has accepted that, see docs/COMPLIANCE.md. It reaches nothing but its own table, which has a limit.
            return null;
        }
        bool reads = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
        bool looks = isPage || request.Path.Equals("/ws", StringComparison.OrdinalIgnoreCase) || Readable.Any((PathString path) => request.Path.StartsWithSegments(path));
        return reads && looks ? null : Refusal;
    }

    /// <summary>The address the request came to, or the name of this computer. Another name could be a website that was pointed at it.</summary>
    private static bool IsOwnName(string host, IPAddress? local)
    {
        if (IPAddress.TryParse(host, out IPAddress? address))
        {
            return local is not null && address.MapToIPv6().Equals(local.MapToIPv6());
        }
        return OwnNames.Value.Contains(host);
    }

    /// <summary>
    /// The complete names this computer can have here: its name alone, with .local, and with the suffixes its network adapters were given.
    /// Only the first part would not do: anybody can own the rest of the name.
    /// </summary>
    private static HashSet<string> FindOwnNames()
    {
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Environment.MachineName, Environment.MachineName + ".local" };
        try
        {
            IEnumerable<string> suffixes = NetworkInterface.GetAllNetworkInterfaces()
                .Select((NetworkInterface adapter) => adapter.GetIPProperties().DnsSuffix)
                .Append(IPGlobalProperties.GetIPGlobalProperties().DomainName);
            foreach (string suffix in suffixes.Where((string s) => !string.IsNullOrWhiteSpace(s)))
            {
                names.Add($"{Environment.MachineName}.{suffix.Trim('.')}");
            }
        }
        catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException)
        {
            // The name alone and the address still work.
        }
        return names;
    }
}
