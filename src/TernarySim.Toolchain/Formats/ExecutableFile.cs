using TernarySim.Core;

namespace TernarySim.Toolchain.Formats;

/// <summary>The .EXE layout of docs/spec/03-toolchain.md: a 27-tryte header, the image, the relocation table, then the shared libraries.</summary>
public sealed class ExecutableFile
{
    public const int HeaderSize = 27;
    public const int FormatVersion = 1;
    public const int DefaultStackSize = 6561;

    /// <summary>The kernel has room for so many, see NBINDING in os/kernel/kernel.h.</summary>
    public const int MaxLibraries = 9;

    private const short Magic0 = (short)'T';
    private const short Magic1 = (short)'X';

    /// <summary>Text and data, linked at 0, or at the absolute base of the build.</summary>
    public required short[] Image { get; init; }

    public int EntryOffset { get; init; }

    public int TextSize { get; init; }

    public int BssSize { get; init; }

    public int StackSize { get; init; } = DefaultStackSize;

    /// <summary>The program needs instructions or memory that an ordinary program may not use. The kernel starts it without the page guard's limits.</summary>
    public bool IsTrusted { get; init; }

    /// <summary>The program was built with <c>gui.h</c>: WIN starts it without a terminal, because it brings windows of its own.</summary>
    public bool HasWindows { get; init; }

    /// <summary>The program was built with index checks (CC /B), at least in part. Nothing depends on it; WHICH shows it.</summary>
    public bool IsChecked { get; init; }

    /// <summary>Image offsets of the words that hold an address. The loader adds the load address to each.</summary>
    public int[] Relocations { get; init; } = [];

    /// <summary>The shared libraries that the program needs.</summary>
    public IReadOnlyList<LibraryUse> Libraries { get; init; } = [];

    /// <summary>Only while a library is built: words among the first values of its variables that hold an address in the shared part.</summary>
    public int[] SharedAddresses { get; init; } = [];

    /// <summary>Only while a library is built: words among the first values of its variables that hold the address of a variable.</summary>
    public int[] OwnAddresses { get; init; } = [];

    public short[] ToTrytes()
    {
        short[] file = new short[HeaderSize + Image.Length + (2 * Relocations.Length) + Libraries.Sum(LibraryFile.SizeOf)];
        file[0] = Magic0;
        file[1] = Magic1;
        PutWord(file, 2, FormatVersion);
        PutWord(file, 4, EntryOffset);
        PutWord(file, 6, Image.Length);
        PutWord(file, 8, BssSize);
        PutWord(file, 10, StackSize);
        PutWord(file, 12, Relocations.Length);
        PutWord(file, 14, TextSize);
        PutWord(file, 16, IsTrusted ? 1 : 0);
        PutWord(file, 18, HasWindows ? 1 : 0);
        PutWord(file, 20, IsChecked ? 1 : 0);
        file[22] = (short)Libraries.Count;
        PutWord(file, 23, Libraries.Sum(use => use.VariablesSize));
        Image.CopyTo(file, HeaderSize);
        int position = HeaderSize + Image.Length;
        foreach (int offset in Relocations)
        {
            PutWord(file, position, offset);
            position += 2;
        }
        LibraryFile.PutUses(file, ref position, Libraries);
        return file;
    }

    /// <summary>Reads and checks an .EXE. Anything after the relocation table is ignored, so sector padding is harmless.</summary>
    /// <exception cref="InvalidDataException">The file is not a valid program.</exception>
    public static ExecutableFile Parse(ReadOnlySpan<short> trytes)
    {
        if (trytes.Length < HeaderSize || trytes[0] != Magic0 || trytes[1] != Magic1)
        {
            throw new InvalidDataException("Not a program: the file does not start with the TX header.");
        }
        int version = GetWord(trytes, 2);
        if (version != FormatVersion)
        {
            throw new InvalidDataException($"Program format version {version} is not supported; expected {FormatVersion}.");
        }
        int entry = GetWord(trytes, 4);
        int imageSize = GetWord(trytes, 6);
        int bssSize = GetWord(trytes, 8);
        int stackSize = GetWord(trytes, 10);
        int relocationCount = GetWord(trytes, 12);
        int textSize = GetWord(trytes, 14);
        if (imageSize < 0 || bssSize < 0 || stackSize < 0 || relocationCount < 0)
        {
            throw new InvalidDataException("Damaged program: the header holds a negative size.");
        }
        long expected = HeaderSize + (long)imageSize + (2L * relocationCount);
        if (trytes.Length < expected)
        {
            throw new InvalidDataException($"Damaged program: the header promises {expected} trytes but the file has {trytes.Length}.");
        }
        if (textSize < 0 || textSize > imageSize)
        {
            throw new InvalidDataException($"Damaged program: the text size {textSize} is outside the image of {imageSize} trytes.");
        }
        if (entry < 0 || entry >= Math.Max(imageSize, 1))
        {
            throw new InvalidDataException($"Damaged program: the entry point {entry} is outside the image of {imageSize} trytes.");
        }
        int[] relocations = new int[relocationCount];
        for (int i = 0; i < relocationCount; i++)
        {
            int offset = GetWord(trytes, HeaderSize + imageSize + (2 * i));
            if (offset < 0 || offset + 2 > imageSize)
            {
                throw new InvalidDataException($"Damaged program: relocation {i} points to {offset}, outside the image of {imageSize} trytes.");
            }
            relocations[i] = offset;
        }
        int next = HeaderSize + imageSize + (2 * relocationCount);
        if (trytes[22] is < 0 or > MaxLibraries)
        {
            throw new InvalidDataException($"Damaged program: it wants {trytes[22]} shared libraries, and 0 to {MaxLibraries} are possible.");
        }
        return new ExecutableFile
        {
            Image = trytes.Slice(HeaderSize, imageSize).ToArray(),
            EntryOffset = entry,
            TextSize = textSize,
            BssSize = bssSize,
            StackSize = stackSize,
            IsTrusted = GetWord(trytes, 16) != 0,
            HasWindows = GetWord(trytes, 18) != 0,
            IsChecked = GetWord(trytes, 20) != 0,
            Libraries = LibraryFile.GetUses(trytes, ref next, trytes[22], imageSize),
            Relocations = relocations,
        };
    }

    /// <summary>The image as the loader leaves it in memory at the given address.</summary>
    public short[] RelocateTo(int loadAddress)
    {
        short[] image = (short[])Image.Clone();
        foreach (int offset in Relocations)
        {
            PutWord(image, offset, T3.Wrap18((long)GetWord(image, offset) + loadAddress));
        }
        return image;
    }

    private static int GetWord(ReadOnlySpan<short> trytes, int index)
    {
        return T3.Join(trytes[index], trytes[index + 1]);
    }

    private static void PutWord(Span<short> trytes, int index, int value)
    {
        trytes[index] = (short)T3.Lo(value);
        trytes[index + 1] = (short)T3.Hi(value);
    }
}
