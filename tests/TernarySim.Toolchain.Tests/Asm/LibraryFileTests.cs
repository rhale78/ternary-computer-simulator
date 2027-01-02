using TernarySim.Toolchain.Formats;

namespace TernarySim.Toolchain.Tests.Asm;

public sealed class LibraryFileTests
{
    private static LibraryUse Use(string name)
    {
        return new LibraryUse { Name = name, Version = "1.0.12", Checksum = -4711, VariablesSize = 40, Calls = [1, 4], Addresses = [2], Variables = [] };
    }

    private static LibraryFile Sample()
    {
        return new LibraryFile
        {
            Name = "NUMBERS",
            Version = "2.10.3",
            Shared = [0, 0, 7, 8, 9, 10],
            Values = [5, 0, 6, 0],
            ZeroSize = 300,
            Relocations = [2],
            SharedAddresses = [0],
            OwnAddresses = [2],
            Libraries = [Use("STDC")],
        };
    }

    [Fact]
    public void A_library_comes_back_from_its_file()
    {
        LibraryFile back = LibraryFile.Parse(Sample().ToTrytes());
        Assert.Equal(("NUMBERS", "2.10.3", 300, 304), (back.Name, back.Version, back.ZeroSize, back.VariablesSize));
        Assert.Equal(Sample().Shared, back.Shared);
        Assert.Equal(Sample().Values, back.Values);
        Assert.Equal([2], back.Relocations);
        Assert.Equal([0], back.SharedAddresses);
        Assert.Equal([2], back.OwnAddresses);
        LibraryUse use = Assert.Single(back.Libraries);
        Assert.Equal(("STDC", "1.0.12", -4711, 40), (use.Name, use.Version, use.Checksum, use.VariablesSize));
        Assert.Equal([1, 4], use.Calls);
        Assert.Equal([2], use.Addresses);
        Assert.Empty(use.Variables);
        Assert.Equal(Sample().Checksum, back.Checksum);
    }

    /// <summary>The checksum tells two libraries apart, also when only the version or a single tryte differs.</summary>
    [Fact]
    public void Every_tryte_counts_for_the_checksum()
    {
        short[] file = Sample().ToTrytes();
        for (int i = 0; i < file.Length; i++)
        {
            short[] damaged = (short[])file.Clone();
            damaged[i] += (short)(damaged[i] == 9841 ? -1 : 1);
            Assert.Throws<InvalidDataException>(() => LibraryFile.Parse(damaged));
        }
        Assert.Throws<InvalidDataException>(() => LibraryFile.Parse(file.AsSpan(0, file.Length - 1)));
        // A disk fills the last sector up.
        Assert.Equal("NUMBERS", LibraryFile.Parse([.. file, 0, 0, 0]).Name);
    }

    [Fact]
    public void A_program_keeps_its_list_of_libraries()
    {
        ExecutableFile program = new() { Image = [1, 2, 3, 4, 5, 6], TextSize = 6, Relocations = [0], Libraries = [Use("STDC"), Use("GUI")] };
        ExecutableFile back = ExecutableFile.Parse(program.ToTrytes());
        Assert.Equal(["STDC", "GUI"], back.Libraries.Select(use => use.Name));
        Assert.Equal([1, 4], back.Libraries[1].Calls);
        Assert.Equal([0], back.Relocations);
        // The loader reserves room before it reads that far.
        short[] trytes = program.ToTrytes();
        Assert.Equal(2, trytes[22]);
        Assert.Equal(80, trytes[23]);
        Assert.Throws<InvalidDataException>(() => ExecutableFile.Parse(trytes.AsSpan(0, trytes.Length - 1)));
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(10)]
    public void A_program_has_0_to_9_libraries(int count)
    {
        short[] trytes = new ExecutableFile { Image = [1, 2, 3, 4, 5, 6], TextSize = 6, Libraries = [.. Enumerable.Repeat(Use("STDC"), Math.Max(count, 0))] }.ToTrytes();
        trytes[22] = (short)count;
        Assert.Throws<InvalidDataException>(() => ExecutableFile.Parse(trytes));
    }

    /// <summary>To the last tryte: the books print such a file.</summary>
    [Fact]
    public void A_program_without_libraries_has_the_file_it_always_had()
    {
        short[] file = new ExecutableFile { Image = [1, 2], TextSize = 2 }.ToTrytes();
        Assert.Equal(29, file.Length);
        Assert.All(file[22..27], tryte => Assert.Equal(0, tryte));
    }

    [Theory]
    [InlineData("TOOLONGNAME", "1.0.0")]
    [InlineData("a b", "1.0.0")]
    [InlineData("", "1.0.0")]
    [InlineData("STDC", "1.0")]
    [InlineData("STDC", "1.0.x")]
    [InlineData("STDC", "1.-1.0")]
    [InlineData("STDC", "1.0.9842")]
    public void A_bad_name_or_version_is_refused(string name, string version)
    {
        Assert.Throws<InvalidDataException>(() => new LibraryFile { Name = name, Version = version, Shared = [0, 0], Values = [] }.ToTrytes());
    }
}
