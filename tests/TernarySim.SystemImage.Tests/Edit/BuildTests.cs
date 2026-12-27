using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Edit;

/// <summary>
/// F5 and what follows. A small stand-in for the compiler makes these tests quick and independent of the real
/// one: it reports every line with the word BAD, and otherwise copies a ready-made program.
/// </summary>
public sealed class BuildTests
{
    private const int Down = 40;
    private const string Source = @"C:\T\P.C";

    private const string Compiler = """
        #include <stdio.h>
        #include <string.h>
        #include <dos.h>
        int main(int argc, char **argv) {
            char line[200];
            char exe[PATH_MAX];
            int number = 0, errors = 0, c;
            FILE *f = fopen(argv[1], "r");
            if (f == NULL) { printf("cannot open %s\n", argv[1]); return 2; }
            printf("Stand-in compiler\n");
            while (fgets(line, 200, f)) {
                number++;
                if (strstr(line, "BAD")) { printf("%s(%d): error: this is bad\n", argv[1], number); errors++; }
                if (strstr(line, "HEADER")) { printf("C:\\T\\P.H(2): error: wrong in the header\n"); errors++; }
            }
            fclose(f);
            if (errors) return 1;
            strcpy(exe, argv[1]);
            strcpy(path_extension(exe), ".EXE");
            FILE *from = fopen("C:\\T\\MODEL.BIN", "r");
            FILE *to = fopen(exe, "w");
            while ((c = getc(from)) != EOF) putc(c, to);
            fclose(from);
            fclose(to);
            return 0;
        }
        """;

    private const string Model = """
        #include <stdio.h>
        int main(int argc, char **argv) {
            printf("the program runs with %d arguments\n", argc - 1);
            for (int i = 1; i < argc; i++) printf("<%s>", argv[i]);
            return 5;
        }
        """;

    private static readonly Lazy<(AssemblyOutput Compiler, AssemblyOutput Model)> Programs =
        new(() => (EditSystem.BuildWith(Compiler), EditSystem.BuildWith(Model)));

    private static int F(int number)
    {
        return KeyMap.F1 + number - 1;
    }

    private static EditSystem Start(string arguments, params (string Path, string Text)[] files)
    {
        return EditSystem.Start(arguments, volume =>
        {
            SystemBuilder.InstallProgram(volume, @"C:\BIN\CC.EXE", Programs.Value.Compiler);
            SystemBuilder.InstallProgram(volume, @"C:\BIN\ASM.EXE", Programs.Value.Compiler);
            volume.WriteFile(@"C:\T\MODEL.BIN", Programs.Value.Model.Program!.ToTrytes());
        }, files);
    }

    [Theory]
    [InlineData(@"C:\T\P.C")]
    [InlineData(@"C:\T\P.ASM")]
    public void F5_SavesTranslatesAndRuns(string path)
    {
        EditSystem edit = Start(path);
        edit.Type("good text").Press(F(5));
        edit.Expect("Press any key to return to EDIT.");
        Assert.StartsWith("the program runs with 0 arguments", edit.Rows[0]);
        Assert.Contains("has ended with code 5", edit.Screen);
        edit.Press(32);
        Assert.StartsWith("\u2502good text ", edit.Rows[2]);
        edit.Press(F(4));                                           // no errors: the output screen
        Assert.StartsWith("the program runs with 0 arguments", edit.Rows[0]);
        edit.Press(32);
        Assert.StartsWith("\u2502good text ", edit.Rows[2]);
        Assert.Equal("good text", edit.CheckedVolume().ReadText(path));
    }

    [Fact]
    public void Errors_AreListedAndVisited()
    {
        EditSystem edit = Start(Source, (Source, "one\n  BAD\nthree\nBAD too\n"));
        edit.Press(F(5));
        edit.Expect("2 messages");
        Assert.Contains("P.C(2): this is bad", edit.Screen.Replace("error: ", ""));
        edit.Press(KeyMap.Enter);
        Assert.Contains("Ln 2 Col 3", edit.Screen);
        edit.Press(F(4));
        Assert.Contains("Ln 4 Col 1", edit.Screen);
        edit.Press(F(4));
        Assert.Contains("Ln 2 Col 3", edit.Screen);
        edit.Type("\n\n");                                          // the second message moves with its line
        edit.Press(F(4));
        Assert.Contains("Ln 6 Col 1", edit.Screen);
        edit.Press('S', alt: true).Type("c").Type("BAD").Press(KeyMap.Tab).Type("ok").Press('C', alt: true);
        edit.Press(F(5));
        edit.Expect("has ended with code 5");
        edit.Press(32);
        Assert.DoesNotContain("messages", edit.Screen);
    }

    [Fact]
    public void ErrorInAHeader_OpensItInTheOtherWindow()
    {
        EditSystem edit = Start(Source, (Source, "HEADER\n"), (@"C:\T\P.H", "first\nsecond\n"));
        edit.Press(F(7));
        edit.Expect("1 message");
        edit.Press(KeyMap.Enter);
        Assert.Contains(" P.H ", edit.Screen);
        Assert.Contains("Ln 2 Col 1", edit.Screen);
    }

    [Fact]
    public void Arguments_ReachTheProgram()
    {
        EditSystem edit = Start(Source, (Source, "x\n"));
        edit.Press('R', alt: true).Type("a").Type("one \"two three\"\n");
        edit.Press(F(5));
        edit.Expect("Press any key");
        Assert.Contains("<one><two three>", edit.Screen);
    }

    [Fact]
    public void BatchFiles_RunInTheShell()
    {
        EditSystem edit = Start(@"C:\T\B.BAT", (@"C:\T\B.BAT", "@ECHO hello from %1\n"));
        edit.Press('R', alt: true).Type("a").Type("me\n").Press(F(5));
        edit.Expect("Press any key");
        Assert.StartsWith("hello from me", edit.Rows[0]);
    }

    [Fact]
    public void WithoutACompiler_EditSaysSo()
    {
        EditSystem edit = EditSystem.Start(Source, (Source, "x\n"));
        edit.Press(F(5));
        Assert.Contains("CC.EXE, is not on this disk yet", edit.Screen);
    }

    [Fact]
    public void AnUnnamedText_IsAskedForItsName()
    {
        EditSystem edit = Start("");
        edit.Type("text").Press(F(5));
        Assert.Contains("needs a name first", edit.Screen);
        edit.Press(KeyMap.Enter).Type("C:\\T\\NEW.C\n");
        edit.Expect("has ended with code 5");
    }

    [Fact]
    public void AMessage_CanBeChosenWithTheMouse()
    {
        EditSystem edit = Start(Source, (Source, "one\nBAD\nthree\nBAD too\n"));
        edit.Press(F(7));
        edit.Expect("2 messages");
        EditorTests.Click(edit, "P.C(4)", 2);
        Assert.Contains("Ln 4 Col 1", edit.Screen);
    }

    [Fact]
    public void CtrlC_StopsARunawayProgram_AndTheTextIsStillThere()
    {
        AssemblyOutput endless = EditSystem.BuildWith("#include <stdio.h>\nint main(void) { puts(\"round and round\"); for (;;) { } }");
        EditSystem edit = EditSystem.Start(Source, volume =>
        {
            SystemBuilder.InstallProgram(volume, @"C:\BIN\CC.EXE", Programs.Value.Compiler);
            volume.WriteFile(@"C:\T\MODEL.BIN", endless.Program!.ToTrytes());
        }, (Source, "my text\n"));
        edit.Type("x").Press(F(5));
        edit.Expect("round and round");
        edit.Session.Press('C', ctrl: true);
        edit.Expect("Press any key");
        edit.Press(32);
        Assert.StartsWith("\u2502xmy text", edit.Rows[2]);
    }

    [Fact]
    public void Escape_ClosesTheMessages_FromTheTextToo()
    {
        EditSystem edit = Start(Source, (Source, "one\nBAD\nthree\n"));
        edit.Press(F(7));
        edit.Expect("1 message");
        edit.Press(KeyMap.Enter).Press(Down, shift: true).Press(KeyMap.Escape);
        Assert.Contains("1 message", edit.Screen);                  // first the selection goes
        edit.Press(KeyMap.Escape);
        Assert.DoesNotContain("1 message", edit.Screen);
        Assert.StartsWith("\u2502three", edit.Rows[4]);
    }

    [Fact]
    public void CtrlC_StopsATranslationThatDoesNotEnd()
    {
        AssemblyOutput endless = EditSystem.BuildWith("#include <stdio.h>\nint main(void) { puts(\"P.C(1): error: x\"); for (;;) { } }");
        EditSystem edit = EditSystem.Start(Source, volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\CC.EXE", endless), (Source, "my text\n"));
        edit.Press(F(5));
        edit.Expect("CC is translating");
        edit.Session.RunFor(10_000_000);
        edit.Session.Press('C', ctrl: true);
        edit.Expect("The translation was stopped");
        Assert.StartsWith("\u2502my text", edit.Rows[2]);
    }

    /// <summary>No stand-in: the assembler of the disk, one mistake, one repair.</summary>
    [Fact]
    public void TheRealAssembler_ReportsAndTranslates()
    {
        string folder = Path.Combine(LibraryHost.OsFolder, "bin", "asm");
        AssemblyOutput assembler = SystemBuilder.BuildProgram(
            [.. Directory.GetFiles(folder, "*.c").Order(StringComparer.Ordinal)], Path.Combine(LibraryHost.OsFolder, "lib"));
        Assert.True(assembler.Success, string.Join('\n', assembler.Diagnostics));
        string source = "        .text\n_start: MOV A, 15\n        MOV B, 1\n        MOV C, text\n        MOV D, 6\n        INT 33\n"
            + "        MOVE A, 1\n        MOV B, 3\n        INT 33\n        .data\ntext:   .tryte \"hello!\"\n";
        EditSystem edit = EditSystem.Start(@"C:\T\H.ASM", volume => SystemBuilder.InstallProgram(volume, @"C:\BIN\ASM.EXE", assembler), (@"C:\T\H.ASM", source));
        edit.Press(F(5));
        edit.Expect("1 message");
        edit.Press(KeyMap.Enter);
        Assert.Contains("Unknown instruction MOVE", edit.Rows[24]);
        edit.Press('T', ctrl: true).Type("MOV ").Press(F(5));
        edit.Expect("has ended with code 3");
        Assert.StartsWith("hello!", edit.Rows[0]);
    }
}
