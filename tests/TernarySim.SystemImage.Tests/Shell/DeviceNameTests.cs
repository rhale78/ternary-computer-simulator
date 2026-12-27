using System.Text.RegularExpressions;
using TernarySim.Core;
using TernarySim.Storage;
using TernarySim.Toolchain;

namespace TernarySim.SystemImage.Tests.Shell;

public sealed class DeviceNameTests
{
    /// <summary>CON and NUL are devices in every directory, so nothing on the disk may be called that.</summary>
    [Theory]
    [InlineData("md con", "not a valid name")]
    [InlineData(@"md \t\nul", "not a valid name")]
    [InlineData(@"md nul\deeper", "not found")]
    [InlineData(@"ren \t\one.txt con", "not a valid name")]
    [InlineData(@"ren \t nul", "not a valid name")]
    [InlineData("md com1", "not a valid name")]
    [InlineData(@"ren \t\one.txt COM1", "not a valid name")]
    public void Nothing_can_be_created_with_the_name_of_a_device(string command, string answer)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\ONE.TXT", "1"));
        Assert.Contains(answer, system.Run(command));
        Assert.Equal("1", system.Run(@"type \t\one.txt").Trim());
        Assert.Contains("one.txt", system.Run(@"dir \t\one.txt"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NUL", system.Run(@"dir \ /b"));
    }

    /// <summary>The kernel opens them, the library knows them (PACK, EDIT and path_exists ask it), and the host makes no files that are called so.</summary>
    [Fact]
    public void The_kernel_the_library_and_the_host_know_the_same_devices()
    {
        Match list = Regex.Match(File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "lib", "sys.h")), "#define DEVICE_NAMES (.*)");
        Assert.True(list.Success, "sys.h has the one list of the machine");
        string[] devices = [.. Regex.Matches(list.Groups[1].Value, "\"(.+?)\"").Select(m => m.Groups[1].Value)];
        Assert.Contains("COM1", devices);
        Assert.Equal(TfsEntry.DeviceNames.Order(), devices.Order());

        string[] names = [.. devices, "PRN", "AUX", "COM2", "LPT1", "CON1", "COM", "ORDINARY"];
        string[] paths = [.. names.SelectMany(n => (string[])[n, n.ToLowerInvariant(), "C:\\T\\" + n, "C:" + n, "/T/" + n, n + ".TXT", n + ".", n + ":", "C:\\NONE\\" + n])];
        string program = $$"""
            #include <stdio.h>
            #include <dos.h>
            static const char *paths[] = { {{string.Join(", ", paths.Select(p => '"' + p.Replace("\\", "\\\\") + '"'))}} };
            int main(void) {
                FILE *f = fopen("C:\\T\\OUT.TXT", "w");
                for (int i = 0; i < {{paths.Length}}; i++) {
                    int handle = dos_open(paths[i], O_READ);
                    if (handle >= 0) dos_close(handle);
                    fprintf(f, "%d%d%d\n", handle >= 0, path_isdevice(path_name(paths[i]), 99), path_exists(paths[i]));
                }
                fclose(f);
                return 0;
            }
            """;
        ShellSystem system = ShellSystem.Boot((@"C:\T\D.EXE", program));
        system.Run(@"\t\d");
        string[] said = system.CheckedVolume().ReadText(@"C:\T\OUT.TXT").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(paths.Length, said.Length);
        for (int i = 0; i < paths.Length; i++)
        {
            string last = paths[i].Split('\\', '/', ':')[^1];
            int device = TfsEntry.IsDeviceName(last) ? 1 : 0;
            int exists = paths[i].Contains("NONE") ? 0 : device;            // the kernel does not ask whether the folder is there
            Assert.Equal((paths[i], $"{device}{device}{exists}"), (paths[i], said[i]));
        }
    }

    /// <summary>COM1 became a device on 2026-12-26. Whoever had a file of that name can still get at it by its old entry.</summary>
    [Fact]
    public void An_old_file_with_the_name_of_a_device_can_be_renamed_and_deleted()
    {
        ShellSystem Old() => ShellSystem.Boot(volume => volume.WriteText(@"C:\T\ONE.TXT", "mine\n"), disk =>
        {
            TfsVolume volume = TfsVolume.Open(disk);
            int start = volume.List(@"C:\").Single(e => e.Name == "T").Start;
            short[] sector = new short[729];
            disk.ReadSector(start, sector);
            sector.AsSpan(0, 16).Clear();
            TryteText.Encode("COM1").CopyTo(sector, 0);
            disk.WriteSector(start, sector);
            return disk;
        });
        ShellSystem system = Old();
        Assert.Contains("COM1", system.Run(@"dir \t /b"));
        system.Run(@"ren \t\com1 saved.txt");
        Assert.Equal("mine", system.Run(@"type \t\saved.txt").Trim());
        system = Old();
        system.Run(@"del \t\com1");
        Assert.Empty(system.CheckedVolume().List(@"C:\T"));
    }
}
