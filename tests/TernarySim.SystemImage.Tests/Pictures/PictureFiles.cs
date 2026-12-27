using System.IO.Compression;
using System.Text;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Pictures;

/// <summary>A picture of the tests: red, green, blue and opacity of a pixel, each 0 to 255.</summary>
internal sealed record Sample(int Width, int Height, Func<int, int, (int R, int G, int B, int A)> At)
{
    /// <summary>A picture in which every part changes, with every value from 0 to 255 somewhere when it is large enough.</summary>
    public static Sample Colourful(int width, int height)
    {
        return new Sample(width, height, (int x, int y) => ((x * 7) + y & 255, (y * 11) + (x * x / 5) & 255, ((x + y) * 5) & 255, 255));
    }
}

/// <summary>Writes PNG, GIF and BMP files as other computers do, and says what the machine should make of a colour.</summary>
internal static class PictureFiles
{
    /// <summary>0 to 255 becomes -13 to 13.</summary>
    public static int Level(int value)
    {
        return (((value * 26) + 127) / 255) - 13;
    }

    public static int Dot(int r, int g, int b)
    {
        return (729 * Level(r)) + (27 * Level(g)) + Level(b);
    }

    /// <summary>What image_read() should give for a sample: transparent parts show the colour behind, white.</summary>
    public static int[] Dots(Sample s)
    {
        int[] dots = new int[s.Width * s.Height];
        for (int i = 0; i < dots.Length; i++)
        {
            (int r, int g, int b, int a) = s.At(i % s.Width, i / s.Width);
            int Mix(int c) => ((c * a) + (255 * (255 - a)) + 127) / 255;
            dots[i] = Dot(Mix(r), Mix(g), Mix(b));
        }
        return dots;
    }

    /// <summary>A system with files of bytes, one in each tryte, beside those that are texts or programs.</summary>
    public static ShellSystem Boot((string Path, byte[] Bytes)[] pictures, params (string Path, string Text)[] files)
    {
        return ShellSystem.Boot((TfsVolume volume) =>
        {
            foreach ((string path, byte[] bytes) in pictures)
            {
                volume.WriteFile(path, [.. bytes.Select((byte b) => (short)b)]);
            }
            foreach ((string path, string text) in files)
            {
                if (path.EndsWith(".EXE", StringComparison.Ordinal))
                {
                    AssemblyOutput built = ProgramBuilder.Build([new SourceText("test.c", text)], Path.Combine(LibraryHost.OsFolder, "lib"));
                    Assert.True(built.Success, string.Join('\n', built.Diagnostics));
                    SystemBuilder.InstallProgram(volume, path, built);
                }
                else
                {
                    volume.WriteText(path, text);
                }
            }
        });
    }

    // ------------------------------------------------------------------------------------------ PNG

    private static readonly int[][] Passes = [[0, 0, 8, 8], [4, 0, 8, 8], [0, 4, 4, 8], [2, 0, 4, 4], [0, 2, 2, 4], [1, 0, 2, 2], [0, 1, 1, 2]];

    /// <summary>
    /// type: 0 grey, 2 colours, 3 palette (6 x 6 x 6 colours or as many as the depth allows), 4 grey and opacity, 6 colours and opacity. The five filters take turns.
    /// </summary>
    public static byte[] Png(Sample s, int type = 2, int depth = 8, bool interlaced = false, CompressionLevel level = CompressionLevel.Optimal, int part = 3000, byte[]? transparent = null)
    {
        List<byte> raw = [];
        foreach (int[] pass in interlaced ? Passes : [[0, 0, 1, 1]])
        {
            int width = (s.Width - pass[0] + pass[2] - 1) / pass[2];
            int height = (s.Height - pass[1] + pass[3] - 1) / pass[3];
            if (width > 0 && height > 0)
            {
                Rows(raw, width, height, (int x, int y) => Values(s.At(pass[0] + (x * pass[2]), pass[1] + (y * pass[3])), type, depth), depth);
            }
        }
        using MemoryStream packed = new();
        using (ZLibStream zlib = new(packed, level, leaveOpen: true))
        {
            zlib.Write([.. raw]);
        }
        List<byte[]> chunks = [];
        if (type == 3)
        {
            chunks.Add(Chunk("PLTE", Palette(depth)));
        }
        if (transparent is not null)
        {
            chunks.Add(Chunk("tRNS", transparent));
        }
        byte[] data = packed.ToArray();
        for (int i = 0; i < data.Length; i += part)
        {
            chunks.Add(Chunk("IDAT", data[i..Math.Min(i + part, data.Length)]));
        }
        return PngOf([Header(s.Width, s.Height, depth, type, interlaced), .. chunks, Chunk("IEND", [])]);
    }

    public static byte[] PngOf(params byte[][] chunks)
    {
        return [137, 80, 78, 71, 13, 10, 26, 10, .. chunks.SelectMany((byte[] c) => c)];
    }

    public static byte[] Header(int width, int height, int depth, int type, bool interlaced = false)
    {
        return Chunk("IHDR", [.. Big(width), .. Big(height), (byte)depth, (byte)type, 0, 0, (byte)(interlaced ? 1 : 0)]);
    }

    public static byte[] Chunk(string name, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(name), .. data];
        return [.. Big(data.Length), .. body, .. Big(unchecked((int)Crc(body)))];
    }

    public static byte[] Zlib(byte[] raw)
    {
        using MemoryStream packed = new();
        using (ZLibStream zlib = new(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }
        return packed.ToArray();
    }

    private static byte[] Big(int value)
    {
        return [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    private static uint Crc(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
            }
        }
        return ~crc;
    }

    /// <summary>The colours of a palette: red grows fastest.</summary>
    public static (int R, int G, int B) Entry(int index, int depth)
    {
        return depth == 8 ? (index % 6 * 51, index / 6 % 6 * 51, index / 36 % 6 * 51) : (index * 255 / ((1 << depth) - 1), 255 - (index * 255 / ((1 << depth) - 1)), 51);
    }

    private static byte[] Palette(int depth)
    {
        return [.. Enumerable.Range(0, depth == 8 ? 216 : 1 << depth).SelectMany((int i) => new[] { (byte)Entry(i, depth).R, (byte)Entry(i, depth).G, (byte)Entry(i, depth).B })];
    }

    private static int[] Values((int R, int G, int B, int A) c, int type, int depth)
    {
        int Scale(int v) => depth == 16 ? (v << 8) + 77 : v >> (8 - depth);
        return type switch
        {
            0 => [Scale(c.R)],
            2 => [Scale(c.R), Scale(c.G), Scale(c.B)],
            3 => [c.R],                                                      // the sample gives the number of the colour
            4 => [Scale(c.R), Scale(c.A)],
            _ => [Scale(c.R), Scale(c.G), Scale(c.B), Scale(c.A)],
        };
    }

    private static void Rows(List<byte> raw, int width, int height, Func<int, int, int[]> at, int depth)
    {
        byte[] before = [];
        for (int y = 0; y < height; y++)
        {
            List<byte> row = [];
            int bits = 0;
            int held = 0;
            for (int x = 0; x < width; x++)
            {
                foreach (int v in at(x, y))
                {
                    if (depth == 16)
                    {
                        row.Add((byte)(v >> 8));
                        row.Add((byte)v);
                        continue;
                    }
                    held = (held << depth) + v;
                    bits += depth;
                    if (bits == 8)
                    {
                        row.Add((byte)held);
                        held = bits = 0;
                    }
                }
            }
            if (bits > 0)
            {
                row.Add((byte)(held << (8 - bits)));
            }
            int unit = Math.Max(1, at(0, 0).Length * depth / 8);
            int filter = y % 5;
            raw.Add((byte)filter);
            for (int i = 0; i < row.Count; i++)
            {
                int a = i >= unit ? row[i - unit] : 0;
                int b = y > 0 ? before[i] : 0;
                int c = i >= unit && y > 0 ? before[i - unit] : 0;
                int p = a + b - c;
                int paeth = Math.Abs(p - a) <= Math.Abs(p - b) && Math.Abs(p - a) <= Math.Abs(p - c) ? a : Math.Abs(p - b) <= Math.Abs(p - c) ? b : c;
                raw.Add((byte)(row[i] - (filter switch { 0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2, _ => paeth })));
            }
            before = [.. row];
        }
    }

    // ------------------------------------------------------------------------------------------ GIF

    /// <summary>A picture with 216 colours; `At` gives in R the number of the colour. A pixel with opacity 0 is transparent (number 215).</summary>
    public static byte[] Gif(Sample s, bool interlaced = false, int left = 0, int top = 0, int screenWidth = 0, int screenHeight = 0, bool ownColours = false)
    {
        List<byte> file = [.. Encoding.ASCII.GetBytes("GIF89a")];
        void Small(int v)
        {
            file.Add((byte)v);
            file.Add((byte)(v >> 8));
        }
        byte[] colours = [.. Palette(8), .. new byte[40 * 3]];
        Small(screenWidth > 0 ? screenWidth : s.Width);
        Small(screenHeight > 0 ? screenHeight : s.Height);
        file.AddRange([(byte)(ownColours ? 0x70 : 0xF7), 0, 0]);
        if (!ownColours)
        {
            file.AddRange(colours);
        }
        file.AddRange([0x21, 0xFE, 3, (byte)'h', (byte)'i', (byte)'!', 0]);          // a remark
        file.AddRange([0x21, 0xF9, 4, 1, 0, 0, 215, 0]);                              // 215 is transparent
        file.Add(0x2C);
        Small(left);
        Small(top);
        Small(s.Width);
        Small(s.Height);
        file.Add((byte)((ownColours ? 0x87 : 0) + (interlaced ? 0x40 : 0)));
        if (ownColours)
        {
            file.AddRange(colours);
        }
        List<int> rows = [];
        if (interlaced)
        {
            foreach ((int first, int step) in new[] { (0, 8), (4, 8), (2, 4), (1, 2) })
            {
                for (int y = first; y < s.Height; y += step)
                {
                    rows.Add(y);
                }
            }
        }
        else
        {
            rows.AddRange(Enumerable.Range(0, s.Height));
        }
        byte[] pixels = [.. rows.SelectMany((int y) => Enumerable.Range(0, s.Width).Select((int x) => s.At(x, y).A == 0 ? (byte)215 : (byte)s.At(x, y).R))];
        file.Add(8);
        byte[] packed = Lzw(pixels, 8);
        for (int i = 0; i < packed.Length; i += 255)
        {
            byte[] block = packed[i..Math.Min(i + 255, packed.Length)];
            file.Add((byte)block.Length);
            file.AddRange(block);
        }
        file.AddRange([0, 0x3B]);
        return [.. file];
    }

    private static byte[] Lzw(byte[] pixels, int bits)
    {
        List<byte> bytes = [];
        int held = 0;
        int count = 0;
        void Put(int code, int width)
        {
            held |= code << count;
            count += width;
            while (count >= 8)
            {
                bytes.Add((byte)held);
                held >>= 8;
                count -= 8;
            }
        }
        int clear = 1 << bits;
        Dictionary<(int, byte), int> known = [];
        int next = clear + 2;
        int width = bits + 1;
        Put(clear, width);
        int before = pixels[0];
        foreach (byte p in pixels.Skip(1))
        {
            if (known.TryGetValue((before, p), out int code))
            {
                before = code;
                continue;
            }
            Put(before, width);
            if (next < 4096)
            {
                known[(before, p)] = next++;
                if (next == (1 << width) + 1 && width < 12)
                {
                    width++;
                }
            }
            else
            {
                Put(clear, width);
                known.Clear();
                next = clear + 2;
                width = bits + 1;
            }
            before = p;
        }
        Put(before, width);
        next++;
        if (next == (1 << width) + 1 && width < 12)
        {
            width++;
        }
        Put(clear + 1, width);
        Put(0, 7);
        return [.. bytes];
    }

    // ------------------------------------------------------------------------------------------ BMP

    /// <summary>bits: 1, 4 and 8 with a palette (`At` gives the number of the colour in R), 16, 24 or 32 without.</summary>
    public static byte[] Bmp(Sample s, int bits = 24, bool fromTheTop = false, int packing = 0)
    {
        List<byte> file = [];
        void Number(int value, int size)
        {
            for (int i = 0; i < size; i++)
            {
                file.Add((byte)(value >> (8 * i)));
            }
        }
        int colours = bits <= 8 ? 1 << bits : 0;
        int row = ((s.Width * bits) + 31) / 32 * 4;
        int start = 54 + (4 * colours) + (packing == 3 ? 12 : 0);
        file.AddRange([(byte)'B', (byte)'M']);
        Number(start + (row * s.Height), 4);
        Number(0, 4);
        Number(start, 4);
        Number(40, 4);
        Number(s.Width, 4);
        Number(fromTheTop ? -s.Height : s.Height, 4);
        Number(1, 2);
        Number(bits, 2);
        Number(packing, 4);
        Number(row * s.Height, 4);
        Number(2835, 4);
        Number(2835, 4);
        Number(0, 4);
        Number(0, 4);
        if (packing == 3)
        {
            Number(0xFF0000, 4);
            Number(0xFF00, 4);
            Number(0xFF, 4);
        }
        for (int i = 0; i < colours; i++)
        {
            (int r, int g, int b) = Entry(i, bits);
            file.AddRange([(byte)b, (byte)g, (byte)r, 0]);
        }
        for (int i = 0; i < s.Height; i++)
        {
            int y = fromTheTop ? i : s.Height - 1 - i;
            int begin = file.Count;
            int held = 0;
            int many = 0;
            for (int x = 0; x < s.Width; x++)
            {
                (int r, int g, int b, int _) = s.At(x, y);
                if (bits <= 8)
                {
                    held = (held << bits) + r;
                    many += bits;
                    if (many == 8)
                    {
                        file.Add((byte)held);
                        held = many = 0;
                    }
                }
                else if (bits == 16)
                {
                    Number(((r >> 3) << 10) + ((g >> 3) << 5) + (b >> 3), 2);
                }
                else
                {
                    Number((r << 16) + (g << 8) + b, bits / 8);
                }
            }
            if (many > 0)
            {
                file.Add((byte)(held << (8 - many)));
            }
            file.AddRange(new byte[row - (file.Count - begin)]);
        }
        return [.. file];
    }
}
