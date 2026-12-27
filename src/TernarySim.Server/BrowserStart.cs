using System.ComponentModel;
using System.Diagnostics;

namespace TernarySim.Server;

/// <summary>Opens the page in the browser of the user.</summary>
internal static class BrowserStart
{
    /// <param name="start">For tests, which must not open anything.</param>
    public static void Open(string address, TextWriter output, Func<ProcessStartInfo, Process?>? start = null)
    {
        try
        {
            (start ?? Process.Start)(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or PlatformNotSupportedException)
        {
            // For example a Linux without a desktop.
            output.WriteLine($"No browser could be opened. Open this address yourself: {address}");
        }
    }
}
