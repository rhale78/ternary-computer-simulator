using System.IO.Compression;
using System.Text;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Pictures;

/// <summary>
/// image.h on the machine: reading PNG, GIF and BMP, also damaged ones, and working with pictures. The library is built with
/// index checks here, as it is in the programs that open pictures.
/// </summary>
public sealed class ImageLibraryTests
{
    /// <summary>Gives the file in pieces of so many bytes, as a disk or a network would.</summary>
    private static string Program(byte[] file, string main, int piece = 1000)
    {
        StringBuilder text = new();
        foreach (byte b in file)
        {
            text.Append(b is >= 32 and < 127 and not (byte)'"' and not (byte)'\\' ? ((char)b).ToString() : $"\\u{{{(int)b:X}}}");
        }
        return $$"""
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include <image.h>
            static const char data[] = "{{text}}";
            static int at;
            static struct image im;
            static int give(void *with, char *to, int most)
            {
                int count = {{file.Length}} - at;
                count = count > most ? most : count;
                count = count > {{piece}} ? {{piece}} : count;
                memcpy(to, data + at, count);
                at += count;
                return count;
            }
            static void print(const struct image *p)
            {
                printf("%d %d", p->width, p->height);
                for (int i = 0; i < p->width * p->height; i++) printf(" %d", p->dots[i]);
                printf("\n");
            }
            {{main}}
            """;
    }

    private static int[] Read(byte[] file, int width, int height, int piece = 1000, int most = 100_000)
    {
        (string output, int code) = LibraryHost.Run(Program(file, $$"""
            int main(void) {
                int result = image_read(&im, give, NULL, {{most}}, IMAGE_WHITE);
                if (result != 1) { printf("result %d: %s", result, image_error(result)); return 1; }
                if (im.part) printf("part ");
                print(&im);
                return 0;
            }
            """, piece), 600_000_000, checks: true);
        Assert.True(code == 0, output);
        string[] words = output.Trim().Split(' ');
        Assert.Equal([$"{width}", $"{height}"], words[..2]);
        return [.. words[2..].Select(int.Parse)];
    }

    private static string Refused(byte[] file, int most = 100_000)
    {
        (string output, int code) = LibraryHost.Run(Program(file, $$"""
            int main(void) {
                int result = image_read(&im, give, NULL, {{most}}, IMAGE_WHITE);
                printf(result == 1 ? im.part ? "part" : "all" : image_error(result));
                if (result != 1 && im.dots != NULL) printf(" but it has dots");
                image_free(&im);
                return 0;
            }
            """), 600_000_000, checks: true);
        Assert.True(code == 0, output);
        return output;
    }

    // ------------------------------------------------------------------------------------------ PNG

    [Theory]
    [InlineData(0, 8, false)]
    [InlineData(0, 16, true)]
    [InlineData(2, 8, false)]
    [InlineData(2, 8, true)]
    [InlineData(2, 16, false)]
    [InlineData(4, 8, true)]
    [InlineData(4, 16, false)]
    [InlineData(6, 8, false)]
    [InlineData(6, 16, true)]
    public void Png_with_full_values(int type, int depth, bool interlaced)
    {
        Sample source = Sample.Colourful(37, 29);
        Sample s = source with { At = (int x, int y) => (source.At(x, y).R, source.At(x, y).G, source.At(x, y).B, type < 4 || x < 9 ? 255 : x < 18 ? 0 : (x * y * 3) & 255) };
        Sample seen = type is 0 or 4 ? s with { At = (int x, int y) => (s.At(x, y).R, s.At(x, y).R, s.At(x, y).R, s.At(x, y).A) } : s;
        Assert.Equal(PictureFiles.Dots(seen), Read(PictureFiles.Png(s, type, depth, interlaced), 37, 29));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    [InlineData(8, true)]
    public void Png_with_a_palette_and_with_few_greys(int depth, bool interlaced)
    {
        int colours = depth == 8 ? 216 : 1 << depth;
        Sample numbers = new(19, 13, (int x, int y) => (((x * 5) + (y * 3)) % colours, 0, 0, 255));
        Sample seen = numbers with
        {
            At = (int x, int y) =>
            {
                (int r, int g, int b) = PictureFiles.Entry(numbers.At(x, y).R, depth);
                return (r, g, b, numbers.At(x, y).R == 1 ? 0 : 255);         // colour 1 is transparent
            },
        };
        Assert.Equal(PictureFiles.Dots(seen), Read(PictureFiles.Png(numbers, 3, depth, interlaced, transparent: [255, 0]), 19, 13));
        if (depth < 8)
        {
            Sample greys = new(19, 13, (int x, int y) => (numbers.At(x, y).R << (8 - depth), 0, 0, 255));
            Sample grey = greys with { At = (int x, int y) => (numbers.At(x, y).R * 255 / (colours - 1), numbers.At(x, y).R * 255 / (colours - 1), numbers.At(x, y).R * 255 / (colours - 1), 255) };
            Assert.Equal(PictureFiles.Dots(grey), Read(PictureFiles.Png(greys, 0, depth, interlaced), 19, 13));
        }
    }

    [Theory]
    [InlineData(CompressionLevel.NoCompression, 7)]
    [InlineData(CompressionLevel.Fastest, 100)]
    [InlineData(CompressionLevel.SmallestSize, 1)]
    public void Png_from_every_kind_of_block_and_in_small_parts(CompressionLevel level, int part)
    {
        Sample s = Sample.Colourful(60, 40);
        Assert.Equal(PictureFiles.Dots(s), Read(PictureFiles.Png(s, 2, 8, false, level, part), 60, 40, piece: 13));
    }

    [Fact]
    public void Png_larger_than_the_window_of_the_packing()
    {
        Sample s = new(210, 130, (int x, int y) => (x * y & 255, (x + (y / 7)) & 255, x * 3 & 255, 255));
        Assert.Equal(PictureFiles.Dots(s), Read(PictureFiles.Png(s), 210, 130));
    }

    [Fact]
    public void A_picture_with_too_many_pixels_loses_some()
    {
        Sample s = Sample.Colourful(41, 31);
        int[] dots = PictureFiles.Dots(s);
        int[] half = [.. from y in Enumerable.Range(0, 16) from x in Enumerable.Range(0, 21) select dots[(y * 2 * 41) + (x * 2)]];
        Assert.Equal(half, Read(PictureFiles.Png(s), 21, 16, most: 400));
        Assert.Equal(half, Read(PictureFiles.Png(s, 2, 8, true), 21, 16, most: 400));
        Assert.Equal(half, Read(PictureFiles.Bmp(s), 21, 16, most: 400));
    }

    // ------------------------------------------------------------------------------------------ GIF and BMP

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Gif(bool interlaced, bool ownColours)
    {
        Sample numbers = new(97, 83, (int x, int y) => ((x * x / 7) + (y * 3) + (x * y / 11) & 127, 0, 0, x == y ? 0 : 255));
        Sample seen = numbers with
        {
            At = (int x, int y) =>
            {
                (int r, int g, int b) = PictureFiles.Entry(numbers.At(x, y).R, 8);
                return (r, g, b, numbers.At(x, y).A);
            },
        };
        Assert.Equal(PictureFiles.Dots(seen), Read(PictureFiles.Gif(numbers, interlaced, ownColours: ownColours), 97, 83, piece: 100));
    }

    [Fact]
    public void Gif_on_a_larger_screen_and_cut_by_a_smaller_one()
    {
        Sample red = new(6, 5, (int _, int _) => (5, 0, 0, 255));            // 5 is red
        int[] dots = Read(PictureFiles.Gif(red, left: 2, top: 1, screenWidth: 10, screenHeight: 4), 10, 4);
        int[] wanted = [.. from y in Enumerable.Range(0, 4) from x in Enumerable.Range(0, 10) select y >= 1 && x is >= 2 and < 8 ? PictureFiles.Dot(255, 0, 0) : 9841];
        Assert.Equal(wanted, dots);
    }

    [Theory]
    [InlineData(1, false, 0)]
    [InlineData(4, true, 0)]
    [InlineData(8, false, 0)]
    [InlineData(24, false, 0)]
    [InlineData(24, true, 0)]
    [InlineData(32, false, 0)]
    [InlineData(32, true, 3)]
    public void Bmp(int bits, bool fromTheTop, int packing)
    {
        Sample colours = Sample.Colourful(23, 17);
        Sample s = bits > 8 ? colours : colours with { At = (int x, int y) => (((x * 3) + y) % (bits == 8 ? 216 : 1 << bits), 0, 0, 255) };
        Sample seen = bits > 8 ? s : s with
        {
            At = (int x, int y) =>
            {
                (int r, int g, int b) = PictureFiles.Entry(s.At(x, y).R, bits);
                return (r, g, b, 255);
            },
        };
        Assert.Equal(PictureFiles.Dots(seen), Read(PictureFiles.Bmp(s, bits, fromTheTop, packing), 23, 17));
    }

    // ------------------------------------------------------------------------------------------ files that want to do harm

    public static TheoryData<string, string> Hostile()
    {
        TheoryData<string, string> data = [];
        Sample s = Sample.Colourful(20, 20);
        void Add(byte[] file, string wanted) => data.Add(Convert.ToBase64String(file), wanted);
        byte[] good = PictureFiles.Png(s);
        const string Unknown = "this is no picture that TernDOS knows";
        const string Damaged = "the picture is damaged";
        const string Large = "the picture is too large";
        Add([], Unknown);
        Add([137, 80], Unknown);
        Add(Encoding.ASCII.GetBytes("<html>not found</html>"), Unknown);
        Add([0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 74, 70, 73, 70, 0], "JPG pictures cannot be shown");
        Add(good[..8], Damaged);
        Add(good[..30], Damaged);
        Add(good[..60], Damaged);                                            // no complete row
        Add(PictureFiles.PngOf(PictureFiles.Header(0, 5, 8, 2)), Damaged);
        Add(PictureFiles.PngOf(PictureFiles.Header(-1, 5, 8, 2)), Large);
        Add(PictureFiles.PngOf(PictureFiles.Header(2_000_000_000, 2_000_000_000, 8, 2)), Large);
        Add(PictureFiles.PngOf(PictureFiles.Header(10_000, 5, 8, 2)), Large);
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 3, 2)), Damaged);
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 16, 3)), Damaged);
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 5)), Damaged);
        byte[] idat = PictureFiles.Chunk("IDAT", PictureFiles.Zlib(new byte[5 * 6]));
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 3), idat), Damaged);                                          // no palette
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 3), PictureFiles.Chunk("PLTE", new byte[900]), idat), Damaged);
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 3), PictureFiles.Chunk("PLTE", new byte[3]), PictureFiles.Chunk("tRNS", new byte[300]), idat), Damaged);
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 3), PictureFiles.Chunk("PLTE", new byte[3]), idat), "all");
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 0), PictureFiles.Chunk("IDAT", PictureFiles.Zlib([9, 0, 0, 0, 0, 0]))), Damaged);     // filter 9
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 0), PictureFiles.Chunk("IDAT", PictureFiles.Zlib(new byte[100_000]))), "all");        // more than belongs to it
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 0), PictureFiles.Chunk("IDAT", PictureFiles.Zlib(new byte[13]))), "part");            // less
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 0), PictureFiles.Chunk("IDAT", [0x78, 0x9C, 0x07])), Damaged);                         // block type 3
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 0), PictureFiles.Chunk("IDAT", [0x78, 0x9C, 0x03, 0x02, 0, 0])), Damaged);             // back to before the beginning
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 0), PictureFiles.Chunk("IDAT", [0x79, 0x9C, 0x03, 0])), Damaged);
        Add(PictureFiles.PngOf(PictureFiles.Header(5, 5, 8, 0), PictureFiles.Chunk("IDAT", [0x78, 0x9C, 0x01, 5, 0, 5, 0, 1, 2, 3])), Damaged);     // length and its check
        byte[] gif = PictureFiles.Gif(new Sample(20, 20, (int x, int y) => (x * y % 216, 0, 0, 255)));
        Add(gif[..10], Damaged);
        Add(gif[..500], Damaged);
        Add(gif[..900], "part");
        byte[] wide = [.. gif];
        wide[7] = 0xFF;
        wide[9] = 0xFF;
        Add(wide, Large);
        byte[] none = [.. gif];
        none[6] = none[7] = 0;
        Add(none, Damaged);
        byte[] bmp = PictureFiles.Bmp(s);
        Add(bmp[..40], Damaged);
        Add(bmp[..900], "part");
        byte[] far = [.. bmp];
        far[12] = 0x7F;                                                      // the pixels begin a long way behind the end
        Add(far, Damaged);
        byte[] huge = [.. bmp];
        huge[21] = 0x7F;
        Add(huge, Large);
        byte[] odd = [.. bmp];
        odd[28] = 7;
        Add(odd, "this kind of BMP is not known here");
        return data;
    }

    [Theory]
    [MemberData(nameof(Hostile))]
    public void Files_that_are_not_what_they_say(string file, string wanted)
    {
        Assert.Equal(wanted, Refused(Convert.FromBase64String(file)));
    }

    /// <summary>One byte is changed somewhere: whatever happens, the program goes on and nothing is written elsewhere.</summary>
    [Theory]
    [InlineData("png", "HEAP_MARKED")]
    [InlineData("gif", "HEAP_MARKED")]
    [InlineData("bmp", "HEAP_MARKED")]
    [InlineData("png", "HEAP_STRICT")]
    [InlineData("gif", "HEAP_STRICT")]
    [InlineData("bmp", "HEAP_STRICT")]
    public void Random_damage(string kind, string heap)
    {
        Sample s = Sample.Colourful(24, 18);
        Sample numbers = s with { At = (int x, int y) => (((x * y) + (x * 3)) % 216, 0, 0, 255) };
        byte[] file = kind == "png" ? PictureFiles.Png(numbers, 3, 8, true) : kind == "gif" ? PictureFiles.Gif(numbers) : PictureFiles.Bmp(numbers, 8);
        string text = Program(file, $$"""
            #include <heap.h>
            static char work[{{file.Length}}];
            static int hurt(void *with, char *to, int most)
            {
                int count = {{file.Length}} - at;
                count = count > most ? most : count;
                memcpy(to, work + at, count);
                at += count;
                return count;
            }
            int main(void) {
                int good = 0, bad = 0;
                heap_mode({{heap}});
                srand(7);
                for (int i = 0; i < 400; i++) {
                    char *guard = malloc(2000);
                    int result;
                    memcpy(work, data, sizeof(work));
                    for (int k = 0; k <= i % 3; k++) work[8 + abs(rand()) % (i % 2 ? sizeof(work) - 8 : 60)] = abs(rand()) % (i % 50 ? 256 : 9000);
                    memset(guard, 77, 2000);
                    at = 0;
                    result = image_read(&im, hurt, NULL, 5000, 0);
                    if (result == 1) good++; else bad++;
                    if (result == 1 && (im.width * im.height > 5000 || im.width < 1 || im.height < 1)) printf("%d x %d\n", im.width, im.height);
                    image_free(&im);
                    for (int k = 0; k < 2000; k++) if (guard[k] != 77) { printf("overwritten"); return 1; }
                    free(guard);
                }
                printf("%s", good > 9 && bad > 9 ? "both" : "strange");
                return 0;
            }
            """);
        ShellSystem system = ShellSystem.Boot((TernarySim.Storage.TfsVolume volume) => volume.WriteFile(@"C:\T\HURT.EXE", LibraryHost.Compile(text, checks: true).ToTrytes()));
        Assert.Equal("both", system.Run(@"\t\hurt", 6_000_000_000));
    }

    /// <summary>
    /// The same files for the program IMAGE as it is on drive C, under the kernel, with every block at the end of its pages:
    /// a single tryte written or read behind one would stop it.
    /// </summary>
    [Fact]
    public void Files_that_are_not_what_they_say_in_strict_mode()
    {
        (string File, string Wanted)[] files = [.. Hostile().Select(row => ((string)row[0], (string)row[1]))];
        ShellSystem system = PictureFiles.Boot([.. files.Select((item, i) => ($@"C:\T\H{i}.PNG", Convert.FromBase64String(item.File)))]);
        system.Run(@"cd \t");
        system.Run("SET HEAP=STRICT");
        for (int i = 0; i < files.Length; i++)
        {
            string shown = system.Run($"image h{i}.png out.bmp invert", 2_000_000_000).Trim();
            bool isRead = files[i].Wanted is "all" or "part";
            Assert.True(isRead ? shown.Contains("out.bmp: ") : shown.Contains(files[i].Wanted), $"{i}, {files[i].Wanted}: {shown}");
            Assert.DoesNotContain("stopped", shown);
            Assert.DoesNotContain("heap:", shown);
        }
        Assert.EndsWith("(built with checks)", system.Run("which image").Trim());
    }

    // ------------------------------------------------------------------------------------------ changing, against plain arithmetic

    private const int Wide = 23;
    private const int High = 14;

    private static (int[] Before, int[] After, int Width, int Height) Change(string call, int width = Wide, int height = High)
    {
        Sample s = Sample.Colourful(width, height);
        (string output, int code) = LibraryHost.Run(Program(PictureFiles.Png(s), $$"""
            int main(void) {
                image_read(&im, give, NULL, 100000, IMAGE_WHITE);
                {{call}}
                print(&im);
                return 0;
            }
            """), 600_000_000, checks: true);
        Assert.True(code == 0, output);
        string[] words = output.Trim().Split(' ');
        return (PictureFiles.Dots(s), [.. words[2..].Select(int.Parse)], int.Parse(words[0]), int.Parse(words[1]));
    }

    private static int[] Parts(int dot)
    {
        int red = (int)Math.Round(dot / 729.0);
        int green = (int)Math.Round((dot - (729 * red)) / 27.0);
        return [red, green, dot - (729 * red) - (27 * green)];
    }

    private static int Join(IEnumerable<int> parts)
    {
        return parts.Aggregate(0, (int sum, int part) => (27 * sum) + Math.Clamp(part, -13, 13));
    }

    /// <summary>Each part of each pixel from the nine around it, those at the edge twice.</summary>
    private static int[] Around(int[] dots, int width, int height, Func<int[], int> of)
    {
        return [.. from y in Enumerable.Range(0, height) from x in Enumerable.Range(0, width)
            select Join(Enumerable.Range(0, 3).Select((int part) => of([.. from dy in new[] { -1, 0, 1 } from dx in new[] { -1, 0, 1 }
                select Parts(dots[(Math.Clamp(y + dy, 0, height - 1) * width) + Math.Clamp(x + dx, 0, width - 1)])[part]])))];
    }

    [Fact]
    public void Light_contrast_grey_and_the_other_way_round()
    {
        (int[] before, int[] after, _, _) = Change("image_light(&im, 4, 100);");
        Assert.Equal(before.Select((int d) => Join(Parts(d).Select((int p) => p + 4))), after);
        (before, after, _, _) = Change("image_light(&im, -3, 150);");
        Assert.Equal(before.Select((int d) => Join(Parts(d).Select((int p) => (int)Math.Round(p * 1.5, MidpointRounding.AwayFromZero) - 3))), after);
        (before, after, _, _) = Change("image_invert(&im);", 23, 13);
        Assert.Equal(before.Select((int d) => -d), after);
        (before, after, _, _) = Change("image_grey(&im);");
        Assert.Equal(before.Select((int d) => 757 * (int)Math.Round(((3 * Parts(d)[0]) + (5 * Parts(d)[1]) + Parts(d)[2]) / 9.0)), after);
    }

    [Fact]
    public void Blur_sharpen_and_edges()
    {
        (int[] before, int[] after, int width, int height) = Change("image_blur(&im);");
        Assert.Equal(Around(before, width, height, (int[] n) => (int)Math.Round(n.Sum() / 9.0)), after);
        (before, after, _, _) = Change("image_sharpen(&im);");
        Assert.Equal(Around(before, width, height, (int[] n) => (5 * n[4]) - n[1] - n[3] - n[5] - n[7]), after);
        (before, after, _, _) = Change("image_edges(&im);");
        Assert.Equal(Around(before, width, height, (int[] n) => (Math.Abs((9 * n[4]) - n.Sum()) / 2) - 13), after);
        (before, after, _, _) = Change("image_blur(&im);", 1, 1);
        Assert.Equal(before, after);
    }

    [Fact]
    public void Turning_cutting_and_other_sizes()
    {
        (int[] before, int[] after, int width, int height) = Change("image_turn(&im, IMAGE_RIGHT);");
        Assert.Equal((High, Wide), (width, height));
        Assert.Equal(from y in Enumerable.Range(0, Wide) from x in Enumerable.Range(0, High) select before[((High - 1 - x) * Wide) + y], after);
        Assert.Equal(before, Change("image_turn(&im, IMAGE_RIGHT); image_turn(&im, IMAGE_LEFT);").After);
        Assert.Equal(before.Reverse(), Change("image_turn(&im, IMAGE_HALF);").After);
        Assert.Equal(before.Reverse(), Change("image_turn(&im, IMAGE_MIRROR); image_turn(&im, IMAGE_FLIP);").After);
        Assert.Equal(from y in Enumerable.Range(0, High) from x in Enumerable.Range(0, Wide) select before[(y * Wide) + Wide - 1 - x], Change("image_turn(&im, IMAGE_MIRROR);").After);
        (_, after, width, height) = Change("image_crop(&im, 5, -2, 9, 8);");
        Assert.Equal((9, 6), (width, height));
        Assert.Equal(from y in Enumerable.Range(0, 6) from x in Enumerable.Range(5, 9) select before[(y * Wide) + x], after);
        Assert.Equal(before, Change("if (image_crop(&im, 23, 0, 5, 5) != IMAGE_LARGE) im.width = 1;").After);
        foreach ((int w, int h) in new[] { (46, 28), (7, 5), (30, 9), (1, 1) })
        {
            (_, after, width, height) = Change($"image_resize(&im, {w}, {h});");
            Assert.Equal((w, h), (width, height));
            int Place(int k, int old, int now) => ((2 * k) + 1) * old / (6 * now);
            Assert.Equal(from y in Enumerable.Range(0, h) from x in Enumerable.Range(0, w)
                select Join(Enumerable.Range(0, 3).Select((int part) => (int)Math.Round((from i in Enumerable.Range(0, 3) from k in Enumerable.Range(0, 3)
                    select Parts(before[(Place((3 * y) + i, High, h) * Wide) + Place((3 * x) + k, Wide, w)])[part]).Sum() / 9.0))), after);
        }
    }

    /// <summary>A grey ramp keeps its brightness with 27 colours, and each way to mix uses only colours that are allowed.</summary>
    [Fact]
    public void Few_colours()
    {
        static double Mean(IEnumerable<int> dots) => dots.Average((int d) => Parts(d).Average());
        foreach (string colours in new[] { "image_standard(&c);", "image_paint(&c);", "image_choose(&c, &im, 9);" })
        {
            foreach (string how in new[] { "IMAGE_NEAREST", "IMAGE_PATTERN", "IMAGE_SPREAD" })
            {
                (int[] before, int[] after, _, _) = Change($"struct image_colors c; {colours} image_reduce(&im, &c, {how});", 60, 48);
                Assert.InRange(after.Distinct().Count(), 5, colours.Contains("choose") ? 9 : colours.Contains("paint") ? 21 : 27);
                if (how != "IMAGE_NEAREST")
                {
                    Assert.InRange(Mean(after) - Mean(before), -0.6, 0.6);
                }
                if (!colours.Contains("choose"))
                {
                    Assert.All(after, (int d) => Assert.All(Parts(d), (int p) => Assert.Contains(p, new[] { -13, 0, 13 })));
                }
            }
        }
        // a quarter of light becomes a pattern of black and grey, and pure colours stay what they are
        int[] flat = Change("struct image_colors c; image_standard(&c); memset(im.dots, GR(-7), im.width * im.height); image_reduce(&im, &c, IMAGE_PATTERN);".Replace("GR(-7)", "-7 * 757"), 16, 16).After;
        Assert.Equal([-9841, 0], flat.Distinct().Order());
        Assert.InRange(flat.Count((int d) => d == 0), 112, 144);
        Assert.All(Change("struct image_colors c; image_choose(&c, &im, 27); memset(im.dots, 9477, im.width * im.height); image_choose(&c, &im, 27); if (c.count == 1) image_reduce(&im, &c, IMAGE_SPREAD);").After, (int d) => Assert.Equal(9477, d));
    }

    [Fact]
    public void Dots_for_the_screen_and_back()
    {
        (int[] before, int[] after, _, _) = Change("""
            struct image_colors c;
            char *dots = malloc(8 * 14);
            image_standard(&c);
            image_reduce(&im, &c, IMAGE_PATTERN);
            image_dots(&im, &c, IMAGE_PATTERN, dots);
            struct image other;
            image_from_dots(&other, dots, im.width, im.height);
            if (memcmp(other.dots, im.dots, im.width * im.height)) printf("other ");
            """);
        Assert.Equal(before.Length, after.Length);
    }

    [Theory]
    [InlineData("OUT.BMP", "")]
    [InlineData("OUT.BMP", "image_reduce(&im, &c, IMAGE_SPREAD);")]
    [InlineData("OUT.PIC", "image_reduce(&im, &c, IMAGE_PATTERN);")]
    public void What_is_written_can_be_read_again(string name, string first)
    {
        Sample s = Sample.Colourful(50, 21);
        ShellSystem system = PictureFiles.Boot([(@"C:\T\IN.PNG", PictureFiles.Png(s))], (@"C:\T\SAVE.EXE", $$"""
            #include <stdio.h>
            #include <string.h>
            #include <image.h>
            int main(void) {
                struct image im, other;
                struct image_colors c;
                image_paint(&c);
                printf("%d ", image_load(&im, "C:\\T\\IN.PNG", 100000, 0));
                {{first}}
                printf("%d ", image_save(&im, "C:\\T\\{{name}}"));
                printf("%d ", image_load(&other, "C:\\T\\{{name}}", 100000, 0));
                printf("%d ", other.width == 50 && other.height == 21 && memcmp(im.dots, other.dots, 50 * 21) == 0);
                printf("%s", image_error(image_save(&im, "C:\\NO\\{{name}}")));
                return 0;
            }
            """));
        Assert.StartsWith("1 1 1 1 ", system.Run(@"\t\save"));
        short[] file = system.CheckedVolume().ReadFile(@"C:\T\" + name);
        Assert.Equal(name == "OUT.PIC" ? 6 + (17 * 21) : first.Length > 0 ? 54 + (52 * 21) + (4 * Colours(file)) : 54 + (152 * 21), file.Length);
    }

    private static int Colours(short[] bmp)
    {
        return bmp[46];
    }

    // ------------------------------------------------------------------------------------------ what a review asked for on 2026-12-26

    /// <summary>A block with fixed codes that unpacks to `fill` bytes, then `many` stored blocks of one byte each, then an empty one.</summary>
    private static (byte[] Packed, byte[] Plain) SmallBlocks(int fill, int many)
    {
        List<byte> packed = [];
        List<byte> plain = [];
        int held = 0;
        int count = 0;
        void Bit(int bit)
        {
            held |= bit << count;
            if (++count == 8)
            {
                packed.Add((byte)held);
                held = count = 0;
            }
        }
        void Code(int code, int length)                                      // codes come with their highest bit first
        {
            for (int i = length - 1; i >= 0; i--)
            {
                Bit((code >> i) & 1);
            }
        }
        void Stored(byte[] bytes, int last)
        {
            Bit(last);
            Bit(0);
            Bit(0);
            while (count > 0)
            {
                Bit(0);
            }
            packed.AddRange([(byte)bytes.Length, 0, (byte)~bytes.Length, 0xFF, .. bytes]);
        }
        Bit(0);
        Bit(1);
        Bit(0);
        while (plain.Count < fill)
        {
            if (plain.Count >= 3 && fill - plain.Count >= 258)
            {
                Code(0xC5, 8);                                               // 258 bytes ...
                Code(2, 5);                                                  // ... from 3 before
                for (int i = 0; i < 258; i++)
                {
                    plain.Add(plain[^3]);
                }
                continue;
            }
            byte letter = (byte)(plain.Count % 100);
            Code(0x30 + letter, 8);
            plain.Add(letter);
        }
        Code(0, 7);
        for (int i = 0; i < many; i++)
        {
            byte[] one = [(byte)((i * 7) & 255)];
            Stored(one, 0);
            plain.AddRange(one);
        }
        Stored([], 1);
        return ([.. packed], [.. plain]);
    }

    private static int Sum(byte[] bytes)
    {
        return bytes.Aggregate(0, (int sum, byte b) => ((sum * 3) + b) % 1_000_003);
    }

    /// <summary>The buffer has 65,536 bytes, is emptied from 65,236 on and keeps 32,768. What lies behind it may not change.</summary>
    [Theory]
    [InlineData(32_767)]
    [InlineData(32_768)]
    [InlineData(32_769)]
    [InlineData(65_235)]
    [InlineData(65_236)]
    [InlineData(65_237)]
    [InlineData(65_493)]                                                     // the longest repetition begins at 65,235
    public void Many_small_stored_blocks_stay_inside_the_window(int fill)
    {
        (byte[] packed, byte[] plain) = SmallBlocks(fill, 700);
        (string output, int code) = LibraryHost.Run(Program(packed, """
            #include <inflate.h>
            static char *guard;
            static int all, sum;
            static char piece[100];
            static int more(void *with, const char **from)
            {
                if (guard == NULL) {               /* the next memory behind that of inflate() */
                    guard = malloc(2000);
                    memset(guard, 77, 2000);
                }
                *from = piece;
                return give(NULL, piece, 100);
            }
            static int take(void *with, const char *bytes, int count)
            {
                all += count;
                for (int i = 0; i < count; i++) sum = (sum * 3 + bytes[i]) % 1000003;
                return 1;
            }
            int main(void) {
                int result = inflate(more, take, NULL, 0);
                int changed = 0;
                for (int i = 0; i < 2000; i++) changed += guard[i] != 77;
                printf("%d, %d bytes, sum %d, %d changed", result, all, sum, changed);
                return 0;
            }
            """), 600_000_000, checks: true);
        Assert.Equal(($"1, {plain.Length} bytes, sum {Sum(plain)}, 0 changed", 0), (output, code));
    }

    /// <summary>Under the real kernel large copies go to the block mover, also the one that empties the window and overlaps itself.</summary>
    [Fact]
    public void A_large_picture_is_right_under_the_kernel()
    {
        Sample s = new(300, 260, (int x, int y) => (x * y & 255, (x + (y / 7)) & 255, x * 3 & 255, 255));
        int wanted = PictureFiles.Dots(s).Aggregate(0, (int sum, int d) => ((sum * 3) + d + 9841) % 1_000_003);
        ShellSystem system = PictureFiles.Boot([(@"C:\T\IN.PNG", PictureFiles.Png(s))], (@"C:\T\SUM.EXE", """
            #include <stdio.h>
            #include <image.h>
            int main(void) {
                struct image im;
                int sum = 0;
                int result = image_load(&im, "C:\\T\\IN.PNG", 100000, 0);
                for (int i = 0; i < im.width * im.height; i++) sum = (sum * 3 + im.dots[i] + 9841) % 1000003;
                printf("%d %d %d", result, im.part, sum);
                return 0;
            }
            """));
        Assert.Equal($"1 0 {wanted}", system.Run(@"\t\sum", 2_000_000_000));
    }

    /// <summary>The same as Refused() for files whose trytes are no bytes.</summary>
    private static string RefusedTrytes(string trytes, int most = 100_000)
    {
        (string output, int code) = LibraryHost.Run($$"""
            #include <stdio.h>
            #include <string.h>
            #include <image.h>
            static const char data[] = { {{trytes}} };
            static int at;
            static struct image im;
            static int give(void *with, char *to, int most)
            {
                int count = sizeof(data) - at;
                count = count > most ? most : count;
                memcpy(to, data + at, count);
                at += count;
                return count;
            }
            int main(void) {
                int result = image_read(&im, give, NULL, {{most}}, IMAGE_WHITE);
                if (result != 1) printf("%s", image_error(result));
                else printf("%s %d x %d", im.part ? "part" : "all", im.width, im.height);
                return 0;
            }
            """, 600_000_000, checks: true);
        Assert.True(code == 0, output);
        return output;
    }

    [Fact]
    public void Pic_with_sizes_that_cannot_be()
    {
        const string Damaged = "the picture is damaged";
        Assert.Equal(Damaged, RefusedTrytes("80, 73, 67, 1, 9841, 9841, 0, 0, 0"));
        Assert.Equal(Damaged, RefusedTrytes("80, 73, 67, 1, 0, 5, 0, 0, 0"));
        Assert.Equal(Damaged, RefusedTrytes("80, 73, 67, 1, 5, 0, 0, 0, 0"));
        Assert.Equal(Damaged, RefusedTrytes("80, 73, 67, 1, -5, -5, 0, 0, 0"));
        Assert.Equal("all 3 x 2", RefusedTrytes("80, 73, 67, 1, 3, 2, 0, 0"));
        // a head that promises 933,800 trytes and brings two rows: no more memory than the pixels that were allowed
        Assert.Equal("part 334 x 234", RefusedTrytes("80, 73, 67, 1, 2000, 1400, " + string.Join(", ", Enumerable.Repeat(0, 2 * 667))));
    }

    [Fact]
    public void Gif_with_frames_that_do_not_belong_to_their_screen()
    {
        Sample red = new(6, 5, (int _, int _) => (5, 0, 0, 255));
        byte[] Frame(int left, int top, int width, int height)
        {
            byte[] file = PictureFiles.Gif(red, screenWidth: 20, screenHeight: 20);
            int at = Array.LastIndexOf(file, (byte)0x2C, file.Length - 12) + 1;
            foreach (int value in new[] { left, top, width, height })
            {
                file[at++] = (byte)value;
                file[at++] = (byte)(value >> 8);
            }
            return file;
        }
        Assert.Equal("the picture is too large", Refused(Frame(0, 0, 1000, 1000)));   // more than the 100,000 pixels that are allowed
        Assert.Equal("the picture is too large", Refused(Frame(0, 0, 9841, 9841)));
        Assert.Equal("the picture is too large", Refused(Frame(0, 0, 65535, 65535)));
        Assert.Equal("all", Refused(Frame(0, 0, 6, 5)));
        Assert.Equal("all", Refused(Frame(17, 18, 6, 5)));                    // cut at the edge
        Assert.Equal("the picture is damaged", Refused(Frame(20, 0, 6, 5)));  // nothing of it can be seen
        Assert.Equal("the picture is damaged", Refused(Frame(0, 65535, 6, 5)));
    }

    [Fact]
    public void A_length_that_runs_over_and_a_limit_of_nothing()
    {
        byte[] good = PictureFiles.Png(Sample.Colourful(20, 20));
        byte[] false_part = [0x7F, 0xFF, 0xFF, 0xFF, (byte)'P', (byte)'L', (byte)'T', (byte)'E'];
        Assert.Equal("the picture is damaged", Refused([.. good[..33], .. false_part, .. good[33..]]));
        byte[] bmp = PictureFiles.Bmp(Sample.Colourful(20, 20), 24);
        new byte[] { 0, 0, 0, 0x80 }.CopyTo(bmp, 10);                         // the pixels begin far in front of the file
        Assert.Equal("the picture is damaged", Refused(bmp));
        new byte[] { 53, 0, 0, 0 }.CopyTo(bmp, 10);
        Assert.Equal("the picture is damaged", Refused(bmp));
        Assert.Equal("all", Refused(good, most: 0));                          // one pixel is always allowed
    }

    [Fact]
    public void Sizes_at_the_end_of_a_word_for_cutting_and_scaling()
    {
        (int[] before, int[] after, int width, int height) = Change("image_crop(&im, 5, 4, 193710244, 193710244);");
        Assert.Equal((Wide - 5, High - 4), (width, height));
        Assert.Equal(from y in Enumerable.Range(4, High - 4) from x in Enumerable.Range(5, Wide - 5) select before[(y * Wide) + x], after);
        const string Refuse = """
            if (image_crop(&im, -193710244, 0, 5, 5) != IMAGE_LARGE || image_crop(&im, 193710244, 0, 193710244, 5) != IMAGE_LARGE
                || image_crop(&im, 0, 0, -5, 5) != IMAGE_LARGE || image_resize(&im, 0, 5) != IMAGE_LARGE || image_resize(&im, 5, -1) != IMAGE_LARGE
                || image_resize(&im, 9842, 1) != IMAGE_LARGE || image_resize(&im, 193710244, 193710244) != IMAGE_LARGE
                || image_resize(&im, 9841, 9841) == 1) im.width = 1;
            """;
        Assert.Equal(before, Change(Refuse).After);
    }
}
