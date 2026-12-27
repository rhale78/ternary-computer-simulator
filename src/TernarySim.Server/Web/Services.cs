using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Storage;

namespace TernarySim.Server.Web;

/// <summary>What the endpoints work with.</summary>
public sealed record Services(
    ServerOptions Options,
    MachineHost Host,
    DriveC Drive,
    SharedFolder Share,
    HostFolder HostFiles,
    SourceStore Sources,
    AppDatabase Database,
    ShareWatcher Watcher,
    ILogger Log) : IDisposable
{
    public void Dispose()
    {
        Watcher.Dispose();
        HostFiles.Dispose();
        Drive.Dispose();
        Database.Dispose();
    }
}
