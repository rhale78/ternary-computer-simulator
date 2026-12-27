namespace TernarySim.Server.Network.Gateway;

/// <summary>Sentences for the log that are used in more than one place.</summary>
internal static class Reasons
{
    public const string Off = "The gateway is off.";
    public const string TooMany = "Too many are open at the same time.";
    public const string TooManyOfOne = "This station has too many open at the same time.";
    public const string TooFast = "Too many new ones in a short time.";
    public const string Changed = "The settings of the gateway were changed.";
    public const string Closed = "This port belongs to TernarySim now.";
    public const string Silent = "Nothing was said for too long.";
}
