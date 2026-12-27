namespace TernarySim.Server.Protocol;

/// <summary>Block types of a frame, as in web/src/net/protocol.ts.</summary>
public static class Block
{
    public const byte Status = 1;
    public const byte Screen = 2;
    public const byte Nets = 3;
    public const byte Fets = 4;
    public const byte Activity = 5;
    public const byte Memory = 6;
    public const byte Cpu = 7;
    public const byte Pipeline = 8;
    public const byte Stats = 9;
    public const byte Os = 10;
    public const byte Trace = 11;
    public const byte Cache = 12;
    public const byte Devices = 13;

    public const int ProtocolVersion = 1;

    /// <summary>int16 values before the picture in a screen block.</summary>
    public const int ScreenHeader = 36;

    /// <summary>Word of the screen block: 1 when only the changed rows follow, in as many pieces as the next word says.</summary>
    public const int ScreenPart = 4;
}
