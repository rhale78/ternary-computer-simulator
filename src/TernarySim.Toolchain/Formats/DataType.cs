using TernarySim.Core;

namespace TernarySim.Toolchain.Formats;

/// <summary>What a tryte or a word of the data of a program means. Behind Self follow the packings, in the order of <see cref="Packing"/>.</summary>
public enum DataKind : byte
{
    Tryte,
    Char,
    Trit,
    Word,
    Pointer,
    Float,

    /// <summary>A number in coded decimal digits.</summary>
    Tcd,

    /// <summary>A text that names its packings. Its count is in trytes, as for all packings.</summary>
    Self,
}

/// <summary>So many values of one kind in a row.</summary>
public readonly record struct TypeGroup(DataKind Kind, int Count)
{
    public int Size => Count * Kind.Size();
}

/// <summary>What stands from this offset of the image on: the groups in order, and all of them so many times.</summary>
public sealed record TypeRecord(int Offset, int Repeat, IReadOnlyList<TypeGroup> Groups)
{
    public int Size => Repeat * Groups.Sum((TypeGroup group) => group.Size);
}

public static class DataKinds
{
    /// <summary>In the order of the enumeration.</summary>
    public static IReadOnlyList<string> Names { get; } = ["tryte", "char", "trit", "word", "pointer", "float", "tcd", "self", .. PackedText.Names];

    public static string Name(this DataKind kind)
    {
        return Names[(int)kind];
    }

    /// <summary>Trytes of one.</summary>
    public static int Size(this DataKind kind)
    {
        return kind is DataKind.Word or DataKind.Pointer or DataKind.Float or DataKind.Tcd ? 2 : 1;
    }

    public static DataKind Of(Packing packing)
    {
        return (DataKind)((int)DataKind.Self + 1 + (int)packing);
    }

    public static bool TryParse(ReadOnlySpan<char> name, out DataKind kind)
    {
        for (int i = 0; i < Names.Count; i++)
        {
            if (name.Equals(Names[i], StringComparison.OrdinalIgnoreCase))
            {
                kind = (DataKind)i;
                return true;
            }
        }
        kind = default;
        return false;
    }
}
