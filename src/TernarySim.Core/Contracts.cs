namespace TernarySim.Core;

/// <summary>A disk as the controller sees it: numbered sectors of 729 trytes.</summary>
public interface ISectorStore
{
    int SectorCount { get; }

    void ReadSector(int sector, Span<short> destination);

    void WriteSector(int sector, ReadOnlySpan<short> source);
}

/// <summary>
/// Files on the real computer, confined to one shared folder. Results follow the host bridge table in
/// docs/spec/02-machine.md: 0 or a positive value on success, a negative error code otherwise.
/// Directory entries use the 27-tryte layout of docs/spec/04-os.md.
/// </summary>
public interface IHostFiles
{
    /// <param name="path">Path inside the shared folder.</param>
    /// <param name="mode">0 read, 1 create, 2 read and write.</param>
    /// <param name="binary">True for one byte per tryte, false for UTF-8 text with one code point per tryte.</param>
    int Open(string path, int mode, bool binary);

    /// <summary>Opens a file in a form that the program asks for. Folders that know only the two old ones refuse the others.</summary>
    int Open(string path, int mode, HostForm form)
    {
        return form is HostForm.ByContent or HostForm.ByName ? Open(path, mode, form == HostForm.ByName) : HostError.Failed;
    }

    /// <summary>What an open file is taken for: a <see cref="HostForm"/> from <see cref="HostForm.Text"/> on, or a negative error code.</summary>
    int Form(int handle)
    {
        return HostError.Failed;
    }

    int Close(int handle);

    /// <summary>
    /// Closes a file that was opened with mode 1 and forgets what was written: the file that was there before is back.
    /// All others are just closed, and the answer is <see cref="HostError.Failed"/>.
    /// </summary>
    /// <param name="handle">What <see cref="Open"/> gave.</param>
    /// <param name="alsoNew">A file that was not there before goes away again. False keeps what was written to it.</param>
    int Discard(int handle, bool alsoNew)
    {
        return HostError.Failed;
    }

    int Read(int handle, Span<short> destination);

    int Write(int handle, ReadOnlySpan<short> source);

    int Seek(int handle, int position);

    int Stat(string path, Span<short> entry);

    /// <returns>1 with the entry filled in, or 0 past the last entry.</returns>
    int List(string path, int index, Span<short> entry);

    int Delete(string path);

    int MakeDirectory(string path);

    int RemoveDirectory(string path);

    int Rename(string from, string to);

    /// <summary>Like <see cref="Rename"/>, for files only. A file that has the name already is gone afterwards, and never before.</summary>
    int Replace(string from, string to)
    {
        return HostError.Failed;
    }

    /// <summary>Read-only 3, hidden 9 and system 27, added together. Denied when the host cannot store them all.</summary>
    int SetAttributes(string path, int attributes)
    {
        return HostError.Denied;
    }
}

public static class HostError
{
    public const int Failed = -1;
    public const int NotFound = -2;
    public const int Exists = -3;
    public const int BadHandle = -4;
    public const int Denied = -5;

    /// <summary>The same number as in the kernel, so programs say that the disk is full, as on drive C:.</summary>
    public const int DiskFull = -6;

    /// <summary>The file cannot hold this value: a byte is 0 to 255, a character is not negative.</summary>
    public const int Unfit = -15;

    /// <summary>Trits in bytes (.TRB) whose head, length or check sum is wrong.</summary>
    public const int Damaged = -16;
}

/// <summary>How the trytes of a program and the bytes of a file on drive H belong together. A program asks for one of the first five.</summary>
public enum HostForm
{
    /// <summary>The name decides, and for unknown names the content: text, or bytes when it is none.</summary>
    ByContent = 0,

    /// <summary>The name says trytes, or it is a file of bytes.</summary>
    ByName = 1,

    /// <summary>UTF-8, one character per tryte.</summary>
    Text = 2,

    /// <summary>One byte per tryte.</summary>
    Bytes = 3,

    /// <summary>Five trits per byte with a head: the file type .TRB.</summary>
    Trits = 4,

    /// <summary>Two bytes per tryte: .EXE, .PIC and .PAK. Only an answer.</summary>
    Raw = 5,
}

/// <summary>Everything a program can see of the CPU. Either engine can start from it and hand it back.</summary>
public sealed class CpuState
{
    /// <summary>Entries of the page guard as it is built usually, nine sets of three.</summary>
    public const int GuardEntries = 27;

    /// <summary>With 27 sets, see <see cref="GuardSets"/>.</summary>
    public const int MostGuardEntries = 81;

    /// <summary>An empty entry of <see cref="Guard"/>.</summary>
    public const int NoPage = -1;

    /// <summary>SP, FP, Y, X, A, B, C, D, E: index = register field + 4.</summary>
    public int[] Registers { get; } = new int[9];

    public int Pc { get; set; }

    public int S { get; set; }

    public int C { get; set; }

    /// <summary>Interrupts are enabled when this is 1.</summary>
    public int I { get; set; } = -1;

    /// <summary>Trit 3 of FLAGS: -1 the kernel, 0 a trusted program that may use ports, 1 an ordinary program.</summary>
    public int Mode { get; set; } = -1;

    public int Epc { get; set; }

    public int Efl { get; set; }

    public int Ivec { get; set; }

    /// <summary>Feature switches, trit 0 to 6: PIPE, FWD, BP, ICACHE, DCACHE, GUARD, MAP.</summary>
    public int Cfg { get; set; }

    public int Cause { get; set; }

    /// <summary>
    /// The page guard, index = sets * way + set: way 0 to 2 for the groups -, 0 and +, set = low two trits of the page number + 4, or with 27 sets the low
    /// three + 13. An entry is 729 * page + right, right 0 to read, 1 to write as well. -1 is empty. What is behind sets * 3 stays empty.
    /// </summary>
    public int[] Guard { get; } = Enumerable.Repeat(NoPage, MostGuardEntries).ToArray();

    /// <summary>9, or 27 when the processor was built with the large page guard. Programs see no difference but time.</summary>
    public int GuardSets { get; private set; } = 9;

    /// <summary>Another guard in the processor. It is empty.</summary>
    public void BuildGuard(bool large)
    {
        int sets = large ? 27 : 9;
        if (sets != GuardSets)
        {
            GuardSets = sets;
            Array.Fill(Guard, NoPage);
            Array.Clear(Frames);
        }
    }

    /// <summary>Which set a page belongs to, from 0.</summary>
    public int GuardSetOf(int page)
    {
        return T3.Mask(page, GuardSets / 2) + (GuardSets / 2);
    }

    /// <summary>The trit that says into which group the next entry goes: -, 0 or +.</summary>
    public int GuardNext { get; set; } = -1;

    /// <summary>For each entry of <see cref="Guard"/> the frame in memory where the page is, counted like the pages. Only CFG.MAP makes use of it.</summary>
    public int[] Frames { get; } = new int[MostGuardEntries];

    /// <summary>The frame that the next new entry of the guard takes.</summary>
    public int Frame { get; set; }

    /// <summary>The lowest 12 trits: more frames there are not.</summary>
    public static int ToFrame(int value)
    {
        return T3.Mask(value, 265_720);
    }

    public int Scratch0 { get; set; }

    public int Scratch1 { get; set; }

    /// <summary>Waiting in HLT.</summary>
    public bool Halted { get; set; }

    public long Cycles { get; set; }

    public long Instructions { get; set; }

    public int Flags
    {
        get => S + (3 * C) + (9 * I) + (27 * Mode);
        set
        {
            S = T3.GetTrit(value, 0);
            C = T3.GetTrit(value, 1);
            I = T3.GetTrit(value, 2);
            Mode = T3.GetTrit(value, 3);
        }
    }

    public void CopyTo(CpuState other)
    {
        Registers.CopyTo(other.Registers, 0);
        other.Pc = Pc;
        other.S = S;
        other.C = C;
        other.I = I;
        other.Mode = Mode;
        other.BuildGuard(GuardSets == 27);
        Guard.CopyTo(other.Guard, 0);
        other.GuardNext = GuardNext;
        Frames.CopyTo(other.Frames, 0);
        other.Frame = Frame;
        other.Epc = Epc;
        other.Efl = Efl;
        other.Ivec = Ivec;
        other.Cfg = Cfg;
        other.Cause = Cause;
        other.Scratch0 = Scratch0;
        other.Scratch1 = Scratch1;
        other.Halted = Halted;
        other.Cycles = Cycles;
        other.Instructions = Instructions;
    }
}
