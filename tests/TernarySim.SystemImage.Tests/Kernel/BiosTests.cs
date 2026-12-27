using TernarySim.Storage;
using TernarySim.SystemImage;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Kernel;

public sealed class BiosTests
{
    [Fact]
    public void Rom_and_boot_sector_assemble_and_fit()
    {
        AssemblyOutput rom = SystemBuilder.BuildRom(TestSystem.OsFolder);
        Assert.True(rom.Success, string.Join('\n', rom.Diagnostics));
        Assert.Equal(9841, rom.Program!.EntryOffset);
        Assert.InRange(rom.Program.Image.Length, 9842, 19683);

        AssemblyOutput boot = SystemBuilder.BuildBoot(TestSystem.OsFolder);
        Assert.True(boot.Success, string.Join('\n', boot.Diagnostics));
        Assert.InRange(boot.Program!.Image.Length, 48, 729);
    }

    [Fact]
    public void A_blank_disk_is_reported_and_a_key_tries_again()
    {
        short[] rom = SystemBuilder.BuildRom(TestSystem.OsFolder).Program!.Image;
        HeadlessSession session = new(rom, new MemoryDisk());
        Assert.True(session.RunUntilScreenContains("press a key", 100_000_000), session.Screen);
        Assert.Contains("6,377,292 trytes  OK", session.Screen);
        Assert.Contains("19,683 sectors", session.Screen);
        Assert.Contains("This disk holds no system.", session.Screen);
        Assert.Equal(-5, session.Computer.System.PostCode);
        session.Type(" ");
        Assert.True(session.RunUntil(s => s.Computer.System.PostCode == 5, 100_000_000));
    }

    [Fact]
    public void A_machine_without_the_upper_RAM_counts_what_it_has()
    {
        short[] rom = SystemBuilder.BuildRom(TestSystem.OsFolder).Program!.Image;
        HeadlessSession session = new(rom, new MemoryDisk(), null, upperRam: false);
        Assert.True(session.RunUntilScreenContains("press a key", 100_000_000), session.Screen);
        Assert.Contains("1,594,323 trytes  OK", session.Screen);
    }

    /// <summary>The test must leave the memory as it was: what it finds there may be of use after a crash.</summary>
    [Fact]
    public void The_memory_test_puts_back_what_was_there()
    {
        short[] rom = SystemBuilder.BuildRom(TestSystem.OsFolder).Program!.Image;
        HeadlessSession session = new(rom, new MemoryDisk());
        int[] places = [2_391_485, 2_391_485 + 728, 2_391_485 + (6560 * 728), 7_174_452];
        foreach (int place in places)
        {
            session.Computer.Memory.WriteWord(place, place);
        }
        Assert.True(session.RunUntilScreenContains("press a key", 100_000_000), session.Screen);
        Assert.All(places, (int place) => Assert.Equal(place, session.Computer.Memory.ReadWord(place)));
    }

    [Fact]
    public void A_formatted_disk_without_a_kernel_is_reported()
    {
        short[] rom = SystemBuilder.BuildRom(TestSystem.OsFolder).Program!.Image;
        MemoryDisk disk = new();
        TfsVolume volume = TfsVolume.Format(disk, "EMPTY");
        volume.InstallBoot(SystemBuilder.BuildBoot(TestSystem.OsFolder).Program!.Image);
        HeadlessSession session = new(rom, disk);
        Assert.True(session.RunUntilScreenContains("This disk holds no system.", 100_000_000), session.Screen);
        Assert.Equal(20, session.Computer.System.PostCode);
    }
}
