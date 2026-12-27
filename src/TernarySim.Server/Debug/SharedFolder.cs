using TernarySim.Storage;

namespace TernarySim.Server.Debug;

/// <summary>Turns H:\ paths from the browser into real paths and refuses everything outside of the shared folder.</summary>
public sealed class SharedFolder
{
    public SharedFolder(string root)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    /// <summary>For tests: what somebody on the PC does between the check of a path and the work with it.</summary>
    internal Action? AfterCheck { get; set; }

    /// <summary>For tests: a new file is complete and about to take the place of the old one.</summary>
    internal Action? BeforeReplacing { get; set; }

    /// <summary>Keeps the folders on the way to a checked path in their place while something is done with it by name.</summary>
    /// <exception cref="UnauthorizedAccessException">One of them leads somewhere else by now.</exception>
    public HeldFolders Hold(string real)
    {
        AfterCheck?.Invoke();
        return new HeldFolders(Root, real);
    }

    /// <returns>Null when the path is not on drive H or would leave the folder.</returns>
    public string? TryResolve(string path)
    {
        if (!path.StartsWith("H:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        string current = Root;
        foreach (string part in path[2..].Split('\\', '/'))
        {
            if (part.Length == 0 || part == ".")
            {
                continue;
            }
            if (!HostFolder.IsPlainName(part))
            {
                return null;
            }
            try
            {
                current = Path.Combine(current, HostFolder.SpellingOf(current, part));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Several files differ only in case, or the folder cannot be read.
                return null;
            }
            // A link inside the folder could point anywhere.
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return null;
            }
        }
        // Windows takes REPORT~1.TXT for the short name of another file.
        return Path.GetFullPath(current).Equals(current, StringComparison.OrdinalIgnoreCase) ? current : null;
    }

    public string ToDrivePath(string realPath)
    {
        string relative = Path.GetRelativePath(Root, realPath);
        return relative == "." ? @"H:\" : @"H:\" + relative.Replace('/', '\\');
    }

    // Removed 2026-12-24: the machine's bridge to the same folder knew more forbidden names. Both now ask HostFolder.IsPlainName.
    // private static readonly char[] Forbidden = [':', '*', '?', '"', '<', '>', '|'];
    // private static bool IsDeviceName(string part)
    // {
    //     string name = part.Split('.')[0].TrimEnd().ToUpperInvariant();
    //     return name is "CON" or "PRN" or "AUX" or "NUL"
    //         || (name.Length == 4 && (name.StartsWith("COM") || name.StartsWith("LPT")) && char.IsAsciiDigit(name[3]));
    // }
}
