using TernarySim.Core;

namespace TernarySim.Storage;

/// <summary>
/// The TernDOS file system (docs/spec/04-os.md) on any sector store. The FAT is kept in memory and written
/// through, so use one volume at a time per disk and not while a machine is running on it. Not thread-safe.
/// An operation that ends with a <see cref="TfsException"/> has written nothing. When the process dies in the middle of a
/// write, the file has its old content or its new one, because new data and its clusters are on the disk before the
/// directory points at them. So a new content that would only fit into the clusters of the old one is refused, as TernDOS does.
/// At worst some clusters are lost, or a file that was being moved has two names, and <see cref="Check"/> tells.
/// One gap is left: a table word that lies across two sectors (cluster 364 and every 729 after it) takes two writes. This class
/// keeps directories away from such clusters, but TernDOS does not. A death while a directory that ends in one grows to a
/// cluster above 9841 leaves a broken chain, which Check reports.
/// </summary>
public sealed class TfsVolume
{
    private const int SectorSize = 729;

    /// <summary>Sectors of the largest disk.</summary>
    public const int MaxSectors = 19683;

    private const int Version = 1;
    private const int FatStart = 1;
    private const int FatSectors = 54;
    private const int KernelStart = 55;
    private const int KernelMaxSectors = 243;
    private const int RootCluster = 298;
    private const int DataStart = 299;
    private const int EntriesPerSector = SectorSize / TfsEntry.Length;
    private const int ParameterStart = 9;
    private const int ParameterEnd = 47;

    /// <summary>Behind the boot code: what somebody has chosen on the page of settings in the ROM (struct settings in os/bios/rom.h).</summary>
    private const int SettingsStart = 700;
    private const int LabelOffset = 31;
    private const int LabelLength = 16;

    private const int Free = 0;
    private const int EndOfChain = -1;
    private const int Reserved = -3;

    private readonly ISectorStore _store;
    private readonly int _total;
    private readonly short[] _fat = new short[FatSectors * SectorSize];
    private readonly bool[] _fatDirty = new bool[FatSectors];

    private TfsVolume(ISectorStore store, int total, string label)
    {
        _store = store;
        _total = total;
        Label = label;
    }

    /// <summary>Where an entry sits on the disk.</summary>
    private readonly record struct Slot(int Sector, int Offset, TfsEntry Entry);

    /// <summary>
    /// A file or directory that the check has come across. The path is put together only for a report, because the full paths
    /// of a very deep tree would fill the memory.
    /// </summary>
    private sealed class Place(Place? parent, string name, int start)
    {
        // More than any path of 162 characters has, which is as deep as TernDOS goes.
        private const int ShownNames = 81;

        public Place? Parent { get; } = parent;

        public string Name { get; } = name;

        public int Start { get; } = start;

        public override string ToString()
        {
            List<string> names = [];
            Place place = this;
            while (place.Parent is Place parent && names.Count < ShownNames)
            {
                names.Add(place.Name);
                place = parent;
            }
            names.Reverse();
            return (place.Parent is null ? "\\" : "...\\") + string.Join('\\', names);
        }
    }

    public string Label { get; }

    public int TotalSectors => _total;

    public int FreeSectors
    {
        get
        {
            int count = 0;
            for (int cluster = DataStart; cluster < _total; cluster++)
            {
                if (GetFat(cluster) == Free)
                {
                    count++;
                }
            }
            return count;
        }
    }

    public static TfsVolume Format(ISectorStore store, string label)
    {
        if (store.SectorCount is <= DataStart or > MaxSectors)
        {
            throw new ArgumentException($"A TFS disk has {DataStart + 1} to {MaxSectors} sectors, not {store.SectorCount}.", nameof(store));
        }
        short[] name = TryteText.Encode(label);
        if (name.Length > LabelLength)
        {
            throw new ArgumentException($"A volume label has at most {LabelLength} characters.", nameof(label));
        }

        short[] boot = new short[SectorSize];
        boot[ParameterStart] = (short)'T';
        boot[ParameterStart + 1] = (short)'F';
        int[] parameters = [Version, store.SectorCount, FatStart, FatSectors, RootCluster, DataStart, KernelStart, 0, 0, 0];
        for (int i = 0; i < parameters.Length; i++)
        {
            TfsEntry.PutWord(boot, 11 + (2 * i), parameters[i]);
        }
        name.CopyTo(boot, LabelOffset);

        TfsVolume volume = new(store, store.SectorCount, label);
        for (int cluster = 0; cluster < MaxSectors; cluster++)
        {
            // Clusters past the end of a small disk are marked too, so a scan of the whole FAT never hands them out.
            bool reserved = cluster < RootCluster || cluster >= store.SectorCount;
            volume.SetFat(cluster, reserved ? Reserved : cluster == RootCluster ? EndOfChain : Free);
        }
        Array.Fill(volume._fatDirty, true);
        volume.FlushFat();
        store.WriteSector(RootCluster, new short[SectorSize]);
        store.WriteSector(0, boot);
        return volume;
    }

    public static TfsVolume Open(ISectorStore store)
    {
        short[] boot = new short[SectorSize];
        store.ReadSector(0, boot);
        if (boot[ParameterStart] != 'T' || boot[ParameterStart + 1] != 'F')
        {
            throw new TfsException(TfsException.Failed, "The disk has no TFS file system.");
        }
        int total = TfsEntry.GetWord(boot, 13);
        bool known = TfsEntry.GetWord(boot, 11) == Version
            && total > DataStart && total <= Math.Min(MaxSectors, store.SectorCount)
            && TfsEntry.GetWord(boot, 15) == FatStart && TfsEntry.GetWord(boot, 17) == FatSectors
            && TfsEntry.GetWord(boot, 19) == RootCluster && TfsEntry.GetWord(boot, 21) == DataStart
            && TfsEntry.GetWord(boot, 23) == KernelStart;
        if (!known)
        {
            throw new TfsException(TfsException.Failed, "The TFS parameter block is damaged or from another version.");
        }
        ReadOnlySpan<short> label = boot.AsSpan(LabelOffset, LabelLength);
        int length = label.IndexOf((short)0);
        TfsVolume volume = new(store, total, TryteText.Decode(length < 0 ? label : label[..length]));
        for (int i = 0; i < FatSectors; i++)
        {
            store.ReadSector(FatStart + i, volume._fat.AsSpan(i * SectorSize, SectorSize));
        }
        return volume;
    }

    public IReadOnlyList<TfsEntry> List(string path)
    {
        return Slots(FindDirectory(Split(path))).Select(slot => slot.Entry).ToList();
    }

    public bool Exists(string path)
    {
        try
        {
            string[] parts = Split(path);
            return parts.Length == 0 || TryFind(FindDirectory(parts[..^1]), parts[^1], out Slot _);
        }
        catch (TfsException)
        {
            return false;
        }
    }

    /// <summary>Length of a file in trytes, without reading it.</summary>
    public int SizeOf(string path)
    {
        return FindEntry(path).Entry.Size;
    }

    public short[] ReadFile(string path)
    {
        TfsEntry entry = FindEntry(path).Entry;
        if (entry.IsDirectory)
        {
            throw new TfsException(TfsException.IsADirectory, $"{path} is a directory.");
        }
        List<int> chain = Chain(entry);
        if (entry.Size < 0 || entry.Size > (long)chain.Count * SectorSize)
        {
            throw new TfsException(TfsException.Failed, $"{path} is damaged: its size does not match its sectors.");
        }
        short[] data = new short[entry.Size];
        short[] sector = new short[SectorSize];
        for (int done = 0, i = 0; done < data.Length; done += SectorSize, i++)
        {
            _store.ReadSector(chain[i], sector);
            sector.AsSpan(0, Math.Min(SectorSize, data.Length - done)).CopyTo(data.AsSpan(done));
        }
        return data;
    }

    public string ReadText(string path)
    {
        return TryteText.Decode(ReadFile(path));
    }

    public void WriteText(string path, string text, DateTime? stamp = null)
    {
        WriteFile(path, TryteText.Encode(text), stamp);
    }

    /// <summary>Creates or replaces a file, and creates the directories on the way to it.</summary>
    /// <param name="path">Where the file goes.</param>
    /// <param name="data">Its content.</param>
    /// <param name="stamp">Its date, now if null.</param>
    /// <param name="overOld">
    /// Writes over the old content when there is no room beside it. Only for a disk nobody would miss, such as a copy in memory:
    /// if the process dies meanwhile, the file is empty.
    /// </param>
    public void WriteFile(string path, ReadOnlySpan<short> data, DateTime? stamp = null, bool overOld = false)
    {
        string[] parts = Split(path);
        if (parts.Length == 0)
        {
            throw new TfsException(TfsException.IsADirectory, $"{path} is a directory.");
        }
        CheckName(parts[^1]);
        DateTime time = stamp ?? DateTime.Now;
        int directory = FindLastDirectory(parts[..^1], out string[] missing);
        Slot slot = default;
        bool replaces = missing.Length == 0 && TryFind(directory, parts[^1], out slot);
        if (replaces && slot.Entry.IsDirectory)
        {
            throw new TfsException(TfsException.IsADirectory, $"{path} is a directory.");
        }
        if (replaces && slot.Entry.IsReadOnly)
        {
            throw new TfsException(TfsException.Denied, $"{path} is read-only.");
        }

        List<int> old = replaces ? Chain(slot.Entry) : [];
        int needed = (data.Length + SectorSize - 1) / SectorSize;
        int forDirectories = replaces ? 0 : ClustersFor(directory, missing.Length);
        int free = FreeSectors;
        if (needed + forDirectories > free + (overOld ? old.Count : 0))
        {
            throw DiskFullError(path);
        }
        // Everything that can go wrong has been looked at. From here on the disk changes.
        if (!replaces)
        {
            slot = NewSlot(CreateDirectories(directory, missing, time));
        }
        if (needed > free)
        {
            // The new data goes over the old, so the entry must not describe these clusters any more. Otherwise the old
            // copy survives until the new one is complete.
            WriteEntry(slot, slot.Entry with { Start = 0, Size = 0, Stamp = time });
            FreeChain(old);
            FlushFat();
            old = [];
        }

        List<int> chain = Allocate(needed);
        short[] sector = new short[SectorSize];
        for (int i = 0; i < chain.Count; i++)
        {
            ReadOnlySpan<short> part = data[(i * SectorSize)..Math.Min(data.Length, (i + 1) * SectorSize)];
            part.CopyTo(sector);
            sector.AsSpan(part.Length).Clear();
            _store.WriteSector(chain[i], sector);
        }
        FlushFat();
        string name = replaces ? slot.Entry.Name : parts[^1];
        int attributes = replaces ? slot.Entry.Attributes : 0;
        WriteEntry(slot, new TfsEntry(name, attributes, chain.Count == 0 ? 0 : chain[0], data.Length, time));
        FreeChain(old);
        FlushFat();
    }

    /// <summary>Creates the directory and any missing parents. A directory that is already there is fine.</summary>
    public void MakeDirectory(string path)
    {
        int directory;
        string[] missing;
        try
        {
            directory = FindLastDirectory(Split(path), out missing);
        }
        catch (TfsException error) when (error.Code == TfsException.NotADirectory && Exists(path))
        {
            throw new TfsException(TfsException.AlreadyExists, $"{path} exists and is a file.");
        }
        if (missing.Length > 0 && ClustersFor(directory, missing.Length) > FreeSectors)
        {
            throw DiskFullError(path);
        }
        CreateDirectories(directory, missing, DateTime.Now);
    }

    /// <summary>Deletes a file or an empty directory.</summary>
    public void Delete(string path)
    {
        Slot slot = FindEntry(path);
        if (slot.Entry.IsReadOnly)
        {
            throw new TfsException(TfsException.Denied, $"{path} is read-only.");
        }
        List<int> chain = Chain(slot.Entry);
        if (slot.Entry.IsDirectory && Slots(chain).Count > 0)
        {
            throw new TfsException(TfsException.NotEmpty, $"{path} is not empty.");
        }
        MarkDeleted(slot);
        FreeChain(chain);
        FlushFat();
    }

    /// <summary>Renames or moves. The target must not exist, except to change the case of a name.</summary>
    public void Rename(string from, string to)
    {
        Slot source = FindEntry(from);
        string[] parts = Split(to);
        if (parts.Length == 0)
        {
            throw new TfsException(TfsException.AlreadyExists, $"{to} exists.");
        }
        CheckName(parts[^1]);
        int directory = RootCluster;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            directory = FindDirectory([parts[i]], directory);
            if (source.Entry.IsDirectory && directory == source.Entry.Start)
            {
                throw new TfsException(TfsException.BadArgument, "A directory cannot move into itself.");
            }
        }
        if (TryFind(directory, parts[^1], out Slot target) && (target.Sector, target.Offset) != (source.Sector, source.Offset))
        {
            throw new TfsException(TfsException.AlreadyExists, $"{to} exists.");
        }
        TfsEntry renamed = source.Entry with { Name = parts[^1] };
        if (Chain(directory).Contains(source.Sector))
        {
            WriteEntry(source, renamed);
            return;
        }
        WriteEntry(NewSlot(directory), renamed);
        MarkDeleted(source);
    }

    public void SetAttributes(string path, int attributes)
    {
        Slot slot = FindEntry(path);
        int kind = slot.Entry.IsDirectory ? TfsEntry.DirectoryAttribute : 0;
        if (!AreAttributes(attributes))
        {
            throw new TfsException(TfsException.BadArgument, $"{attributes} is not a sum of attributes.");
        }
        WriteEntry(slot, slot.Entry with { Attributes = attributes - T3.GetTrit(attributes, 0) + kind });
    }

    /// <summary>Writes the boot code around the parameter block, which keeps offsets 9 to 46.</summary>
    public void InstallBoot(ReadOnlySpan<short> code)
    {
        if (code.Length > SectorSize)
        {
            throw new ArgumentException($"The boot sector holds {SectorSize} trytes; this code has {code.Length}.", nameof(code));
        }
        short[] old = new short[SectorSize];
        _store.ReadSector(0, old);
        short[] boot = new short[SectorSize];
        code.CopyTo(boot);
        old.AsSpan(ParameterStart..ParameterEnd).CopyTo(boot.AsSpan(ParameterStart));
        KeepSettings(old, boot);
        _store.WriteSector(0, boot);
    }

    /// <summary>Takes the settings of the ROM along into a new sector 0, unless its boot code needs the place.</summary>
    public static void KeepSettings(ReadOnlySpan<short> old, Span<short> boot)
    {
        if (old[SettingsStart] == 'S' && old[SettingsStart + 1] == 'E' && !boot[SettingsStart..].ContainsAnyExcept((short)0))
        {
            old[SettingsStart..].CopyTo(boot[SettingsStart..]);
        }
    }

    public void InstallKernel(ReadOnlySpan<short> image, int loadAddress, int entryAddress)
    {
        int sectors = (image.Length + SectorSize - 1) / SectorSize;
        if (sectors > KernelMaxSectors)
        {
            throw new ArgumentException($"The kernel needs {sectors} sectors; the disk has room for {KernelMaxSectors}.", nameof(image));
        }
        short[] sector = new short[SectorSize];
        for (int i = 0; i < sectors; i++)
        {
            ReadOnlySpan<short> part = image[(i * SectorSize)..Math.Min(image.Length, (i + 1) * SectorSize)];
            part.CopyTo(sector);
            sector.AsSpan(part.Length).Clear();
            _store.WriteSector(KernelStart + i, sector);
        }
        _store.ReadSector(0, sector);
        TfsEntry.PutWord(sector, 25, sectors);
        TfsEntry.PutWord(sector, 27, loadAddress);
        TfsEntry.PutWord(sector, 29, entryAddress);
        _store.WriteSector(0, sector);
    }

    /// <summary>Looks for damage and describes it, one line per problem. Changes nothing.</summary>
    public IReadOnlyList<string> Check()
    {
        List<string> problems = [];
        Place?[] owner = new Place?[_total];
        for (int cluster = 0; cluster < RootCluster; cluster++)
        {
            if (GetFat(cluster) != Reserved)
            {
                problems.Add($"Sector {cluster} belongs to the system but is not marked reserved.");
            }
        }
        // Not recursive: a disk image can hold directories thousands of levels deep.
        Stack<Place> waiting = new([new Place(null, "", RootCluster)]);
        while (waiting.TryPop(out Place? directory))
        {
            CheckDirectory(directory, owner, problems, waiting);
        }

        int lost = 0;
        int firstLost = 0;
        for (int cluster = DataStart; cluster < _total; cluster++)
        {
            if (GetFat(cluster) != Free && owner[cluster] is null)
            {
                firstLost = lost == 0 ? cluster : firstLost;
                lost++;
            }
        }
        if (lost > 0)
        {
            problems.Add($"{lost} lost clusters belong to no file, the first is {firstLost}.");
        }
        return problems;
    }

    private static TfsException DiskFullError(string path)
    {
        return new TfsException(TfsException.DiskFull, $"The disk is full; {path} was not written.");
    }

    private static bool AreAttributes(int value)
    {
        // Four trits, each 0 or +: any - trit or higher trit means the value is not a sum of attributes.
        return value is >= 0 and <= 40 && T3.Min(value, 0) == 0;
    }

    /// <summary>
    /// For the name of a new file or directory. TernDOS opens its devices under their names in every directory, so it could never open such a file.
    /// </summary>
    private static void CheckName(string name)
    {
        if (!TfsEntry.IsValidName(name))
        {
            throw new TfsException(TfsException.BadArgument, $"'{name}' is not a valid name.");
        }
        if (TfsEntry.IsDeviceName(name))
        {
            throw new TfsException(TfsException.BadArgument, $"{name} is the name of a device in TernDOS and cannot be the name of a file or directory.");
        }
    }

    private static string[] Split(string path)
    {
        ReadOnlySpan<char> rest = path;
        if (rest.Length >= 2 && rest[1] == ':')
        {
            if (rest[0] is not ('C' or 'c'))
            {
                throw new TfsException(TfsException.BadArgument, $"{path} is not on drive C:.");
            }
            rest = rest[2..];
        }
        List<string> parts = [];
        foreach (string part in rest.ToString().Split('\\', '/'))
        {
            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (part.Length > 0 && part != ".")
            {
                parts.Add(part);
            }
        }
        return parts.ToArray();
    }

    /// <summary>Checks one directory and its files, and adds its subdirectories to those that wait.</summary>
    private void CheckDirectory(Place directory, Place?[] owner, List<string> problems, Stack<Place> waiting)
    {
        List<int>? chain = CheckChain(directory, owner, problems);
        if (chain is null)
        {
            return;
        }
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        List<Place> subdirectories = [];
        foreach (Slot slot in Slots(chain))
        {
            TfsEntry entry = slot.Entry;
            Place full = new(directory, entry.Name, entry.Start);
            if (!TfsEntry.IsValidName(entry.Name))
            {
                problems.Add($"{full}: bad name.");
            }
            if (!names.Add(entry.Name))
            {
                problems.Add($"{full}: the name is there twice.");
            }
            if (!AreAttributes(entry.Attributes))
            {
                problems.Add($"{full}: bad attributes {entry.Attributes}.");
            }
            if (entry.IsDirectory)
            {
                if (entry.Start == 0)
                {
                    problems.Add($"{full}: broken directory, it has no cluster.");
                    continue;
                }
                subdirectories.Add(full);
                continue;
            }
            List<int>? clusters = entry.Start == 0 ? [] : CheckChain(full, owner, problems);
            if (clusters is not null && (entry.Size < 0 || clusters.Count != ((long)entry.Size + SectorSize - 1) / SectorSize))
            {
                problems.Add($"{full}: wrong size, {entry.Size} trytes in {clusters.Count} clusters.");
            }
        }
        // The last one goes first, so that the first one is taken first. One that belongs to a loop or a cross link has a
        // cluster that is already owned: CheckChain reports it and the walk stops there.
        for (int i = subdirectories.Count - 1; i >= 0; i--)
        {
            waiting.Push(subdirectories[i]);
        }
        // Removed 2026-12-24: one call per level overflowed the stack on deep trees. Check() has a stack of its own now.
        // foreach (TfsEntry directory in directories)
        // {
        //     CheckDirectory(directory.Name, directory.Start, owner, problems);
        // }
    }

    /// <summary>Claims the clusters of a chain. Null when the chain is broken; the problem is then already reported.</summary>
    private List<int>? CheckChain(Place path, Place?[] owner, List<string> problems)
    {
        List<int> chain = [];
        int cluster = path.Start;
        // Who has no cluster has the start 0. The end mark is only valid behind a cluster.
        while (cluster != EndOfChain || chain.Count == 0)
        {
            bool isRoot = cluster == RootCluster && chain.Count == 0 && path.Parent is null;
            if (cluster == Free && chain.Count > 0)
            {
                problems.Add($"{path}: runs into free cluster {chain[^1]}.");
                return null;
            }
            if (!isRoot && (cluster < DataStart || cluster >= _total))
            {
                problems.Add($"{path}: points to cluster {cluster}, which cannot hold files.");
                return null;
            }
            if (owner[cluster] is Place other)
            {
                problems.Add(chain.Contains(cluster)
                    ? $"{path}: its clusters form a loop at {cluster}."
                    : $"{path}: cross linked with {other} at cluster {cluster}.");
                return null;
            }
            owner[cluster] = path;
            chain.Add(cluster);
            cluster = GetFat(cluster);
        }
        return chain;
    }

    private Slot FindEntry(string path)
    {
        string[] parts = Split(path);
        if (parts.Length == 0)
        {
            // The root has no entry of its own.
            throw new TfsException(TfsException.Denied, "Not possible with the root directory.");
        }
        return TryFind(FindDirectory(parts[..^1]), parts[^1], out Slot slot)
            ? slot
            : throw new TfsException(TfsException.NotFound, $"{path} not found.");
    }

    private int FindDirectory(string[] parts, int start = RootCluster)
    {
        int directory = start;
        foreach (string part in parts)
        {
            if (!TryFind(directory, part, out Slot slot))
            {
                throw new TfsException(TfsException.NotFound, $"Directory {part} not found.");
            }
            directory = DirectoryStart(slot.Entry);
        }
        return directory;
    }

    /// <summary>Follows the path as far as it exists. The rest has good names and can be created. Writes nothing.</summary>
    private int FindLastDirectory(string[] parts, out string[] missing)
    {
        int directory = RootCluster;
        missing = [];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!TryFind(directory, parts[i], out Slot slot))
            {
                missing = parts[i..];
                Array.ForEach(missing, CheckName);
                break;
            }
            directory = DirectoryStart(slot.Entry);
        }
        return directory;
    }

    /// <summary>What it costs to put one more entry into a directory, with so many new directories in between.</summary>
    private int ClustersFor(int directory, int newDirectories)
    {
        return newDirectories + (FindFreeSlot(Chain(directory)) is null ? 1 : 0);
    }

    /// <summary>Creates directories inside each other. The caller made sure that there is room. Returns the last one.</summary>
    private int CreateDirectories(int directory, string[] names, DateTime stamp)
    {
        foreach (string name in names)
        {
            Slot target = NewSlot(directory);
            int cluster = AllocateEmptyCluster(name);
            FlushFat();
            WriteEntry(target, new TfsEntry(name, TfsEntry.DirectoryAttribute, cluster, 0, stamp));
            directory = cluster;
        }
        return directory;
    }

    private int DirectoryStart(TfsEntry entry)
    {
        if (!entry.IsDirectory)
        {
            throw new TfsException(TfsException.NotADirectory, $"{entry.Name} is not a directory.");
        }
        if (entry.Start < DataStart || entry.Start >= _total)
        {
            throw new TfsException(TfsException.Failed, $"The directory {entry.Name} is damaged; run a disk check.");
        }
        return entry.Start;
    }

    private bool TryFind(int directory, string name, out Slot found)
    {
        foreach (Slot slot in Slots(directory))
        {
            if (string.Equals(slot.Entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                found = slot;
                return true;
            }
        }
        found = default;
        return false;
    }

    private List<Slot> Slots(int directory)
    {
        return Slots(Chain(directory));
    }

    private List<Slot> Slots(List<int> chain)
    {
        List<Slot> slots = [];
        short[] sector = new short[SectorSize];
        foreach (int cluster in chain)
        {
            _store.ReadSector(cluster, sector);
            for (int i = 0; i < EntriesPerSector; i++)
            {
                int offset = i * TfsEntry.Length;
                if (sector[offset] == 0)
                {
                    return slots;
                }
                if (sector[offset] > 0)
                {
                    slots.Add(new Slot(cluster, offset, TfsEntry.Read(sector.AsSpan(offset, TfsEntry.Length))));
                }
            }
        }
        return slots;
    }

    /// <summary>The first deleted or unused entry; the directory grows by a cluster when there is none.</summary>
    private Slot NewSlot(int directory)
    {
        List<int> chain = Chain(directory);
        if (FindFreeSlot(chain) is Slot free)
        {
            return free;
        }
        int added = AllocateEmptyCluster("the directory entry");
        // The two table entries can lie in different sectors: the new end must be there before anything leads to it.
        FlushFat();
        SetFat(chain[^1], added);
        FlushFat();
        return new Slot(added, 0, new TfsEntry("", 0, 0, 0, default));
    }

    private Slot? FindFreeSlot(List<int> chain)
    {
        short[] sector = new short[SectorSize];
        foreach (int cluster in chain)
        {
            _store.ReadSector(cluster, sector);
            for (int offset = 0; offset < SectorSize; offset += TfsEntry.Length)
            {
                if (sector[offset] <= 0)
                {
                    return new Slot(cluster, offset, new TfsEntry("", 0, 0, 0, default));
                }
            }
        }
        return null;
    }

    private int AllocateEmptyCluster(string purpose)
    {
        if (FreeSectors == 0)
        {
            throw DiskFullError(purpose);
        }
        int cluster = Allocate(1, forDirectory: true)[0];
        _store.WriteSector(cluster, new short[SectorSize]);
        return cluster;
    }

    private void WriteEntry(Slot slot, TfsEntry entry)
    {
        short[] sector = new short[SectorSize];
        _store.ReadSector(slot.Sector, sector);
        int next = slot.Offset + TfsEntry.Length;
        if (sector[slot.Offset] == 0 && next < EntriesPerSector * TfsEntry.Length)
        {
            // The end of the directory moves on by one, whatever is left behind it.
            sector[next] = 0;
        }
        entry.Write(sector.AsSpan(slot.Offset, TfsEntry.Length));
        _store.WriteSector(slot.Sector, sector);
    }

    private void MarkDeleted(Slot slot)
    {
        short[] sector = new short[SectorSize];
        _store.ReadSector(slot.Sector, sector);
        sector[slot.Offset] = -1;
        _store.WriteSector(slot.Sector, sector);
    }

    /// <summary>Takes the first gap that holds everything, or else the first free clusters. The caller made sure there are enough.</summary>
    private List<int> Allocate(int count, bool forDirectory = false)
    {
        List<int> chain = new(count);
        if (count == 0)
        {
            return chain;
        }
        // The end of a directory is changed when it grows, and that must take one write.
        for (int cluster = DataStart; forDirectory && cluster < _total && chain.Count < count; cluster++)
        {
            if (GetFat(cluster) == Free && !LiesAcrossSectors(cluster))
            {
                chain.Add(cluster);
            }
        }
        int run = 0;
        for (int cluster = DataStart; chain.Count < count && cluster < _total; cluster++)
        {
            run = GetFat(cluster) == Free ? run + 1 : 0;
            if (run == count)
            {
                chain.AddRange(Enumerable.Range(cluster - count + 1, count));
            }
        }
        for (int cluster = DataStart; chain.Count < count; cluster++)
        {
            if (GetFat(cluster) == Free)
            {
                chain.Add(cluster);
            }
        }
        for (int i = 0; i < count; i++)
        {
            SetFat(chain[i], i + 1 < count ? chain[i + 1] : EndOfChain);
        }
        return chain;
    }

    private void FreeChain(List<int> chain)
    {
        foreach (int cluster in chain)
        {
            SetFat(cluster, Free);
        }
    }

    /// <summary>The clusters of an entry, none when its start is 0. Only the root itself may own the root cluster.</summary>
    private List<int> Chain(TfsEntry entry)
    {
        return entry.Start == 0 ? [] : entry.Start == RootCluster ? throw Broken(entry.Start) : Chain(entry.Start);
    }

    private static TfsException Broken(int start)
    {
        return new TfsException(TfsException.Failed, $"The cluster chain from {start} is damaged; run a disk check.");
    }

    private List<int> Chain(int start)
    {
        List<int> chain = [];
        int cluster = start;
        while (cluster != EndOfChain || chain.Count == 0)
        {
            bool isRoot = cluster == RootCluster && chain.Count == 0;
            if ((cluster < DataStart && !isRoot) || cluster >= _total || chain.Count > _total)
            {
                throw Broken(start);
            }
            chain.Add(cluster);
            cluster = GetFat(cluster);
        }
        return chain;
    }

    /// <summary>The table is one run of words, and 729 is odd: the word of some clusters begins in one sector and ends in the next.</summary>
    private static bool LiesAcrossSectors(int cluster)
    {
        return cluster * 2 % SectorSize == SectorSize - 1;
    }

    private int GetFat(int cluster)
    {
        // Below the reserved value the cluster is free too: TernDOS keeps there what UNDELETE needs.
        int value = TfsEntry.GetWord(_fat, cluster * 2);
        return value < Reserved ? Free : value;
    }

    private void SetFat(int cluster, int value)
    {
        int offset = cluster * 2;
        TfsEntry.PutWord(_fat, offset, value);
        // The FAT is one run of words, and 729 is odd: a word can lie across two sectors.
        _fatDirty[offset / SectorSize] = true;
        _fatDirty[(offset + 1) / SectorSize] = true;
    }

    private void FlushFat()
    {
        for (int i = 0; i < FatSectors; i++)
        {
            if (_fatDirty[i])
            {
                _store.WriteSector(FatStart + i, _fat.AsSpan(i * SectorSize, SectorSize));
                _fatDirty[i] = false;
            }
        }
    }
}
