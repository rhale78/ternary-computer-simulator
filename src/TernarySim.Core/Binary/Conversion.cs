using System.Buffers.Binary;
using System.Text;

namespace TernarySim.Core.Binary;

/// <summary>How the content of a file is written. The names are those of CONVERT and <c>tern convert</c>.</summary>
public enum FileForm
{
    /// <summary>One character per tryte in the machine. On the computer it is UTF-8 with plain ends of lines, as on drive H.</summary>
    Text,

    /// <summary>Trytes as they are. On the computer little-endian int16, as in an .EXE.</summary>
    Trytes,
    Utf8,
    Utf16,
    Utf16Be,
    Latin1,
    Cp437,
    Bytes,

    /// <summary>The packing <c>bytes</c>, seven in four trytes.</summary>
    Packed,

    /// <summary>A .TRB file.</summary>
    Trits,
    Hex,
    Base64,
}

/// <summary>
/// Files of the computer from one form to another. In between everything is a row of trytes: characters, bytes from 0 to 255,
/// or anything. So each form needs one reader and one writer, and a form that cannot hold a value says so.
/// </summary>
public static class Conversion
{
    /// <summary>How much of a file <see cref="Guess"/> looks at.</summary>
    public const int Sample = 65536;

    public static bool TryParse(string name, out FileForm form)
    {
        // Enum.TryParse would take numbers, too.
        return Enum.TryParse(name, true, out form) && name.All(char.IsAsciiLetterOrDigit) && !char.IsAsciiDigit(name[0]);
    }

    /// <summary>What the file seems to hold. Hexadecimal and base 64 are texts like others and not recognised.</summary>
    /// <param name="name">Only its end counts, and only for .EXE, .PIC and .PAK.</param>
    public static FileForm Guess(ReadOnlySpan<byte> file, string name)
    {
        if (TritFile.IsHead(file))
        {
            return FileForm.Trits;
        }
        string extension = Path.GetExtension(name).ToUpperInvariant();
        if (extension is ".EXE" or ".LIB" or ".PIC" or ".PAK" && file.Length % 2 == 0)
        {
            return FileForm.Trytes;
        }
        if (ByteText.MarkLength(file, out TextCode code) > 0)
        {
            return code switch
            {
                TextCode.Utf16 => FileForm.Utf16,
                TextCode.Utf16BigEnd => FileForm.Utf16Be,
                _ => FileForm.Utf8,
            };
        }
        bool more = file.Length > Sample;
        ReadOnlySpan<byte> start = more ? file[..Sample] : file;
        return ByteText.LooksLikeText(start, more) ? FileForm.Utf8 : FileForm.Bytes;
    }

    /// <param name="replace">Puts a question mark for what cannot be a character. Otherwise such a text is refused.</param>
    /// <exception cref="InvalidDataException">The content does not have this form.</exception>
    public static short[] Read(ReadOnlySpan<byte> file, FileForm form, bool replace, out TextLoss loss)
    {
        loss = TextLoss.None;
        switch (form)
        {
            case FileForm.Trytes:
                return ReadTrytes(file);
            case FileForm.Packed:
                return Widen(Codings.FromPacked(ReadTrytes(file)));
            case FileForm.Trits:
                return TritFile.Read(file, out _);
            case FileForm.Bytes:
                return Widen(file);
            case FileForm.Hex:
                return Widen(Codings.FromHex(Encoding.Latin1.GetString(file)));
            case FileForm.Base64:
                return Widen(Codings.FromBase64(Encoding.Latin1.GetString(file)));
        }
        TextCode code = CodeOf(form);
        int mark = ByteText.MarkLength(file, out TextCode marked);
        if (mark > 0 && (marked == code || (marked != TextCode.Utf8 && code is TextCode.Utf16 or TextCode.Utf16BigEnd)))
        {
            code = marked;
            file = file[mark..];
        }
        short[] text = ByteText.Decode(file, code, out loss);
        if (loss.Count > 0 && !replace)
        {
            throw new InvalidDataException(loss.Broken > 0
                ? $"{loss.Broken} places are no {form.ToString().ToUpperInvariant()}, the first is byte {loss.First}."
                : $"{loss.Foreign} characters are above {T3.TryteMax}, the first is at byte {loss.First}.");
        }
        return form == FileForm.Text ? EndLines(text, false) : text;
    }

    /// <exception cref="InvalidDataException">The form cannot hold one of the values.</exception>
    public static byte[] Write(ReadOnlySpan<short> trytes, FileForm form, bool replace, out TextLoss loss)
    {
        loss = TextLoss.None;
        switch (form)
        {
            case FileForm.Trytes:
                return WriteTrytes(trytes);
            case FileForm.Packed:
                return WriteTrytes(Codings.ToPacked(Narrow(trytes)));
            case FileForm.Trits:
                return TritFile.Write(trytes);
            case FileForm.Bytes:
                return Narrow(trytes);
            case FileForm.Hex:
                return Encoding.ASCII.GetBytes(Codings.ToHex(Narrow(trytes), true));
            case FileForm.Base64:
                return Encoding.ASCII.GetBytes(Codings.ToBase64(Narrow(trytes), true));
        }
        byte[] bytes = ByteText.Encode(trytes, CodeOf(form), out loss);
        if (loss.Count > 0 && !replace)
        {
            throw new InvalidDataException($"{loss.Foreign} trytes are no characters that {form.ToString().ToUpperInvariant()} has, the first is number {loss.First} with the value {trytes[loss.First]}.");
        }
        return form switch
        {
            FileForm.Utf16 => [0xFF, 0xFE, .. bytes],
            FileForm.Utf16Be => [0xFE, 0xFF, .. bytes],
            _ => bytes,
        };
    }

    /// <summary>All ends of lines become CR LF, or LF alone.</summary>
    public static short[] EndLines(ReadOnlySpan<short> text, bool returns)
    {
        List<short> result = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                continue;
            }
            if (text[i] == '\n' && returns)
            {
                result.Add((short)'\r');
            }
            result.Add(text[i]);
        }
        return [.. result];
    }

    private static TextCode CodeOf(FileForm form)
    {
        return form switch
        {
            FileForm.Utf16 => TextCode.Utf16,
            FileForm.Utf16Be => TextCode.Utf16BigEnd,
            FileForm.Latin1 => TextCode.Latin1,
            FileForm.Cp437 => TextCode.Cp437,
            _ => TextCode.Utf8,
        };
    }

    private static short[] Widen(ReadOnlySpan<byte> bytes)
    {
        short[] trytes = new short[bytes.Length];
        for (int i = 0; i < trytes.Length; i++)
        {
            trytes[i] = bytes[i];
        }
        return trytes;
    }

    private static byte[] Narrow(ReadOnlySpan<short> trytes)
    {
        byte[] bytes = new byte[trytes.Length];
        for (int i = 0; i < bytes.Length; i++)
        {
            if (trytes[i] is < 0 or > 255)
            {
                throw new InvalidDataException($"Tryte {i} is {trytes[i]}, and a byte is 0 to 255. TRITS holds every value.");
            }
            bytes[i] = (byte)trytes[i];
        }
        return bytes;
    }

    private static short[] ReadTrytes(ReadOnlySpan<byte> file)
    {
        if (file.Length % 2 != 0)
        {
            throw new InvalidDataException("The length is odd, and a tryte takes two bytes here.");
        }
        short[] trytes = new short[file.Length / 2];
        for (int i = 0; i < trytes.Length; i++)
        {
            trytes[i] = BinaryPrimitives.ReadInt16LittleEndian(file[(2 * i)..]);
            if (trytes[i] is < -T3.TryteMax or > T3.TryteMax)
            {
                throw new InvalidDataException($"Number {i} is {trytes[i]}, and a tryte ends at {T3.TryteMax}.");
            }
        }
        return trytes;
    }

    private static byte[] WriteTrytes(ReadOnlySpan<short> trytes)
    {
        byte[] bytes = new byte[checked(trytes.Length * 2)];
        for (int i = 0; i < trytes.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2 * i), trytes[i]);
        }
        return bytes;
    }
}
