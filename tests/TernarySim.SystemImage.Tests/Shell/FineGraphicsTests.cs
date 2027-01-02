using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>graph.h in fine graphics, on the real kernel: every pixel against a slow and simple model, and what the drawing costs.</summary>
public sealed class FineGraphicsTests(ITestOutputHelper log)
{
    private const int Picture = MemorySystem.VramCentre - MemorySystem.VramMax;

    private const string Header = """
        #include <graph.h>
        #include <conio.h>
        #include <dos.h>
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        int seed;
        int next(int range) { seed = seed * 1664525 + 101390422; int n = seed / 729 % range; return n < 0 ? -n : n; }

        """;

    /// <summary>
    /// Pictures that end exactly where the memory of the program ends. The rows were read, and written, in whole words, so the last one reached one
    /// tryte into the next page. The page guard found that on 2026-12-31: it had stopped WIN, which showed the pictures of a web page.
    /// </summary>
    [Fact]
    public void APictureAtTheEndOfABlock_IsReadAndWrittenToItsLastTryteOnly()
    {
        ShellSystem system = BootWith("""
            int main(void) {
                char *block = dos_alloc(700);
                char *last = (char *)(((int)block >> 6 << 6) + 364);
                int wrong = 0;
                gr_openfine();
                for (int width = 1; width <= 14; width++) {
                    for (int x = 0; x < 6; x++) {
                        int size = gr_size(width, 2);
                        char *picture = last + 1 - size;
                        for (int i = 0; i < 40; i++) { gr_pixel(i, 0, next(27) - 13); gr_pixel(i, 1, next(27) - 13); }
                        gr_save(x, 0, width, 2, picture);
                        for (int to = 0; to < 6; to++) {
                            gr_draw(to + 60, 5, width, 2, picture);
                            for (int i = 0; i < 2 * width; i++) wrong += gr_get(to + 60 + i % width, 5 + i / width) != gr_get(x + i % width, i / width);
                        }
                    }
                }
                gr_close();
                printf("wrong %d", wrong);
                return 0;
            }
            """);
        string output = system.Run(@"\t\test", 1_000_000_000);
        Assert.True(output.EndsWith("wrong 0", StringComparison.Ordinal), output);
    }

    /// <summary>The same numbers as next() of the programs.</summary>
    private sealed class Dice(int seed)
    {
        private int _seed = seed;

        public int Next(int range)
        {
            _seed = T3.Wrap18((_seed * 1664525L) + 101390422);
            return Math.Abs(_seed / 729 % range);
        }
    }

    /// <summary>One pixel at a time, and a copy of the whole picture before anything moves.</summary>
    private sealed class Model
    {
        private readonly int _width;
        private readonly int _height;
        private int _left;
        private int _top;
        private int _right;
        private int _bottom;

        public Model(bool isFine)
        {
            _width = isFine ? 648 : 243;
            _height = isFine ? 486 : 162;
            Pixels = new int[_width, _height];
            for (int x = 0; x < _width; x++)
            {
                for (int y = 0; y < _height; y++)
                {
                    Pixels[x, y] = isFine ? -13 : -9841;
                }
            }
            Clip(0, 0, _width, _height);
        }

        public int[,] Pixels { get; private set; }

        public void Clip(int x, int y, int width, int height)
        {
            (_left, _top, _right, _bottom) = (Math.Max(x, 0), Math.Max(y, 0), Math.Min(x + width, _width), Math.Min(y + height, _height));
        }

        public void NoClip()
        {
            Clip(0, 0, _width, _height);
        }

        public void Pixel(int x, int y, int colour)
        {
            if (x >= _left && x < _right && y >= _top && y < _bottom)
            {
                Pixels[x, y] = colour;
            }
        }

        public void Fill(int x, int y, int width, int height, int colour)
        {
            for (int i = 0; i < width; i++)
            {
                for (int j = 0; j < height; j++)
                {
                    Pixel(x + i, y + j, colour);
                }
            }
        }

        public void Line(int x1, int y1, int x2, int y2, int colour)
        {
            int dx = Math.Abs(x2 - x1);
            int dy = Math.Abs(y2 - y1);
            int error = dx - dy;
            while (true)
            {
                Pixel(x1, y1, colour);
                if (x1 == x2 && y1 == y2)
                {
                    return;
                }
                int twice = 2 * error;
                if (twice > -dy)
                {
                    error -= dy;
                    x1 += Math.Sign(x2 - x1);
                }
                if (twice < dx)
                {
                    error += dx;
                    y1 += Math.Sign(y2 - y1);
                }
            }
        }

        public void Circle(int cx, int cy, int radius, int colour, bool isFilled)
        {
            int x = radius;
            int error = 1 - radius;
            for (int y = 0; x >= y;)
            {
                foreach ((int across, int down) in new[] { (x, y), (x, -y), (y, x), (y, -x) })
                {
                    if (isFilled)
                    {
                        Fill(cx - across, cy + down, (2 * across) + 1, 1, colour);
                    }
                    else
                    {
                        Pixel(cx - across, cy + down, colour);
                        Pixel(cx + across, cy + down, colour);
                    }
                }
                y++;
                if (error >= 0)
                {
                    x--;
                }
                error += error < 0 ? (2 * y) + 1 : (2 * (y - x)) + 1;
            }
        }

        public void Copy(int x, int y, int width, int height, int toX, int toY)
        {
            int[,] before = (int[,])Pixels.Clone();
            for (int i = 0; i < width; i++)
            {
                for (int j = 0; j < height; j++)
                {
                    if (x + i >= 0 && x + i < _width && y + j >= 0 && y + j < _height)
                    {
                        Pixel(toX + i, toY + j, before[x + i, y + j]);
                    }
                }
            }
        }
    }

    private static ShellSystem BootWith(string source)
    {
        AssemblyOutput program = ProgramBuilder.Build([new SourceText("test.c", Header + source)], Path.Combine(LibraryHost.OsFolder, "lib"));
        Assert.True(program.Success, string.Join('\n', program.Diagnostics));
        return ShellSystem.BootWithProgram(@"C:\T\TEST.EXE", program);
    }

    private static int Pixel(Computer computer, bool isFine, int x, int y)
    {
        if (!isFine)
        {
            return computer.Memory.ReadTryte(MemorySystem.VramCentre + 19683 + (y * 243) + x);
        }
        int tryte = computer.Memory.ReadTryte(Picture + (y * 216) + (x / 3));
        return T3.ShiftCount(T3.Shr(tryte, 3 * (x % 3)));
    }

    private const string Random = """
        char bits[60];
        int mask[60];
        char kept[14000];
        int main(int argc, char **argv) {
            int fine = atoi(argv[1]);
            int colors = fine ? 27 : 19683;
            seed = atoi(argv[2]);
            int count = atoi(argv[3]);
            if ((fine ? gr_openfine() : gr_open()) < 0) return 1;
            for (int i = 0; i < count; i++) {
                int what = next(10);
                int x = next(gr_width + 80) - 40;
                int y = next(gr_height + 80) - 40;
                int w = next(5) ? next(60) : next(gr_width);
                int h = next(5) ? next(40) : next(100);
                int color = next(colors) - colors / 2;
                int to_x = next(3) ? x + next(41) - 20 : next(gr_width + 80) - 40;
                int to_y = next(3) ? y + next(21) - 10 : next(gr_height + 80) - 40;
                switch (what) {
                case 0: gr_clip(x, y, w * 4, h * 4); break;
                case 1: gr_noclip(); break;
                case 2: gr_fill(x, y, w, h, color); break;
                case 3: gr_box(x, y, w + 2, h + 2, color); break;
                case 4: gr_copy(x, y, w, h, to_x, next(4) ? to_y : y); break;
                case 5:
                    w = w % 100 + 1; h = h % 40 + 1;
                    memset(kept, 77, sizeof kept);
                    gr_save(x, y, w, h, kept + 9);
                    if (kept[8] != 77 || kept[9 + gr_size(w, h)] != 77) { gr_close(); printf("too far\n"); return 1; }
                    if (x >= 0 && x + w <= gr_width && y >= 0 && y + h <= gr_height) gr_draw(to_x, to_y, w, h, kept + 9);
                    break;
                case 6:
                    w = w % 25 + 1; h = h % 10 + 1;
                    for (int k = 0; k < 60; k++) bits[k] = next(19683) - 9841;
                    gr_makemask(mask, bits, w, h);
                    gr_stamp(x, y, w, h, mask, color, next(2) ? color / 2 : GR_NONE);
                    break;
                case 7: gr_print(x, y, "Balanced!", color, next(2) ? color / 2 : GR_NONE, NULL); break;
                case 9:
                    w = w % 25 + 1; h = h % 10 + 1;
                    for (int k = 0; k < 60; k++) bits[k] = next(19683) - 9841;
                    { int plus = next(3) ? color : GR_NONE; int zero = next(3) ? GR_NONE : -color; int minus = next(3) ? color / 3 : GR_NONE;
                      gr_sprite(x, y, w, h, bits, plus, zero, minus); }
                    break;
                case 8: gr_pixel(x, y, color); gr_hline(to_x, to_y, w, color); gr_vline(to_x, y, h, color); break;
                }
            }
            gr_noclip();
            if (gr_get(0, 0) == 9999) return 2;
            gr_palette(0, 1234);
            con_getch();
            gr_close();
            printf("fine %d\n", fine);
            return 0;
        }
        """;

    /// <summary>Rectangles at all places of a tryte, cut at every side, moved over themselves; masks and letters too.</summary>
    [Theory]
    [InlineData(true, 1, 400)]
    [InlineData(true, 2, 400)]
    [InlineData(true, 3, 400)]
    [InlineData(false, 4, 400)]
    public void RandomDrawing_MatchesThePixelsOfAModel(bool isFine, int seed, int count)
    {
        ShellSystem system = BootWith(Random);
        Computer computer = system.Session.Computer;
        int page = MemorySystem.VramCentre + HeadlessSession.TextPages;
        system.Session.Type($"\\t\\test {(isFine ? 1 : 0)} {seed} {count}\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0), system.Screen);
        short[] text = new short[13_122];
        computer.Memory.ReadBlock(page, text);
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 0 || s.Computer.Video.Palette[13] == 1234, 3_000_000_000), "It did not end.");
        Model model = Draw(isFine, seed, count, SmallFont());
        List<string> wrong = [];
        for (int y = 0; y < (isFine ? 486 : 162); y++)
        {
            for (int x = 0; x < (isFine ? 648 : 243); x++)
            {
                int real = Pixel(computer, isFine, x, y);
                if (real != model.Pixels[x, y])
                {
                    wrong.Add($"{x},{y}: {real} instead of {model.Pixels[x, y]}");
                }
            }
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong pixels: {string.Join("; ", wrong.Take(9))}");
        short[] after = new short[13_122];
        computer.Memory.ReadBlock(page, after);
        Assert.Equal(text, after);
        system.Session.Type(" ");
        system.Expect($"fine {(isFine ? 1 : 0)}");
    }

    /// <summary>
    /// Large rectangles go to the block mover, and their edges to the processor. Each one is moved by whole trytes over itself, in every
    /// direction and with every kind of edge: the order of the parts matters then. The small ones of the test above never get there.
    /// </summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    [InlineData(false, 4)]
    [InlineData(false, 5)]
    public void LargeRectangles_MatchThePixelsOfAModel(bool isFine, int seed)
    {
        ShellSystem system = BootWith($$"""
            int main(void) {
                seed = {{seed}};
                {{(isFine ? "gr_openfine" : "gr_open")}}();
                for (int i = 0; i < 600; i++) {
                    int left = next(gr_width);           /* the order in which arguments are worked out is open */
                    int top = next(gr_height);
                    int width = 1 + next(60);
                    int height = 1 + next(19);
                    gr_fill(left, top, width, height, next(27) - 13);
                }
                for (int i = 0; i < 12; i++) {
                    int x = next(gr_width / 2);
                    int y = next(gr_height / 2);
                    int w = 60 + next(gr_width / 2);
                    int h = 40 + next(gr_height / 2);
                    int right = 3 * (next(21) - 10);
                    int down = next(41) - 20;
                    gr_copy(x, y, w, h, x + right, y + down);
                    x = next(gr_width);
                    y = next(gr_height);
                    w = 9 + next(150);
                    h = 40 + next(100);
                    gr_fill(x, y, w, h, next(27) - 13);
                }
                gr_palette(0, 1234);
                con_getch();
                gr_close();
                return 0;
            }
            """);
        Computer computer = system.Session.Computer;
        system.Session.Type("\\t\\test\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0 && s.Computer.Video.Palette[13] == 1234, 3_000_000_000), system.Screen);
        Dice dice = new Dice(seed);
        Model model = new Model(isFine);
        (int fullWidth, int fullHeight) = isFine ? (648, 486) : (243, 162);
        for (int i = 0; i < 600; i++)
        {
            int left = dice.Next(fullWidth);
            int top = dice.Next(fullHeight);
            int width = 1 + dice.Next(60);
            int height = 1 + dice.Next(19);
            model.Fill(left, top, width, height, dice.Next(27) - 13);
        }
        for (int i = 0; i < 12; i++)
        {
            int x = dice.Next(fullWidth / 2);
            int y = dice.Next(fullHeight / 2);
            int w = 60 + dice.Next(fullWidth / 2);
            int h = 40 + dice.Next(fullHeight / 2);
            int right = 3 * (dice.Next(21) - 10);
            int down = dice.Next(41) - 20;
            model.Copy(x, y, w, h, x + right, y + down);
            x = dice.Next(fullWidth);
            y = dice.Next(fullHeight);
            w = 9 + dice.Next(150);
            h = 40 + dice.Next(100);
            model.Fill(x, y, w, h, dice.Next(27) - 13);
        }
        int wrong = 0;
        for (int y = 0; y < fullHeight; y++)
        {
            for (int x = 0; x < fullWidth; x++)
            {
                wrong += Pixel(computer, isFine, x, y) == model.Pixels[x, y] ? 0 : 1;
            }
        }
        Assert.Equal(0, wrong);
    }

    /// <summary>Lines in all directions, circles and discs, whole and cut at every side: the loops in assembly against the method from the book.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(false, 3)]
    [InlineData(false, 4)]
    public void LinesAndCircles_MatchThePixelsOfAModel(bool isFine, int seed)
    {
        ShellSystem system = BootWith($$"""
            int main(void) {
                seed = {{seed}};
                if ({{(isFine ? "gr_openfine()" : "gr_open()")}} < 0) return 1;
                for (int i = 0; i < 500; i++) {
                    int what = next(8);
                    int x = next(gr_width + 60) - 30;
                    int y = next(gr_height + 60) - 30;
                    int w = next(3) ? next(40) - 20 : next(2 * gr_width) - gr_width;
                    int h = next(3) ? next(40) - 20 : next(2 * gr_height) - gr_height;
                    int color = next(27) - 13;
                    if (what == 0 && next(3) == 0) gr_clip(x, y, 150, 100);
                    else if (what == 1) gr_noclip();
                    else if (what == 2) gr_circle(x, y, abs(h) % 60, color);
                    else if (what == 3) gr_disc(x, y, abs(h) % 30, color);
                    else if (what == 4) gr_line(x, y, x + w, y + (w < 0 ? -w : w), color);
                    else if (what == 5) gr_line(x, y, x, y + h, color);
                    else gr_line(x, y, x + w, y + h, color);
                }
                gr_palette(0, 1234);
                con_getch();
                gr_close();
                return 0;
            }
            """);
        Computer computer = system.Session.Computer;
        system.Session.Type("\\t\\test\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0 && s.Computer.Video.Palette[13] == 1234, 3_000_000_000), system.Screen);
        Dice dice = new Dice(seed);
        Model model = new Model(isFine);
        (int width, int height) = isFine ? (648, 486) : (243, 162);
        for (int i = 0; i < 500; i++)
        {
            int what = dice.Next(8);
            int x = dice.Next(width + 60) - 30;
            int y = dice.Next(height + 60) - 30;
            int w = dice.Next(3) != 0 ? dice.Next(40) - 20 : dice.Next(2 * width) - width;
            int h = dice.Next(3) != 0 ? dice.Next(40) - 20 : dice.Next(2 * height) - height;
            int colour = dice.Next(27) - 13;
            if (what == 0 && dice.Next(3) == 0)
            {
                model.Clip(x, y, 150, 100);
            }
            else if (what == 1)
            {
                model.NoClip();
            }
            else if (what is 2 or 3)
            {
                model.Circle(x, y, Math.Abs(h) % (what == 2 ? 60 : 30), colour, what == 3);
            }
            else
            {
                model.Line(x, y, what == 5 ? x : x + w, what == 4 ? y + Math.Abs(w) : y + h, colour);
            }
        }
        List<string> wrong = [];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int real = Pixel(computer, isFine, x, y);
                if (real != model.Pixels[x, y])
                {
                    wrong.Add($"{x},{y}: {real} instead of {model.Pixels[x, y]}");
                }
            }
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} wrong pixels: {string.Join("; ", wrong.Take(9))}");
    }

    /// <summary>Where the calculations of the cut could overflow, and colours that are no tryte. The page guard stops a program that writes outside the picture.</summary>
    [Fact]
    public void WildNumbersStayInThePicture()
    {
        ShellSystem system = BootWith("""
            int main(void) {
                int wrong = 0;
                for (int fine = 0; fine < 2; fine++) {
                    if (fine) gr_openfine(); else gr_open();
                    int black = gr_get(0, 0);
                    gr_line(0, -32286, 6000, -26286, 5);
                    gr_line(-32286, 0, -26286, 6000, 5);
                    gr_line(100000, -100, 105000, 300, 5);
                    gr_line(0, 20000000, 5000, 20000100, 5);
                    gr_line(-3000, 3, -1, 2000, 5);
                    gr_circle(193710240, 80, 20, 5);
                    gr_circle(-193710240, 80, 20, 5);
                    gr_circle(80, 193710240, 20, 5);
                    for (int y = 0; y < gr_height; y += 3) for (int x = 0; x < gr_width; x += 3) wrong += gr_get(x, y) != black;
                    gr_line(-3000, 0, 3001, 1, 5);
                    for (int x = 1; x < gr_width; x += 7) wrong += gr_get(x, 1) != 5 || gr_get(x, 0) != black;
                    if (!fine) {
                        gr_fill(10, 10, 9, 9, 19690);
                        for (int i = 0; i < 81; i++) wrong += gr_get(10 + i % 9, 10 + i / 9) != 7;
                    }
                    gr_close();
                }
                printf("wrong %d", wrong);
                return 0;
            }
            """);
        string output = system.Run(@"\t\test", 1_000_000_000);
        Assert.True(output.EndsWith("wrong 0", StringComparison.Ordinal), output);
    }

    /// <summary>The same for normal graphics, where until 2027-01-01 every pixel of a line, a circle or a letter was a call of its own.</summary>
    [Fact]
    public void DrawingInNormalGraphicsIsFastEnough()
    {
        ShellSystem system = BootWith("""
            char kept[6000], bits[40];
            int began, cycles;
            FILE *out;
            int now(void) { asm("MFS A, CYC\n ST [cycles], A"); return cycles; }
            void done(char *what, int limit) { int took = now() - began; fprintf(out, "%s %d %d\n", what, took, limit); began = now(); }
            int main(void) {
                const char *text = "The quick brown fox jumps";
                for (int i = 0; i < 40; i++) bits[i] = 3000 + 77 * i;
                out = fopen("\\T\\COST.TXT", "w");
                gr_open();
                gr_text(0, 0, "A", 3);
                began = now(); done("nothing", 10000);
                for (int i = 0; i < 10; i++) gr_line(5, 5, 155, 105, i); done("line-150", 33000);
                for (int i = 0; i < 10; i++) gr_line(5, 155, 55, 5, i); done("line-150-steep", 40000);
                for (int i = 0; i < 10; i++) gr_line(-5, -5, 145, 95, i); done("line-150-cut", 33000);
                for (int i = 0; i < 10; i++) gr_vline(5, 5, 150, i); done("vline-150", 25000);
                for (int i = 0; i < 10; i++) gr_hline(5, 5, 150, i); done("hline-150", 7000);
                for (int i = 0; i < 10; i++) gr_circle(80, 80, 60, i); done("circle-60", 42000);
                gr_disc(80, 80, 60, 5); done("disc-60", 68000);
                gr_box(5, 5, 150, 150, 3); done("box-150", 7000);
                gr_fill(5, 5, 150, 150, 3); done("fill-150x150", 42000);
                for (int i = 0; i < 10; i++) gr_fill(5, 5, 20, 20, i); done("fill-20x20", 16000);
                gr_copy(0, 8, 243, 154, 0, 0); done("scroll-screen", 105000);
                gr_copy(0, 0, 243, 154, 0, 8); done("scroll-down", 105000);
                for (int i = 0; i < 10; i++) gr_sprite(20 + i, 20, 18, 18, bits, 3, GR_NONE, 5); done("sprite-18x18", 70000);
                for (int i = 0; i < 10; i++) gr_text(5 + i, 20, text, 3); done("text-25", 100000);
                for (int i = 0; i < 10; i++) gr_char(5 + i, 20, 'A', 3); done("char", 12000);
                gr_close();
                fclose(out);
                return 0;
            }
            """);
        system.Run("\\t\\test");
        Measured(system, 15);
    }

    /// <summary>
    /// What a desktop does all day must feel immediate at 5 MHz. The limits are a little above what was measured on 2026-12-25; the
    /// log has the numbers for docs/os/c-library.md. With the block mover clearing and scrolling got lower limits, and the disc a higher one:
    /// the same code took 163,000 to 213,000 cycles in three programs, depending on where it lay in the caches.
    /// 2027-01-01: the same for the diagonal line, 22,400 to 35,000 cycles; its limit was 28,000. And for the circle, 30,600 with a kernel that was
    /// a few trytes longer; its limit was 25,000.
    /// </summary>
    [Fact]
    public void DrawingIsFastEnough()
    {
        ShellSystem system = BootWith("""
            char kept[20000];
            char line[109];
            int began;
            int cycles;
            FILE *out;
            int now(void) { asm("MFS A, CYC\n ST [cycles], A"); return cycles; }
            void done(char *what, int limit) { int took = now() - began; fprintf(out, "%s %d %d\n", what, took, limit); began = now(); }
            void text(int x, int back) {
                for (int i = 0; i < 10; i++) gr_print(x, 9 * i, line, 13, back, NULL);
            }
            int main(void) {
                out = fopen("\\T\\COST.TXT", "w");
                memset(line, 'e', 100); line[100] = 0;
                for (int i = 0; i < 100; i += 6) line[i] = ' ';
                began = now(); done("nothing", 10000);
                gr_openfine(); done("open", 175000);
                gr_clear(-3); done("clear", 175000);
                gr_fill(1, 1, 646, 484, 5); done("fill-646x484", 240000);
                gr_fill(100, 100, 300, 200, 4); done("fill-300x200", 54000);
                text(0, GR_NONE); done("text-1000-first", 360000);
                text(0, GR_NONE); done("text-1000", 260000);
                text(1, GR_NONE); done("text-1000-at-1", 400000);
                text(2, GR_NONE); done("text-1000-at-2", 430000);
                text(2, 7); done("text-1000-with-background", 480000);
                gr_copy(100, 100, 300, 200, 100, 110); done("move-down", 110000);
                gr_copy(100, 110, 300, 200, 97, 100); done("move-3-left-up", 110000);
                gr_copy(97, 100, 300, 200, 98, 103); done("move-1-right-down", 150000);
                gr_copy(98, 103, 300, 200, 100, 100); done("move-2-right-up", 160000);
                gr_copy(100, 100, 300, 200, 101, 100); done("move-1-right", 310000);
                gr_copy(101, 100, 300, 200, 104, 100); done("move-3-right", 280000);
                gr_copy(104, 100, 300, 200, 100, 100); done("move-4-left", 180000);
                gr_copy(0, 8, 648, 478, 0, 0); done("scroll-screen", 310000);
                gr_save(100, 100, 120, 200, kept); done("save-120x200", 100000);
                gr_draw(100, 100, 120, 200, kept); done("draw-120x200", 100000);
                gr_save(12, 12, 12, 18, kept); done("save-12x18", 6000);
                gr_draw(13, 13, 12, 18, kept); done("draw-12x18", 8000);
                gr_box(10, 10, 300, 200, 13); done("box-300x200", 19000);
                gr_hline(0, 5, 648, 13); done("hline-648", 1300);
                for (int i = 0; i < 3; i++) gr_vline(5 + i, 0, 486, 13); done("vline-486-three-times", 72000);
                gr_line(0, 0, 647, 485, 13); done("line-648-diagonal", 45000);
                gr_circle(300, 240, 100, 13); done("circle-100", 34000);
                gr_disc(300, 240, 100, 13); done("disc-100", 160000);
                for (int i = 0; i < 1000; i++) gr_pixel(i & 0t1111, 50, 3);
                done("pixel-1000", 95000);
                gr_close();
                fclose(out);
                return 0;
            }
            """);
        system.Run("\\t\\test");
        Measured(system, 20);
    }

    private void Measured(ShellSystem system, int least)
    {
        string[] lines = system.CheckedVolume().ReadText(@"C:\T\COST.TXT").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        List<string> slow = [];
        foreach (string[] parts in lines.Select(l => l.Split(' ')))
        {
            int cycles = int.Parse(parts[1]);
            log.WriteLine($"{parts[0],-28} {cycles,9:N0} cycles {cycles / 5000.0,7:0.0} ms");
            if (cycles > int.Parse(parts[2]))
            {
                slow.Add(parts[0]);
            }
        }
        Assert.True(lines.Length > least, string.Join('\n', lines));
        Assert.Empty(slow);
    }

    /// <summary>The window of C:\SAMPLES\FINE.C leaves nothing behind on its way, at any side it bounces off.</summary>
    [Fact]
    public void TheSampleMovesItsWindowWithoutATrace()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        Computer computer = system.Session.Computer;
        system.Session.Type("c:\\samples\\fine\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 2), system.Screen);
        system.Session.RunFor(20_000_000);
        (int X, int Y) began = Corner(computer);
        system.Session.RunFor(60_000_000);
        // The background colour and the two of the threads; everything else belongs to the window or to the row of colours.
        (int X, int Y) corner = Corner(computer);
        Assert.NotEqual(began, corner);
        for (int y = 0; y < 486; y++)
        {
            for (int x = 0; x < 648; x++)
            {
                bool window = x >= corner.X - 3 && x < corner.X + 203 && y >= corner.Y - 2 && y < corner.Y + 122;
                bool colours = y is >= 230 and < 256;
                if (!window && !colours)
                {
                    int pixel = Pixel(computer, true, x, y);
                    Assert.True(pixel is -12 or 8 or -5, $"Pixel {x},{y} is {pixel}, the window is at {corner}.");
                }
            }
        }
        system.Session.Type(" ");
        system.Expect(">");
    }

    /// <summary>The top left corner of the window: the first white pixel with a white one to its right and below it.</summary>
    private static (int X, int Y) Corner(Computer computer)
    {
        for (int y = 0; y < 484; y++)
        {
            for (int x = 0; x < 640; x++)
            {
                if (Pixel(computer, true, x, y) == 13 && Pixel(computer, true, x + 6, y) == 13 && Pixel(computer, true, x, y + 1) == 13 && (y < 229 || y > 256))
                {
                    return (x, y);
                }
            }
        }
        return (-1, -1);
    }

    private static Model Draw(bool isFine, int seed, int count, bool[][,] font)
    {
        Model model = new(isFine);
        Dice dice = new(seed);
        int colours = isFine ? 27 : 19683;
        (int width, int height) = isFine ? (648, 486) : (243, 162);
        for (int i = 0; i < count; i++)
        {
            int what = dice.Next(10);
            int x = dice.Next(width + 80) - 40;
            int y = dice.Next(height + 80) - 40;
            int w = dice.Next(5) != 0 ? dice.Next(60) : dice.Next(width);
            int h = dice.Next(5) != 0 ? dice.Next(40) : dice.Next(100);
            int colour = dice.Next(colours) - (colours / 2);
            int toX = dice.Next(3) != 0 ? x + dice.Next(41) - 20 : dice.Next(width + 80) - 40;
            int toY = dice.Next(3) != 0 ? y + dice.Next(21) - 10 : dice.Next(height + 80) - 40;
            switch (what)
            {
                case 0:
                    model.Clip(x, y, w * 4, h * 4);
                    break;
                case 1:
                    model.NoClip();
                    break;
                case 2:
                    model.Fill(x, y, w, h, colour);
                    break;
                case 3:
                    model.Fill(x, y, w + 2, 1, colour);
                    model.Fill(x, y + h + 1, w + 2, 1, colour);
                    model.Fill(x, y, 1, h + 2, colour);
                    model.Fill(x + w + 1, y, 1, h + 2, colour);
                    break;
                case 4:
                    model.Copy(x, y, w, h, toX, dice.Next(4) != 0 ? toY : y);
                    break;
                case 5:
                    w = (w % 100) + 1;
                    h = (h % 40) + 1;
                    if (x >= 0 && x + w <= width && y >= 0 && y + h <= height)
                    {
                        model.Copy(x, y, w, h, toX, toY);
                    }
                    break;
                case 6:
                    w = (w % 25) + 1;
                    h = (h % 10) + 1;
                    int[] bits = [.. Enumerable.Range(0, 60).Select(_ => dice.Next(19683) - 9841)];
                    if (dice.Next(2) != 0)
                    {
                        model.Fill(x, y, w, h, colour / 2);
                    }
                    for (int row = 0; row < h; row++)
                    {
                        for (int column = 0; column < w; column++)
                        {
                            if (T3.GetTrit(bits[(row * ((w + 8) / 9)) + (column / 9)], column % 9) != 0)
                            {
                                model.Pixel(x + column, y + row, colour);
                            }
                        }
                    }
                    break;
                case 7:
                    if (dice.Next(2) != 0)
                    {
                        model.Fill(x, y, 54, 8, colour / 2);
                    }
                    foreach (char c in "Balanced!")
                    {
                        for (int row = 0; row < 7; row++)
                        {
                            for (int column = 0; column < 5; column++)
                            {
                                if (font[c - ' '][column, row])
                                {
                                    model.Pixel(x + column, y + row, colour);
                                }
                            }
                        }
                        x += 6;
                    }
                    break;
                case 9:
                    w = (w % 25) + 1;
                    h = (h % 10) + 1;
                    int[] art = [.. Enumerable.Range(0, 60).Select(_ => dice.Next(19683) - 9841)];
                    int? plus = dice.Next(3) != 0 ? colour : null;
                    int? zero = dice.Next(3) != 0 ? null : -colour;
                    int? minus = dice.Next(3) != 0 ? colour / 3 : null;
                    for (int row = 0; row < h; row++)
                    {
                        for (int column = 0; column < w; column++)
                        {
                            int trit = T3.GetTrit(art[(row * ((w + 8) / 9)) + (column / 9)], column % 9);
                            if ((trit > 0 ? plus : trit < 0 ? minus : zero) is int seen)
                            {
                                model.Pixel(x + column, y + row, seen);
                            }
                        }
                    }
                    break;
                default:
                    model.Pixel(x, y, colour);
                    model.Fill(toX, toY, w, 1, colour);
                    model.Fill(toX, y, 1, h, colour);
                    break;
            }
        }
        return model;
    }

    /// <summary>The letters as os/lib/font.c describes them: nine pixels in a tryte, row by row, five in a row.</summary>
    private static bool[][,] SmallFont()
    {
        string source = File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "lib", "font.c"));
        int[][] letters = [.. System.Text.RegularExpressions.Regex.Matches(source, @"\{(\d+),(\d+),(\d+),(\d+)\}")
            .Select(m => m.Groups.Values.Skip(1).Select(g => int.Parse(g.Value)).ToArray())];
        Assert.Equal(95, letters.Length);
        return [.. letters.Select(letter =>
        {
            bool[,] pixels = new bool[5, 7];
            for (int i = 0; i < 35; i++)
            {
                pixels[i % 5, i / 5] = T3.GetTrit(letter[i / 9], i % 9) != 0;
            }
            return pixels;
        })];
    }
}
