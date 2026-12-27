using TernarySim.Core.Binary;
using TernarySim.Storage;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>What programs and COPY see of the forms of drive H (docs/spec/12-binary.md).</summary>
public sealed class HostFormShellTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-forms-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private string Shared(string name)
    {
        return Spelled.Below(_folder, name.Split('\\'));
    }

    [Fact]
    public void AProgramAsksForAFormAndLearnsWhichOneItGot()
    {
        File.WriteAllBytes(Shared("A.TXT"), [65, 0xC3, 0xA4]);
        File.WriteAllBytes(Shared("B.TXT"), [65, 0xE4]);
        File.WriteAllBytes(Shared("C.TRB"), TritFile.Write([1, -2, 300]));
        File.WriteAllBytes(Shared("D.TRB"), [1, 2, 3]);
        File.WriteAllBytes(Shared("E.EXE"), [1, 0, 2, 0]);
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\F.EXE", """
            #include <dos.h>
            #include <stdio.h>
            void show(const char *name, int mode) {
                char to[9];
                int h = dos_open(name, mode);
                if (h < 0) { printf("%d ", h); return; }
                printf("%d:%d", dos_form(h), dos_read(h, to, 9));
                printf(":%d ", to[1]);
                dos_close(h);
            }
            int main(void) {
                int h;
                show("H:\\A.TXT", O_READ);
                show("H:\\A.TXT", O_READ + O_BYTES);
                show("H:\\A.TXT", O_READ + O_BYNAME);
                show("H:\\B.TXT", O_READ);
                show("H:\\B.TXT", O_READ + O_TEXT);
                show("H:\\C.TRB", O_READ);
                show("H:\\C.TRB", O_READ + O_BYTES);
                show("H:\\D.TRB", O_READ);
                show("H:\\D.TRB", O_READ + O_BYTES);
                show("H:\\A.TXT", O_READ + O_TRITS);
                show("H:\\E.EXE", O_READ);
                show("C:\\T\\F.EXE", O_READ + O_BYTES);
                show("CON", 4);
                show("H:\\A.TXT", 45);
                show("H:\\A.TXT", -9);
                printf("%d %d ", dos_form(77), dos_form(0));
                h = dos_open("H:\\N", O_APPEND + O_TRITS);
                dos_write(h, "ab", 2);
                dos_close(h);
                h = dos_open("H:\\N", O_APPEND + O_TRITS);
                dos_write(h, "c", 1);
                printf("%d", dos_close(h));
                return 0;
            }
            """));
        Assert.Equal("2:2:228 3:3:195 3:3:195 3:2:228 2:2:63 4:3:-2 3:9:82 -16 3:3:2 -16 5:2:2 0:9:88 -13 -13 -13 -4 0 0",
            system.Run(@"t\f").Replace("\n", " ").Replace("  ", " "));
        Assert.Equal([97, 98, 99], TritFile.Read(File.ReadAllBytes(Shared("N")), out _));
    }

    [Fact]
    public void CopyTakesTheFormFromTheFileItself()
    {
        byte[] picture = [0x89, 0x50, 0, 0xFF, 13, 10, 26, 10];
        File.WriteAllBytes(Shared("P.QOI"), picture);
        File.WriteAllBytes(Shared("L.TXT"), [65, 0xE4, 10]);
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host);
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\p.qoi c:\t"));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\p.qoi h:\q.qoi"));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\l.txt h:\m.txt"));
        Assert.Contains("1 file", system.Run(@"xcopy h:\p.qoi h:\back\"));
        Assert.Equal(picture.Select(b => (short)b), system.CheckedVolume().ReadFile(@"C:\T\P.QOI"));
        Assert.Equal(picture, File.ReadAllBytes(Shared("Q.QOI")));
        Assert.Equal(picture, File.ReadAllBytes(Shared(@"BACK\P.QOI")));
        Assert.Equal([65, 0xE4, 10], File.ReadAllBytes(Shared("M.TXT")));
    }

    [Fact]
    public void CopyWithSwitches()
    {
        using HostFolder host = new(_folder);
        short[] all = [84, -9841, 9841, 0, 13, 10, 300];
        ShellSystem system = ShellSystem.Boot(host, volume =>
        {
            volume.WriteFile(@"C:\T\X.DAT", all);
            volume.WriteFile(@"C:\T\B.TXT", [0, 200, 255]);
            volume.WriteText(@"C:\T\T.BIN", "Grüße\n");
        });
        // What does not fit is refused, and the message says what to do.
        string refused = system.Run(@"copy t\x.dat h:");
        Assert.Contains("cannot hold this content", refused);
        Assert.Contains("COPY /T", refused);
        Assert.False(File.Exists(Shared("X.DAT")));

        // There and back again.
        Assert.EndsWith("1 file copied", system.Run(@"copy /t t\x.dat h:"));
        Assert.Equal(all, TritFile.Read(File.ReadAllBytes(Shared("X.DAT.TRB")), out _));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\x.dat.trb c:\"));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\x.dat.trb c:\y.trb"));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\x.dat.trb h:\z.trb"));
        Assert.EndsWith("1 file copied", system.Run(@"copy /b h:\x.dat.trb c:\t"));
        Assert.EndsWith("1 file copied", system.Run(@"copy c:\t\x.dat.trb h:\again.trb /b"));
        Assert.Equal(all, system.CheckedVolume().ReadFile(@"C:\X.DAT"));
        Assert.Equal(all, system.CheckedVolume().ReadFile(@"C:\Y.TRB"));
        Assert.Equal(File.ReadAllBytes(Shared("X.DAT.TRB")), File.ReadAllBytes(Shared("Z.TRB")));
        Assert.Equal(File.ReadAllBytes(Shared("X.DAT.TRB")), File.ReadAllBytes(Shared("AGAIN.TRB")));

        // Bytes and text, whatever the name.
        Assert.EndsWith("1 file copied", system.Run(@"copy t\b.txt h: /b"));
        Assert.Equal([0, 200, 255], File.ReadAllBytes(Shared("B.TXT")));
        Assert.EndsWith("1 file copied", system.Run(@"copy t\t.bin h: /a"));
        Assert.Equal("Grüße\n", File.ReadAllText(Shared("T.BIN")));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\t.bin c:\u.bin /a"));
        Assert.Equal("Grüße\n", system.CheckedVolume().ReadText(@"C:\U.BIN"));

        // A file whose name does not tell.
        File.Copy(Shared("X.DAT.TRB"), Shared("PLAIN"));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\plain c:\t /t"));
        Assert.Equal(all, system.CheckedVolume().ReadFile(@"C:\T\PLAIN"));
    }

    [Fact]
    public void CopyWithSwitches_Refusals()
    {
        File.WriteAllBytes(Shared("BAD.TRB"), [84, 82, 66, 49, 0]);
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host, (@"C:\T\ABCDEFGH.TXT", "a\n"), (@"C:\T\ABCDEFGH.TEXT", "b\n"));
        Assert.Contains("damaged", system.Run(@"copy h:\bad.trb c:\t"));
        Assert.Contains("File not found", system.Run(@"dir t\bad*"));
        Assert.EndsWith("1 file copied", system.Run(@"copy /t t\abcdefgh.txt h:"));        // 16 characters with .TRB
        string tooLong = system.Run(@"copy /t t\abcdefgh.text h:");
        Assert.Contains("16", tooLong);
        Assert.EndsWith("0 files copied", tooLong);
        Assert.Contains("only one of", system.Run(@"copy /a /b t\abcdefgh.txt h:"));
        Assert.Contains("needs a place", system.Run(@"copy /t t\abcdefgh.txt+t\abcdefgh.text"));
        Assert.Equal(["ABCDEFGH.TXT.TRB", "BAD.TRB"], Directory.GetFiles(_folder).Select(p => Path.GetFileName(p).ToUpperInvariant()).Order());

        // Several into one.
        Assert.EndsWith("1 file joined", system.Run(@"copy /t t\abcdefgh.txt+t\abcdefgh.text h:\j").Replace("2 files", "1 file"));
        Assert.Equal([97, 10, 98, 10], TritFile.Read(File.ReadAllBytes(Shared("J.TRB")), out TritFileKind kind));
        Assert.Equal(TritFileKind.Text, kind);
    }

    [Fact]
    public void AProgramSurvivesTheWayThroughTrits()
    {
        using HostFolder host = new(_folder);
        ShellSystem system = ShellSystem.Boot(host);
        system.Run(@"copy /t bin\mem.exe h:");
        TritFile.Read(File.ReadAllBytes(Shared("MEM.EXE.TRB")), out TritFileKind kind);
        Assert.Equal(TritFileKind.Program, kind);
        Assert.Equal("", system.Run(@"cd t"));
        Assert.EndsWith("1 file copied", system.Run(@"copy h:\mem.exe.trb"));
        Assert.Contains("Memory for programs", system.Run(@".\mem.exe"));
    }
}
