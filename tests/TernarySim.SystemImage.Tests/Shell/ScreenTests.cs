using TernarySim.Core;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>conio.h, graph.h and the parts of stdio.h that need real files, on the real kernel.</summary>
public sealed class ScreenTests
{
    private static ShellSystem BootWith(string source)
    {
        AssemblyOutput program = ProgramBuilder.Build([new SourceText("test.c", source)], Path.Combine(LibraryHost.OsFolder, "lib"));
        Assert.True(program.Success, string.Join('\n', program.Diagnostics));
        return ShellSystem.BootWithProgram(@"C:\T\TEST.EXE", program);
    }

    [Fact]
    public void Conio_DrawsWindowsAndRestoresWhatWasBehind()
    {
        ShellSystem system = BootWith("""
            #include <conio.h>
            int main(void) {
                con_open();
                con_fill(0, 0, con.cols, con.rows, '.', ATTR(WHITE, DARKBLUE));
                struct window *w = con_window(10, 5, 20, 4, BOX_DOUBLE, ATTR(BLACK, GREY), "Title");
                con_text(12, 6, "inside", ATTR(YELLOW, BLACK));
                con_field(20, 7, 5, "toolong", ATTR(YELLOW, BLACK));
                con_printf(0, 0, ATTR(WHITE, BLACK), "%d keys", 3);
                while (KEY_CODE(con_key()) != KEY_F1) { }
                con_endwindow(w);
                con_key();
                con_close();
                return 0;
            }
            """);
        system.Session.Type("\\t\\test\n");
        system.Expect("3 keys");
        string[] lines = system.Screen.Split('\n');
        Assert.StartsWith("3 keys...", lines[0]);
        Assert.Equal("..........╔═ Title ══════════╗....", lines[5][..34]);
        Assert.Equal("..........║ inside           ║....", lines[6][..34]);
        Assert.Equal("..........║         toolo    ║....", lines[7][..34]);
        Assert.Equal("..........╚══════════════════╝....", lines[8][..34]);
        Assert.Equal(11 - (27 * 13), system.Session.Computer.Memory.ReadTryte(MemorySystem.VramCentre + HeadlessSession.TextPages + (2 * ((6 * 80) + 12)) + 1));
        system.Session.Press(96);
        Assert.True(system.Session.RunUntil(s => s.Screen.Split('\n')[6].Trim('.').Length == 0));
        system.Session.Press(32, ' ');
        system.Expect(@"C:\>");
        Assert.DoesNotContain("....", system.Screen);
    }

    [Fact]
    public void Ungetc_WorksAtTheStartOfTheBuffer()
    {
        ShellSystem system = BootWith("""
            #include <stdio.h>
            int main(void) {
                FILE *f = fopen("C:\\README.TXT", "r");
                int first = getc(f);
                int second = getc(f);
                fseek(f, 0, SEEK_SET);
                int back = ungetc('#', f);
                printf("%d ", back == '#');
                printf("%d ", ftell(f));
                printf("%d ", getc(f) == '#' && getc(f) == first && getc(f) == second);
                fseek(f, 1, SEEK_SET);
                ungetc(first, f);
                printf("%d ", ftell(f));
                printf("%d ", getc(f) == first && getc(f) == second);
                fseek(f, 0, SEEK_END);
                int end = getc(f);
                ungetc('!', f);
                printf("%d ", end == EOF);
                printf("%d ", !feof(f) && getc(f) == '!');
                printf("%d", getc(f) == EOF && feof(f));
                ungetc('a', f);
                printf(" %d\n", ungetc('b', f) == 'b' && getc(f) == 'b' && getc(f) == 'a');
                return 0;
            }
            """);
        Assert.Equal("1 0 1 0 1 1 1 1 1", system.Run("\\t\\test"));
    }

    [Fact]
    public void Conio_EditsAField()
    {
        ShellSystem system = BootWith("""
            #include <stdio.h>
            #include <conio.h>
            int main(void) {
                char text[12] = "abc";
                con_open();
                int ok = con_ask(5, 5, 6, text, 12, ATTR(BLACK, GREY));
                con_close();
                printf("%d %s", ok, text);
                getch();
                return 0;
            }
            """);
        system.Session.Type("\\t\\test\n");
        system.Session.RunUntil(s => s.Screen.Split('\n')[5].Contains("abc"));
        system.Session.Press(36);
        system.Session.Type("x");
        system.Session.Press(46);
        system.Session.Press(35);
        system.Session.Type("0123456789");
        system.Session.Press(8);
        system.Session.Type("!\n");
        system.Expect("1 xbc0123456!");
    }

    [Fact]
    public void Graphics_DrawsPixelsLinesCirclesAndText()
    {
        ShellSystem system = BootWith("""
            #include <graph.h>
            #include <conio.h>
            int main(void) {
                gr_open();
                gr_line(0, 0, 100, 50, GR_WHITE);
                gr_box(110, 10, 20, 10, GR_RED);
                gr_fill(-5, 150, 20, 50, GR_BLUE);
                gr_circle(180, 80, 30, GR_GREEN);
                gr_text(10, 100, "T", GR_YELLOW);
                getch();
                gr_close();
                return 0;
            }
            """);
        system.Session.Type("\\t\\test\n");
        Computer computer = system.Session.Computer;
        int Pixel(int x, int y) => computer.Memory.ReadTryte(MemorySystem.VramCentre + 19683 + (y * 243) + x);
        Assert.True(system.Session.RunUntil(_ => computer.Video.Mode == 1 && Pixel(12, 106) == (729 * 13) + (27 * 13) - 13));
        int white = 9841;
        int black = -9841;
        int red = (729 * 13) - (27 * 13) - 13;
        Assert.Equal([white, white, white], new[] { Pixel(0, 0), Pixel(50, 25), Pixel(100, 50) });
        Assert.Equal([red, red, black], new[] { Pixel(110, 10), Pixel(129, 19), Pixel(115, 15) });
        Assert.Equal(Pixel(0, 150), Pixel(14, 161));
        Assert.Equal(black, Pixel(15, 161));
        Assert.Equal(Pixel(210, 80), Pixel(180, 50));
        Assert.NotEqual(black, Pixel(210, 80));
        Assert.Equal([Pixel(10, 100), black], new[] { Pixel(14, 100), Pixel(10, 103) });
        system.Session.Type(" ");
        Assert.True(system.Session.RunUntil(_ => computer.Video.Mode == 0));
        system.Expect(@"C:\>");
    }

    [Fact]
    public void Files_AreWrittenReadPositionedAndUpdated()
    {
        ShellSystem system = BootWith("""
            #include <stdio.h>
            #include <string.h>
            int main(void) {
                char line[30];
                FILE *f = fopen("\\T\\DATA.TXT", "w");
                for (int i = 0; i < 500; i++) { fprintf(f, "line %d\n", i); }
                printf("%d ", ftell(f));
                fclose(f);
                f = fopen("\\T\\DATA.TXT", "r+");
                fgets(line, 30, f);
                printf("%d ", ftell(f));
                fseek(f, -9, SEEK_END);
                fgets(line, 30, f);
                printf("%.8s ", line);
                fgets(line, 30, f);
                printf("%d ", feof(f));
                fseek(f, 5, SEEK_SET);
                fputc('X', f);
                rewind(f);
                fgets(line, 30, f);
                printf("%.6s ", line);
                ungetc('Q', f);
                putchar(getc(f));
                printf("%c ", getc(f));
                fclose(f);
                f = fopen("\\T\\DATA.TXT", "a");
                fputs("end\n", f);
                fclose(f);
                if (fopen("\\T\\NONE", "r") == NULL) { perror("NONE"); }
                printf("%d ", rename("\\T\\DATA.TXT", "\\T\\NEW.TXT"));
                printf("%d", remove("\\T\\DATA.TXT"));
                return 0;
            }
            """);
        Assert.Equal("4390 7 line 499 1 line X Ql NONE: File not found\n0 -1", system.Run("\\t\\test"));
        string text = system.CheckedVolume().ReadText(@"C:\T\NEW.TXT");
        Assert.Equal(4394, text.Length);
        Assert.StartsWith("line X\nline 1\n", text);
        Assert.EndsWith("line 499\nend\n", text);
    }

    [Fact]
    public void Files_CanBeReadBackInTheModesWithAPlus()
    {
        ShellSystem system = BootWith("""
            #include <stdio.h>
            int main(void) {
                char line[30];
                FILE *f = fopen("\\T\\P.TXT", "w+");
                fputs("one\ntwo\n", f);
                rewind(f);
                fgets(line, 30, f);
                printf("%.3s ", line);
                fclose(f);
                f = fopen("\\T\\P.TXT", "a+");
                fputs("three\n", f);
                rewind(f);
                fgets(line, 30, f);
                printf("%.3s ", line);
                fseek(f, 0, SEEK_END);
                fputs("four\n", f);
                fclose(f);
                return 0;
            }
            """);
        Assert.Equal("one one", system.Run("\\t\\test").TrimEnd());
        Assert.Equal("one\ntwo\nthree\nfour\n", system.CheckedVolume().ReadText(@"C:\T\P.TXT"));
    }

    [Fact]
    public void Spawn_PassesArgumentsHandlesAndTheExitCode()
    {
        ShellSystem system = BootWith("""
            #include <stdio.h>
            #include <stdlib.h>
            #include <dos.h>
            int main(int argc, char **argv) {
                if (argc > 1) {
                    printf("child %s %s %s\n", argv[1], argv[2], getenv("MOOD"));
                    return 42;
                }
                setenv("MOOD", "good");
                printf("before\n");
                int code = spawnl(P_WAIT, "\\T\\TEST.EXE", "TEST", "two words", "x", NULL);
                printf("code %d\n", code);
                printf("system %d\n", system("exit 5"));
                printf("missing %d\n", spawnl(P_WAIT, "NOWHERE.EXE", "N", NULL));
                return 0;
            }
            """);
        Assert.Equal("before\nchild two words x good\ncode 42\nsystem 5\nmissing -2", system.Run("\\t\\test"));
    }

    [Fact]
    public void SharedFolder_IsUsedLikeAnyDrive()
    {
        string folder = Directory.CreateTempSubdirectory("ternshare").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "HOST.TXT"), "from outside\n");
            ShellSystem system = ShellSystem.Boot(new HostFolder(folder));
            Assert.Equal("from outside", system.Run("type h:\\host.txt"));
            Assert.EndsWith("1 file copied", system.Run("copy h:\\host.txt \\t"));
            Assert.Equal("", system.Run("echo from inside > h:\\in.txt"));
            Assert.Equal("from inside", File.ReadAllText(Path.Combine(folder, "in.txt")).Trim());
            Assert.Contains("HOST.TXT", system.Run("dir h:"));
            system.Run("h:");
            Assert.Equal("H:\\", system.Run("cd"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>The bridge lets programs fill only a part of the real disk; they see it as a full one.</summary>
    [Fact]
    public void SharedFolder_IsFullLikeAnyDrive()
    {
        string folder = Directory.CreateTempSubdirectory("ternshare").FullName;
        try
        {
            using HostFolder host = new HostFolder(folder, new HostLimits { Growth = 5000, Spare = 0 });
            ShellSystem system = ShellSystem.Boot(host);
            Assert.Contains("disk is full", system.Run(@"copy c:\bin\more.exe h:\"));
            Assert.InRange(Directory.GetFiles(folder).Sum(file => new FileInfo(file).Length), 0, 5000);
            Assert.EndsWith("1 file copied", system.Run(@"copy c:\autoexec.bat h:\"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
