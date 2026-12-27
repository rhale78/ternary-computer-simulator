using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.SystemImage;

namespace TernarySim.Server.Machine;

/// <summary>
/// Which files a setup has put on drive C, with a mark of their content. So the next one can tell its own files from those of the user.
/// It belongs to the disk that has the same kernel.
/// </summary>
internal sealed class SystemRecord
{
    private const string KernelKey = "kernel";

    /// <summary>More than one mark for a file only while an update is under way.</summary>
    private readonly Dictionary<string, HashSet<string>> _marks = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> Paths => _marks.Keys.Where((string p) => p != KernelKey);

    /// <returns>Null when there is none.</returns>
    public static SystemRecord? Load(string file)
    {
        if (!File.Exists(file))
        {
            return null;
        }
        SystemRecord record = new SystemRecord();
        foreach (string line in File.ReadAllLines(file))
        {
            int space = line.IndexOf(' ');
            if (space > 0)
            {
                record.Add(line[(space + 1)..], line[..space]);
            }
        }
        return record;
    }

    public void Save(string file)
    {
        string temporary = file + ".tmp";
        File.WriteAllLines(temporary, _marks.SelectMany((KeyValuePair<string, HashSet<string>> f) => f.Value.Select((string mark) => $"{mark} {f.Key}")));
        File.Move(temporary, file, true);
    }

    public void AddKernel(short[] kernel)
    {
        Add(KernelKey, SymbolFolder.MarkOf(kernel));
    }

    public bool HasKernel(short[] kernel)
    {
        return IsOurs(KernelKey, kernel);
    }

    public void Add(string path, ReadOnlySpan<short> content)
    {
        Add(path, SymbolFolder.MarkOf(content));
    }

    /// <param name="other">Another record.</param>
    /// <param name="onlyMissing">Leaves out the files that this one has already.</param>
    public void AddAll(SystemRecord other, bool onlyMissing)
    {
        foreach ((string path, HashSet<string> marks) in other._marks)
        {
            if (!onlyMissing || !_marks.ContainsKey(path))
            {
                foreach (string mark in marks)
                {
                    Add(path, mark);
                }
            }
        }
    }

    public bool Has(string path)
    {
        return _marks.ContainsKey(path);
    }

    /// <summary>Whether a setup wrote exactly this content.</summary>
    public bool IsOurs(string path, ReadOnlySpan<short> content)
    {
        return _marks.TryGetValue(path, out HashSet<string>? marks) && marks.Contains(SymbolFolder.MarkOf(content));
    }

    private void Add(string path, string mark)
    {
        if (!_marks.TryGetValue(path, out HashSet<string>? marks))
        {
            marks = new HashSet<string>();
            _marks.Add(path, marks);
        }
        marks.Add(mark);
    }
}
