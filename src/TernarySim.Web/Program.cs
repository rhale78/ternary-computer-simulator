using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using TernarySim.Server.Web;

namespace TernarySim.Web;

/// <summary>The door between the page and the machine. web/src/local/worker.ts stands on the other side of it.</summary>
[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static PageHost? _page;
    private static readonly Queue<byte[]> Moments = new Queue<byte[]>();
    private static string[] _kept = [];

    private static PageHost Page => _page ?? throw new InvalidOperationException("The machine is not there yet.");

    private static void Main()
    {
    }

    /// <summary>Builds the circuits. That takes a moment.</summary>
    [JSExport]
    internal static void Create()
    {
        _page = new PageHost("/ternary", TimeProvider.System);
    }

    [JSExport]
    internal static void Start(byte[] rom, byte[] disk, byte[] written, string kernelSymbols, string romSymbols)
    {
        Page.Start(rom, disk, written, kernelSymbols, romSymbols);
    }

    [JSExport]
    internal static bool IsCurrent(byte[] disk, byte[] written)
    {
        return PageHost.IsCurrent(disk, written);
    }

    /// <summary>Files that the last <see cref="Renew"/> left as they were, because the user has changed them.</summary>
    [JSExport]
    internal static string[] KeptFiles()
    {
        return _kept;
    }

    [JSExport]
    internal static byte[] Renew(byte[] disk, byte[] before, byte[] written)
    {
        byte[] renewed = PageHost.Renew(disk, before, written, out IReadOnlyList<string> kept);
        _kept = [.. kept];
        return renewed;
    }

    [JSExport]
    internal static void AddSources(byte[] archive)
    {
        PageHost.Unpack(archive, Page.Sources);
    }

    [JSExport]
    internal static void AddSymbols(byte[] archive)
    {
        PageHost.Unpack(archive, Page.System);
        Page.SymbolsHaveCome();
    }

    [JSExport]
    internal static void Receive(string message)
    {
        Page.Receive(message);
    }

    [JSExport]
    internal static double Tick()
    {
        return Page.Tick();
    }

    [JSExport]
    internal static byte[]? TakeFrame()
    {
        return Page.TakeFrame();
    }

    [JSExport]
    internal static string[] TakeEvents()
    {
        return Page.TakeEvents();
    }

    [JSExport]
    internal static byte[] TakeWritten()
    {
        return Page.Disk?.TakeWritten(200) ?? [];
    }

    [JSExport]
    internal static Task<string> Ask(string method, string address, string body)
    {
        return Page.Ask(method, address, body);
    }

    /// <summary>Bytes cannot come with a promise, so <see cref="TakenMoment"/> hands them over, the oldest first.</summary>
    [JSExport]
    internal static async Task TakeMoment()
    {
        Moments.Enqueue(await Page.TakeMoment());
    }

    [JSExport]
    internal static byte[] TakenMoment()
    {
        return Moments.Dequeue();
    }

    [JSExport]
    internal static Task LoadMoment(byte[] moment, bool run)
    {
        return Page.LoadMoment(moment, run);
    }

    /// <summary>A file for a download. The first byte is 1 when its content is trits although its name does not say so.</summary>
    [JSExport]
    internal static byte[] Download(string path, string form)
    {
        FileBytes file = Page.Download(path, form);
        return [(byte)(file.Form == "trits" ? 1 : 0), .. file.Bytes];
    }
}
