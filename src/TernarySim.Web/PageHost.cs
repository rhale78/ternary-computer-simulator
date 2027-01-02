using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;
using TernarySim.Toolchain.Formats;

namespace TernarySim.Web;

/// <summary>
/// The machine for one page, without a server and without a thread: whoever has it calls <see cref="Tick"/> again and again, gives it the messages of the
/// page and takes the frames. The same host, debugger and circuits as behind the server, so the page cannot tell the difference.
/// </summary>
internal sealed class PageHost : IDisposable
{
    private const bool FastAdder = true;

    private readonly ClientSession _page = new ClientSession(null, () => { });
    private readonly SharedFolder _share;
    private readonly DriveC _drive = new DriveC();
    private readonly PageRequests _requests;

    /// <param name="folder">Where the sources and the symbols of the system will be, and an empty drive H. In a page this is a folder in memory.</param>
    /// <param name="time">Drives the machine.</param>
    public PageHost(string folder, TimeProvider time)
    {
        Sources = Path.Combine(folder, "os");
        System = Path.Combine(folder, "system");
        Directory.CreateDirectory(Sources);
        Directory.CreateDirectory(System);
        _share = new SharedFolder(Path.Combine(folder, "share"));
        SourceStore sources = new SourceStore(Sources, _share, () => _drive.Store, System);
        TransistorSource transistors = new TransistorSource();
        Computer computer = new Computer(new ComputerOptions { Time = time });
        FastEngine engine = new FastEngine(computer);
        Func<CircuitSet> PrepareCircuits(CpuOptions cpu)
        {
            CellCatalog catalog = new CellCatalog(Board.Elaborate(cpu), transistors.CountOf);
            return () => new CircuitSet(new GateCircuit(computer, cpu, engine.Breakpoints), catalog);
        }
        Host = new MachineHost(new HostParts(computer, engine, PrepareCircuits(new CpuOptions(FastAdder))(), transistors, sources, new HostText("", "page"), time, NullLogger.Instance)
        {
            PrepareCircuits = PrepareCircuits,
            FastAdder = FastAdder,
        });
        _requests = new PageRequests(Host, _drive, new FileStore(_share, _drive, Host), sources, transistors, Sources);
        Host.Connect(_page);
    }

    public MachineHost Host { get; }

    /// <summary>The folder for the sources of the system.</summary>
    public string Sources { get; }

    /// <summary>The folder for its symbols.</summary>
    public string System { get; }

    public BufferedDisk? Disk => _drive.Disk;

    /// <summary>Puts files from an archive into a folder: for each the length of its name in four bytes, the name, the length of the content in four bytes, the content.</summary>
    /// <exception cref="InvalidDataException">The archive is damaged, or a name leads out of the folder.</exception>
    public static void Unpack(ReadOnlySpan<byte> archive, string folder)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        while (archive.Length > 0)
        {
            string name = Encoding.UTF8.GetString(Next(ref archive));
            ReadOnlySpan<byte> content = Next(ref archive);
            string path = Path.GetFullPath(Path.Combine(root, name));
            if (!path.StartsWith(root, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"'{name}' does not belong into this folder.");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
        }
    }

    /// <summary>Switches the machine on.</summary>
    /// <param name="rom">Two bytes for each tryte, low byte first.</param>
    /// <param name="disk">Drive C in the same way.</param>
    /// <param name="written">Sectors of this drive that have changed since, as <see cref="BufferedDisk.TakeWritten"/> gave them; empty for a fresh one.</param>
    /// <param name="kernelSymbols">Names in the kernel.</param>
    /// <param name="romSymbols">Names in the ROM.</param>
    public void Start(ReadOnlySpan<byte> rom, ReadOnlySpan<byte> disk, ReadOnlySpan<byte> written, string kernelSymbols, string romSymbols)
    {
        BufferedDisk drive = new BufferedDisk(MemoryMarshal.Cast<byte, short>(disk).ToArray());
        drive.PutWritten(written);
        _drive.Insert(drive);
        Host.Install(new InstalledSystem(MemoryMarshal.Cast<byte, short>(rom).ToArray(), SymbolFile.Parse(romSymbols), SymbolFile.Parse(kernelSymbols), "", false, null), drive);
    }

    /// <summary>False when a drive has the kernel of another version, although it was kept with this one: a moment from before the new version was loaded.</summary>
    /// <param name="disk">The drive of this version.</param>
    /// <param name="written">What the user has written to it.</param>
    public static bool IsCurrent(ReadOnlySpan<byte> disk, ReadOnlySpan<byte> written)
    {
        using BufferedDisk system = new BufferedDisk(MemoryMarshal.Cast<byte, short>(disk).ToArray());
        using BufferedDisk used = new BufferedDisk(system.Copy());
        used.PutWritten(written);
        return SystemUpdate.HaveSameKernel(system, used);
    }

    /// <summary>Reads the names of the programs again that run already. For symbols that came after them.</summary>
    public void SymbolsHaveCome()
    {
        Host.FollowSymbolsAgain();
    }

    /// <summary>
    /// The system is a new one since the last visit: the files of the user move onto its drive, and files of the system that they have changed stay as they
    /// are, as when the server is updated.
    /// </summary>
    /// <param name="disk">The new drive.</param>
    /// <param name="before">The drive of the last visit as it was delivered.</param>
    /// <param name="written">What the user had written to that one.</param>
    /// <param name="kept">Files of the system that the user has changed, or that have the name of a file of the user. They stayed as they were.</param>
    /// <returns>The sectors to write to the new drive, as <see cref="BufferedDisk.TakeWritten"/> gives them.</returns>
    public static byte[] Renew(ReadOnlySpan<byte> disk, ReadOnlySpan<byte> before, ReadOnlySpan<byte> written, out IReadOnlyList<string> kept)
    {
        using BufferedDisk system = new BufferedDisk(MemoryMarshal.Cast<byte, short>(disk).ToArray());
        using BufferedDisk old = new BufferedDisk(MemoryMarshal.Cast<byte, short>(before).ToArray());
        SystemRecord record = SystemUpdate.RecordOf(old);
        old.PutWritten(written);
        kept = SystemUpdate.Run(system, old, record, true);
        using BufferedDisk renewed = new BufferedDisk(MemoryMarshal.Cast<byte, short>(disk).ToArray());
        if (renewed.SectorCount != old.SectorCount)
        {
            throw new InvalidDataException("The new drive has another size.");
        }
        renewed.Restore(old.Copy());
        return renewed.TakeWritten(renewed.SectorCount);
    }

    /// <summary>A message of the page, as the server gets it through the WebSocket.</summary>
    public void Receive(string json)
    {
        ClientMessage? message = null;
        try
        {
            message = JsonSerializer.Deserialize(json, WireInput.Default.ClientMessage);
        }
        catch (JsonException e)
        {
            _page.SendEvent(new NoticeEvent("notice", "error", "A message from this page could not be read: " + e.Message), WireJson.Default.NoticeEvent);
        }
        if (message is not null)
        {
            Host.Receive(_page, message);
        }
    }

    /// <returns>Seconds until there is something to do again.</returns>
    public double Tick()
    {
        return Host.Tick();
    }

    /// <summary>A frame for the page, or null.</summary>
    public byte[]? TakeFrame()
    {
        return _page.TakeFrame();
    }

    /// <summary>Events for the page, each as JSON.</summary>
    public string[] TakeEvents()
    {
        return [.. _page.TakeEvents()];
    }

    /// <summary>What the page asks at an address below /api. Never throws.</summary>
    /// <returns>JSON with the status, as in HTTP, and the body.</returns>
    public async Task<string> Ask(string method, string address, string body)
    {
        (int status, string answer) = await _requests.Answer(method, address, body);
        return "{\"status\":" + status + ",\"body\":" + (answer.Length == 0 ? "null" : answer) + "}";
    }

    /// <summary>The whole computer as it is now, to be kept by the page.</summary>
    /// <returns>The length of the text on the screen in four bytes, that text, and the packed computer.</returns>
    /// <exception cref="InvalidOperationException">There is nothing to keep, for a reason that the message tells.</exception>
    public async Task<byte[]> TakeMoment()
    {
        BufferedDisk disk = _drive.Disk ?? throw new InvalidOperationException("The system is still being prepared.");
        (MachineSnapshot snapshot, string screen) = await Host.Ask(() => Host.TakeSnapshot(disk));
        byte[] text = Encoding.UTF8.GetBytes(screen);
        byte[] length = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, text.Length);
        return [.. length, .. text, .. snapshot.Pack()];
    }

    /// <summary>Goes back to a moment.</summary>
    /// <param name="moment">What <see cref="TakeMoment"/> gave.</param>
    /// <param name="run">False: it stands still there.</param>
    /// <exception cref="InvalidDataException">These bytes are no moment.</exception>
    public async Task LoadMoment(byte[] moment, bool run)
    {
        BufferedDisk disk = _drive.Disk ?? throw new InvalidOperationException("The system is still being prepared.");
        ReadOnlySpan<byte> rest = moment;
        _ = Next(ref rest);
        MachineSnapshot snapshot = MachineSnapshot.Unpack(rest.ToArray());
        await Host.Ask(() =>
        {
            Host.RestoreSnapshot(snapshot, disk, run);
            return true;
        });
    }

    public FileBytes Download(string path, string form)
    {
        return _requests.Download(path, form);
    }

    public void Dispose()
    {
        Host.Dispose();
        _drive.Dispose();
    }

    private static ReadOnlySpan<byte> Next(ref ReadOnlySpan<byte> archive)
    {
        int length = archive.Length < sizeof(int) ? -1 : BinaryPrimitives.ReadInt32LittleEndian(archive);
        if (length < 0 || length > archive.Length - sizeof(int))
        {
            throw new InvalidDataException("The archive is damaged.");
        }
        ReadOnlySpan<byte> part = archive.Slice(sizeof(int), length);
        archive = archive[(sizeof(int) + length)..];
        return part;
    }
}
