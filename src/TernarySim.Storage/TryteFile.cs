namespace TernarySim.Storage;

/// <summary>Raw trytes in a host file, two little-endian bytes each. This is how an .EXE, a shared library (.LIB), a .PIC, a .PAK (archive of PACK), a disk (.TFS) or a ROM (.TRYTES) looks outside the machine.</summary>
public static class TryteFile
{
    /// <summary>Neither text nor bytes can hold the negative trytes of programs, shared libraries and the pictures of WIN.</summary>
    public static bool IsFor(string name)
    {
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".pic", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".pak", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".lib", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".tfs", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".trytes", StringComparison.OrdinalIgnoreCase);
    }

    public static short[] Read(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length % 2 != 0)
        {
            throw new InvalidDataException($"{path} does not hold trytes: its length is odd.");
        }
        return FromBytes(bytes);
    }

    /// <summary>The other way round than <see cref="ToBytes"/>. The number of bytes must be even.</summary>
    public static short[] FromBytes(ReadOnlySpan<byte> bytes)
    {
        short[] trytes = new short[bytes.Length / 2];
        SectorImage.FromBytes(bytes, trytes);
        return trytes;
    }

    public static void Write(string path, ReadOnlySpan<short> trytes)
    {
        File.WriteAllBytes(path, ToBytes(trytes));
    }

    /// <summary>What <see cref="Write"/> puts into the file.</summary>
    public static byte[] ToBytes(ReadOnlySpan<short> trytes)
    {
        byte[] bytes = new byte[trytes.Length * 2];
        SectorImage.ToBytes(trytes, bytes);
        return bytes;
    }
}
