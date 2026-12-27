namespace TernarySim.Server.Tests;

/// <summary>A test whose set-up exists on Windows only, such as a lock on part of a file that others cannot ignore. Elsewhere it counts as skipped.</summary>
internal sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
        {
            Skip = "Only Windows has what this test needs.";
        }
    }
}
