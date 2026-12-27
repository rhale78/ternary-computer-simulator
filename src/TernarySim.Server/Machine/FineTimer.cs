using System.Runtime.InteropServices;

namespace TernarySim.Server.Machine;

/// <summary>Asks Windows for 1 ms sleeps in this process while it exists. The default of 15.6 ms makes frames uneven.</summary>
internal sealed partial class FineTimer : IDisposable
{
    public FineTimer()
    {
        if (OperatingSystem.IsWindows())
        {
            _ = Begin(1);
        }
    }

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
        {
            _ = End(1);
        }
    }

    [LibraryImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static partial uint Begin(uint milliseconds);

    [LibraryImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static partial uint End(uint milliseconds);
}
