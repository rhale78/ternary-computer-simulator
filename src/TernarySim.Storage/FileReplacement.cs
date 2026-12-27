using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace TernarySim.Storage;

/// <summary>
/// New content for a file that exists. It is written to a second file beside the old one, which takes the place of the old
/// one in a single step when it is complete. Whatever stops the program or the computer before, the old file is still there.
/// </summary>
/// <remarks>
/// When the computer itself stops, the unfinished file stays behind as <c>SAVE????????.$$$</c>, until
/// <see cref="RemoveLeftovers"/> finds it. A file called <c>KEEP????????.$$$</c> is complete, and what it was to be copied
/// into may not be: that one is left for the user.
/// </remarks>
public sealed partial class FileReplacement : IDisposable
{
    private static readonly DateTime Started = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    private readonly string _root;
    private readonly string _full;
    private string _beside;
    private readonly FileStream _old;
    private bool _keep;

    /// <param name="root">The shared folder.</param>
    /// <param name="full">A checked path below it.</param>
    /// <param name="old">The old file, open for writing, so that nobody else changes it in the meantime. It is closed here.</param>
    public FileReplacement(string root, string full, FileStream old)
    {
        _root = root;
        _full = full;
        _old = old;
        _beside = Path.Combine(Path.GetDirectoryName(full)!, $"SAVE{RandomNumberGenerator.GetHexString(8)}.$$$");
        try
        {
            Stream = new FileStream(_beside, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
        }
        catch
        {
            old.Dispose();
            throw;
        }
        try
        {
            if (!OpenedFile.IsBelow(root, _beside, Stream.SafeFileHandle))
            {
                throw new UnauthorizedAccessException("The file lies outside of the shared folder.");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The new content.</summary>
    public FileStream Stream { get; }

    /// <summary>The first line of the old text ends with CR LF, as Windows writes it.</summary>
    internal bool OldLinesEndWithReturn()
    {
        byte[] head = new byte[65536];
        _old.Position = 0;
        int length = _old.ReadAtLeast(head, head.Length, false);
        int end = head.AsSpan(0, length).IndexOf((byte)'\n');
        return end > 0 && head[end - 1] == '\r';
    }

    /// <summary>The name of the second file, which nobody needs to see.</summary>
    public string Name => Path.GetFileName(_beside);

    /// <summary>After <see cref="Dispose"/>: the second file takes up no room any more.</summary>
    public bool Gone => !File.Exists(_beside);

    /// <summary>Writes a whole file, which may exist or not.</summary>
    /// <param name="root">The shared folder.</param>
    /// <param name="full">A checked path below it.</param>
    /// <param name="bytes">All of the new content.</param>
    /// <param name="complete">For tests: called when the old file is about to be replaced.</param>
    public static void Write(string root, string full, byte[] bytes, Action? complete = null)
    {
        if (!File.Exists(full))
        {
            using FileStream file = HostFolder.OpenBelow(root, full, 1);
            file.Write(bytes);
            return;
        }
        using FileReplacement replacement = new(root, full, HostFolder.OpenBelow(root, full, 2));
        replacement.Stream.Write(bytes);
        replacement.Commit(complete);
    }

    /// <summary>
    /// Deletes what is left in a folder from a time when the simulator or the computer stopped in the middle. Files of a
    /// simulator that still runs are younger than this one, or open.
    /// </summary>
    internal static void RemoveLeftovers(string folder)
    {
        try
        {
            foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles("SAVE*.$$$"))
            {
                if (Unfinished().IsMatch(file.Name) && file.LastWriteTimeUtc < Started)
                {
                    Remove(file);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // It is only tidying up.
        }
    }

    private static void Remove(FileInfo file)
    {
        try
        {
            file.Delete();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Another simulator is writing it.
        }
    }

    [GeneratedRegex(@"^SAVE[0-9A-F]{8}\.\$\$\$\z")]
    private static partial Regex Unfinished();

    /// <summary>The path with the name as the file has it: x.txt that takes the place of X.TXT is called X.TXT.</summary>
    internal static string Spelled(string full)
    {
        string name = Path.GetFileName(full);
        FileInfo? found = new DirectoryInfo(Path.GetDirectoryName(full)!).EnumerateFiles(name)
            .FirstOrDefault(file => string.Equals(file.Name, name, StringComparison.OrdinalIgnoreCase));
        return found?.FullName ?? full;
    }

    /// <summary>The new content is complete: it takes the place of the old one. If that throws, the old file is still there.</summary>
    public void Commit(Action? complete = null)
    {
        // Without this the new name could reach the disk before the content does.
        Stream.Flush(true);
        Stream.Dispose();
        TakeOver();
        complete?.Invoke();
        _old.Dispose();
        using HeldFolders held = new(_root, _full);
        try
        {
            File.Move(_beside, Spelled(_full), true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Windows does not give a name away while another program has the file open, even if it only reads.
            CopyOver();
        }
    }

    /// <summary>Without <see cref="Commit"/> the new content is thrown away.</summary>
    public void Dispose()
    {
        Stream.Dispose();
        _old.Dispose();
        if (_keep)
        {
            return;
        }
        try
        {
            File.Delete(_beside);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A virus scanner may look at it just now. The old file is what counts.
        }
    }

    private void TakeOver()
    {
        const FileAttributes known = FileAttributes.Hidden | FileAttributes.System;
        FileAttributes attributes = File.GetAttributes(_full) & known;
        if (attributes != 0)
        {
            File.SetAttributes(_beside, File.GetAttributes(_beside) | attributes);
        }
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(_beside, File.GetUnixFileMode(_full));
        }
    }

    private void CopyOver()
    {
        string kept = Path.Combine(Path.GetDirectoryName(_beside)!, "KEEP" + Path.GetFileName(_beside)[4..]);
        File.Move(_beside, kept);
        _beside = kept;
        using FileStream source = new(_beside, FileMode.Open, FileAccess.Read, FileShare.Read);
        using FileStream target = HostFolder.OpenBelow(_root, _full, 2);
        // From here on the second file is the only one that is surely complete.
        _keep = true;
        source.CopyTo(target);
        target.SetLength(source.Length);
        target.Flush(true);
        _keep = false;
    }
}
