using TernarySim.Cli;

namespace TernarySim.Storage.Tests;

public sealed class CliDiskTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly string _image;
    private string _output = "";
    private string _errors = "";

    public CliDiskTests()
    {
        _image = _temp.File("c.tfs");
        Assert.Equal(0, Run("format", _image, "--label", "TEST"));
    }

    public void Dispose()
    {
        _temp.Dispose();
    }

    private int Run(params string[] arguments)
    {
        StringWriter output = new();
        StringWriter errors = new();
        int code = DiskCommands.Run(arguments, output, errors);
        _output = output.ToString();
        _errors = errors.ToString();
        return code;
    }

    [Fact]
    public void Text_goes_in_and_out()
    {
        File.WriteAllText(_temp.File("a.txt"), "h\u00E9\r\nx");
        Assert.Equal(0, Run("put", _image, _temp.File("a.txt"), "\\DOCS\\A.TXT"));
        Assert.Equal(0, Run("ls", _image, "docs"));
        Assert.Contains("A.TXT", _output);
        Assert.Contains("4", _output);
        Assert.Contains("1 entry, ", _output);
        Assert.Equal(0, Run("get", _image, "docs\\a.txt", _temp.File("back.txt")));
        Assert.Equal("h\u00E9\nx", File.ReadAllText(_temp.File("back.txt")));
        Assert.Equal(0, Run("get", _image, "docs\\a.txt"));
        Assert.Equal("h\u00E9\nx", _output);
        Assert.Equal(0, Run("check", _image));
        Assert.Contains("No problems", _output);
    }

    [Fact]
    public void Put_into_a_directory_keeps_the_name()
    {
        File.WriteAllText(_temp.File("a.txt"), "x");
        Assert.Equal(0, Run("mkdir", _image, "D"));
        Assert.Equal(0, Run("put", _image, _temp.File("a.txt"), "D"));
        Assert.Equal(0, Run("put", _image, _temp.File("a.txt")));
        Assert.Equal(0, Run("put", _image, _temp.File("a.txt"), "E\\"));
        TfsVolume volume = TfsVolume.Open(MemoryDisk.Load(_image));
        Assert.True(volume.Exists("D\\a.txt"));
        Assert.True(volume.Exists("a.txt"));
        Assert.True(volume.Exists("E\\a.txt"));
    }

    [Fact]
    public void Programs_and_bytes_are_not_treated_as_text()
    {
        TryteFile.Write(_temp.File("p.exe"), new short[] { 84, -9841, 13, 10 });
        File.WriteAllBytes(_temp.File("b.png"), [200, 13, 10]);
        File.WriteAllBytes(_temp.File("b.any"), [200, 13, 10]);
        Assert.Equal(0, Run("put", _image, _temp.File("p.exe")));
        Assert.Equal(0, Run("put", _image, _temp.File("b.png")));
        Assert.Equal(0, Run("put", _image, _temp.File("b.any"), "--binary"));
        TfsVolume volume = TfsVolume.Open(MemoryDisk.Load(_image));
        Assert.Equal(new short[] { 84, -9841, 13, 10 }, volume.ReadFile("p.exe"));
        Assert.Equal(new short[] { 200, 13, 10 }, volume.ReadFile("b.png"));
        Assert.Equal(new short[] { 200, 13, 10 }, volume.ReadFile("b.any"));
        Assert.Equal(0, Run("get", _image, "p.exe", _temp.File("q.exe")));
        Assert.Equal(File.ReadAllBytes(_temp.File("p.exe")), File.ReadAllBytes(_temp.File("q.exe")));
        Assert.Equal(1, Run("get", _image, "p.exe"));
        // Pictures of WIN and archives of PACK are trytes, too.
        TryteFile.Write(_temp.File("a.pak"), new short[] { 84, -9841, 13, 10 });
        Assert.Equal(0, Run("put", _image, _temp.File("a.pak")));
        Assert.Equal(new short[] { 84, -9841, 13, 10 }, TfsVolume.Open(MemoryDisk.Load(_image)).ReadFile("a.pak"));
        Assert.Equal(0, Run("get", _image, "a.pak", _temp.File("b.pak")));
        Assert.Equal(File.ReadAllBytes(_temp.File("a.pak")), File.ReadAllBytes(_temp.File("b.pak")));
    }

    [Fact]
    public void Remove_is_not_caught_in_a_circle_of_directories()
    {
        Assert.Equal(0, Run("mkdir", _image, "CIRCLE"));
        Assert.Equal(0, Run("mkdir", _image, "CIRCLE\\BACK"));
        using (DiskFile disk = new(_image))
        {
            int circle = TfsVolume.Open(disk).List("\\").Single(e => e.Name == "CIRCLE").Start;
            short[] sector = new short[729];
            disk.ReadSector(circle, sector);
            new TfsEntry("BACK", TfsEntry.DirectoryAttribute, circle, 0, default).Write(sector);
            disk.WriteSector(circle, sector);
        }
        Assert.Equal(1, Run("rm", _image, "CIRCLE", "-r"));
        Assert.Contains("tern disk check", _errors);
    }

    [Fact]
    public void Remove_deletes_a_tree_only_when_asked()
    {
        File.WriteAllText(_temp.File("a.txt"), "x");
        Run("put", _image, _temp.File("a.txt"), "D\\E\\a.txt");
        Assert.Equal(1, Run("rm", _image, "D"));
        Assert.Contains("not empty", _errors);
        Assert.Equal(0, Run("rm", _image, "D", "-r"));
        Assert.Equal(0, Run("ls", _image));
        Assert.DoesNotContain("D ", _output);
    }

    [Fact]
    public void Check_reports_damage_with_exit_code_1()
    {
        using (DiskFile disk = new(_image))
        {
            short[] sector = new short[729];
            disk.ReadSector(2, sector);
            sector[1] = -1;
            disk.WriteSector(2, sector);
        }
        Assert.Equal(1, Run("check", _image));
        Assert.Contains("lost", _output);
    }

    [Theory]
    [InlineData]
    [InlineData("frobnicate")]
    [InlineData("ls")]
    [InlineData("ls", "image", "path", "more")]
    [InlineData("ls", "image", "--wrong")]
    [InlineData("format", "image", "--label")]
    public void Wrong_usage_gives_2(params string[] arguments)
    {
        Assert.Equal(2, Run(arguments));
        Assert.Contains("tern disk", _errors);
    }

    [Fact]
    public void A_missing_image_gives_1_and_format_does_not_overwrite()
    {
        Assert.Equal(1, Run("ls", _temp.File("none.tfs")));
        Assert.NotEmpty(_errors);
        Assert.Equal(1, Run("format", _image));
        Assert.Equal(0, Run("format", _image, "--force"));
    }

    [Fact]
    public void Arguments_accept_both_spellings_of_a_value()
    {
        CommandArguments parsed = CommandArguments.Parse(["a", "-o", "x", "--text=y z", "-S", "--", "-b"], ["-S", "-O0"], ["-o", "--text"]);
        Assert.Equal(new[] { "a", "-b" }, parsed.Positionals);
        Assert.Equal("x", parsed.Value("-o"));
        Assert.Equal("y z", parsed.Value("--text"));
        Assert.True(parsed.Has("-S"));
        Assert.False(parsed.Has("-O0"));
    }
}
