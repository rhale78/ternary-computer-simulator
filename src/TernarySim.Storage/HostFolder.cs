using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using TernarySim.Core;
using TernarySim.Core.Binary;

namespace TernarySim.Storage;

/// <summary>
/// The host bridge's files (docs/spec/02-machine.md, k=7), confined to one folder. A path is taken apart and
/// rebuilt from checked names, never handed to the operating system as the program wrote it. Links are refused
/// wherever they point. Host names a TernDOS entry cannot hold are listed under a short alias, see <see cref="AliasOf"/>.
/// </summary>
public sealed class HostFolder : IHostFiles, IDisposable
{
    private const int MaxHandles = 81;

    /// <summary>What a file or folder takes on the computer even when it is empty.</summary>
    private const int EntrySize = 1024;

    /// <summary>Bytes written between two looks at the free space of the drive.</summary>
    private const long LookEvery = 1 << 20;

    /// <summary>Bytes that are looked at before a whole file is read to find out whether it is a text.</summary>
    private const int FirstLook = 1 << 16;

    private sealed class DiskFullException : IOException;

    private readonly object _gate = new();
    private readonly string _root;
    private readonly HostLimits _limits;
    private readonly OpenFile?[] _handles = new OpenFile?[MaxHandles + 1];
    private long _growth;
    private long _room;
    private long _sinceLook;
    private int _textInMemory;
    private string? _listedPath;
    private List<HostEntry> _listed = [];

    public HostFolder(string root, HostLimits? limits = null)
    {
        _limits = limits ?? new HostLimits();
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        Directory.CreateDirectory(_root);
        FileReplacement.RemoveLeftovers(_root);
    }

    private sealed record HostEntry(FileSystemInfo Info, string Name);

    public string Root => _root;

    /// <summary>For tests: what somebody else on the computer does between the check of the paths and their use.</summary>
    internal Action? AfterCheck { get; set; }

    /// <summary>For tests: the same while the folders on the way are held.</summary>
    internal Action? WhileHeld { get; set; }

    /// <summary>For tests: a new file is complete and about to take the place of the old one.</summary>
    internal Action? BeforeReplacing { get; set; }

    public int Open(string path, int mode, bool binary)
    {
        return Open(path, mode, binary ? HostForm.ByName : HostForm.ByContent);
    }

    public int Open(string path, int mode, HostForm form)
    {
        return Guard(() =>
        {
            int handle = Array.IndexOf(_handles, null, 1);
            if (handle < 0 || mode is < 0 or > 2 || form is < HostForm.ByContent or > HostForm.Trits)
            {
                // The path is still checked first, so a forbidden one always reads as denied.
                Resolve(path);
                return HostError.Failed;
            }
            string full = Resolve(path);
            if (Directory.Exists(full))
            {
                return HostError.Denied;
            }
            if (mode != 0 && Array.Exists(_handles, file => file is { CanWrite: true } && SameName(file.Path, full)))
            {
                // One writer at a time. Windows sees to that by itself, other systems do not.
                return HostError.Failed;
            }
            using HeldFolders held = Hold(full);
            Source source = mode == 1 ? Create(full) : new Source(full, mode, OpenBelow(_root, full, mode), null);
            try
            {
                // Changed 2026-12-25. What was no text became one all the same, and lost what does not fit into a text:
                // TryteFile.IsFor(full) ? new ProgramFile(this, source) : binary ? new BinaryFile(this, source) : new TextFile(this, source);
                _handles[handle] = FormOf(source, form) switch
                {
                    HostForm.Raw => new ProgramFile(this, source),
                    HostForm.Bytes => new BinaryFile(this, source),
                    HostForm.Trits => new TritsFile(this, source),
                    _ => new TextFile(this, source),
                };
            }
            catch
            {
                source.Replacement?.Dispose();
                source.Stream.Dispose();
                throw;
            }
            return handle;
        });
    }

    public int Form(int handle)
    {
        return Guard(() => Find(handle) is OpenFile file ? (int)file.Form : HostError.BadHandle);
    }

    /// <summary>What to take a file for: what the program wants, then what the name says, then what is in it.</summary>
    private HostForm FormOf(Source source, HostForm wanted)
    {
        if (wanted is not (HostForm.ByContent or HostForm.ByName))
        {
            return wanted;
        }
        if (TritFile.IsFor(source.Full))
        {
            return HostForm.Trits;
        }
        if (TryteFile.IsFor(source.Full))
        {
            return HostForm.Raw;
        }
        return wanted == HostForm.ByName || ByteFile.IsFor(source.Full) || !IsText(source.Stream) ? HostForm.Bytes : HostForm.Text;
    }

    /// <summary>
    /// Would the whole file come back as it was? A text that is too large for the memory counts as one after the first look;
    /// it cannot be opened as a text then.
    /// </summary>
    private bool IsText(FileStream stream)
    {
        int size = (int)Math.Min(stream.Length, FirstLook);
        bool all = size == stream.Length;
        while (true)
        {
            byte[] bytes = new byte[size];
            stream.Position = 0;
            int count = stream.ReadAtLeast(bytes, size, false);
            stream.Position = 0;
            ReadOnlySpan<byte> content = bytes.AsSpan(0, count);
            if (ByteText.MarkLength(content, out TextCode code) > 0 && code is TextCode.Utf16 or TextCode.Utf16BigEnd)
            {
                ByteText.Decode(content, code, out TextLoss loss);
                if (all || loss.Broken > 1)          // one may be a pair that is cut in the middle
                {
                    return loss.Broken == 0;
                }
            }
            else if (all || !ByteText.LooksLikeText(content, true))
            {
                return ByteText.LooksLikeText(content, !all);
            }
            if (stream.Length > _limits.Text - _textInMemory)
            {
                return true;
            }
            size = (int)stream.Length;
            all = true;
        }
    }

    public int Close(int handle)
    {
        return Guard(() =>
        {
            if (Find(handle) is not OpenFile file)
            {
                return HostError.BadHandle;
            }
            _handles[handle] = null;
            return file.Close();
        });
    }

    public int Discard(int handle, bool alsoNew)
    {
        return Guard(() =>
        {
            if (Find(handle) is not OpenFile file)
            {
                return HostError.BadHandle;
            }
            _handles[handle] = null;
            if (!file.Begun || (!file.Replaces && !alsoNew))
            {
                int result = file.Close();
                return file.Begun ? result : HostError.Failed;
            }
            file.Drop();
            return 0;
        });
    }

    /// <summary>
    /// Closes everything a program left open, for a reset or power-off of the machine. What was written is saved, but a file
    /// that was being replaced stays as it was, as on drive C.
    /// </summary>
    public void CloseAll()
    {
        for (int handle = 1; handle <= MaxHandles; handle++)
        {
            // Close(handle);  2026-12-24: half of a new file took the place of the old one.
            if (Find(handle) is OpenFile { Begun: true })
            {
                Discard(handle, false);
            }
            else
            {
                Close(handle);
            }
        }
    }

    public int Read(int handle, Span<short> destination)
    {
        lock (_gate)
        {
            try
            {
                return Find(handle) is OpenFile file ? file.Read(destination) : HostError.BadHandle;
            }
            catch (Exception error) when (ErrorCode(error) is int)
            {
                return ErrorCode(error)!.Value;
            }
        }
    }

    public int Write(int handle, ReadOnlySpan<short> source)
    {
        lock (_gate)
        {
            try
            {
                if (Find(handle) is not OpenFile file)
                {
                    return HostError.BadHandle;
                }
                if (!file.CanWrite)
                {
                    return HostError.Denied;
                }
                int position = file.Position;
                int result;
                try
                {
                    result = file.Write(source);
                }
                catch (Exception error) when (ErrorCode(error) is int)
                {
                    result = ErrorCode(error)!.Value;
                }
                if (result < 0)
                {
                    file.Missed(position + source.Length, result);
                }
                return result;
            }
            catch (Exception error) when (ErrorCode(error) is int)
            {
                return ErrorCode(error)!.Value;
            }
        }
    }

    /// <summary>A position past the end stops at the end, so files never get holes.</summary>
    public int Seek(int handle, int position)
    {
        return Guard(() =>
        {
            if (Find(handle) is not OpenFile file)
            {
                return HostError.BadHandle;
            }
            return position < 0 ? HostError.Failed : file.Seek(position);
        });
    }

    public int Stat(string path, Span<short> entry)
    {
        TfsEntry? found = null;
        int result = Guard(() =>
        {
            string full = Resolve(path);
            FileSystemInfo? info = Find(full);
            if (info is null)
            {
                return HostError.NotFound;
            }
            string name = ".";
            if (full != _root)
            {
                // The name as the host spells it, not as the program typed it.
                DirectoryInfo parent = new(Path.GetDirectoryName(full)!);
                name = ListedName(parent.EnumerateFileSystemInfos(info.Name).FirstOrDefault()?.Name ?? info.Name);
            }
            found = ToEntry(info, name);
            return 0;
        });
        found?.Write(entry);
        return result;
    }

    public int List(string path, int index, Span<short> entry)
    {
        TfsEntry? found = null;
        int result = Guard(() =>
        {
            string full = Resolve(path);
            if (index < 0 || File.Exists(full))
            {
                return HostError.Failed;
            }
            // Programs ask for entry 0, 1, 2...: one look at the folder serves the whole listing.
            if (index == 0 || _listedPath != full)
            {
                // The folder itself is held too, because leftovers are deleted in it.
                using HeldFolders held = Hold(Path.Combine(full, "x"));
                FileReplacement.RemoveLeftovers(full);
                _listed = Entries(full).FindAll(entry => !IsUnfinished(entry.Info.FullName));
                _listedPath = full;
            }
            if (index >= _listed.Count)
            {
                return 0;
            }
            found = ToEntry(_listed[index].Info, _listed[index].Name);
            return 1;
        });
        found?.Write(entry);
        return result;
    }

    public int Delete(string path)
    {
        return Guard(() =>
        {
            string full = Resolve(path);
            if (Directory.Exists(full))
            {
                return HostError.Denied;
            }
            if (!File.Exists(full))
            {
                return HostError.NotFound;
            }
            // Only Windows would refuse to delete a file that is read-only.
            if (IsOpen(full) || new FileInfo(full).IsReadOnly)
            {
                return HostError.Denied;
            }
            using HeldFolders held = Hold(full);
            long size = new FileInfo(full).Length;
            File.Delete(full);
            Shrink(size + EntrySize);
            return 0;
        });
    }

    public int MakeDirectory(string path)
    {
        return Guard(() =>
        {
            string full = Resolve(path);
            if (Path.Exists(full))
            {
                return HostError.Exists;
            }
            if (!Directory.Exists(Path.GetDirectoryName(full)))
            {
                return HostError.NotFound;
            }
            using HeldFolders held = Hold(full);
            Grow(EntrySize);
            Directory.CreateDirectory(full);
            return 0;
        });
    }

    public int RemoveDirectory(string path)
    {
        return Guard(() =>
        {
            string full = Resolve(path);
            if (full == _root)
            {
                return HostError.Denied;
            }
            if (!Directory.Exists(full))
            {
                return HostError.NotFound;
            }
            using HeldFolders held = Hold(full);
            Directory.Delete(full, false);
            Shrink(EntrySize);
            return 0;
        });
    }

    public int Rename(string from, string to)
    {
        return Guard(() =>
        {
            string source = Resolve(from);
            string target = Resolve(to);
            if (source == _root || target == _root || IsOpen(source))
            {
                return HostError.Denied;
            }
            bool isDirectory = Directory.Exists(source);
            if (!isDirectory && !File.Exists(source))
            {
                return HostError.NotFound;
            }
            if (Path.Exists(target) && !SameName(source, target))
            {
                return HostError.Exists;
            }
            if (SameName(source, target))
            {
                // Only the spelling changes, so the new one counts and not the one that was found.
                target = Resolve(to, true);
            }
            using HeldFolders held = Hold(source, target);
            if (isDirectory)
            {
                WhenFree(() => Directory.Move(source, target));
            }
            else
            {
                WhenFree(() => File.Move(source, target, false));
            }
            return 0;
        });
    }

    public int SetAttributes(string path, int attributes)
    {
        const FileAttributes known = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System;
        return Guard(() =>
        {
            string full = Resolve(path);
            FileSystemInfo? info = Find(full);
            if (info is null || full == _root || IsUnfinished(full))
            {
                return info is null ? HostError.NotFound : HostError.Denied;
            }
            using HeldFolders held = Hold(full);
            FileAttributes wanted = 0;
            wanted |= T3.GetTrit(attributes, 1) == 1 ? FileAttributes.ReadOnly : 0;
            wanted |= T3.GetTrit(attributes, 2) == 1 ? FileAttributes.Hidden : 0;
            wanted |= T3.GetTrit(attributes, 3) == 1 ? FileAttributes.System : 0;
            FileAttributes before = File.GetAttributes(full);
            File.SetAttributes(full, (before & ~known) | wanted);
            if ((File.GetAttributes(full) & known) == wanted)
            {
                return 0;
            }
            // Only Windows has all three; others leave out what they do not know, without a word.
            File.SetAttributes(full, before);
            return HostError.Denied;
        });
    }

    public int Replace(string from, string to)
    {
        return Guard(() =>
        {
            string source = Resolve(from);
            string target = Resolve(to);
            if (Directory.Exists(source) || Directory.Exists(target) || IsOpen(source) || IsOpen(target))
            {
                return HostError.Denied;
            }
            if (!File.Exists(source))
            {
                return HostError.NotFound;
            }
            // Only Windows would refuse this by itself.
            if (!SameName(source, target) && File.Exists(target) && new FileInfo(target).IsReadOnly)
            {
                return HostError.Denied;
            }
            using HeldFolders held = Hold(source, target);
            Settle(source);
            long replaced = !SameName(source, target) && File.Exists(target) ? new FileInfo(target).Length + EntrySize : 0;
            WhenFree(() => File.Move(source, SameName(source, target) ? target : FileReplacement.Spelled(target), true));
            Shrink(replaced);
            return 0;
        });
    }

    public void Dispose()
    {
        CloseAll();
    }

    /// <summary>
    /// Windows renames nothing that somebody has open, and a virus scanner or the search index looks into a new file for some milliseconds.
    /// So this tries again for about 0.3 seconds. What is really not allowed is refused after that.
    /// </summary>
    private static void WhenFree(Action move)
    {
        const int sharing = unchecked((int)0x80070020);
        for (int wait = 10; ; wait *= 2)
        {
            try
            {
                move();
                return;
            }
            catch (Exception error) when (OperatingSystem.IsWindows() && wait <= 160 && (error is UnauthorizedAccessException || error.HResult == sharing))
            {
                Thread.Sleep(wait);
            }
        }
    }

    /// <summary>A program has this file open, or one in this folder. As on drive C it cannot go away then.</summary>
    private bool IsOpen(string full)
    {
        string inside = full + Path.DirectorySeparatorChar;
        return IsUnfinished(full)
            || Array.Exists(_handles, file => file is not null && (SameName(file.Path, full) || file.Path.StartsWith(inside, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The second file of a <see cref="FileReplacement"/>, which programs should not know of.</summary>
    private bool IsUnfinished(string full)
    {
        return Array.Exists(_handles, file => file?.Hides(full) == true);
    }

    /// <summary>To be called when the paths are checked, before anything is done with them.</summary>
    private HeldFolders Hold(string path, string? second = null)
    {
        AfterCheck?.Invoke();
        HeldFolders held = new(_root, path, second);
        WhileHeld?.Invoke();
        return held;
    }

    private Source Create(string full)
    {
        if (!File.Exists(full))
        {
            Grow(EntrySize);
            try
            {
                return new Source(full, 1, OpenBelow(_root, full, 1), null);
            }
            catch
            {
                Shrink(EntrySize);
                throw;
            }
        }
        // The old one counts until it is gone: for a while both take up room.
        FileReplacement replacement = new(_root, full, OpenBelow(_root, full, 2));
        return new Source(full, 1, replacement.Stream, replacement);
    }

    /// <summary>The content of a file that is about to replace another one should be on the disk before its new name is.</summary>
    private static void Settle(string full)
    {
        try
        {
            using FileStream file = new(full, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            file.Flush(true);
        }
        catch (Exception error) when (ErrorCode(error) is int)
        {
            // Write-protected or in use: whether it can be moved is for the move to say.
        }
    }

    /// <summary>Called before the folder gets larger. Throws when programs have used up what they may.</summary>
    private void Grow(long bytes)
    {
        if (bytes <= 0)
        {
            Shrink(-bytes);
            return;
        }
        if (_growth + bytes > _limits.Growth)
        {
            throw new DiskFullException();
        }
        if (bytes > _room || _sinceLook > LookEvery)
        {
            _room = _limits.FreeSpace(_root) - _limits.Spare;
            _sinceLook = 0;
            if (bytes > _room)
            {
                throw new DiskFullException();
            }
        }
        _room -= bytes;
        _sinceLook += bytes;
        _growth += bytes;
    }

    private void Shrink(long bytes)
    {
        _growth -= bytes;
    }

    /// <summary>
    /// Opens a checked path and then looks where the file really is: since the check, somebody on the PC may have put a link
    /// in the place of a folder.
    /// </summary>
    /// <param name="mode">0 to read, 1 to begin a new or emptied file, 2 to read and write an old one.</param>
    /// <exception cref="UnauthorizedAccessException">It leads out of the folder by now, or the system does not allow it.</exception>
    public static FileStream OpenBelow(string root, string full, int mode)
    {
        FileStream stream = mode switch
        {
            0 => new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite),
            // FileMode.Create would empty the file before anybody has looked at it.
            1 => new FileStream(full, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read),
            _ => new FileStream(full, FileMode.Open, FileAccess.ReadWrite, FileShare.Read),
        };
        try
        {
            if (!OpenedFile.IsBelow(root, full, stream.SafeFileHandle))
            {
                throw new UnauthorizedAccessException("The file lies outside of the shared folder.");
            }
            if (mode == 1)
            {
                stream.SetLength(0);
            }
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Turns a program's path into a real one, or throws <see cref="UnauthorizedAccessException"/>.</summary>
    /// <param name="asTyped">Do not look for another spelling of the last name.</param>
    private string Resolve(string path, bool asTyped = false)
    {
        if (path.Length > 1 && IsSlash(path[0]) && IsSlash(path[1]))
        {
            throw new UnauthorizedAccessException("Network and device paths are not allowed.");
        }
        List<string> names = [];
        foreach (string part in path.Split('\\', '/'))
        {
            if (part is "" or ".")
            {
                continue;
            }
            if (part == "..")
            {
                if (names.Count == 0)
                {
                    throw new UnauthorizedAccessException("The path leaves the shared folder.");
                }
                names.RemoveAt(names.Count - 1);
                continue;
            }
            CheckName(part);
            names.Add(part);
        }

        string full = _root;
        for (int i = 0; i < names.Count; i++)
        {
            string name = names[i];
            string next = Path.Combine(full, asTyped && i == names.Count - 1 ? name : SpellingOf(full, name));
            FileSystemInfo? info = Find(next);
            if (name.Contains('~') && Directory.Exists(full))
            {
                List<HostEntry> aliased = Entries(full).FindAll(entry => entry.Name != entry.Info.Name && SameName(entry.Name, name));
                if (aliased.Count > (info is null ? 1 : 0))
                {
                    // A wrong guess could overwrite or delete the other file.
                    throw new UnauthorizedAccessException($"'{name}' stands for more than one file.");
                }
                if (aliased.Count == 1)
                {
                    info = aliased[0].Info;
                    next = Path.Combine(full, info.Name);
                }
            }
            if (info is not null && IsLink(info))
            {
                throw new UnauthorizedAccessException("Links are not followed.");
            }
            full = next;
        }
        // Windows drops a space at the end of a host name, and takes REPORT~1.TXT for the short name of another file.
        string final = Path.GetFullPath(full);
        if (!SameName(final, full))
        {
            throw new UnauthorizedAccessException($"The system takes '{full}' for '{final}'.");
        }
        // Cannot fail after the checks above; it is here so that a mistake in them stays harmless.
        if (!IsInside(_root, final))
        {
            throw new UnauthorizedAccessException("The path leaves the shared folder.");
        }
        return final;
    }

    /// <summary>True for the folder itself and everything below it.</summary>
    internal static bool IsInside(string root, string path)
    {
        // A drive root keeps its separator, also after TrimEndingDirectorySeparator. All other folders have none.
        string start = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        return path == root || path.StartsWith(start, StringComparison.Ordinal);
    }

    private static bool IsSlash(char c)
    {
        return c is '\\' or '/';
    }

    private static void CheckName(string name)
    {
        if (!IsPlainName(name))
        {
            throw new UnauthorizedAccessException($"'{name}' is not allowed.");
        }
    }

    /// <summary>The Windows rules, applied on every system: they are what keeps a name from meaning something else.</summary>
    public static bool IsPlainName(string name)
    {
        // A colon would be a drive letter or an alternate data stream; Windows drops a final dot or space.
        return name.Length > 0 && !name.Any(c => c < ' ' || ":<>\"|?*\\/".Contains(c)) && name[^1] is not ('.' or ' ') && !IsDeviceName(name);
    }

    private static bool IsDeviceName(string name)
    {
        // CON.txt and "CON .txt" are the console as much as CON is.
        int dot = name.IndexOf('.');
        string stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" or "CLOCK$")
        {
            return true;
        }
        return stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
            && (char.IsAsciiDigit(stem[3]) || stem[3] is '\u00B9' or '\u00B2' or '\u00B3');
    }

    private static bool IsLink(FileSystemInfo info)
    {
        return (info.Attributes & FileAttributes.ReparsePoint) != 0;
    }

    private static bool SameName(string a, string b)
    {
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The name as the folder has it. To TernDOS and Windows hello.c and HELLO.C are one file, to Linux they are two. (Added 2026-12-26.)
    /// </summary>
    /// <returns>The name itself when it is there in this spelling, or not at all.</returns>
    /// <exception cref="UnauthorizedAccessException">Several files differ only in case, and none of them is written like this.</exception>
    public static string SpellingOf(string folder, string name)
    {
        if (OperatingSystem.IsWindows() || Find(Path.Combine(folder, name)) is not null || !Directory.Exists(folder))
        {
            return name;
        }
        List<string> found = new DirectoryInfo(folder).EnumerateFileSystemInfos().Select(info => info.Name).Where(other => SameName(other, name)).ToList();
        return found.Count switch
        {
            0 => name,
            1 => found[0],
            _ => throw new UnauthorizedAccessException($"'{name}' stands for more than one file."),
        };
    }

    private static FileSystemInfo? Find(string full)
    {
        // The attributes of a dangling link still exist, while File.Exists would say no.
        FileInfo file = new(full);
        if ((int)file.Attributes == -1)
        {
            return null;
        }
        return (file.Attributes & FileAttributes.Directory) != 0 ? new DirectoryInfo(full) : file;
    }

    private static List<HostEntry> Entries(string directory)
    {
        return new DirectoryInfo(directory).EnumerateFileSystemInfos()
            .Where(info => !IsLink(info))
            .OrderBy(info => info.Name, StringComparer.OrdinalIgnoreCase)
            .Select(info => new HostEntry(info, ListedName(info.Name)))
            .ToList();
    }

    private static string ListedName(string hostName)
    {
        return TfsEntry.IsValidName(hostName) ? hostName : AliasOf(hostName);
    }

    /// <summary>
    /// "long file name.txt" becomes long_~ckdjg3.txt. The digits come from the whole name and from nothing else, so an alias
    /// that a program has kept never moves to another file when files come and go.
    /// </summary>
    internal static string AliasOf(string hostName)
    {
        // Without i, l, o and u, which are easily misread.
        const string Digits = "0123456789abcdefghjkmnpqrstvwxyz";
        string clean = string.Concat(hostName.Select(c => TfsEntry.IsNameCharacter(c) ? c : '_'));
        string extension = Path.GetExtension(clean);
        // With its dots, the start of CON.TAR.GZ would be taken for the device.
        string stem = clean[..^extension.Length].Replace('.', '_');
        byte[] hash = SHA256.HashData(MemoryMarshal.AsBytes(hostName.AsSpan()));
        string tail = "~" + string.Concat(hash.Take(6).Select(b => Digits[b % 32])) + extension[..Math.Min(extension.Length, 5)];
        return stem[..Math.Min(stem.Length, TfsEntry.NameLength - tail.Length)] + tail;
    }

    // Removed 2026-12-24: the number depended on the other files in the folder, so an alias could move to another file. See AliasOf.
    // private static string MakeAlias(string name, HashSet<string> used)
    // {
    //     string clean = string.Concat(name.Select(c => TfsEntry.IsNameCharacter(c) ? c : '_'));
    //     string extension = Path.GetExtension(clean);
    //     string stem = clean[..^extension.Length];
    //     extension = extension.Length > 5 ? extension[..5] : extension;
    //     for (int number = 1; ; number++)
    //     {
    //         string tail = $"~{number}{extension}";
    //         string alias = stem[..Math.Min(stem.Length, TfsEntry.NameLength - tail.Length)] + tail;
    //         if (!used.Contains(alias))
    //         {
    //             return alias;
    //         }
    //     }
    // }

    // 2026-12-25: replaced by TryteFile.IsFor, because the pictures of WIN (.PIC) hold trytes as well.
    // private static bool IsProgram(string name)
    // {
    //     return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    // }

    private static TfsEntry ToEntry(FileSystemInfo info, string name)
    {
        int attributes = 0;
        attributes += (info.Attributes & FileAttributes.Directory) != 0 ? TfsEntry.DirectoryAttribute : 0;
        attributes += (info.Attributes & FileAttributes.ReadOnly) != 0 ? TfsEntry.ReadOnlyAttribute : 0;
        attributes += (info.Attributes & FileAttributes.Hidden) != 0 ? TfsEntry.HiddenAttribute : 0;
        attributes += (info.Attributes & FileAttributes.System) != 0 ? TfsEntry.SystemAttribute : 0;
        long size = info is FileInfo file ? file.Length : 0;
        size = TryteFile.IsFor(info.Name) ? size / 2 : TritFile.IsFor(info.Name) ? TritFile.TrytesIn(size) : size;
        return new TfsEntry(name, attributes, 0, (int)Math.Min(size, T3.WordMax), info.LastWriteTime);
    }

    private OpenFile? Find(int handle)
    {
        return handle is > 0 and <= MaxHandles ? _handles[handle] : null;
    }

    private int Guard(Func<int> action)
    {
        lock (_gate)
        {
            try
            {
                return action();
            }
            catch (Exception error) when (ErrorCode(error) is int)
            {
                return ErrorCode(error)!.Value;
            }
        }
    }

    private static int? ErrorCode(Exception error)
    {
        return error switch
        {
            DiskFullException => HostError.DiskFull,
            InvalidDataException => HostError.Damaged,
            UnauthorizedAccessException => HostError.Denied,
            FileNotFoundException or DirectoryNotFoundException => HostError.NotFound,
            IOException or ArgumentException or NotSupportedException => HostError.Failed,
            _ => null,
        };
    }

    /// <param name="Full">The checked path.</param>
    /// <param name="Mode">0 to read, 1 begun, 2 to read and write.</param>
    /// <param name="Stream">What is read and written.</param>
    /// <param name="Replacement">Not null when there was a file, whose place this one takes when it is closed.</param>
    private sealed record Source(string Full, int Mode, FileStream Stream, FileReplacement? Replacement);

    private abstract class OpenFile(HostFolder folder, Source source)
    {
        /// <summary>Bytes of the file that this one replaces.</summary>
        private readonly long _replaced = source.Replacement is null ? 0 : new FileInfo(source.Full).Length;

        private int _wanted;
        private int _why;

        protected HostFolder Folder { get; } = folder;

        protected Source Source { get; } = source;

        protected FileStream Stream => Source.Stream;

        public abstract HostForm Form { get; }

        public bool CanWrite => Source.Mode != 0;

        /// <summary>Opened to be written from the start.</summary>
        public bool Begun => Source.Mode == 1;

        /// <summary>There was a file of this name before, and it is still there.</summary>
        public bool Replaces => Source.Replacement is not null;

        /// <summary>In trytes, as <see cref="Length"/>.</summary>
        public abstract int Position { get; }

        protected abstract int Length { get; }

        /// <summary>Bytes that count into the growth of the folder.</summary>
        protected virtual long Size => Stream.Length;

        public abstract int Read(Span<short> destination);

        public abstract int Write(ReadOnlySpan<short> source);

        public abstract int Seek(int position);

        /// <summary>Something did not fit. Unless the file gets that long after all, it is no replacement for the old one.</summary>
        public void Missed(int end, int why)
        {
            _wanted = Math.Max(_wanted, end);
            _why = why;
        }

        public string Path => Source.Full;

        public bool Hides(string full)
        {
            return Source.Replacement is FileReplacement beside && SameName(full, System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, beside.Name));
        }

        /// <returns>0, or the reason why the old file has stayed.</returns>
        public int Close()
        {
            if (Replaces && Length < _wanted)
            {
                Drop();
                return _why;
            }
            bool done = false;
            long size = Size;
            try
            {
                Save();
                size = Size;
                Source.Replacement?.Commit(Folder.BeforeReplacing);
                done = true;
                return 0;
            }
            finally
            {
                Release();
                Folder.Shrink(done ? _replaced : Source.Replacement?.Gone == true ? size : 0);
            }
        }

        /// <summary>What was written counts for nothing.</summary>
        public void Drop()
        {
            long size = Size;
            Release();
            if (Replaces)
            {
                Folder.Shrink(Source.Replacement?.Gone == true ? size : 0);
                return;
            }
            using HeldFolders held = Folder.Hold(Source.Full);
            if (File.Exists(Source.Full))
            {
                // Throws when the program has write-protected it. Then it stays, and counts.
                File.Delete(Source.Full);
                Folder.Shrink(size + EntrySize);
            }
        }

        /// <summary>Puts what is only in memory into the file.</summary>
        protected virtual void Save()
        {
        }

        protected virtual void Release()
        {
            Source.Replacement?.Dispose();
            Stream.Dispose();
        }

        /// <summary>Writes at the current position, if the disk may take what the file grows by.</summary>
        protected void Append(byte[] bytes)
        {
            Folder.Grow(Math.Max(0, Stream.Position + bytes.Length - Stream.Length));
            Stream.Write(bytes);
        }
    }

    private sealed class BinaryFile(HostFolder folder, Source source) : OpenFile(folder, source)
    {
        public override HostForm Form => HostForm.Bytes;

        public override int Position => (int)Stream.Position;

        protected override int Length => (int)Stream.Length;

        public override int Read(Span<short> destination)
        {
            byte[] bytes = new byte[destination.Length];
            int count = Stream.ReadAtLeast(bytes, bytes.Length, false);
            for (int i = 0; i < count; i++)
            {
                destination[i] = bytes[i];
            }
            return count;
        }

        public override int Write(ReadOnlySpan<short> source)
        {
            byte[] bytes = new byte[source.Length];
            for (int i = 0; i < bytes.Length; i++)
            {
                // Changed 2026-12-25. What is no byte was cut without a word: bytes[i] = unchecked((byte)source[i]);
                if (source[i] is < 0 or > 255)
                {
                    return HostError.Unfit;
                }
                bytes[i] = (byte)source[i];
            }
            Append(bytes);
            return bytes.Length;
        }

        public override int Seek(int position)
        {
            return (int)Stream.Seek(Math.Min(position, Stream.Length), SeekOrigin.Begin);
        }
    }

    /// <summary>Two little-endian bytes per tryte, as in <see cref="TryteFile"/>.</summary>
    private sealed class ProgramFile(HostFolder folder, Source source) : OpenFile(folder, source)
    {
        public override HostForm Form => HostForm.Raw;

        public override int Position => (int)(Stream.Position / 2);

        protected override int Length => (int)(Stream.Length / 2);

        public override int Read(Span<short> destination)
        {
            byte[] bytes = new byte[destination.Length * 2];
            int count = Stream.ReadAtLeast(bytes, bytes.Length, false) / 2;
            SectorImage.FromBytes(bytes, destination[..count]);
            return count;
        }

        public override int Write(ReadOnlySpan<short> source)
        {
            byte[] bytes = new byte[source.Length * 2];
            SectorImage.ToBytes(source, bytes);
            Append(bytes);
            return source.Length;
        }

        public override int Seek(int position)
        {
            return (int)(Stream.Seek(Math.Min(position, Stream.Length / 2) * 2, SeekOrigin.Begin) / 2);
        }
    }

    /// <summary>
    /// A file whose trytes have no fixed place on the disk, so the whole file is held in memory and saved on closing when
    /// it changed. What it will take on the disk counts into the growth of the folder at once.
    /// </summary>
    private abstract class HeldFile(HostFolder folder, Source source) : OpenFile(folder, source)
    {
        private short[] _content = [];
        private int _length;
        private int _position;
        private long _size;

        public override int Position => _position;

        protected override int Length => _length;

        protected override long Size => _size;

        protected bool Changed { get; private set; }

        protected int MemoryLeft => Folder._limits.Text - Folder._textInMemory;

        /// <summary>To be called at the end of the constructor.</summary>
        protected void Hold(short[] content)
        {
            _content = content;
            _length = content.Length;
            _size = Stream.Length;
            Folder._textInMemory += content.Length;
        }

        public override int Read(Span<short> destination)
        {
            int count = Math.Min(destination.Length, _length - _position);
            _content.AsSpan(_position, count).CopyTo(destination);
            _position += count;
            return count;
        }

        public override int Write(ReadOnlySpan<short> source)
        {
            if (!Takes(source))
            {
                return HostError.Unfit;
            }
            int end = _position + source.Length;
            int more = end - _content.Length;
            if (more > MemoryLeft)
            {
                return HostError.Failed;
            }
            long growth = GrowthOf(source, _content.AsSpan(_position, Math.Min(_length, end) - _position));
            Folder.Grow(growth);
            _size += growth;
            if (more > 0)
            {
                more = Math.Min(Math.Max(more, _content.Length), MemoryLeft);
                Folder._textInMemory += more;
                Array.Resize(ref _content, _content.Length + more);
            }
            source.CopyTo(_content.AsSpan(_position));
            _position = end;
            _length = Math.Max(_length, end);
            Changed |= source.Length > 0;
            return source.Length;
        }

        public override int Seek(int position)
        {
            _position = Math.Min(position, _length);
            return _position;
        }

        /// <summary>Can the file hold these trytes?</summary>
        protected abstract bool Takes(ReadOnlySpan<short> trytes);

        /// <summary>Bytes that the file gets longer when these trytes take the place of the old ones, which may be fewer.</summary>
        protected abstract long GrowthOf(ReadOnlySpan<short> trytes, ReadOnlySpan<short> old);

        /// <summary>The whole file as it belongs on the disk.</summary>
        protected abstract byte[] ToBytes(ReadOnlySpan<short> trytes);

        /// <summary>A new file has to be written even when it is empty.</summary>
        protected virtual bool IsSaved => Changed;

        protected override void Save()
        {
            if (!IsSaved)
            {
                return;
            }
            byte[] bytes = ToBytes(_content.AsSpan(0, _length));
            if (Begun)
            {
                Stream.Write(bytes);
            }
            else
            {
                // Changed 2026-12-24. Between the two lines the text was in memory only:
                // Stream.SetLength(0);
                // Stream.Write(bytes);
                using FileReplacement whole = new(Folder._root, Source.Full, Stream);
                whole.Stream.Write(bytes);
                whole.Commit(Folder.BeforeReplacing);
            }
            // A byte order mark and line ends of the other kind are gone now.
            Folder.Shrink(_size - bytes.Length);
            _size = bytes.Length;
        }

        protected override void Release()
        {
            Folder._textInMemory -= _content.Length;
            _content = [];
            base.Release();
        }
    }

    /// <summary>Text positions count characters, which have no fixed size in UTF-8.</summary>
    private sealed class TextFile : HeldFile
    {
        /// <summary>
        /// The lines of the file end with CR LF, or those of the one that it replaces. The machine sees only the LF; on the disk the text keeps its kind.
        /// </summary>
        private readonly bool _returns;

        public TextFile(HostFolder folder, Source source)
            : base(folder, source)
        {
            if (Stream.Length > MemoryLeft)
            {
                throw new IOException("The open text files are too large together; open this one as binary.");
            }
            using StreamReader reader = new(Stream, Encoding.UTF8, true, -1, true);
            string text = reader.ReadToEnd();
            int end = text.IndexOf('\n');
            _returns = source.Replacement?.OldLinesEndWithReturn() ?? (end > 0 && text[end - 1] == '\r');
            Hold(TryteText.Encode(text));
        }

        public override HostForm Form => HostForm.Text;

        /// <summary>A negative value is no character; it became a question mark until 2026-12-25.</summary>
        protected override bool Takes(ReadOnlySpan<short> trytes)
        {
            foreach (short c in trytes)
            {
                if (c < 0)
                {
                    return false;
                }
            }
            return true;
        }

        protected override long GrowthOf(ReadOnlySpan<short> trytes, ReadOnlySpan<short> old)
        {
            return SizeOf(trytes) - SizeOf(old);
        }

        /// <summary>Bytes in UTF-8.</summary>
        private long SizeOf(ReadOnlySpan<short> text)
        {
            long size = 0;
            foreach (short c in text)
            {
                size += c == '\n' && _returns ? 2 : c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
            }
            return size;
        }

        protected override byte[] ToBytes(ReadOnlySpan<short> trytes)
        {
            // Changed 2026-12-25. The line ends of Windows were lost: .Replace("\r\n", "\n")
            string text = TryteText.Decode(trytes).Replace("\r\n", "\n");
            return Encoding.UTF8.GetBytes(_returns ? text.Replace("\n", "\r\n") : text);
        }
    }

    /// <summary>Trits in bytes: the check sum in the head is known only when all is there.</summary>
    private sealed class TritsFile : HeldFile
    {
        public TritsFile(HostFolder folder, Source source)
            : base(folder, source)
        {
            if (TritFile.TrytesIn(Stream.Length) > MemoryLeft)
            {
                throw new IOException("The open files are too large together; open this one as bytes.");
            }
            if (Begun)
            {
                Hold([]);
                return;
            }
            byte[] bytes = new byte[Stream.Length];
            Stream.ReadExactly(bytes);
            Hold(TritFile.Read(bytes, out _));
        }

        public override HostForm Form => HostForm.Trits;

        protected override bool IsSaved => Begun || Changed;

        protected override bool Takes(ReadOnlySpan<short> trytes)
        {
            return true;
        }

        protected override long GrowthOf(ReadOnlySpan<short> trytes, ReadOnlySpan<short> old)
        {
            return TritFile.BytesFor(Length + trytes.Length - old.Length) - TritFile.BytesFor(Length);
        }

        protected override byte[] ToBytes(ReadOnlySpan<short> trytes)
        {
            return TritFile.Write(trytes);
        }
    }
}
