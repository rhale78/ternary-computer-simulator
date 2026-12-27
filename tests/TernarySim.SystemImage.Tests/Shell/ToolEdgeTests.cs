using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>CALC, FIND, MORE and DIR at the edges: long lines, empty files, pipes, redirection and Ctrl+C in the middle.</summary>
public sealed class ToolEdgeTests
{
    private static void CtrlC(ShellSystem system)
    {
        system.Session.Press(67, '\u0003', ctrl: true);
    }

    [Theory]
    [InlineData("0t1+1", 2)]
    [InlineData("0t1-1", 0)]
    [InlineData("0t+-0", 6)]
    [InlineData("0t+-0+1", 58)]
    [InlineData("0t1T0 + 1", 7)]
    [InlineData("2*0t10-0t1", 5)]
    [InlineData("0t-+1", -5)]
    [InlineData("-0t+", -1)]
    [InlineData("0z1-1", 0)]
    [InlineData("0t0+0t-", -1)]
    public void Calc_reads_signs_as_digits_only_when_the_literal_starts_with_one(string text, int value)
    {
        Assert.StartsWith($"  decimal  {value}\n", ShellSystem.Boot().Run($"calc \"{text}\""));
    }

    /// <summary>The shell takes 485 characters, so CALC must calculate all of them.</summary>
    [Fact]
    public void Calc_never_calculates_only_a_part_of_a_long_line()
    {
        string sum = string.Join('+', Enumerable.Repeat("1", 220));
        string longer = string.Join('+', Enumerable.Repeat("1", 1500));
        ShellSystem system = ShellSystem.Boot((@"C:\T\L.BAT", $"@calc {sum}\n"), (@"C:\T\IN.TXT", sum + "\n"), (@"C:\T\LONG.TXT", longer + "\n7*8\n"));
        system.Run(@"cd \t");
        Assert.Contains("decimal  220\n", system.Run("l"));
        Assert.Contains("decimal  220\n", system.Run("calc < in.txt"));
        string refused = system.Run("calc < long.txt");
        Assert.Contains("too long", refused);
        Assert.Contains("decimal  56\n", refused);
        Assert.Single(refused.Split('\n'), line => line.Contains("decimal"));
    }

    [Theory]
    [InlineData(727)]
    [InlineData(728)]
    [InlineData(729)]
    [InlineData(730)]
    [InlineData(1458)]
    [InlineData(9000)]
    public void Find_takes_a_line_of_any_length_as_one(int length)
    {
        // The word lies across every place where a buffer could end.
        string line = new string('x', length - 3) + "needle" + new string('y', 5);
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", $"first\n{line}\nlast needle"), (@"C:\T\E.TXT", ""), (@"C:\T\N.TXT", "\n\n\n"));
        system.Run(@"cd \t");
        Assert.Equal("---------- A.TXT: 2", system.Run("find /c needle a.txt"));
        Assert.Equal("1", system.Run("type a.txt | find /v /c \"needle\""));
        system.Run("find /n needle < a.txt > o.txt");
        system.Run("find needle e.txt > e.out");
        Assert.Equal("---------- E.TXT: 0", system.Run("find /c /v needle e.txt"));
        Assert.Equal("---------- N.TXT: 3", system.Run("find /c /v needle n.txt"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal($"[2]{line}\n[3]last needle\n", volume.ReadText(@"C:\T\O.TXT"));
        Assert.Equal("---------- E.TXT\n", volume.ReadText(@"C:\T\E.OUT"));
    }

    [Fact]
    public void More_copies_everything_into_a_file_and_says_nothing_about_an_empty_one()
    {
        string text = new string('w', 2000) + "\n" + string.Concat(Enumerable.Range(0, 100).Select(i => $"row {i}\n")) + "no end";
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", text), (@"C:\T\E.TXT", ""));
        system.Run(@"cd \t");
        Assert.Equal("", system.Run("more e.txt").Trim());
        system.Run("more a.txt > o.txt");
        system.Run("type a.txt | more > p.txt");
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(text, volume.ReadText(@"C:\T\O.TXT"));
        Assert.Equal(text, volume.ReadText(@"C:\T\P.TXT"));
        // 2000 characters fill 25 rows of 80, one more than fit.
        system.Session.Type("cls\nmore a.txt\n");
        system.Expect("-- More (");
        CtrlC(system);
        // Keys that come before the program has ended belong to the program.
        system.Expect("^C");
        system.Session.RunFor(5_000_000);
        Assert.Equal("ok", system.Run("echo ok"));
    }

    [Fact]
    public void Dir_gives_the_same_on_the_screen_in_a_file_and_in_a_pipe()
    {
        ShellSystem system = ShellSystem.Boot([.. Enumerable.Range(100, 300).Select(i => ($@"C:\T\FILE{i}.TXT", "x"))]);
        string all = string.Concat(Enumerable.Range(100, 300).Select(i => $"FILE{i}.TXT\n"));
        system.Run(@"dir /b \t > \o.txt");
        system.Run(@"dir /b \t | more > \p.txt");
        system.Run(@"dir \t >> \q.txt");
        Assert.Equal("300", system.Run(@"dir /b \t | find /c "".TXT"""));
        system.Run(@"dir /b \t");
        Assert.Contains("FILE398.TXT\nFILE399.TXT\nC:\\>", system.Screen);
        // What fails must not swallow or turn round what was printed before.
        Assert.Matches(@"(?s)^FILE399\.TXT\n.*not found.*nothing", system.Run(@"dir /b \t\file399.txt \t\nothing"));
        TfsVolume volume = system.CheckedVolume();
        Assert.Equal(all, volume.ReadText(@"C:\O.TXT"));
        Assert.Equal(all, volume.ReadText(@"C:\P.TXT"));
        string table = volume.ReadText(@"C:\Q.TXT");
        Assert.Contains("300 file(s)", table);
        Assert.Contains("trytes free\n", table);
    }

    [Theory]
    [InlineData(@"dir /b \t | more", "-- More --")]
    [InlineData(@"dir /s \", "FILE130")]
    [InlineData(@"type \t\big.txt | find ""a""", "aaaa")]
    [InlineData(@"find /v ""zz"" \t\big.txt", "aaaa")]
    public void Ctrl_C_in_the_middle_leaves_a_good_shell(string command, string sign)
    {
        ShellSystem system = ShellSystem.Boot([(@"C:\T\BIG.TXT", string.Concat(Enumerable.Repeat(new string('a', 70) + "\n", 3000))),
            .. Enumerable.Range(100, 200).Select(i => ($@"C:\T\FILE{i}.TXT", "x"))]);
        system.Session.Type(command + "\n");
        system.Expect(sign);
        CtrlC(system);
        // Keys that come before the program has ended belong to the program.
        system.Expect("^C");
        system.Session.RunFor(5_000_000);
        Assert.Equal("ok", system.Run("echo ok"));
        Assert.Equal("FILE100.TXT", system.Run(@"dir /b \t\file100.txt"));
        system.Run(@"echo saved > \o.txt");
        Assert.StartsWith("saved", system.CheckedVolume().ReadText(@"C:\O.TXT"));
    }

    [Fact]
    public void Dir_into_a_full_disk_says_so_and_the_shell_goes_on()
    {
        (string, string)[] files = [.. Enumerable.Range(100, 200).Select(i => ($@"C:\T\FILE{i}.TXT", ""))];
        int free = TfsVolume.Open(ShellSystem.Boot(files).Disk).FreeSectors;
        ShellSystem system = ShellSystem.Boot([.. files, (@"C:\BALLAST", new string('b', (free - 1) * 729))]);
        string text = system.Run(@"dir \t > \o.txt");
        Assert.Contains("full", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("FILE100.TXT", system.Run(@"dir /b \t\file100.txt"));
        Assert.Equal("ok", system.Run("echo ok"));
        system.CheckedVolume();
    }

    [Fact]
    public void Ungetc_works_at_both_ends_of_a_file()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\A.TXT", "abc"), (@"C:\T\BIG.TXT", new string('q', 729) + "rs"), (@"C:\T\E.TXT", ""), (@"C:\T\U.EXE", """
            #include <stdio.h>
            static void show(FILE *f, int count) { while (count--) { int c = getc(f); putchar(c == EOF ? '.' : c); } }
            int main(void)
            {
                FILE *f = fopen("A.TXT", "r+");
                ungetc('x', f);
                show(f, 5);
                ungetc('y', f);
                printf(" %d", feof(f) != 0);
                show(f, 2);
                printf("%d ", feof(f) != 0);
                fseek(f, 0, SEEK_SET);
                ungetc('z', f);
                printf("%d ", ftell(f));
                fseek(f, 1, SEEK_SET);
                show(f, 1);
                printf("%d", ftell(f));
                ungetc('b', f);
                printf(" %d", ftell(f));
                fseek(f, 0, SEEK_CUR);
                putc('B', f);
                fseek(f, 0, SEEK_SET);
                putchar(' ');
                show(f, 3);
                putchar(' ');
                fclose(f);
                f = fopen("BIG.TXT", "r");
                fseek(f, 729, SEEK_SET);
                ungetc('1', f);
                show(f, 4);
                putchar(' ');
                fclose(f);
                f = fopen("E.TXT", "r");
                show(f, 1);
                ungetc('2', f);
                show(f, 2);
                putchar('\n');
                fclose(f);
                return 0;
            }
            """));
        system.Run(@"cd \t");
        Assert.Equal("xabc. 0y.1 0 b2 1 aBc 1rs. .2.", system.Run("u"));
        Assert.Equal("aBc", system.CheckedVolume().ReadText(@"C:\T\A.TXT"));
    }

    /// <summary>The real calendar decides, also for fields far outside their range.</summary>
    [Fact]
    public void Mktime_agrees_with_the_real_calendar()
    {
        Random random = new(6);
        System.Text.StringBuilder rows = new();
        System.Text.StringBuilder wanted = new();
        for (int i = 0; i < 150; i++)
        {
            int[] f = [random.Next(2015, 2037), random.Next(-30, 40), random.Next(-900, 900), random.Next(-3000, 3000), random.Next(-90000, 90000), random.Next(-9_000_000, 9_000_000)];
            rows.Append('{').AppendJoin(',', f).Append("},");
            DateTime when = new DateTime(f[0], 1, 1).AddMonths(f[1] - 1).AddDays(f[2] - 1).AddHours(f[3]).AddMinutes(f[4]).AddSeconds(f[5]);
            double seconds = (when - new DateTime(2026, 1, 1)).TotalSeconds;
            wanted.Append(Math.Abs(seconds) > 193_710_244 ? "-1\n" : $"{seconds} {when:yyyyMMdd HHmmss} {(int)when.DayOfWeek} {when.DayOfYear}\n");
        }
        (string output, int _) = LibraryHost.Run($$"""
            #include <stdio.h>
            #include <time.h>
            static int rows[][6] = { {{rows}} };
            int main(void)
            {
                for (int i = 0; i < 150; i++) {
                    struct tm t;
                    int n;
                    t.tm_year = rows[i][0] - 1900; t.tm_mon = rows[i][1] - 1; t.tm_mday = rows[i][2];
                    t.tm_hour = rows[i][3]; t.tm_min = rows[i][4]; t.tm_sec = rows[i][5];
                    n = mktime(&t);
                    printf("%d", n);
                    if (n != -1) {
                        printf(" %04d%02d%02d %02d%02d%02d %d %d", t.tm_year + 1900, t.tm_mon + 1, t.tm_mday,
                               t.tm_hour, t.tm_min, t.tm_sec, t.tm_wday, t.tm_yday + 1);
                    }
                    printf("\n");
                }
                return 0;
            }
            """, 1_000_000_000);
        Assert.Equal(wanted.ToString(), output);
    }
}
