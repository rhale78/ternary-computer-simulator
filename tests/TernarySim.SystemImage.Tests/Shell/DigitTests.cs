using TernarySim.Machine;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>C:\SAMPLES\DIGIT.C: a small net with weights of -1, 0 and +1 names a drawn digit.</summary>
public sealed class DigitTests(ITestOutputHelper log)
{
    private const int Pad = 81;

    private static string Samples => Path.Combine(LibraryHost.OsFolder, "samples");

    /// <summary>
    /// tools/digit/train.mjs wrote down ten drawings, what the net must see in them, and what it must say to them. The program works with whole numbers and
    /// eighteen places at a time, and has to come to the same.
    /// </summary>
    [Fact]
    public void TheProgramSeesAndSaysTheSameAsTheOneThatTrainedIt()
    {
        string[] lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Shell", "digits.txt"));
        const int each = Pad + 18 + 1;
        Assert.Equal(10 * each, lines.Length);
        string source = File.ReadAllText(Path.Combine(Samples, "DIGIT.C"))
            .Replace("\"DIGITNET.H\"", "\"digitnet.h\"", StringComparison.Ordinal)
            .Replace("int main(void)", "int drawing_main(void)", StringComparison.Ordinal) + """

            int main(void)
            {
                FILE *f = fopen("C:\\T\\PADS.TXT", "r");
                char line[90];
                for (int n = 0; n < 10; n++) {
                    for (int y = 0; y < PAD; y++) {
                        fgets(line, 90, f);
                        for (int x = 0; x < PAD; x++) pad[y][x] = line[x] == '#';
                    }
                    look();
                    int best = think();
                    for (int y = 0; y < 18; y++) printf("%d ", seen[y]);
                    printf("%d:", best);
                    for (int d = 0; d < 10; d++) printf(" %d", score[d]);
                    printf("\n");
                }
                return 0;
            }
            """;
        string pads = string.Join('\n', Enumerable.Range(0, 10).SelectMany((int n) => lines.Skip(n * each).Take(Pad))) + "\n";
        ShellSystem system = ShellSystem.Boot((@"C:\T\DIGITNET.H", File.ReadAllText(Path.Combine(Samples, "DIGITNET.H"))), (@"C:\T\PADS.TXT", pads), (@"C:\T\TRY.C", source));
        string made = system.Run(@"cc \t\try.c", 4_000_000_000);
        Assert.DoesNotContain("error", made);
        string[] said = system.Run(@"\t\try > \t\out.txt", 1_000_000_000) == "" ? system.CheckedVolume().ReadText(@"C:\T\OUT.TXT").Split('\n', StringSplitOptions.RemoveEmptyEntries) : [];
        Assert.Equal(10, said.Length);
        for (int n = 0; n < 10; n++)
        {
            string[] rows = lines[((n * each) + Pad)..((n * each) + Pad + 18)];
            IEnumerable<int> words = rows.Select((string row) => row.Reverse().Aggregate(0, (int sum, char c) => (3 * sum) + (c == '+' ? 1 : c == '-' ? -1 : 0)));
            int[] scores = lines[(n * each) + each - 1].Split(' ').Select(int.Parse).ToArray();
            Assert.Equal($"{string.Join(' ', words)} {Array.IndexOf(scores, scores.Max())}: {string.Join(' ', scores)}", said[n]);
        }
    }

    /// <summary>With the mouse, as somebody would do it. The strokes are none of those in tools/digit/drawings.mjs.</summary>
    [Theory]
    [InlineData(0, "40,20 25,30 22,45 28,62 42,68 55,58 58,40 52,25 40,20")]
    [InlineData(1, "42,15 41,40 40,65")]
    [InlineData(2, "25,28 35,18 50,22 50,35 38,50 24,64 40,64 58,63")]
    [InlineData(4, "35,15 24,45 56,45|48,30 48,68")]
    [InlineData(7, "22,18 56,18 45,40 36,66")]
    public void ADigitDrawnWithTheMouseIsNamed(int digit, string strokes)
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        MouseDevice mouse = system.Session.Computer.Mouse;
        system.Session.Type("\\samples\\digit\n");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode != 0), system.Screen);
        system.Session.RunFor(20_000_000);
        void Move(int x, int y, int buttons)
        {
            (x, y) = (x + 6, y + 14);
            mouse.Update(x * 81 / 243, y * 27 / 162, x, y, buttons);
            system.Session.RunFor(300_000);
        }
        foreach (string stroke in strokes.Split('|'))
        {
            (int X, int Y)[] points = [.. stroke.Split(' ').Select(p => p.Split(',')).Select(p => (int.Parse(p[0]), int.Parse(p[1])))];
            Move(points[0].X, points[0].Y, 0);
            foreach ((int x, int y) in points)
            {
                Move(x, y, 1);
            }
            Move(points[^1].X, points[^1].Y, 0);
        }
        long before = system.Session.Computer.Cpu.Cycles;
        system.Session.RunFor(5_000_000);
        if (Environment.GetEnvironmentVariable("DIGIT_PICTURE") is string folder)
        {
            IEnumerable<string> pixels = Enumerable.Range(0, 243 * 162).Select(i => system.Session.Computer.Memory.ReadTryte(MemorySystem.VramCentre + 19683 + i) + 9841)
                .Select(p => $"{p / 729} {p / 27 % 27} {p % 27}");
            File.WriteAllText(Path.Combine(folder, $"digit{digit}.ppm"), "P3 243 162 26\n" + string.Join('\n', pixels));
        }
        system.Session.Press(27, (char)27);
        system.Expect($"The last drawing looked like a {digit}.");
        log.WriteLine($"{system.Session.Computer.Cpu.Cycles - before:N0} cycles");
    }
}
