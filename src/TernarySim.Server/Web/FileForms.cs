using System.Text;
using TernarySim.Core.Binary;
using TernarySim.Storage;

namespace TernarySim.Server.Web;

/// <summary>What the bytes of a request or an answer stand for.</summary>
public enum TransferForm
{
    ByName,
    Text,
    Bytes,
    Trits,
}

/// <param name="Form"><c>text</c>, <c>bytes</c>, <c>trytes</c> (two bytes each) or <c>trits</c> (a .TRB file).</param>
public sealed record FileBytes(byte[] Bytes, string Form);

/// <summary>Trytes of drive C as bytes for the browser, and back. Nothing is cut: what does not fit is refused, or comes as .TRB.</summary>
public static class FileForms
{
    public static TransferForm Parse(string? name)
    {
        return name switch
        {
            null => TransferForm.ByName,
            "text" => TransferForm.Text,
            "bytes" => TransferForm.Bytes,
            "trits" => TransferForm.Trits,
            _ => throw ApiException.Bad("The form is text, bytes or trits."),
        };
    }

    /// <exception cref="ApiException">The form that was asked for cannot hold the file.</exception>
    public static FileBytes FromDisk(string path, ReadOnlySpan<short> trytes, TransferForm wanted)
    {
        FileForm form = wanted == TransferForm.ByName ? ByName(path) : Asked(wanted);
        if (wanted == TransferForm.ByName && form == FileForm.Text && trytes.Contains((short)0))
        {
            form = FileForm.Bytes;              // no text on the way back either, see ToDisk
        }
        try
        {
            return new FileBytes(Conversion.Write(trytes, form, false, out _), NameOf(form));
        }
        catch (InvalidDataException) when (wanted == TransferForm.ByName)
        {
            return new FileBytes(TritFile.Write(trytes), NameOf(FileForm.Trits));
        }
        catch (InvalidDataException e)
        {
            throw ApiException.Unfit($"{path} does not fit into this form. {e.Message}");
        }
    }

    /// <exception cref="ApiException">The bytes are not what the form or the name promises.</exception>
    public static short[] ToDisk(string path, ReadOnlySpan<byte> bytes, TransferForm given)
    {
        FileForm form = given == TransferForm.ByName ? ByName(path) : Asked(given);
        if (given == TransferForm.ByName && form == FileForm.Text && !ByteText.LooksLikeText(bytes, false))
        {
            form = FileForm.Bytes;
        }
        return Read(path, bytes, form);
    }

    /// <summary>What a program in the machine reads from this file of drive H.</summary>
    public static short[] FromHost(string path, ReadOnlySpan<byte> bytes)
    {
        return Read(path, bytes, HostForm(path, bytes));
    }

    /// <summary>What the content of a file of drive H is.</summary>
    public static string NameOnHost(string path, ReadOnlySpan<byte> bytes)
    {
        return NameOf(HostForm(path, bytes));
    }

    private static FileForm HostForm(string path, ReadOnlySpan<byte> bytes)
    {
        FileForm form = TritFile.IsFor(path) ? FileForm.Trits : ByName(path);
        return form == FileForm.Text && !ByteText.LooksLikeText(bytes, false) ? FileForm.Bytes : form;
    }

    private static short[] Read(string path, ReadOnlySpan<byte> bytes, FileForm form)
    {
        try
        {
            return Conversion.Read(bytes, form, false, out _);
        }
        catch (InvalidDataException) when (form == FileForm.Trytes)
        {
            throw ApiException.Bad("This is not a program or picture for the ternary machine.");
        }
        catch (InvalidDataException e)
        {
            throw ApiException.Unfit($"{path}: {e.Message}{(form == FileForm.Text ? " As bytes it can be stored unchanged." : "")}");
        }
    }

    private static FileForm Asked(TransferForm form)
    {
        return form switch
        {
            TransferForm.Text => FileForm.Text,
            TransferForm.Bytes => FileForm.Bytes,
            _ => FileForm.Trits,
        };
    }

    private static FileForm ByName(string path)
    {
        return TryteFile.IsFor(path) ? FileForm.Trytes : ByteFile.IsFor(path) || TritFile.IsFor(path) ? FileForm.Bytes : FileForm.Text;
    }

    private static string NameOf(FileForm form)
    {
        return form.ToString().ToLowerInvariant();
    }
}
