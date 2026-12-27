using TernarySim.Core.Binary;
using TernarySim.Machine;

namespace TernarySim.Server.Network.Gateway;

/// <summary>
/// How a datagram of the Internet travels in the simulated network: {to station, from station, 4, 4, the datagram in packed bytes, check}.
/// </summary>
internal static class GatewayFrame
{
    /// <summary>The number of the gateway. No cable leads to it: machines have 1 to 13.</summary>
    public const int Station = NetworkCable.MaxStation + 1;

    /// <summary>The port of the kernels for datagrams of the Internet.</summary>
    private const short Port = 4;
    private const int HeaderLength = 4;

    /// <returns>Null when the frame is not for the gateway, is damaged, or carries something else.</returns>
    public static (int Station, byte[] Datagram)? Read(ReadOnlySpan<short> frame)
    {
        if (frame.Length <= HeaderLength + 1 || frame[0] != Station || frame[1] is < 1 or > NetworkCable.MaxStation || frame[2] != Port || frame[3] != Port
            || NetworkPort.CheckOf(frame[..^1]) != frame[^1])
        {
            return null;
        }
        try
        {
            return (frame[1], Codings.FromPacked(frame[HeaderLength..^1]));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>A frame from the gateway, with its check.</summary>
    public static short[] Write(int to, byte[] datagram)
    {
        short[] frame = [(short)to, Station, Port, Port, .. Codings.ToPacked(datagram)];
        return [.. frame, NetworkPort.CheckOf(frame)];
    }
}
