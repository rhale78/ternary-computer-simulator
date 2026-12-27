using System.Net;

namespace TernarySim.Server.Network.Gateway;

/// <summary>An IPv4 address is a number of 32 bits here, the first of its four parts on top.</summary>
internal static class Ip4
{
    /// <summary>The gateway in the simulated network: 10.18.0.254, station 14.</summary>
    public const uint Gateway = 0x0A1200FE;

    private const uint Network = 0x0A120000;
    private const uint NetworkMask = 0xFFFFFF00;

    public static uint OfStation(int station)
    {
        return Network + (uint)station;
    }

    /// <summary>Belongs to the simulated network and is never meant for the outside.</summary>
    public static bool IsSimulated(uint address)
    {
        return (address & NetworkMask) == Network;
    }

    /// <summary>
    /// Reads four decimal numbers with points between them, and nothing else. Other programs also take 127.1, 0x7f.1, 0177.0.0.1 or 2130706433
    /// for an address; here none of them is one, so nobody can hide an address behind its spelling.
    /// </summary>
    public static bool TryParse(string text, out uint address)
    {
        address = 0;
        string[] parts = text.Split('.');
        if (parts.Length != 4)
        {
            return false;
        }
        uint read = 0;
        foreach (string part in parts)
        {
            if (part.Length is 0 or > 3 || !part.All(char.IsAsciiDigit) || (part.Length > 1 && part[0] == '0'))
            {
                return false;
            }
            int value = 0;
            foreach (char digit in part)
            {
                value = (value * 10) + (digit - '0');
            }
            if (value > 255)
            {
                return false;
            }
            read = (read << 8) + (uint)value;
        }
        address = read;
        return true;
    }

    public static string Text(uint address)
    {
        return $"{address >> 24}.{(address >> 16) & 255}.{(address >> 8) & 255}.{address & 255}";
    }

    public static IPAddress ToHost(uint address)
    {
        return new IPAddress([(byte)(address >> 24), (byte)(address >> 16), (byte)(address >> 8), (byte)address]);
    }

    /// <summary>For addresses of IPv4, also when they are written as IPv6.</summary>
    public static uint From(IPAddress address)
    {
        byte[] parts = address.MapToIPv4().GetAddressBytes();
        return ((uint)parts[0] << 24) + ((uint)parts[1] << 16) + ((uint)parts[2] << 8) + parts[3];
    }
}
