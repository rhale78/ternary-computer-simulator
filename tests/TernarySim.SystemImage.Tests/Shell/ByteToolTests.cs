using System.Security.Cryptography;
using System.Text;
using TernarySim.Core.Binary;
using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>CONVERT, HASH and DUMP for files of bytes. CONVERT must do the same as <c>tern convert</c>.</summary>
public sealed class ByteToolTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-bytes-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private static short[] Wide(byte[] bytes)
    {
        return [.. bytes.Select(b => (short)b)];
    }

    /// <summary>What CONVERT writes on drive C: characters and trytes as they are, bytes one to a tryte.</summary>
    private static short[] Expected(short[] trytes, FileForm form)
    {
        return form switch
        {
            FileForm.Text or FileForm.Trytes => trytes,
            FileForm.Packed => Codings.ToPacked([.. trytes.Select(t => (byte)t)]),
            _ => Wide(Conversion.Write(trytes, form, false, out _)),
        };
    }

    /// <summary>Longer than the buffers, there and back, on both drives.</summary>
    [Fact]
    public void ConvertDoesWhatTheHostDoes()
    {
        Random random = new(7);
        short[] text = [.. Enumerable.Range(0, 5000).Select(i => (short)(i % 60 == 59 ? '\n' : random.Next(5) == 0 ? random.Next(0x3B1, 0x3C9) : random.Next(32, 127)))];
        short[] latin = [.. text.Select(c => c > 255 ? (short)'ü' : c)];
        short[] bytes = [.. Enumerable.Range(0, 4999).Select(_ => (short)random.Next(256))];
        short[] any = [.. Enumerable.Range(0, 4998).Select(_ => (short)random.Next(-9841, 9842))];
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, volume =>
        {
            volume.WriteFile(@"C:\T\TEXT", text);
            volume.WriteFile(@"C:\T\LATIN", latin);
            volume.WriteFile(@"C:\T\BYTES", bytes);
            volume.WriteFile(@"C:\T\ANY", any);
        });
        system.Run("cd t");
        (string File, short[] Content, FileForm From, FileForm[] To)[] all =
        [
            ("TEXT", text, FileForm.Text, [FileForm.Utf8, FileForm.Utf16, FileForm.Utf16Be, FileForm.Trits]),
            ("LATIN", latin, FileForm.Text, [FileForm.Latin1, FileForm.Cp437]),
            ("BYTES", bytes, FileForm.Bytes, [FileForm.Hex, FileForm.Base64, FileForm.Packed]),
            ("ANY", any, FileForm.Trytes, [FileForm.Trits]),
        ];
        foreach ((string file, short[] content, FileForm from, FileForm[] to) in all)
        {
            foreach (FileForm form in to)
            {
                string shown = system.Run($"convert {file} x /from:{from} /to:{form}", 4_000_000_000);
                Assert.True(shown.StartsWith($"x: {form.ToString().ToUpperInvariant()}, {content.Length} ", StringComparison.Ordinal), $"{form}: {shown}");
                shown = system.Run($"convert x y /from:{form} /to:{from}", 4_000_000_000);
                Assert.True(shown.StartsWith($"y: {from.ToString().ToUpperInvariant()}, {content.Length} ", StringComparison.Ordinal), $"{form}: {shown}");
                TfsVolume volume = system.CheckedVolume();
                Assert.Equal(Expected(content, form), volume.ReadFile(@"C:\T\X"));
                Assert.Equal(content, volume.ReadFile(@"C:\T\Y"));
            }
        }
        // On drive H a text is UTF-8, and the form TRITS is the file itself.
        system.Run(@"convert text h:\a.txt", 4_000_000_000);
        system.Run(@"convert any h:\a.trb /from:trytes", 4_000_000_000);
        Assert.Equal(ByteText.Encode(text, TextCode.Utf8, out _), File.ReadAllBytes(Path.Combine(_folder, "a.txt")));
        Assert.Equal(TritFile.Write(any), File.ReadAllBytes(Path.Combine(_folder, "a.trb")));
        Assert.Contains("taken for UTF8", system.Run(@"convert h:\a.txt b.txt", 4_000_000_000));
        Assert.Contains("taken for TRITS", system.Run(@"convert h:\a.trb b.exe", 4_000_000_000));
        Assert.Equal(text, system.CheckedVolume().ReadFile(@"C:\T\B.TXT"));
        Assert.Equal(any, system.CheckedVolume().ReadFile(@"C:\T\B.EXE"));
    }

    [Fact]
    public void ConvertGuessesAndChangesEndsOfLines()
    {
        File.WriteAllBytes(Path.Combine(_folder, "w.txt"), Encoding.UTF8.GetBytes("Grüße\r\nzwei\rdrei\r"));
        File.WriteAllBytes(Path.Combine(_folder, "p.xyz"), [0x89, 80, 0, 255]);
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, volume =>
        {
            volume.WriteText(@"C:\T\A", "Grüße\n\nEnde");
            volume.WriteFile(@"C:\T\B", [.. new short[] { 0xFF, 0xFE }, .. Wide(Encoding.Unicode.GetBytes("aé\n"))]);
            volume.WriteFile(@"C:\T\C", Wide([0x89, 80, 0, 255]));
            volume.WriteFile(@"C:\T\D", Wide(Encoding.UTF8.GetBytes("Grüße")));
            volume.WriteFile(@"C:\T\E", [5, -1]);
            volume.WriteFile(@"C:\T\F", [900, 10]);
            volume.WriteFile(@"C:\T\G", []);
        });
        system.Run("cd t");
        Assert.Contains("taken for TEXT", system.Run("convert a a1 /to:utf8 /e:crlf"));
        Assert.Contains("taken for UTF16\n", system.Run("convert b b1 /to:text"));
        Assert.Contains("taken for BYTES", system.Run("convert c c1"));
        Assert.Contains("taken for UTF8", system.Run("convert d d1 /to:text"));
        Assert.Contains("taken for TRYTES", system.Run("convert e e1.trb"));
        Assert.Contains("taken for TEXT", system.Run("convert f f1.txt"));
        Assert.Contains("0 characters", system.Run("convert g g1.txt"));
        Assert.Contains("taken for BYTES", system.Run(@"convert h:\p.xyz p"));
        system.Run(@"convert h:\w.txt w1 /from:text /to:text");
        system.Run(@"convert h:\w.txt w2 /from:utf8 /to:text");
        system.Run(@"convert a h:\w3 /to:text /e:crlf");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(Wide(Encoding.UTF8.GetBytes("Grüße\r\n\r\nEnde")), volume.ReadFile(@"C:\T\A1"));
        Assert.Equal("aé\n", volume.ReadText(@"C:\T\B1"));
        Assert.Equal("Grüße", volume.ReadText(@"C:\T\D1"));
        Assert.Equal(TritFile.Write([5, -1]), volume.ReadFile(@"C:\T\E1.TRB").Select(t => (byte)t));
        Assert.Equal("Grüße\nzwei\rdrei\r".Select(c => (short)c), volume.ReadFile(@"C:\T\W1"));
        Assert.Equal("Grüße\r\nzwei\rdrei\r".Select(c => (short)c), volume.ReadFile(@"C:\T\W2"));
        Assert.Equal(Encoding.UTF8.GetBytes("Grüße\r\n\r\nEnde"), File.ReadAllBytes(Path.Combine(_folder, "w3")));
    }

    [Fact]
    public void ConvertRefusesAndKeepsTheOldFile()
    {
        byte[] trb = TritFile.Write([1, 2, 3, 4, 5, 6]);
        byte[] flipped = [.. trb];
        flipped[20] ^= 1;
        ShellSystem system = ShellSystem.Boot(volume =>
        {
            volume.WriteText(@"C:\T\OLD", "old");
            volume.WriteFile(@"C:\T\N", [65, 300, -4]);
            volume.WriteFile(@"C:\T\U", Wide([65, 0xC3, 66]));
            volume.WriteFile(@"C:\T\H", Wide("12 3"u8.ToArray()));
            volume.WriteFile(@"C:\T\T1", Wide(flipped));
            volume.WriteFile(@"C:\T\T2", Wide(trb[..^1]));
            volume.WriteFile(@"C:\T\T3", Wide([.. trb, 121]));
            volume.WriteFile(@"C:\T\T4", Wide(trb[..9]));
            volume.WriteFile(@"C:\T\P", [17001 - 19683, 0]);
        });
        system.Run("cd t");
        foreach ((string command, string message) in new[]
        {
            ("n old /from:trytes /to:bytes", "tryte 1 is 300"),
            ("n old /from:text /to:latin1", "tryte 2 is -4"),
            ("n old /from:trytes /to:latin1", "tryte 1 is 300"),
            ("n old /from:bytes /to:trits", "tryte 1 is 300"),
            ("n old /from:trytes /to:text", "tryte 2 is -4"),
            ("n old /from:utf8 /to:text", "byte 1"),
            ("u old /from:utf8 /to:text", "byte 1"),
            ("h old /from:hex", "no HEX"),
            ("h old /from:base64", "no BASE64"),
            ("t1 old /from:trits /to:trytes", "check sum"),
            ("t2 old /from:trits /to:trytes", "end is missing"),
            ("t3 old /from:trits /to:trytes", "longer than"),
            ("t4 old /from:trits /to:trytes", "no head"),
            ("p old /from:packed", "no PACKED"),
            ("old old", "into itself"),
            ("none old", "File not found"),
            ("n old /from:utf9", "no form utf9"),
            ("n old /x", "switch /x"),
            ("n", "needs a file"),
        })
        {
            string shown = system.Run("convert " + command);
            Assert.True(shown.Contains(message, StringComparison.Ordinal), $"{command}: {shown}");
        }
        Assert.Equal("old", system.CheckedVolume().ReadText(@"C:\T\OLD"));
        Assert.Contains("1 of them became a ?", system.Run("convert u old /from:utf8 /to:text /r"));
        Assert.Equal("A?B", system.CheckedVolume().ReadText(@"C:\T\OLD"));
        Assert.Contains("2 of them became a ?", system.Run("convert n old /from:text /to:latin1 /r"));
        Assert.Equal("A??", system.CheckedVolume().ReadText(@"C:\T\OLD"));
    }

    [Fact]
    public void HashPrintsWhatOtherComputersPrint()
    {
        byte[] bytes = [.. Enumerable.Range(0, 3000).Select(i => (byte)(i * i))];
        File.WriteAllBytes(Path.Combine(_folder, "a.exe"), bytes);
        short[] any = [.. Enumerable.Range(0, 2000).Select(i => (short)((i * 37 % 19683) - 9841))];
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, volume =>
        {
            volume.WriteFile(@"C:\T\B", Wide(bytes));
            volume.WriteFile(@"C:\T\E", []);
            volume.WriteFile(@"C:\T\ANY", any);
        });
        string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.Contains(sha, system.Run(@"hash h:\a.exe"));
        string both = system.Run(@"hash t\b t\e");
        Assert.Contains(sha, both);
        Assert.Contains("CRC-32   00000000\n  SHA-256  e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", both);
        string refused = system.Run(@"hash t\any");
        Assert.Contains("tryte 0 is -9841", refused);
        Assert.DoesNotContain("SHA", refused);
        string packed = system.Run(@"hash t\any /t");
        Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(TritFile.Write(any))), packed);
        system.Run(@"copy /t t\any h:");
        Assert.Contains(packed.Split("SHA-256")[1].Trim(), system.Run(@"hash h:\any.trb"));
        Assert.Contains("File not found", system.Run(@"hash t\none"));
        Assert.Contains("needs the name", system.Run("hash"));
    }

    [Fact]
    public void DumpShowsBytesAndNumbers()
    {
        List<byte> numbers = [];
        foreach (double d in new[] { 1, -0.1, 1e300, 5e-324, 1.0 / 3, double.NaN, double.NegativeInfinity, 0 })
        {
            numbers.AddRange(BitConverter.GetBytes(d));
        }
        List<byte> singles = [];
        foreach (float f in new[] { 1.5f, 0.1f, float.MaxValue, 1e-45f, -1234567.9f, 0.0001f, float.PositiveInfinity, 16777216f })
        {
            singles.AddRange(BitConverter.GetBytes(f).Reverse());
        }
        File.WriteAllBytes(Path.Combine(_folder, "w.exe"), [.. Enumerable.Range(60, 20).Select(i => (byte)i)]);
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, volume =>
        {
            volume.WriteFile(@"C:\T\D", Wide([.. numbers]));
            volume.WriteFile(@"C:\T\F", Wide([.. singles]));
            volume.WriteFile(@"C:\T\I", Wide([1, 0, 255, 255, 0, 0, 0, 128, 7]));
            volume.WriteFile(@"C:\T\N", [65, -1, 66, 300]);
        });
        Assert.Equal("""
                   0  3c 3d 3e 3f 40 41 42 43 44 45 46 47 48 49 4a 4b  <=>?@ABCDEFGHIJK
                  16  4c 4d 4e 4f                                      LMNO
            """.ReplaceLineEndings("\n"), system.Run(@"dump h:\w.exe /x"));
        Assert.Contains("      18  4e  ", system.Run(@"dump h:\w.exe 18 1 /x"));
        Assert.Contains("has 20 bytes", system.Run(@"dump h:\w.exe 20 /x"));
        string[] words = system.Run(@"dump t\d /f64").Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["0", "1", "-0.1", "16", "1e+300", "5e-324", "32", "0.3333333333333333", "nan", "48", "-inf", "0"], words.Select(Short));
        words = system.Run(@"dump t\f /f32 /be").Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["0", "1.5", "0.100000001", "3.40282347e+38", "1.40129846e-45", "16", "-1234567.88", "0.0000999999975", "inf", "16777216"], words);
        Assert.Equal("       0        1      -1       0  -32768\n1 byte at the end is not enough for a number", system.Run(@"dump t\i /i16"));
        Assert.Contains("65535       0   32768", system.Run(@"dump t\i /u16"));
        Assert.Contains("-65535  -2147483648", system.Run(@"dump t\i /i32"));
        string bad = system.Run(@"dump t\n /x");
        Assert.Contains("41 ** 42 **", bad);
        Assert.Contains("2 of them hold a tryte that is no byte", bad);
        Assert.Contains("one way at a time", system.Run(@"dump t\n /x /f32"));
        Assert.Contains("do not go with", system.Run(@"dump t\n /x /d"));
        Assert.Contains("/BE goes with", system.Run(@"dump t\n /be"));
    }

    private static string Short(string number)
    {
        return double.TryParse(number, System.Globalization.CultureInfo.InvariantCulture, out double d) && !double.IsNaN(d) && !double.IsInfinity(d)
            ? d.ToString("R", System.Globalization.CultureInfo.InvariantCulture).Replace("E", "e") : number;
    }

    [Theory]
    [InlineData("convert", "Writes the content")]
    [InlineData("hash", "SHA-256")]
    [InlineData("dump", "/F64")]
    public void HelpIsThere(string name, string text)
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        Assert.Contains(text, system.Run("help " + name));
    }
}
