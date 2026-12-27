using Microsoft.Win32.SafeHandles;

namespace TernarySim.Storage;

/// <summary>
/// Keeps every folder on the way to a path in its place while something is done by its name. A folder that is open
/// without the right to delete it can neither be renamed nor replaced by a link, and each one is looked at after it was
/// opened: it must be where its name says.
/// </summary>
/// <remarks>
/// Not full protection: Windows can turn an empty folder into a link in place, open or not. A program on the computer
/// itself that empties a held folder and turns it, between the look and the work, still leads the work outside, also a
/// deletion. It needs the rights of the same user, so it could do that work by itself; programs in the machine cannot make
/// links. What lies above the shared folder is up to its owner. Other systems than Windows do not hold a folder by opening
/// it; there each folder is only looked at once more, right before the work.
/// </remarks>
public sealed class HeldFolders : IDisposable
{
    private readonly List<SafeFileHandle> _handles = [];

    /// <param name="root">The shared folder.</param>
    /// <param name="path">A checked path below it. The folders that contain it are held, it is not.</param>
    /// <param name="second">Another one, for work with two names.</param>
    /// <exception cref="UnauthorizedAccessException">One of the folders is somewhere else by now.</exception>
    public HeldFolders(string root, string path, string? second = null)
    {
        try
        {
            Hold(root, path);
            if (second is not null)
            {
                Hold(root, second);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (SafeFileHandle handle in _handles)
        {
            handle.Dispose();
        }
        _handles.Clear();
    }

    private void Hold(string root, string path)
    {
        if (path.Length <= root.Length)
        {
            return;
        }
        string folder = root;
        string? expected = RealPath(root);
        string[] names = path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in names[..^1])
        {
            folder = Path.Combine(folder, name);
            string? real = RealPath(folder);
            if (expected is null || real is null)
            {
                // This drive does not tell where its files are.
                continue;
            }
            expected = Path.Combine(expected, name);
            if (!string.Equals(real, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException($"'{folder}' leads somewhere else now.");
            }
        }
    }

    /// <summary>Where a folder is. On Windows it is held from now on.</summary>
    private string? RealPath(string folder)
    {
        return OperatingSystem.IsWindows() ? OpenedFile.RealPath(Open(folder)) : OpenedFile.RealPath(folder);
    }

    private SafeFileHandle Open(string folder)
    {
        SafeFileHandle handle = OpenedFile.OpenFolder(folder, FileShare.ReadWrite);
        _handles.Add(handle);
        return handle;
    }
}
