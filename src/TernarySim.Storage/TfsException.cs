namespace TernarySim.Storage;

/// <summary>A file system error with the code TernDOS uses for it (docs/spec/04-os.md).</summary>
public sealed class TfsException(int code, string message) : IOException(message)
{
    public const int Failed = -1;
    public const int NotFound = -2;
    public const int AlreadyExists = -3;
    public const int Denied = -5;
    public const int DiskFull = -6;
    public const int NotADirectory = -7;
    public const int IsADirectory = -8;
    public const int BadArgument = -13;
    public const int NotEmpty = -14;

    public int Code { get; } = code;
}
