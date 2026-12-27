using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TernarySim.Storage;

/// <summary>Tells where an open file really is. A path can lead somewhere else from one moment to the next, an open file stays the same.</summary>
internal static partial class OpenedFile
{
    // FILE_FLAG_BACKUP_SEMANTICS. Windows opens a folder only with it.
    private const FileOptions FolderOption = (FileOptions)0x02000000;

    // VOLUME_NAME_NT. The other kinds of names do not exist for every drive.
    private const uint DeviceName = 2;

    private const int LongestPath = 32768;

    /// <summary>On Linux a link to every file this process has open.</summary>
    private const string ProcessFiles = "/proc/self/fd/";

    /// <summary>False when the file lies outside of the folder. Always true where the drive does not tell.</summary>
    /// <param name="path">The name it was opened by.</param>
    public static bool IsBelow(string folder, string path, SafeFileHandle file)
    {
        if (!OperatingSystem.IsWindows())
        {
            // 2026-12-26: was always true here. macOS has no /proc, so there the name is followed once more, right after the opening.
            string? where = File.ResolveLinkTarget(ProcessFiles + file.DangerousGetHandle(), false)?.FullName ?? RealPath(path);
            return RealPath(folder) is not string top || (where is not null && HostFolder.IsInside(top, where));
        }
        using SafeFileHandle opened = OpenFolder(folder, FileShare.ReadWrite | FileShare.Delete);
        return RealPath(opened) is not string root || (RealPath(file) is string real && HostFolder.IsInside(root, real));
    }

    public static SafeFileHandle OpenFolder(string folder, FileShare share)
    {
        return File.OpenHandle(folder, FileMode.Open, FileAccess.Read, share, FolderOption);
    }

    /// <summary>The path without links and short names, or null when the drive does not tell.</summary>
    public static string? RealPath(SafeFileHandle handle)
    {
        char[] buffer = new char[LongestPath];
        uint length = GetFinalPathName(handle, buffer, LongestPath, DeviceName);
        return length is 0 or > LongestPath ? null : new string(buffer, 0, (int)length);
    }

    /// <summary>The same for a name, on other systems than Windows. Null when it leads nowhere.</summary>
    public static string? RealPath(string path)
    {
        nint found = FollowPath(path, 0);
        if (found == 0)
        {
            return null;
        }
        try
        {
            return Marshal.PtrToStringUTF8(found);
        }
        finally
        {
            Free(found);
        }
    }

    [LibraryImport("libc", EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint FollowPath(string path, nint buffer);

    [LibraryImport("libc", EntryPoint = "free")]
    private static partial void Free(nint memory);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathName(SafeFileHandle file, [Out] char[] path, uint length, uint flags);
}
