using System.Text;
using TernarySim.Core;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Web;

/// <summary>
/// Files of drive C (inside the disk image) and drive H (the shared folder) for the browser. Contents cross the border
/// the way the host bridge does it: programs as two bytes per tryte, pictures and data as bytes, everything else as UTF-8,
/// unless a form is asked for (<see cref="FileForms"/>).
/// </summary>
public sealed class FileStore(SharedFolder share, DriveC drive, MachineHost host)
{
    private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>Bytes of a file that the page can show: as many as it can send back. A download has no limit.</summary>
    private const long MaxShown = TernaryServer.MaxBodyBytes;

    public async Task<FileEntryDto[]> List(string path)
    {
        if (path.Length == 0)
        {
            return
            [
                new FileEntryDto("C:", @"C:\", true, 0, "", await IsOn()),
                new FileEntryDto("H:", @"H:\", true, 0, "", false),
            ];
        }
        if (IsHost(path))
        {
            DirectoryInfo folder = new DirectoryInfo(Real(path));
            if (!folder.Exists)
            {
                throw ApiException.NotFound($"There is no folder {path}.");
            }
            return folder.EnumerateFileSystemInfos()
                .Where((FileSystemInfo f) => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .Select((FileSystemInfo f) => new FileEntryDto(
                    f.Name, share.ToDrivePath(f.FullName), f is DirectoryInfo, f is FileInfo file ? file.Length : 0,
                    f.LastWriteTime.ToString(TimeFormat), f.Attributes.HasFlag(FileAttributes.ReadOnly) && f is FileInfo))
                .OrderByDescending((FileEntryDto f) => f.Directory).ThenBy((FileEntryDto f) => f.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        bool on = await IsOn();
        string prefix = path.TrimEnd('\\') + "\\";
        return OnDisk(path, (TfsVolume volume) => volume.List(path)
            .Select((TfsEntry e) => new FileEntryDto(e.Name, prefix + e.Name, e.IsDirectory, e.Size, e.Stamp.ToString(TimeFormat), on || e.IsReadOnly))
            .OrderByDescending((FileEntryDto f) => f.Directory).ThenBy((FileEntryDto f) => f.Name, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    /// <summary>A whole file in the form that was asked for, or as its name says. What does not fit its name comes as .TRB.</summary>
    /// <param name="shown">For the page and not for a download, so there is a limit on drive C as well.</param>
    public FileBytes Read(string path, TransferForm form, bool shown)
    {
        FileBytes file;
        if (IsHost(path))
        {
            byte[] bytes = Read(path);
            file = form == TransferForm.ByName
                ? new FileBytes(bytes, FileForms.NameOnHost(path, bytes))
                : FileForms.FromDisk(path, FileForms.FromHost(path, bytes), form);
        }
        else
        {
            short[] trytes = OnDisk(path, (TfsVolume volume) => volume.ReadFile(path));
            file = FileForms.FromDisk(path, trytes, form);
        }
        return shown ? Showable(path, file) : file;
    }

    /// <summary>The bytes of a file of drive H as they are. For the page and for conversions, so not for large files.</summary>
    public byte[] Read(string path)
    {
        using Stream file = Open(path);
        if (file.Length > MaxShown)
        {
            throw ApiException.TooLarge($"{path} has more than {MaxShown >> 20} MB, which is too much to show. Download works.");
        }
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static FileBytes Showable(string path, FileBytes file)
    {
        return file.Bytes.Length <= MaxShown ? file : throw ApiException.TooLarge($"{path} has more than {MaxShown >> 20} MB, which is too much to show. Download works.");
    }

    /// <summary>The same bytes for a download. The file is not read into memory.</summary>
    public Stream Open(string path)
    {
        string real = Real(path);
        if (!File.Exists(real))
        {
            throw ApiException.NotFound($"There is no file {path}.");
        }
        try
        {
            using HeldFolders held = share.Hold(real);
            return HostFolder.OpenBelow(share.Root, real, 0);
        }
        catch (Exception e) when (IsRefusal(e))
        {
            throw Refused(path);
        }
    }

    /// <param name="form">What the bytes stand for. Drive H keeps them as they are, but only when they are that.</param>
    public async Task Write(string path, byte[] bytes, TransferForm form = TransferForm.ByName)
    {
        if (IsHost(path))
        {
            string real = Real(path);
            if (real == share.Root || Directory.Exists(real))
            {
                throw ApiException.Bad($"{path} is a folder.");
            }
            if (!Directory.Exists(Path.GetDirectoryName(real)))
            {
                throw ApiException.NotFound($"The folder for {path} does not exist.");
            }
            if (form != TransferForm.ByName)
            {
                FileForms.ToDisk(path, bytes, form);
            }
            try
            {
                using HeldFolders held = share.Hold(real);
                FileReplacement.Write(share.Root, real, bytes, share.BeforeReplacing);
            }
            catch (Exception e) when (IsRefusal(e))
            {
                throw Refused(path);
            }
            return;
        }
        short[] trytes = FileForms.ToDisk(path, bytes, form);
        await ChangeDisk(path, (TfsVolume volume) => volume.WriteFile(path, trytes, DateTime.Now));
    }

    public async Task MakeFolder(string path)
    {
        if (!IsHost(path))
        {
            await ChangeDisk(path, (TfsVolume volume) => volume.MakeDirectory(path));
            return;
        }
        string real = Real(path);
        if (Directory.Exists(real) || File.Exists(real))
        {
            throw ApiException.Conflict($"{path} exists already.");
        }
        if (!Directory.Exists(Path.GetDirectoryName(real)))
        {
            throw ApiException.NotFound($"The folder for {path} does not exist.");
        }
        try
        {
            using HeldFolders held = share.Hold(real);
            Directory.CreateDirectory(real);
        }
        catch (Exception e) when (IsRefusal(e))
        {
            throw Refused(path);
        }
    }

    public async Task Delete(string path)
    {
        if (IsHost(path))
        {
            string real = Real(path);
            if (real == share.Root)
            {
                throw ApiException.Bad("The shared folder itself cannot be deleted.");
            }
            bool isFile = File.Exists(real);
            if (!isFile && !Directory.Exists(real))
            {
                throw ApiException.NotFound($"There is no file {path}.");
            }
            try
            {
                if (!isFile && Directory.EnumerateFileSystemEntries(real).Any())
                {
                    throw ApiException.Conflict($"{path} is not empty.");
                }
                if (isFile && new FileInfo(real).IsReadOnly)
                {
                    // Only Windows would refuse this by itself.
                    throw Refused(path);
                }
                using HeldFolders held = share.Hold(real);
                if (isFile)
                {
                    File.Delete(real);
                }
                else
                {
                    Directory.Delete(real);
                }
            }
            catch (Exception e) when (IsRefusal(e))
            {
                throw Refused(path);
            }
            return;
        }
        await ChangeDisk(path, (TfsVolume volume) => volume.Delete(path));
    }

    public static bool IsHost(string path)
    {
        return path.StartsWith("H:", StringComparison.OrdinalIgnoreCase);
    }

    // 2026-12-25: replaced by TryteFile.IsFor, because the pictures of WIN (.PIC) hold trytes as well.
    // private static bool IsProgram(string path)
    // {
    //     return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    // }

    private string Real(string path)
    {
        return share.TryResolve(path) ?? throw ApiException.Bad($"'{path}' is not a path inside the shared folder.");
    }

    private static bool IsRefusal(Exception e)
    {
        return e is IOException or UnauthorizedAccessException;
    }

    /// <summary>The system's own words name the real path and may be in any language, so they stay out.</summary>
    private static ApiException Refused(string path)
    {
        return ApiException.Conflict($"This computer does not allow that for {path}: it is write-protected, used by another program, or was just moved, or the disk is full.");
    }

    private Task<bool> IsOn()
    {
        return host.Ask(() => host.Powered);
    }

    private static void CheckDrive(string path)
    {
        if (!path.StartsWith("C:", StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.Bad($"'{path}' does not start with C: or H:.");
        }
    }

    private T OnDisk<T>(string path, Func<TfsVolume, T> work)
    {
        CheckDrive(path);
        BufferedDisk disk = drive.Disk ?? throw ApiException.Conflict("Drive C is still being prepared.");
        try
        {
            return work(TfsVolume.Open(disk));
        }
        catch (TfsException e)
        {
            throw ApiException.NotFound(e.Message);
        }
    }

    /// <summary>
    /// The kernel keeps parts of the disk in memory and would overwrite our changes, so C can only be changed while the
    /// machine is off. Doing it on the machine thread keeps it off until we are done; the disk is in memory, so it is quick.
    /// </summary>
    private async Task ChangeDisk(string path, Action<TfsVolume> work)
    {
        // First, or a path of drive D would be told that drive C is in use.
        CheckDrive(path);
        await host.Ask(() =>
        {
            if (host.Powered)
            {
                throw ApiException.Conflict("Drive C can only be changed while the machine is switched off. Drive H works at any time.");
            }
            return OnDisk(path, (TfsVolume volume) =>
            {
                work(volume);
                return true;
            });
        });
        host.Broadcast(new FilesChangedEvent("filesChanged", path), WireJson.Default.FilesChangedEvent);
    }
}
