using TernarySim.Core;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>
/// Drive H with one file that is looked at before and after every request. If the computer stopped there, this is what the
/// user would find.
/// </summary>
internal sealed class WatchedFolder : IHostFiles, IDisposable
{
    private readonly HostFolder _host;
    private readonly string _file;

    public WatchedFolder(string folder, string name, string old, HostLimits? limits = null)
    {
        _file = Path.Combine(folder, name);
        File.WriteAllText(_file, old);
        _host = new HostFolder(folder, limits);
        Seen.Add(old);
    }

    /// <summary>Everything the file has held, "(gone)" when it was not there.</summary>
    public List<string> Seen { get; } = [];

    public string Now => Seen[^1];

    public void Dispose()
    {
        _host.Dispose();
    }

    /// <summary>The names under which programs began new files.</summary>
    public List<string> Created { get; } = [];

    public int Open(string path, int mode, bool binary)
    {
        if (mode == 1)
        {
            Created.Add(path.ToUpperInvariant());
        }
        return Look(_host.Open(path, mode, binary));
    }

    public int Close(int handle) => Look(_host.Close(handle));

    public int Discard(int handle, bool alsoNew) => Look(_host.Discard(handle, alsoNew));

    public int Read(int handle, Span<short> destination) => _host.Read(handle, destination);

    public int Write(int handle, ReadOnlySpan<short> source) => Look(_host.Write(handle, source));

    public int Seek(int handle, int position) => _host.Seek(handle, position);

    public int Stat(string path, Span<short> entry) => _host.Stat(path, entry);

    public int List(string path, int index, Span<short> entry) => _host.List(path, index, entry);

    public int Delete(string path) => Look(_host.Delete(path));

    public int MakeDirectory(string path) => _host.MakeDirectory(path);

    public int RemoveDirectory(string path) => _host.RemoveDirectory(path);

    public int Rename(string from, string to) => Look(_host.Rename(from, to));

    public int Replace(string from, string to) => Look(_host.Replace(from, to));

    public int SetAttributes(string path, int attributes) => _host.SetAttributes(path, attributes);

    private int Look(int result)
    {
        string now = "(gone)";
        if (File.Exists(_file))
        {
            using FileStream file = new(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(file);
            now = reader.ReadToEnd();
        }
        if (now != Seen[^1])
        {
            Seen.Add(now);
        }
        return result;
    }
}
