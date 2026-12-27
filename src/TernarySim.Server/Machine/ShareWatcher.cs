using TernarySim.Server.Debug;

namespace TernarySim.Server.Machine;

/// <summary>Tells when something in the shared folder changed, once per burst of changes.</summary>
public sealed class ShareWatcher : IDisposable
{
    private const int QuietMs = 200;

    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private readonly SharedFolder _share;
    private readonly Action<string> _changed;
    private string? _path;

    /// <param name="share">Folder to watch.</param>
    /// <param name="changed">Gets the H:\ path of the changed file, or of the folder when there were several.</param>
    public ShareWatcher(SharedFolder share, Action<string> changed)
    {
        _share = share;
        _changed = changed;
        _timer = new Timer((object? _) => Report());
        _watcher = new FileSystemWatcher(share.Root) { IncludeSubdirectories = true };
        _watcher.Changed += (object _, FileSystemEventArgs e) => Note(e.FullPath);
        _watcher.Created += (object _, FileSystemEventArgs e) => Note(e.FullPath);
        _watcher.Deleted += (object _, FileSystemEventArgs e) => Note(e.FullPath);
        _watcher.Renamed += (object _, RenamedEventArgs e) => Note(e.FullPath);
        _watcher.Error += (object _, ErrorEventArgs _) => Note(share.Root);
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _timer.Dispose();
    }

    private void Note(string path)
    {
        string? before = Interlocked.CompareExchange(ref _path, path, null);
        if (before is not null && before != path)
        {
            _path = _share.Root;
        }
        try
        {
            _timer.Change(QuietMs, Timeout.Infinite);
        }
        catch (ObjectDisposedException)
        {
            // A last change while the server stops.
        }
    }

    private void Report()
    {
        string? path = Interlocked.Exchange(ref _path, null);
        if (path is not null)
        {
            _changed(_share.ToDrivePath(path));
        }
    }
}
