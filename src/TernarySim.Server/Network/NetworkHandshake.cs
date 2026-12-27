using System.Globalization;
using TernarySim.Machine;
using TernarySim.Server.Link;

namespace TernarySim.Server.Network;

/// <summary>How a TernarySim introduces itself to the switch at /ws/network. The rules are those of the serial cable: no web page can do it.</summary>
internal static class NetworkHandshake
{
    public const string Path = "/ws/network";

    /// <summary>Carries the port at which the caller can be reached.</summary>
    public const string Header = "X-TernarySim-Network";

    /// <summary>Carries the station number the caller had before the connection broke. It may be missing.</summary>
    public const string StationHeader = "X-TernarySim-Station";

    public const string Protocol = "ternarysim-network-1";

    /// <returns>The reason to refuse, or null.</returns>
    public static string? Check(HttpRequest request)
    {
        return LinkHandshake.Check(request, Header);
    }

    /// <returns>The station number the caller would like, or 0.</returns>
    public static int WishOf(HttpRequest request)
    {
        return int.TryParse(request.Headers[StationHeader].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out int station) && IsPlace(station)
            ? station
            : 0;
    }

    /// <summary>Station 1 is the switch itself, 0 means everybody.</summary>
    public static bool IsPlace(int station)
    {
        return station is > VirtualNetwork.SwitchStation and <= NetworkCable.MaxStation;
    }
}
