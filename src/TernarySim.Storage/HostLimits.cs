namespace TernarySim.Storage;

/// <summary>How much of the real computer the programs on drive H: may use. Tests pass smaller numbers.</summary>
public sealed record HostLimits
{
    /// <summary>
    /// Bytes by which programs can make the shared folder grow until the bridge starts again; what they delete counts
    /// back. A program in a loop writes some 500 MB a second. The whole drive C: has 43 MB.
    /// </summary>
    public long Growth { get; init; } = 1L << 30;

    /// <summary>Bytes that stay free on the drive, because Windows and other programs fail without any.</summary>
    public long Spare { get; init; } = 512L << 20;

    /// <summary>Characters in all open text files together, because each is held in memory as a whole, with two bytes per character.</summary>
    public int Text { get; init; } = 64 * 1024 * 1024;

    /// <summary>Free bytes on the drive that holds a folder.</summary>
    public Func<string, long> FreeSpace { get; init; } = FreeSpaceOf;

    private static long FreeSpaceOf(string folder)
    {
        // Only drives with a letter tell; for a folder on another computer the limit of the growth has to do.
        return folder.StartsWith(@"\\", StringComparison.Ordinal) ? long.MaxValue : new DriveInfo(folder).AvailableFreeSpace;
    }
}
