using TernarySim.Core.Binary;

namespace TernarySim.Cli;

/// <summary>tern convert: the CONVERT of TernDOS for files of this computer (docs/spec/12-binary.md).</summary>
internal static class ConvertCommand
{
    public const string Usage =
        """
        tern convert from to [--from form] [--to form] [--ends crlf|lf] [--replace]

          text     UTF-8 with plain ends of lines, as on drive H
          utf8 utf16 utf16be latin1 cp437     other texts
          bytes    as they are
          trytes   two bytes each, as in an .EXE, .PIC or .PAK
          trits    .TRB: any trytes, with a check sum
          packed   seven bytes in four trytes, two bytes for each tryte
          hex base64     bytes written with characters

        Without --from the content decides, and what it was taken for is printed. Without --to the name does:
        .TRB is trits, .EXE .PIC .PAK are trytes, .HEX is hex, .B64 is base64, .TXT is text, all others are bytes.
        What does not fit is refused, and the file "to" stays as it was. --replace writes a question mark for
        characters that the other side does not have, and counts them.
        """;

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors)
    {
        CommandArguments given = CommandArguments.Parse(arguments, ["--replace"], ["--from", "--to", "--ends"]).Expect(2, 2);
        string source = given.At(0)!;
        string target = given.At(1)!;
        string? ends = given.Value("--ends")?.ToLowerInvariant();
        if (ends is not (null or "crlf" or "lf"))
        {
            throw new UsageException("--ends is crlf or lf.");
        }
        FileForm? from = FormOf(given.Value("--from"));
        FileForm to = FormOf(given.Value("--to")) ?? FormFor(target);
        bool replace = given.Has("--replace");
        byte[] file = File.ReadAllBytes(source);
        if (from is null)
        {
            from = Conversion.Guess(file, source);
            output.WriteLine($"{source}: taken for {Name(from.Value)}");
        }
        short[] trytes = Conversion.Read(file, from.Value, replace, out TextLoss lost);
        if (ends is not null)
        {
            trytes = Conversion.EndLines(trytes, ends == "crlf");
        }
        byte[] result = Conversion.Write(trytes, to, replace, out TextLoss missing);
        // Everything has worked before the target is touched, and it gets its new content at once.
        string beside = $"{Path.GetFullPath(target)}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(beside, result);
            File.Move(beside, target, true);
        }
        finally
        {
            File.Delete(beside);
        }
        output.WriteLine($"{target}: {Name(to)}, {result.Length} bytes");
        if (lost.Count + missing.Count > 0)
        {
            output.WriteLine($"{lost.Count + missing.Count} characters became a question mark");
        }
        return 0;
    }

    private static string Name(FileForm form)
    {
        return form.ToString().ToLowerInvariant();
    }

    private static FileForm? FormOf(string? name)
    {
        if (name is null)
        {
            return null;
        }
        return Conversion.TryParse(name, out FileForm form) ? form : throw new UsageException($"There is no form '{name}'.");
    }

    private static FileForm FormFor(string target)
    {
        return Path.GetExtension(target).ToUpperInvariant() switch
        {
            TritFile.Extension => FileForm.Trits,
            ".EXE" or ".LIB" or ".PIC" or ".PAK" => FileForm.Trytes,
            ".HEX" => FileForm.Hex,
            ".B64" => FileForm.Base64,
            ".TXT" => FileForm.Text,
            _ => FileForm.Bytes,
        };
    }
}
