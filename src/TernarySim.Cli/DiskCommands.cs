using TernarySim.Storage;

namespace TernarySim.Cli;

/// <summary>tern disk: looks into and changes TFS disk images without starting the machine.</summary>
internal static class DiskCommands
{
    /// <summary>TernDOS cannot use longer ones.</summary>
    private const int LongestPath = 162;

    public const string Usage =
        """
        tern disk ls     image [path]
        tern disk get    image path [file] [--binary]     prints text when no file is given
        tern disk put    image file [path] [--binary]
        tern disk rm     image path [-r]
        tern disk mkdir  image path
        tern disk check  image
        tern disk format image [--label name] [--force]   makes an empty disk

        Files are UTF-8 text, except .EXE (two bytes per tryte) and .BIN .DAT .BMP .PNG .WAV
        .ZIP .GZ .TAR .JPG .GIF .PDF or --binary (one byte per tryte).
        Changing an image needs the machine that uses it to be off.
        """;

    private enum FileKind
    {
        Text,
        Bytes,
        Trytes,
    }

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        try
        {
            if (arguments.Count == 0)
            {
                throw new UsageException("What should happen to the disk?");
            }
            List<string> rest = arguments.Skip(1).ToList();
            return arguments[0].ToLowerInvariant() switch
            {
                "ls" or "dir" => List(CommandArguments.Parse(rest, [], []).Expect(1, 2), output),
                "get" => Get(CommandArguments.Parse(rest, ["--binary"], []).Expect(2, 3), output),
                "put" => Put(CommandArguments.Parse(rest, ["--binary"], []).Expect(2, 3), output),
                "rm" => Remove(CommandArguments.Parse(rest, ["-r"], []).Expect(2, 2)),
                "mkdir" => MakeDirectory(CommandArguments.Parse(rest, [], []).Expect(2, 2)),
                "check" => Check(CommandArguments.Parse(rest, [], []).Expect(1, 1), output),
                "format" => Format(CommandArguments.Parse(rest, ["--force"], ["--label"]).Expect(1, 1), output),
                _ => throw new UsageException($"Unknown disk command '{arguments[0]}'."),
            };
        }
        catch (UsageException error)
        {
            errors.WriteLine(error.Message);
            errors.WriteLine();
            errors.WriteLine(Usage);
            return 2;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            errors.WriteLine($"tern: {error.Message}");
            return 1;
        }
    }

    private static int List(CommandArguments arguments, TextWriter output)
    {
        using DiskFile disk = new(arguments.At(0)!, readOnly: true);
        TfsVolume volume = TfsVolume.Open(disk);
        IReadOnlyList<TfsEntry> entries = volume.List(arguments.At(1) ?? "\\");
        foreach (TfsEntry entry in entries.OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
        {
            string size = entry.IsDirectory ? "<DIR>" : entry.Size.ToString();
            string stamp = entry.Stamp == default ? "" : entry.Stamp.ToString("yyyy-MM-dd HH:mm:ss");
            output.WriteLine($"{entry.Name,-16} {size,10}  {stamp}".TrimEnd());
        }
        output.WriteLine($"{entries.Count} {(entries.Count == 1 ? "entry" : "entries")}, {volume.FreeSectors} of {volume.TotalSectors} sectors free, volume {volume.Label}");
        return 0;
    }

    private static int Get(CommandArguments arguments, TextWriter output)
    {
        using DiskFile disk = new(arguments.At(0)!, readOnly: true);
        string path = arguments.At(1)!;
        string? target = arguments.At(2);
        short[] data = TfsVolume.Open(disk).ReadFile(path);
        FileKind kind = KindOf(path, arguments);
        if (target is null)
        {
            if (kind != FileKind.Text)
            {
                throw new IOException($"{path} is not text; name a file to save it in.");
            }
            output.Write(TryteText.Decode(data));
            return 0;
        }
        if (Directory.Exists(target))
        {
            target = Path.Combine(target, LastName(path));
        }
        switch (kind)
        {
            case FileKind.Trytes:
                TryteFile.Write(target, data);
                break;
            case FileKind.Bytes:
                File.WriteAllBytes(target, data.Select(value => unchecked((byte)value)).ToArray());
                break;
            default:
                File.WriteAllText(target, TryteText.Decode(data));
                break;
        }
        return 0;
    }

    private static int Put(CommandArguments arguments, TextWriter output)
    {
        string source = arguments.At(1)!;
        short[] data = KindOf(source, arguments) switch
        {
            FileKind.Trytes => TryteFile.Read(source),
            FileKind.Bytes => Array.ConvertAll(File.ReadAllBytes(source), value => (short)value),
            _ => TryteText.Encode(File.ReadAllText(source)),
        };
        using DiskFile disk = new(arguments.At(0)!);
        TfsVolume volume = TfsVolume.Open(disk);
        string path = arguments.At(2) is string given and not "" ? given : "\\";
        if (path[^1] is '\\' or '/' || IsDirectory(volume, path))
        {
            path = path.TrimEnd('\\', '/') + "\\" + Path.GetFileName(source);
        }
        volume.WriteFile(path, data, File.GetLastWriteTime(source));
        output.WriteLine($"{path}: {data.Length} trytes");
        return 0;
    }

    private static int Remove(CommandArguments arguments)
    {
        using DiskFile disk = new(arguments.At(0)!);
        TfsVolume volume = TfsVolume.Open(disk);
        string path = arguments.At(1)!;
        if (path.TrimStart('C', 'c', ':').Trim('\\', '/', '.').Length == 0)
        {
            throw new IOException("The root directory cannot be removed; 'tern disk format' makes an empty disk.");
        }
        if (arguments.Has("-r") && IsDirectory(volume, path))
        {
            Empty(volume, path);
        }
        volume.Delete(path);
        return 0;
    }

    private static void Empty(TfsVolume volume, string directory)
    {
        if (directory.Length > LongestPath)
        {
            throw new IOException("The directories lie too deep inside each other, or lead back to one another; 'tern disk check' tells.");
        }
        foreach (TfsEntry entry in volume.List(directory))
        {
            string path = $"{directory.TrimEnd('\\', '/')}\\{entry.Name}";
            if (entry.IsDirectory)
            {
                Empty(volume, path);
            }
            volume.Delete(path);
        }
    }

    private static int MakeDirectory(CommandArguments arguments)
    {
        using DiskFile disk = new(arguments.At(0)!);
        TfsVolume.Open(disk).MakeDirectory(arguments.At(1)!);
        return 0;
    }

    private static int Check(CommandArguments arguments, TextWriter output)
    {
        using DiskFile disk = new(arguments.At(0)!, readOnly: true);
        IReadOnlyList<string> problems = TfsVolume.Open(disk).Check();
        foreach (string problem in problems)
        {
            output.WriteLine(problem);
        }
        output.WriteLine(problems.Count == 0 ? "No problems found." : $"{problems.Count} problems found.");
        return problems.Count == 0 ? 0 : 1;
    }

    private static int Format(CommandArguments arguments, TextWriter output)
    {
        string path = arguments.At(0)!;
        if (File.Exists(path) && !arguments.Has("--force"))
        {
            throw new IOException($"{path} exists; --force replaces it.");
        }
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, arguments.Value("--label") ?? "TERNDOS");
        DiskFile.Create(path, disk);
        output.WriteLine($"{path}: {volume.FreeSectors} free sectors");
        return 0;
    }

    private static bool IsDirectory(TfsVolume volume, string path)
    {
        if (!volume.Exists(path))
        {
            return false;
        }
        try
        {
            volume.List(path);
            return true;
        }
        catch (TfsException error) when (error.Code == TfsException.NotADirectory)
        {
            return false;
        }
    }

    private static FileKind KindOf(string path, CommandArguments arguments)
    {
        if (arguments.Has("--binary"))
        {
            return FileKind.Bytes;
        }
        return TryteFile.IsFor(path) ? FileKind.Trytes : ByteFile.IsFor(path) ? FileKind.Bytes : FileKind.Text;
    }

    private static string LastName(string path)
    {
        return path.Split('\\', '/')[^1];
    }
}
