using System.Collections.Concurrent;
using TernarySim.Core;
using TernarySim.Server.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage;

namespace TernarySim.Server.Debug;

/// <summary>
/// Finds and keeps source texts and symbol files. Symbol files name their sources, but they may come from anywhere,
/// so a name is only ever looked up inside the os folder, drive C and the shared folder.
/// </summary>
/// <param name="osFolder">The sources of the system.</param>
/// <param name="share">Drive H.</param>
/// <param name="disk">Drive C, or null while there is none.</param>
/// <param name="systemFolder">Where the symbols of the programs of the system are. Null: nowhere.</param>
public sealed class SourceStore(string osFolder, SharedFolder share, Func<ISectorStore?> disk, string? systemFolder = null)
{
    /// <summary>A file that was not found is looked for again after this time, but not for every frame of the debugger.</summary>
    private const int FailureLastsMs = 2000;

    /// <summary>Bytes in one symbol file or source. The largest of the system, those of the kernel, have 55,000.</summary>
    private const int MaxText = 1 << 20;

    /// <summary>Trytes in a program that is compared with those of the system. The largest of them has less than a tenth.</summary>
    private const int MaxProgram = 1 << 20;

    /// <summary>Sources that are kept. When there are more, all are forgotten and read again as they are needed.</summary>
    public const int MaxSources = 100;

    private readonly ConcurrentDictionary<string, Request> _known = new ConcurrentDictionary<string, Request>(StringComparer.OrdinalIgnoreCase);

    private volatile Tuple<string, Source>? _given;

    /// <param name="IsSystem">It is part of TernarySim, or the same as one that is. Only such sources are shown to other computers.</param>
    public sealed record Source(string Text, string[] Lines, bool IsSystem = false);

    /// <summary>A text that is being read or was read, or that could not be found.</summary>
    private sealed class Request(Func<Source?> find)
    {
        private readonly Lazy<Task<Source?>> _text = new Lazy<Task<Source?>>(() => Task.Run(find));
        private readonly long _started = Environment.TickCount64;

        public Task<Source?> Text => _text.Value;

        public bool IsOutdated => Text.IsCompleted
            && !(Text.IsCompletedSuccessfully && Text.Result is not null)
            && Environment.TickCount64 - _started > FailureLastsMs;
    }

    /// <summary>A source that exists nowhere as a file, because the user has just typed it. It replaces the ones given before.</summary>
    public void Give(string programPath, string file, string text)
    {
        _given = Tuple.Create(programPath + "|" + file, new Source(text, text.ReplaceLineEndings("\n").Split('\n')));
    }

    /// <summary>Reads the text on a worker thread the first time.</summary>
    /// <returns>Null when there is no such file. The task fails with <see cref="InvalidDataException"/> when it is too large.</returns>
    public Task<Source?> Load(string programPath, string file)
    {
        string key = programPath + "|" + file;
        if (_given is (string given, Source typed) && given.Equals(key, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult<Source?>(typed);
        }
        if (_known.Count >= MaxSources && !_known.ContainsKey(key))
        {
            _known.Clear();
        }
        Request request = _known.GetOrAdd(key, (string _) => new Request(() => Find(programPath, file)));
        if (request.IsOutdated)
        {
            // Only this failure goes; another thread may have started a new request already.
            _known.TryRemove(new KeyValuePair<string, Request>(key, request));
            request = _known.GetOrAdd(key, (string _) => new Request(() => Find(programPath, file)));
        }
        return request.Text;
    }

    /// <summary>The line if its file is already loaded. Otherwise starts loading and calls back when that is done.</summary>
    public string? TryLine(string programPath, string file, int line, Action loaded)
    {
        Task<Source?> source = Load(programPath, file);
        if (!source.IsCompleted)
        {
            source.ContinueWith((Task<Source?> _) => loaded(), TaskScheduler.Default);
            return null;
        }
        string[]? lines = source.IsCompletedSuccessfully ? source.Result?.Lines : null;
        return lines is not null && line >= 1 && line <= lines.Length ? lines[line - 1].Trim() : null;
    }

    /// <summary>Forgets the sources of one program, because it was loaded again and may have changed.</summary>
    public void Forget(string programPath)
    {
        foreach (string key in _known.Keys)
        {
            if (key.StartsWith(programPath + "|", StringComparison.OrdinalIgnoreCase))
            {
                _known.TryRemove(key, out _);
            }
        }
    }

    /// <summary>
    /// The symbols of a program as text. Those of the system are not on drive C since 2026-12-26: the content of the program tells whether it
    /// is one of them. So they come first, and an old .SYM beside the program does not count.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is too large.</exception>
    public string? ReadSymbols(string programPath)
    {
        string? system = systemFolder is not null && ReadProgram(programPath) is short[] program ? SymbolFolder.Find(systemFolder, program) : null;
        return system ?? ReadText(ChangeExtension(programPath, ".SYM"));
    }

    public string? ReadText(string path)
    {
        return Read(
            path,
            (FileStream file) => ReadFile(file, path),
            (TfsVolume volume) =>
            {
                CheckSize(volume.SizeOf(path), path);
                return volume.ReadText(path);
            });
    }

    /// <summary>Null also when it is too large to be one of the system.</summary>
    private short[]? ReadProgram(string path)
    {
        return Read(path, ReadTrytes, (TfsVolume volume) => volume.SizeOf(path) > MaxProgram ? null : volume.ReadFile(path));
    }

    private static short[]? ReadTrytes(FileStream file)
    {
        using (file)
        {
            if (file.Length > 2 * MaxProgram || file.Length % 2 != 0)
            {
                return null;
            }
            byte[] bytes = new byte[file.Length];
            file.ReadExactly(bytes);
            return TryteFile.FromBytes(bytes);
        }
    }

    private T? Read<T>(string path, Func<FileStream, T?> fromHost, Func<TfsVolume, T?> fromDisk)
        where T : class
    {
        try
        {
            if (path.StartsWith("H:", StringComparison.OrdinalIgnoreCase))
            {
                string? real = share.TryResolve(path);
                return real is not null && File.Exists(real) ? fromHost(HostFolder.OpenBelow(share.Root, real, 0)) : null;
            }
            if (!path.StartsWith("C:", StringComparison.OrdinalIgnoreCase) || disk() is not ISectorStore store)
            {
                return null;
            }
            T? ReadStill(ISectorStore still)
            {
                TfsVolume volume = TfsVolume.Open(still);
                return volume.Exists(path) ? fromDisk(volume) : null;
            }
            return store is BufferedDisk busy ? busy.ReadTogether(ReadStill) : ReadStill(store);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string ReadFile(FileStream file, string path)
    {
        using StreamReader reader = new StreamReader(file);
        CheckSize(file.Length, path);
        return reader.ReadToEnd();
    }

    /// <summary>Any program can make a file of any size and give it the name of a source.</summary>
    private static void CheckSize(long size, string path)
    {
        if (size > MaxText)
        {
            throw new InvalidDataException($"{path} has more than 1 MB, which is too large for a source or a symbol file.");
        }
    }

    private Source? Find(string programPath, string file)
    {
        if (FindText(programPath, file, out bool isSystem) is not string text)
        {
            return null;
        }
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        // A program beside its source can still be a sample that nobody changed.
        isSystem = isSystem || (FindSystemText(programPath, file) is string original && original.ReplaceLineEndings("\n").Split('\n').SequenceEqual(lines));
        return new Source(text, lines, isSystem);
    }

    private string? FindText(string programPath, string file, out bool isSystem)
    {
        isSystem = false;
        string relative = file.Replace('\\', '/');
        string name = relative[(relative.LastIndexOf('/') + 1)..];
        if (name.Length == 0)
        {
            return null;
        }
        // A program from the shared folder or a user's folder has its own sources beside it, which win over same-named system files.
        string folder = programPath.Contains('\\') ? programPath[..(programPath.LastIndexOf('\\') + 1)] : "";
        if (folder.Length > 0 && !folder.StartsWith(@"C:\BIN", StringComparison.OrdinalIgnoreCase))
        {
            string? beside = ReadText(folder + name);
            if (beside is not null)
            {
                return beside;
            }
        }
        string? system = FindSystemText(programPath, file);
        isSystem = system is not null;
        return system ?? ReadText(@"C:\LIB\" + name);
    }

    /// <summary>The source as it came with TernarySim, from the os folder.</summary>
    private string? FindSystemText(string programPath, string file)
    {
        string relative = file.Replace('\\', '/');
        string name = relative[(relative.LastIndexOf('/') + 1)..];
        string? best = null;
        if (Directory.Exists(osFolder))
        {
            int bestScore = -1;
            foreach (string candidate in Directory.GetFiles(osFolder, "*", SearchOption.AllDirectories))
            {
                if (!Path.GetFileName(candidate).Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                int score = Score(candidate, relative, programPath);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
        }
        return best is not null ? ReadFile(File.OpenRead(best), name) : null;
    }

    /// <summary>Several programs have a main.c. The one whose path ends like the recorded name wins, then the program's own folder.</summary>
    private static int Score(string candidate, string recorded, string programPath)
    {
        string path = candidate.Replace('\\', '/');
        if (path.EndsWith("/" + recorded.TrimStart('/'), StringComparison.OrdinalIgnoreCase) && recorded.Contains('/')
            || path.Equals(recorded, StringComparison.OrdinalIgnoreCase))
        {
            return 3;
        }
        string program = programPath[(programPath.LastIndexOf('\\') + 1)..];
        int dot = program.LastIndexOf('.');
        string folder = "/" + (dot > 0 ? program[..dot] : program) + "/";
        return path.Contains(folder, StringComparison.OrdinalIgnoreCase) ? 2 : path.Contains("/lib/", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    private static string ChangeExtension(string path, string extension)
    {
        int dot = path.LastIndexOf('.');
        return (dot > path.LastIndexOf('\\') ? path[..dot] : path) + extension;
    }
}
