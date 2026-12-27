using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Pictures;

/// <summary>The program IMAGE at the prompt.</summary>
public sealed class ImageCommandTests
{
    private static readonly Sample Small = Sample.Colourful(40, 30);

    private static ShellSystem Boot()
    {
        return PictureFiles.Boot([(@"C:\T\A.PNG", PictureFiles.Png(Small)), (@"C:\T\BAD.PNG", PictureFiles.Png(Small)[..60])], (@"C:\T\GO.BAT", "@image \\t\\a.png \\t\\b.bmp nonsense\n@if errorlevel 2 echo code two\n"));
    }

    /// <summary>Width, height and the pixels of a .BMP with 24 bits, or with a table, as trytes of a picture.</summary>
    private static (int Width, int Height, int[] Dots) Read(ShellSystem system, string path)
    {
        short[] file = system.CheckedVolume().ReadFile(path);
        int width = file[18] + (256 * file[19]);
        int height = file[22] + (256 * file[23]);
        int start = file[10] + (256 * file[11]);
        int bytes = file[28] / 8;
        int row = ((width * bytes) + 3) / 4 * 4;
        int[] dots = new int[width * height];
        for (int i = 0; i < dots.Length; i++)
        {
            int at = start + ((height - 1 - (i / width)) * row) + (i % width * bytes);
            at = bytes == 1 ? 54 + (4 * file[at]) : at;
            dots[i] = PictureFiles.Dot(file[at + 2], file[at + 1], file[at]);
        }
        return (width, height, dots);
    }

    [Fact]
    public void Says_the_size_and_writes_what_was_asked_for()
    {
        ShellSystem system = Boot();
        system.Run(@"cd \t");
        Assert.Equal("a.png: 40 x 30 pixels", system.Run("image a.png").Trim());
        system.Run("image a.png b.bmp");
        (int width, int height, int[] dots) = Read(system, @"C:\T\B.BMP");
        Assert.Equal((40, 30), (width, height));
        Assert.Equal(PictureFiles.Dots(Small), dots);
        Assert.Contains("c.bmp: 10 x 20 pixels", system.Run("image a.png c.bmp crop 5 0 20 10 right invert"));
        (width, height, dots) = Read(system, @"C:\T\C.BMP");
        int[] all = PictureFiles.Dots(Small);
        Assert.Equal(from y in Enumerable.Range(0, 20) from x in Enumerable.Range(0, 10) select -all[((9 - x) * 40) + 5 + y], dots);
        Assert.Contains("d.bmp: 20 x 15 pixels", system.Run("image a.png d.bmp fit 20 20 bright 3 contrast 120 colors 5"));
        Assert.InRange(Read(system, @"C:\T\D.BMP").Dots.Distinct().Count(), 2, 5);
        Assert.Contains("e.pic: 40 x 30 pixels", system.Run("image a.png e.pic grey sharpen"));
        Assert.Equal(6 + (14 * 30), system.CheckedVolume().ReadFile(@"C:\T\E.PIC").Length);
    }

    [Fact]
    public void Says_what_is_wrong_before_it_begins()
    {
        ShellSystem system = Boot();
        system.Run(@"cd \t");
        Assert.Contains("code two", system.Run("go"));
        Assert.False(system.CheckedVolume().Exists(@"C:\T\B.BMP"));
        Assert.Contains("does not know the word shine", system.Run("image a.png grey shine"));
        Assert.Contains("no name of a .BMP or .PIC", system.Run("image a.png b.png"));
        Assert.Contains("Behind SIZE: 2 numbers from 1 to 9841", system.Run("image a.png b.bmp size 5"));
        Assert.Contains("Behind COLORS: 1 number from 1 to 27", system.Run("image a.png b.bmp colors 28"));
        Assert.Contains("there is nothing of the picture", system.Run("image a.png b.bmp crop 100 0 5 5"));
        Assert.Contains("File not found", system.Run("image none.png"));
        Assert.Contains("the picture is damaged", system.Run("image bad.png"));
        Assert.Contains("CROP x y w h", system.Run("image /?"));
        Assert.False(system.CheckedVolume().Exists(@"C:\T\B.BMP"));
    }

    [Fact]
    public void Shows_it_on_the_whole_screen_in_two_ways()
    {
        Sample red = new(40, 30, (int x, int _) => x < 20 ? (255, 0, 0, 255) : (0, 0, 255, 255));
        ShellSystem system = PictureFiles.Boot([(@"C:\T\A.PNG", PictureFiles.Png(red))]);
        system.Session.Type("image \\t\\a.png show\n");
        TernarySim.Machine.Computer computer = system.Session.Computer;
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 1, 400_000_000));
        system.Session.RunFor(5_000_000);
        int middle = 1_594_323 + computer.Video.Start + (81 * 243) + 121;
        Assert.Equal(9477 - 351 - 13, computer.Memory.ReadTryte(middle - 8));
        Assert.Equal(-9477 - 351 + 13, computer.Memory.ReadTryte(middle + 8));
        system.Session.Type("s");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 2, 400_000_000));
        system.Session.RunFor(20_000_000);
        int three = computer.Memory.ReadTryte(1_594_323 + computer.Video.Start + (243 * 216) + 106);
        Assert.Equal(9477 - 351 - 13, computer.Video.Palette[(int)Math.Round(three / 757.0) + 13]);
        system.Session.Type("x");
        Assert.True(system.Session.RunUntil(s => s.Computer.Video.Mode == 0, 100_000_000));
        Assert.EndsWith("ver", system.Run("echo ver").Trim());
    }
}
