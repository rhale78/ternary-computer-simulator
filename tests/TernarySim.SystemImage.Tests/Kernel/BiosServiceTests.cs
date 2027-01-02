using TernarySim.Storage;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>What the ROM offers beside starting TernDOS: services for programs, the start menu, the settings and the monitor.</summary>
public sealed class BiosServiceTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const int F2 = 97;
    private const int Esc = 27;
    private const int Down = 40;
    private const int Right = 39;
    private const long Limit = 200_000_000;

    private static readonly Lazy<short[]> Rom = new(() => SystemBuilder.BuildRom(TestSystem.OsFolder).Program!.Image);

    private static (HeadlessSession Session, MemoryDisk Disk) Start(int key, params (string Name, string Source)[] programs)
    {
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "TEST");
        volume.InstallBoot(SystemBuilder.BuildBoot(TestSystem.OsFolder).Program!.Image);
        volume.MakeDirectory(@"C:\BOOT");
        foreach ((string name, string source) in programs)
        {
            string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}{(source.Contains("main", StringComparison.Ordinal) ? ".c" : ".asm")}");
            File.WriteAllText(file, source);
            try
            {
                AssemblyOutput output = SystemBuilder.BuildProgram([file], Path.Combine(TestSystem.OsFolder, "lib"));
                Assert.True(output.Success, string.Join('\n', output.Diagnostics));
                SystemBuilder.InstallProgram(volume, $@"C:\BOOT\{name}.EXE", output);
            }
            finally
            {
                File.Delete(file);
            }
        }
        return (Begin(disk, key), disk);
    }

    private static MemoryDisk Whole()
    {
        MemoryDisk copy = new();
        short[] sector = new short[729];
        for (int i = 0; i < Shell.ShellSystem.Built.Disk.SectorCount; i++)
        {
            Shell.ShellSystem.Built.Disk.ReadSector(i, sector);
            copy.WriteSector(i, sector);
        }
        return copy;
    }

    private static HeadlessSession Begin(MemoryDisk disk, int key)
    {
        Shell.ShellSystem.MachineTime time = new();     // or the milliseconds would be those of a faster computer
        HeadlessSession session = new(Rom.Value, disk, null, time);
        time.Computer = session.Computer;
        if (key != 0)
        {
            session.Press(key);
        }
        return session;
    }

    private static void See(HeadlessSession session, string text)
    {
        Assert.True(session.RunUntilScreenContains(text, Limit), $"No '{text}' in\n{session.Screen}");
    }

    [Fact]
    public void Esc_lists_what_can_be_started()
    {
        (HeadlessSession session, _) = Start(Esc, ("FIRST", "int main(void) { return 0; }"), ("SECOND", "int main(void) { return 0; }"));
        See(session, "Monitor");
        Assert.Contains("TernDOS", session.Screen);
        Assert.Contains("FIRST", session.Screen);
        Assert.Contains("SECOND", session.Screen);
        Assert.DoesNotContain(".SYM", session.Screen);
    }

    [Fact]
    public void An_ordinary_program_runs_without_TernDOS()
    {
        (HeadlessSession session, _) = Start(Esc, ("HELLO", """
            #include <stdio.h>
            #include <stdlib.h>
            #include <string.h>
            #include <dos.h>
            int main(int argc, char **argv)
            {
                char line[40];
                char *large = malloc(5000);
                float f = 2.5;
                strcpy(large, "memory");
                printf("%s says hello, %s %d, %.2f\n", argv[0], large, argc, f * 3.0);
                printf("name? ");
                fgets(line, sizeof(line), stdin);
                line[strlen(line) - 1] = 0;
                printf("<%s> %d %d\n", line, dos_open("A.TXT", O_READ), KEY_CODE(dos_readkey(1)));
                return 7;
            }
            """));
        See(session, "HELLO");
        session.Press(Down);
        session.Type("\n");
        See(session, "HELLO says hello, memory 1, 7.50");
        See(session, "name?");
        session.Type("Adax\bQ\n");
        session.Press(F2);
        See(session, "<AdaQ> -");
        See(session, " 97");
        See(session, "HELLO has ended with code 7");
        session.Type(" ");
        See(session, "Monitor");
    }

    [Fact]
    public void A_program_uses_the_services_of_the_BIOS()
    {
        (HeadlessSession session, MemoryDisk disk) = Start(Esc, ("USES", """
            #include <bios.h>
            char sector[729];
            int main(void)
            {
                struct datetime t;
                int start = bios_millis();
                bios_clear(BIOS_COLOR(13, -13));
                bios_cursor(10, 5);
                bios_text("at ten, five", BIOS_COLOR(0, -13));
                bios_cursor(0, 7);
                bios_number(bios_info(BIOS_SECTORS));
                bios_text(" sectors\n", 0);
                bios_read(0, sector, 1);
                bios_char(sector[9], 0);
                bios_char(sector[10], 0);
                sector[0] = 42;
                bios_number(bios_write(5000, sector, 1));
                bios_number(bios_read(19682, sector, 2));
                bios_text("\n", 0);
                bios_time(&t);
                bios_text(t.year >= 2000 && t.month >= 1 && t.hour < 24 ? "time good\n" : "time bad\n", 0);
                bios_wait(50);
                bios_text(bios_millis() - start >= 50 && bios_millis() - start < 2000 ? "waited\n" : "not waited\n", 0);
                bios_sound(0, 440, 9);
                while (bios_key(0) == 0) {
                }
                bios_sound(0, 0, 0);
                bios_text("over", 0);
                bios_exit(3);
                return 0;
            }
            """));
        See(session, "USES");
        session.Press(Down);
        session.Type("\n");
        See(session, "waited");
        string[] lines = session.Screen.Split('\n');
        Assert.StartsWith("          at ten, five", lines[5]);
        Assert.StartsWith("19683 sectors", lines[7]);
        Assert.StartsWith("TF0-1", lines[8]);
        Assert.StartsWith("time good", lines[9]);
        Assert.Equal(440, session.Computer.Sound.Voices[1].Frequency);
        short[] sector = new short[729];
        disk.ReadSector(5000, sector);
        Assert.Equal(42, sector[0]);
        session.Type("x");
        See(session, "USES has ended with code 3");
        Assert.Equal(0, session.Computer.Sound.Voices[1].Frequency);
    }

    /// <summary>What docs/os/bios.md says works: conio.h, the time, sleeping, and what does not.</summary>
    [Fact]
    public void The_screen_library_and_the_clock_work_without_TernDOS()
    {
        (HeadlessSession session, _) = Start(Esc, ("SCREEN", """
            #include <stdio.h>
            #include <math.h>
            #include <conio.h>
            #include <dos.h>
            #include <bios.h>
            int main(void)
            {
                struct datetime t;
                int start = dos_millis();
                struct window *w;
                con_open();
                con_box(2, 2, 20, 5, BOX_DOUBLE, ATTR(WHITE, BLUE));
                con_text(4, 4, "in a box", ATTR(WHITE, BLUE));
                w = con_window(30, 2, 20, 5, BOX_SINGLE, ATTR(WHITE, BLACK), "over it");
                con_key();
                con_endwindow(w);
                dos_sleep(20);
                dos_gettime(&t);
                con_printf(4, 10, ATTR(WHITE, BLACK), "%d %d %.3f %d", t.year > 2000, dos_millis() - start >= 20, sqrt(2.0), spawnl(P_WAIT, "C:\\COMMAND.EXE", "x", NULL) < 0);
                con_key();
                return 0;
            }
            """));
        See(session, "SCREEN");
        session.Press(Down);
        session.Type("\n");
        See(session, "over it");
        Assert.Contains("║ in a box", session.Screen);
        session.Type("x");
        See(session, "1 1 1.414 1");
        Assert.DoesNotContain("over it", session.Screen);
        session.Type("x");
        See(session, "SCREEN has ended with code 0");
    }

    [Fact]
    public void A_program_that_goes_wrong_ends_in_the_monitor()
    {
        (HeadlessSession session, _) = Start(Esc, ("WRONG", """
            int main(void)
            {
                asm(" MOV X, 4711\n .tryte 0");
                return 0;
            }
            """));
        See(session, "WRONG");
        session.Press(Down);
        session.Type("\n");
        See(session, "illegal instruction");
        See(session, "*");
        Assert.Contains("4711", session.Screen);
    }

    [Fact]
    public void The_monitor_looks_at_memory_changes_it_and_runs_code()
    {
        (HeadlessSession session, _) = Start(Esc);
        See(session, "Monitor");
        session.Type("m");
        See(session, "*");
        session.Type("w 2000 72 105 0t+0- 0\n");
        session.Type("d 2000 9\n");
        See(session, "2000  ");
        session.RunFor(20_000_000);
        Assert.Matches(@"2000 +72 +105 +8 +0 +0 +0 +0 +0 +0 +Hi", session.Screen);
        session.Type("t 2000 2\n");
        See(session, "0000+0-00");
        session.RunFor(20_000_000);
        Assert.Matches(@"2000 +0000\+0-00 ", session.Screen);
        session.Type("s 0 3000\nd 3009 2\n");
        See(session, "TF");
        // MOV A, 5 and RET, as the assembler makes it
        AssemblyOutput code = Assembler.Assemble([new("x.asm", "_start: MOV A, 5\n RET\n")], new AssemblerOptions { AbsoluteBase = 4000 });
        session.Type($"w 4000 {string.Join(' ', code.Program!.Image)}\ng 4000\n");
        See(session, "A = 5");
        session.Type("zz\n");
        See(session, "? shows all orders");
        session.Type("q\n");
        See(session, "TernDOS");
    }

    [Fact]
    public void Settings_are_kept_on_the_disk()
    {
        (HeadlessSession session, MemoryDisk disk) = Start(F2);
        See(session, "Start with");
        session.Press(Right);
        session.Press(Right);
        See(session, "the monitor");
        session.Press(Down);
        session.Press(Right);
        See(session, "short");
        session.Press(105);                         // F10
        See(session, "TernDOS");
        session = Begin(disk, 0);
        See(session, "*");
        Assert.DoesNotContain("Start with", session.Screen);

        // A new system on the same disk leaves them alone.
        TfsVolume.Open(disk).InstallBoot(SystemBuilder.BuildBoot(TestSystem.OsFolder).Program!.Image);
        session = Begin(disk, 0);
        See(session, "*");
    }

    [Fact]
    public void The_clock_is_set_on_the_settings_page()
    {
        (HeadlessSession session, _) = Start(F2);
        See(session, "Start with");
        for (int i = 0; i < 3; i++)
        {
            session.Press(Down);
        }
        session.Type("2031-02-28\n");
        session.Press(Down);
        session.Type("12:34\n");
        See(session, "2031-02-28");
        See(session, "12:34");
        session.Press(105);
        See(session, "Monitor");
        Assert.Equal(2031, session.Computer.Clock.State.Time.Year);
    }

    /// <summary>The finished system: its two programs without TernDOS, and then TernDOS.</summary>
    [Fact]
    public void The_programs_on_the_disk_run_and_TernDOS_starts_from_the_menu()
    {
        HeadlessSession session = new(Shell.ShellSystem.Built.Rom, Whole());
        session.Press(Esc);
        See(session, "Monitor");
        session.Type("b\n");
        See(session, "Points 0");
        session.Press(27);
        See(session, "The scale says 0, and you have 0 points.");
        session.RunFor(20_000_000);
        session.Type(" ");
        See(session, "BALANCE has ended with code 0");
        session.Type(" ");
        See(session, "Monitor");
        session.Type("c\n");
        See(session, "A key goes back to the menu");
        session.Type(" ");
        See(session, "CLOCK has ended");
        session.Type(" ");
        See(session, "Monitor");
        session.RunFor(5_000_000);
        Assert.Contains("█████  █████  ████   █   █         ██", session.Screen);
        session.Type("t");
        See(session, @"C:\>");
    }

    /// <summary>The ROM looks for Esc and F2, and what else was typed during the start is for TernDOS.</summary>
    [Fact]
    public void Keys_that_are_typed_during_the_start_reach_TernDOS()
    {
        HeadlessSession session = new(Shell.ShellSystem.Built.Rom, Whole());
        session.Type("echo early bird\n");
        See(session, "C:\\>echo early bird\nearly bird");
        session.Type("restart\n");
        Assert.True(session.RunUntil(s => s.Restarts == 1, Limit), session.Screen);
        See(session, "HELP ");
        Assert.DoesNotContain("early", session.Screen);     // once, and not again after the next start
    }

    [Theory]
    [InlineData("/M", "Arrows and Enter")]
    [InlineData("/S", "Memory test")]
    [InlineData("", @"C:\>")]
    public void Restart_goes_where_it_is_told(string how, string see)
    {
        HeadlessSession session = new(Shell.ShellSystem.Built.Rom, Whole());
        See(session, @"C:\>");
        session.Type($"restart {how}\n");
        Assert.True(session.RunUntil(s => s.Restarts == 1, Limit), session.Screen);
        See(session, see);
        if (how.Length > 0)
        {
            session.Press(27);
            See(session, "Arrows and Enter");
            session.Type("t");
            See(session, @"C:\>");                // the note counts once
        }
    }

    [Fact]
    public void A_program_for_the_ROM_is_told_so_under_TernDOS()
    {
        HeadlessSession session = new(Shell.ShellSystem.Built.Rom, Whole());
        See(session, @"C:\>");
        session.Type("c:\\boot\\clock\n");
        See(session, "RESTART /M");
    }

    /// <summary>A program in the boot sector, as `tern bootable` makes it: IVEC is 0, and it can have the services when it wants them.</summary>
    [Fact]
    public void A_boot_sector_finds_the_machine_as_after_a_reset()
    {
        AssemblyOutput boot = Assembler.Assemble([new("x.asm", """
            _start: JMP.L go
                    .space 6
                    .tryte "TF"
                    .space 40
            go:     MFS   A, IVEC
                    OUT   100, A
                    MOV   A, -1595052
                    MTS   IVEC, A
                    MOV   A, 2
                    MOV   B, hello
                    MOV   C, 0
                    INT   16
            stop:   HLT
                    JMP   stop
            hello:  .asciz "from the boot sector"
            """)], new AssemblerOptions { AbsoluteBase = -790_000 });
        Assert.True(boot.Success, string.Join('\n', boot.Diagnostics));
        short[] sector = new short[729];
        boot.Program!.Image.CopyTo(sector, 0);
        MemoryDisk disk = new();
        disk.WriteSector(0, sector);
        HeadlessSession session = Begin(disk, 0);
        See(session, "from the boot sector");
        Assert.Equal(0, session.Computer.System.PostCode);
    }

    [Fact]
    public void Without_a_key_the_disk_starts_as_ever_and_the_boot_code_leaves_room_for_the_settings()
    {
        (HeadlessSession session, _) = Start(0);
        See(session, "This disk holds no system.");
        Assert.InRange(SystemBuilder.BuildBoot(TestSystem.OsFolder).Program!.Image.Length, 48, 700);
        AssemblyOutput rom = SystemBuilder.BuildRom(TestSystem.OsFolder);
        Assert.Equal(0, rom.Program!.BssSize);      // the ROM cannot be written to
        const int centre = 9841;                    // the processor starts here, so what lies before it is a half of its own
        int above = rom.Program.Image.Length - centre;
        int free = 0;                               // between the C part and the vectors
        int run = 0;
        foreach (short tryte in rom.Program.Image.AsSpan(0, centre))
        {
            run = tryte == 0 ? run + 1 : 0;
            free = Math.Max(free, run);
        }
        output.WriteLine($"free: {free} trytes below the centre, {centre - above + 1} above it");
        Assert.True(free > 1000, $"{free} trytes are free below the centre.");
        Assert.InRange(above, 1, centre - 4000);    // room for more
    }

    /// <summary>The whole way on the machine itself: a program in assembly becomes an .EXE, and the ROM starts it without TernDOS.</summary>
    [Fact]
    public void A_program_in_assembly_is_made_in_TernDOS_and_runs_without_it()
    {
        MemoryDisk disk = Whole();
        TfsVolume.Open(disk).WriteText(@"C:\BARE.ASM", """
            _start: MOV   A, 2
                    MOV   B, hello
                    MOV   C, 0
                    INT   16
                    MOV   A, 16
                    MOV   B, 42
                    INT   16
            hello:  .asciz "no system here"
            """);
        HeadlessSession session = new(Shell.ShellSystem.Built.Rom, disk);
        See(session, @"C:\>");
        session.Type("asm bare.asm -o C:\\BOOT\\BARE.EXE\n");
        See(session, "BARE.EXE:");
        session.Type("restart /m\n");
        Assert.True(session.RunUntil(s => s.Restarts == 1, Limit), session.Screen);
        See(session, "Arrows and Enter");
        See(session, "Monitor");
        Assert.Contains("BARE", session.Screen);
        session.Type("bb\n");                       // the first B is BALANCE
        See(session, "no system here");
        See(session, "BARE has ended with code 42");
    }

    /// <summary>Code that the monitor runs belongs to no program of the menu. It ends and fails like one all the same, and TernDOS does not start instead.</summary>
    [Theory]
    [InlineData("MOV A, 16\n MOV B, 7\n INT 16", "has ended with code 7")]
    [InlineData("MOV A, 1\n MOV B, 0\n DIV A, B", "was stopped: division by zero at address 5004")]
    public void Code_that_the_monitor_runs_may_end_or_fail(string code, string see)
    {
        AssemblyOutput bare = Assembler.Assemble([new("x.asm", "_start: " + code + "\n")], new AssemblerOptions { AbsoluteBase = 5000 });
        Assert.True(bare.Success, string.Join('\n', bare.Diagnostics));
        (HeadlessSession session, _) = Start(Esc);
        See(session, "Monitor");
        session.Type("m");
        See(session, "*");
        session.Computer.Memory.WriteBlock(5000, bare.Program!.Image);
        session.Type("g 5000\n");
        See(session, see);
    }

    /// <summary>The first try found no disk of a system. The settings of the one that lies there now count.</summary>
    [Fact]
    public void A_disk_that_comes_later_brings_its_settings()
    {
        (_, MemoryDisk disk) = Start(0);
        short[] good = new short[729];
        disk.ReadSector(0, good);
        good[700] = (short)'S';
        good[701] = (short)'E';
        good[702] = 1;                              // the start menu
        disk.WriteSector(0, new short[729]);
        HeadlessSession session = Begin(disk, 0);
        See(session, "This disk holds no system.");
        disk.WriteSector(0, good);
        session.Type("x");
        See(session, "Arrows and Enter");
    }

    /// <summary>What was typed while a program did not listen must not answer the question after it.</summary>
    [Fact]
    public void Keys_that_a_program_did_not_want_are_gone()
    {
        (HeadlessSession session, _) = Start(Esc, ("DEAF", "#include <bios.h>\n#include <stdio.h>\nint main(void) { printf(\"busy\\n\"); bios_wait(300); return 3; }"));
        See(session, "DEAF");
        session.Press(Down);
        session.Type("\n");
        See(session, "busy");
        // Straight into the keyboard chip. Type() gives the second key only when the first was taken, which can be after the end of the program.
        session.Computer.Keyboard.Press(13, '\n');
        session.Computer.Keyboard.Press(13, '\n');
        See(session, "DEAF has ended with code 3");
        session.RunFor(5_000_000);
        Assert.Contains("DEAF has ended with code 3", session.Screen);
    }

    /// <summary>A line goes on in the next row, and Backspace finds its way back.</summary>
    [Fact]
    public void A_line_is_longer_than_the_row()
    {
        (HeadlessSession session, _) = Start(Esc, ("ASK", """
            #include <stdio.h>
            #include <string.h>
            int main(void)
            {
                char line[40];
                for (int i = 0; i < 77; i++) putchar('.');
                fgets(line, 40, stdin);
                line[strcspn(line, "\n")] = 0;
                printf("[%s]\n", line);
                return 0;
            }
            """));
        See(session, "ASK");
        session.Press(Down);
        session.Type("\n");
        See(session, ".....");
        session.Type("abcdef");
        See(session, "abc\ndef");
        session.Type("\b\b\b\b");
        session.Type("XYZ\n");
        See(session, "[abXYZ]");
    }

    /// <summary>Boot code of somebody else may stand where the settings go.</summary>
    [Fact]
    public void Settings_do_not_write_over_boot_code()
    {
        (_, MemoryDisk disk) = Start(0);
        short[] sector = new short[729];
        disk.ReadSector(0, sector);
        sector[715] = 77;
        disk.WriteSector(0, sector);
        HeadlessSession session = Begin(disk, F2);
        See(session, "Start with");
        session.Press(105);                         // F10
        See(session, "they have no place on this disk");
        short[] after = new short[729];
        disk.ReadSector(0, after);
        Assert.Equal(sector, after);
    }

    [Fact]
    public void A_program_that_lacks_its_end_does_not_start()
    {
        (HeadlessSession session, MemoryDisk disk) = Start(Esc, ("WHOLE", "int main(void) { return 0; }"));
        TfsVolume volume = TfsVolume.Open(disk);
        short[] file = volume.ReadFile(@"C:\BOOT\WHOLE.EXE");
        int image = file[6] + (19683 * file[7]);
        volume.WriteFile(@"C:\BOOT\CUT.EXE", [.. file.AsSpan(0, 12), 0, 0, .. file.AsSpan(14, 27 + image - 15)]);
        session = Begin(disk, Esc);
        See(session, "Monitor");
        session.Type("c\n");
        See(session, "CUT: it is no program");
    }

    /// <summary>The program of the settings was deleted: Right leads to the first one that is there.</summary>
    [Fact]
    public void The_settings_page_skips_no_program()
    {
        (_, MemoryDisk disk) = Start(0, ("ONE", "int main(void) { return 0; }"), ("TWO", "int main(void) { return 0; }"));
        short[] sector = new short[729];
        disk.ReadSector(0, sector);
        "SE".Select(c => (short)c).ToArray().CopyTo(sector, 700);
        sector[702] = 3;                            // a program
        "GONE".Select(c => (short)c).ToArray().CopyTo(sector, 705);
        disk.WriteSector(0, sector);
        HeadlessSession session = Begin(disk, F2);
        See(session, "GONE");
        session.Press(Right);
        See(session, "Start with         ONE");
    }
}
