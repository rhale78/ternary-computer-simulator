using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.Toolchain.Asm;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>EDIT with large files and without memory. 5,000 cycles are one millisecond.</summary>
public sealed class SpeedTests(ITestOutputHelper log)
{
    private const int TextPage = 88573 + HeadlessSession.TextPages;
    private const long KeyLimit = 100_000;
    private const long PageLimit = 250_000;

    /// <summary>EDIT looks for keys once in a timer tick of 50,000 cycles, and one tick may pass between two looks.</summary>
    private const long WaitLimit = 100_000;

    private static string LargeC(int lines)
    {
        string[] pattern =
        [
            "static int count_%(const char *text, int length)", "{", "    int total = 0;   /* nothing yet */",
            "    for (int i = 0; i < length; i++) {", "        if (text[i] == 'x' || text[i] == \"ab\"[%]) {",
            "            total += 0t1T0 + %;", "        }", "    }", "    return total;", "}", "",
        ];
        return string.Concat(Enumerable.Range(0, lines).Select(i => pattern[i % pattern.Length].Replace("%", $"{i}") + "\n"));
    }

    /// <summary>
    /// From the key press to the last change on the screen: the cycles in which the processor worked, and those in which it
    /// slept. How long it sleeps depends only on where in a timer tick the key comes.
    /// </summary>
    private static (long Work, long Wait) Measure(EditSystem edit, int code, char character = '\0', bool ctrl = false)
    {
        const long slice = 250;
        CpuState cpu = edit.Session.Computer.Cpu;
        short[] vram = edit.Session.Computer.Memory.Vram;
        short[] seen = vram.AsSpan(TextPage, 4000).ToArray();
        long start = cpu.Cycles;
        long asleep = 0;
        (long Work, long Wait) last = (0, 0);
        edit.Session.Press(code, character, ctrl: ctrl);
        while (cpu.Cycles < start + 3_000_000)
        {
            long before = cpu.Cycles;
            edit.Session.RunFor(slice);
            asleep += cpu.Halted ? cpu.Cycles - before : 0;
            if (!vram.AsSpan(TextPage, 4000).SequenceEqual(seen))
            {
                vram.AsSpan(TextPage, 4000).CopyTo(seen);
                last = (cpu.Cycles - start - asleep, asleep);
            }
        }
        return last;
    }

    [Fact]
    public void LargeFile_TypingAndPagingAreImmediate()
    {
        string text = LargeC(13_500);
        Assert.True(text.Length > 300_000, $"{text.Length}");
        EditSystem edit = EditSystem.Start(@"C:\T\BIG.C", (@"C:\T\BIG.C", text));
        long started = edit.Session.Computer.Cpu.Cycles;
        edit.Expect("count_0", 100_000_000);
        log.WriteLine($"loading {text.Length} characters: {(edit.Session.Computer.Cpu.Cycles - started) / 5000} ms after the first screen");
        edit.Session.RunFor(30_000_000);                            // comments are followed in the background

        (string Name, long Limit, Func<(long Work, long Wait)> Run)[] steps =
        [
            ("character", KeyLimit, () => Measure(edit, 'Q', 'q')),
            ("next character", KeyLimit, () => Measure(edit, 'Q', 'q')),
            ("down", KeyLimit, () => Measure(edit, 40)),
            ("enter", KeyLimit, () => Measure(edit, 13, '\r')),
            ("backspace", KeyLimit, () => Measure(edit, 8)),
            ("page down", PageLimit, () => Measure(edit, 34)),
            ("page down", PageLimit, () => Measure(edit, 34)),
            ("page up", PageLimit, () => Measure(edit, 33)),
            ("end of text", PageLimit, () => Measure(edit, 35, ctrl: true)),
            ("character at the end", KeyLimit, () => Measure(edit, 'Q', 'q')),
            ("scroll up", KeyLimit, () => Measure(edit, 38, ctrl: true)),
            ("start of text", PageLimit, () => Measure(edit, 36, ctrl: true)),
        ];
        List<string> slow = [];
        foreach ((string name, long limit, Func<(long Work, long Wait)> run) in steps)
        {
            (long work, long wait) = run();
            log.WriteLine($"{name}: {work} cycles of work, {wait} of sleep, {(work + wait) / 5000.0:0.0} ms");
            if (work == 0 || work > limit || wait > WaitLimit)
            {
                slow.Add($"{name}: {work} cycles of work, {wait} of sleep");
            }
        }
        Assert.Empty(slow);

        long before = edit.Session.Computer.Cpu.Cycles;
        edit.Session.Press(KeyMap.F1 + 1);
        edit.Expect("Saved.", 200_000_000);
        log.WriteLine($"saving: {(edit.Session.Computer.Cpu.Cycles - before) / 5000} ms");
        Assert.Equal(text.Length + 4,                               // three characters and a new line
            edit.CheckedVolume().ReadFile(@"C:\T\BIG.C").Length);
    }

    /// <summary>The worst case is a text that nearly matches in every line.</summary>
    [Fact]
    public void Find_InALargeFile()
    {
        string text = string.Concat(Enumerable.Range(1, 5000).Select(i => $"    int value_{i} = compute({i}, \"text\");  /* line {i} */\n"));
        EditSystem edit = EditSystem.Start(@"C:\T\BIG.C", (@"C:\T\BIG.C", text));
        edit.Expect("value_1 ");
        edit.Session.RunFor(30_000_000);
        edit.Press('F', ctrl: true).Type("value_4999");
        long before = edit.Session.Computer.Cpu.Cycles;
        edit.Session.Press(KeyMap.Enter);
        edit.Expect("Ln 4999");
        long forwards = edit.Session.Computer.Cpu.Cycles - before;
        before = edit.Session.Computer.Cpu.Cycles;
        edit.Session.Press(KeyMap.F1 + 2, shift: true);             // backwards, all the way round to the same place
        edit.Session.RunFor(20_000);
        Assert.True(edit.Session.RunUntil(s => !s.Screen.Contains("Searching")), edit.Screen);
        long backwards = edit.Session.Computer.Cpu.Cycles - before;
        log.WriteLine($"find: {forwards / 5000} ms, backwards {backwards / 5000} ms");
        // 1.7 seconds for 240,000 characters. It was 1.6 until 2026-12-24, before the page guard had to be filled for every block.
        Assert.InRange(forwards, 0, 8_600_000);
        Assert.InRange(backwards, 0, 8_600_000);
    }

    /// <summary>A change in every line, shorter and longer, and back again. The longer one leaves no memory for half empty blocks.</summary>
    [Theory]
    [InlineData("v", 5000)]
    [InlineData("a_longer_name", 3700)]
    public void ChangeAll_InALargeFile(string replacement, int lines)
    {
        string text = string.Concat(Enumerable.Range(1, lines).Select(i => $"    int value_{i} = compute({i}, \"text\");  /* line {i} */\n"));
        EditSystem edit = EditSystem.Start(@"C:\T\BIG.C", (@"C:\T\BIG.C", text));
        edit.Expect("value_1 ");
        edit.Press('S', alt: true).Type("c").Type("value").Press(KeyMap.Tab).Type(replacement);
        Timed("change all", () => edit.Session.Press('C', alt: true), $"{lines} changes were made.");
        edit.Press(KeyMap.F1 + 1);
        edit.Expect("Saved.");
        Assert.Equal(text.Replace("value", replacement), edit.CheckedVolume().ReadText(@"C:\T\BIG.C"));
        edit.Press(36, ctrl: true);
        Timed("undo", () => edit.Session.Press('Z', ctrl: true), "value_");
        edit.Press(KeyMap.F1 + 1);
        edit.Expect("Saved.");
        Assert.Equal(text, edit.CheckedVolume().ReadText(@"C:\T\BIG.C"));

        void Timed(string name, Action keys, string expected)
        {
            long before = edit.Session.Computer.Cpu.Cycles;
            keys();
            edit.Expect(expected, 1_000_000_000);
            long cycles = edit.Session.Computer.Cpu.Cycles - before;
            log.WriteLine($"{name}: {cycles / 5000} ms");
            Assert.InRange(cycles, 0, 100_000_000);                 // 20 seconds
        }
    }

    [Fact]
    public void WithoutMemory_NothingIsLost()
    {
        AssemblyOutput hog = EditSystem.BuildWith("""
            #include <dos.h>
            int main(void) {
                struct meminfo info;
                dos_sleep(3000);
                for (;;) {
                    dos_meminfo(&info);
                    if (info.free < 30000 || info.largest < 6000) break;
                    dos_alloc(info.largest - 5000);
                }
                dos_beep(500, 1);
                for (;;) dos_sleep(1000);
            }
            """);
        string text = string.Concat(Enumerable.Range(1, 100).Select(i => $"line number {i}\n"));
        EditSystem edit = EditSystem.Start("", volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\HOG.EXE", hog), (@"C:\T\M.TXT", text));
        edit.Press('X', alt: true);
        edit.Session.Type("HOG &\nEDIT C:\\T\\M.TXT\n");
        edit.Expect("line number 1 ");
        edit.Session.RunFor(20_000_000);
        edit.Press('A', ctrl: true).Press('C', ctrl: true).Press(35, ctrl: true);
        int copies = 0;
        while (!edit.Screen.Contains("enough memory") && copies < 200)
        {
            edit.Press('V', ctrl: true);
            copies++;
        }
        log.WriteLine($"memory ran out after {copies} copies");
        Assert.InRange(copies, 1, 199);
        for (int i = 0; i < 3 && edit.Screen.Contains("enough memory"); i++)
        {
            edit.Press(KeyMap.Escape);
        }
        edit.Press(KeyMap.F1 + 1);
        string saved = edit.CheckedVolume().ReadText(@"C:\T\M.TXT");
        Assert.StartsWith(text + text.Substring(0, 20), saved + "line number 1\nline number 2\n");
        Assert.Equal(0, saved.Length % text.Length);
        edit.Press(38).Type("!");
        Assert.Contains("!line", edit.Screen);
    }
}
