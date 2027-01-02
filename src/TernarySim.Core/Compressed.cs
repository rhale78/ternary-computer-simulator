using System.IO.Compression;

namespace TernarySim.Core;

/// <summary>
/// Bytes made smaller for snapshots. On a computer with Brotli, as always. A browser has none, so the page without a server uses zlib. Its snapshots stay in
/// that browser, so nobody ever meets both kinds.
/// </summary>
public static class Compressed
{
    /// <param name="plain">Any bytes.</param>
    /// <param name="inBrowser">Null: what fits the place where this runs. Tests say it.</param>
    public static byte[] Pack(ReadOnlySpan<byte> plain, bool? inBrowser = null)
    {
        if (!(inBrowser ?? OperatingSystem.IsBrowser()))
        {
            byte[] packed = new byte[BrotliEncoder.GetMaxCompressedLength(plain.Length)];
            return BrotliEncoder.TryCompress(plain, packed, out int size, quality: 3, window: 22) ? packed[..size] : throw new InvalidOperationException("The data could not be packed.");
        }
        using MemoryStream output = new MemoryStream();
        using (ZLibStream packer = new ZLibStream(output, CompressionLevel.Fastest, true))
        {
            packer.Write(plain);
        }
        return output.ToArray();
    }

    /// <param name="packed">What <see cref="Pack"/> gave.</param>
    /// <param name="most">A few hundred kilobytes can unpack to many gigabytes, so this stops at what there can really be.</param>
    /// <param name="inBrowser">As when it was packed.</param>
    /// <exception cref="InvalidDataException">The bytes are damaged, or there are more than <paramref name="most"/>.</exception>
    public static byte[] Unpack(ReadOnlySpan<byte> packed, int most, bool? inBrowser = null)
    {
        using MemoryStream input = new MemoryStream(packed.ToArray());
        using Stream unpacker = inBrowser ?? OperatingSystem.IsBrowser() ? new ZLibStream(input, CompressionMode.Decompress) : new BrotliStream(input, CompressionMode.Decompress);
        using MemoryStream output = new MemoryStream();
        byte[] block = new byte[81920];
        try
        {
            int count;
            while ((count = unpacker.Read(block)) > 0)
            {
                if (output.Length + count > most)
                {
                    throw new InvalidDataException("a part of it is larger than it can be.");
                }
                output.Write(block, 0, count);
            }
        }
        catch (InvalidOperationException e)
        {
            // What Brotli says about damaged bytes.
            throw new InvalidDataException("it cannot be unpacked.", e);
        }
        return output.ToArray();
    }
}
