using TernarySim.Storage;
using TernarySim.SystemImage.Bare;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>BOOTABLE makes in TernDOS what "tern bootable" makes on the host, and disks that start a program with the services of the ROM.</summary>
public sealed class BootableTests
{
    private const string InC = """
        #include <stdio.h>
        #include <stdlib.h>
        int main(int argc, char **argv)
        {
            char *p = malloc(5000);
            printf("%s alone, %d, %.3f\n", argv[0], p != NULL, 1.5);
            return 42;
        }
        """;

    /// <summary>Everything it does, it does itself. With a variable, a changed address, and a number that tells whether the stack is there.</summary>
    private const string InAssembly = """
        _start: MOV   X, text
                MOV.L Y, 1594323
                LD    D, [count]
                TST   D
                JNE   stop
        next:   LDT   A, [X]+
                TST   A
                JEQ   stop
                PUSH  A
                POP   A
                STT   [Y]+, A
                MOV   B, 13 - 27 * 13
                STT   [Y]+, B
                JMP   next
        stop:   HLT
                JMP   stop
        text:   .asciz "all by itself"
                .bss
        count:  .space 2
        """;

    private static MemoryDisk DiskOf(short[] image)
    {
        Assert.Equal(0, image.Length % 729);
        MemoryDisk disk = new MemoryDisk(image.Length / 729);
        for (int i = 0; i < disk.SectorCount; i++)
        {
            disk.WriteSector(i, image.AsSpan(i * 729, 729));
        }
        return disk;
    }

    private static BareProgram Bare(int? address)
    {
        AssemblyOutput output = ProgramBuilder.Build([new SourceText("own.asm", InAssembly)], Path.Combine(LibraryHost.OsFolder, "lib"), withRuntime: false);
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        return BareReader.FromExecutable("OWN", output.Program!, null, address);
    }

    [Fact]
    public void A_program_in_C_starts_from_its_own_disk()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\HELLO.EXE", InC));
        Assert.Equal("HELLO.TFS: a disk that starts HELLO with the services of the ROM", system.Run(@"bootable t\hello.exe"));
        MemoryDisk disk = DiskOf(system.CheckedVolume().ReadFile(@"C:\HELLO.TFS"));
        TfsVolume volume = TfsVolume.Open(disk);
        Assert.Empty(volume.Check());
        Assert.Equal(system.CheckedVolume().ReadFile(@"C:\T\HELLO.EXE"), volume.ReadFile(@"C:\BOOT\HELLO.EXE"));
        HeadlessSession session = new HeadlessSession(ShellSystem.Built.Rom, disk);
        Assert.True(session.RunUntilScreenContains("HELLO has ended with code 42", 200_000_000), session.Screen);
        Assert.Contains("HELLO alone, 1, 1.500", session.Screen);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(" /A -3000", -3000)]
    [InlineData(" /A 2400000", 2_400_000)]
    public void The_boot_sector_loads_a_program_as_from_a_disk_of_the_host(string more, int? address)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\OWN.ASM", InAssembly));
        Assert.Equal("", system.Run("asm own.asm -q"));
        Assert.Equal("out.tfs: a disk that starts OWN, and nothing else", system.Run("bootable own.exe out.tfs /b" + more));
        MemoryDisk disk = DiskOf(system.CheckedVolume().ReadFile(@"C:\OUT.TFS"));
        Assert.Empty(TfsVolume.Open(disk).Check());
        MemoryDisk other = BootMedia.MakeDisk(Bare(address), SystemBuilder.BuildBoot(LibraryHost.OsFolder));
        short[] mine = new short[729];
        short[] theirs = new short[729];
        for (int i = 0; i < 299; i++)
        {
            if (i is >= 1 and < 55)
            {
                continue;               // the table of a smaller disk
            }
            disk.ReadSector(i, mine);
            other.ReadSector(i, theirs);
            if (i == 0)
            {
                theirs[13] = 300;       // its sectors
                theirs[14] = 0;
            }
            Assert.True(mine.AsSpan().SequenceEqual(theirs), $"sector {i}");
        }
        HeadlessSession session = new HeadlessSession(ShellSystem.Built.Rom, disk);
        Assert.True(session.RunUntilScreenContains("all by itself", 200_000_000), session.Screen);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(" /A -3000", -3000)]
    public void A_ROM_is_the_one_of_the_host(string more, int? address)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\OWN.ASM", InAssembly));
        Assert.Equal("", system.Run("asm own.asm -q"));
        Assert.Equal("OWN.TRYTES: a ROM that starts OWN, and nothing else", system.Run("bootable own.exe /r" + more));
        short[] rom = system.CheckedVolume().ReadFile(@"C:\OWN.TRYTES");
        Assert.Equal(BootMedia.MakeRom(Bare(address)), rom);
        HeadlessSession session = new HeadlessSession(rom, new MemoryDisk(300));
        Assert.True(session.RunUntilScreenContains("all by itself", 20_000_000), session.Screen);
    }

    /// <summary>On drive H the files have two bytes for a tryte, as the tools of the host want them.</summary>
    [Theory]
    [InlineData("OWN.TFS", "/b", 300 * 729 * 2)]
    [InlineData("OWN.TRYTES", "/r", 19683 * 2)]
    public void The_tools_of_the_host_can_read_the_file(string name, string kind, int bytes)
    {
        string folder = Directory.CreateTempSubdirectory("bootable-").FullName;
        try
        {
            ShellSystem system = ShellSystem.Boot(new HostFolder(folder), (@"C:\OWN.ASM", InAssembly));
            system.Run("asm own.asm -q");
            system.Run($@"bootable own.exe h:\{name} {kind}");
            system.Run("bootable own.exe " + name + " " + kind);
            Assert.Equal(bytes, new FileInfo(Path.Combine(folder, name)).Length);
            Assert.Equal(system.CheckedVolume().ReadFile(@"C:\" + name), TryteFile.Read(Path.Combine(folder, name)));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Theory]
    [InlineData("nothere.exe", "BOOTABLE: nothere.exe: File not found")]
    [InlineData("readme.txt", "BOOTABLE: readme.txt: this is no program. ASM and CC make one")]
    [InlineData("c:\\bin\\calc.exe", "BOOTABLE: c:\\bin\\calc.exe: it needs shared libraries")]
    [InlineData("big.exe /b", "BOOTABLE: the program: the boot sector loads at most 177,147 trytes")]
    [InlineData("big.exe /r", "BOOTABLE: the program: a ROM has room for 9,842 trytes")]
    [InlineData("small.exe /b /a 797100", "BOOTABLE: the program: there is not enough RAM at and below this address")]
    [InlineData("small.exe /b /a -789900", "BOOTABLE: the program: it would lie over the boot sector at -790000")]
    [InlineData("small.exe small.exe", "BOOTABLE: small.exe: the program and the result are the same file")]
    [InlineData("small.exe /a 5000", "BOOTABLE program.EXE [target] [/B] [/R] [/A address]. BOOTABLE /? explains it.")]
    [InlineData("small.exe /b /r", "BOOTABLE program.EXE [target] [/B] [/R] [/A address]. BOOTABLE /? explains it.")]
    [InlineData("", "BOOTABLE program.EXE [target] [/B] [/R] [/A address]. BOOTABLE /? explains it.")]
    public void It_says_what_is_wrong_and_leaves_no_half_disk(string arguments, string says)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\README.TXT", "This text is longer than the head of a program would be."),
            (@"C:\SMALL.EXE", "int main(void) { return 0; }"), (@"C:\BIG.EXE", "char a[200000]; int main(void) { return a[1]; }"));
        Assert.Equal(says, system.Run("bootable " + arguments));
        TfsVolume volume = system.CheckedVolume();
        Assert.DoesNotContain(volume.List(@"C:\"), e => e.Name.EndsWith(".TFS", StringComparison.Ordinal) || e.Name.EndsWith(".TRYTES", StringComparison.Ordinal));
        Assert.NotEmpty(volume.ReadFile(@"C:\SMALL.EXE"));
    }
}
