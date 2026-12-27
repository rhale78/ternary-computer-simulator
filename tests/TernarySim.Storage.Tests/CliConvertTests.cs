using TernarySim.Cli;
using TernarySim.Core.Binary;

namespace TernarySim.Storage.Tests;

public sealed class CliConvertTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string _output = "";
    private string _errors = "";

    public void Dispose()
    {
        _temp.Dispose();
    }

    private int Run(params string[] arguments)
    {
        StringWriter output = new();
        try
        {
            return ConvertCommand.Run(arguments, output, TextWriter.Null);
        }
        catch (Exception error) when (error is UsageException or InvalidDataException)
        {
            // As in CommandLine.Run, which needs the other projects.
            _errors = error.Message;
            return error is UsageException ? 2 : 1;
        }
        finally
        {
            _output = output.ToString();
        }
    }

    private string Put(string name, params byte[] bytes)
    {
        File.WriteAllBytes(_temp.File(name), bytes);
        return _temp.File(name);
    }

    private byte[] Get(string name)
    {
        return File.ReadAllBytes(_temp.File(name));
    }

    [Fact]
    public void AProgram_GoesIntoTritsAndBack()
    {
        short[] program = [84, 88, 1, .. Enumerable.Range(0, 50).Select(i => (short)(i * 400 - 9841))];
        TryteFile.Write(_temp.File("a.exe"), program);
        Assert.Equal(0, Run(_temp.File("a.exe"), _temp.File("a.trb")));
        Assert.Contains("taken for trytes", _output);
        Assert.Equal(program, TritFile.Read(Get("a.trb"), out _));
        Assert.Equal(0, Run(_temp.File("a.trb"), _temp.File("b.exe")));
        Assert.Contains("taken for trits", _output);
        Assert.Equal(Get("a.exe"), Get("b.exe"));
    }

    [Theory]
    [InlineData("utf16", "FFFE4700FC000A002500")]
    [InlineData("utf16be", "FEFF004700FC000A0025")]
    [InlineData("latin1", "47FC0A25")]
    [InlineData("cp437", "47810A25")]
    [InlineData("hex", "34376663306132350A")]
    [InlineData("base64", "522F774B4A513D3D0A")]
    [InlineData("trytes", "4700FC000A002500")]
    public void AText_InEveryForm(string form, string expected)
    {
        string source = Put("a.txt", 0x47, 0xC3, 0xBC, 0x0A, 0x25);
        Assert.Equal(0, Run(source, _temp.File("b"), "--to", form));
        Assert.Contains("taken for utf8", _output);
        Assert.Equal(expected, Convert.ToHexString(Get("b")));
        Assert.Equal(0, Run(_temp.File("b"), _temp.File("c"), "--from", form, "--to", "utf8"));
        Assert.Equal(File.ReadAllBytes(source), Get("c"));
    }

    [Fact]
    public void EndsOfLines_AreMixedNoMore()
    {
        string source = Put("a.txt", "a\nb\r\nc\r"u8.ToArray());
        Assert.Equal(0, Run(source, _temp.File("b"), "--from", "utf8", "--to", "utf8", "--ends", "crlf"));
        Assert.Equal("a\r\nb\r\nc\r"u8.ToArray(), Get("b"));
        Assert.Equal(0, Run(source, _temp.File("b"), "--from", "utf8", "--to", "utf8", "--ends", "lf"));
        Assert.Equal("a\nb\nc\r"u8.ToArray(), Get("b"));
    }

    [Theory]
    [InlineData("48E2948041", "utf8", "latin1", "number 1 with the value 9472")]
    [InlineData("48E2948041", "utf8", "bytes", "TRITS holds every value")]
    [InlineData("48E294", "utf8", "utf16", "1 places are no UTF8, the first is byte 1")]
    [InlineData("F09F9880", "utf8", "utf16", "above 9841")]
    [InlineData("485", "hex", "bytes", "")]
    [InlineData("0A2600", "trytes", "bytes", "odd")]
    [InlineData("7226", "trytes", "trits", "9842")]
    [InlineData("54524231", "trits", "bytes", "no .TRB file")]
    public void WhatDoesNotFit_IsRefused_AndTheOldFileStays(string hex, string from, string to, string message)
    {
        string source = Put("a", from == "hex" ? System.Text.Encoding.ASCII.GetBytes(hex) : Convert.FromHexString(hex));
        Put("b", 1, 2, 3);
        Assert.Equal(1, Run(source, _temp.File("b"), "--from", from, "--to", to));
        Assert.Contains(message, _errors);
        Assert.Equal([1, 2, 3], Get("b"));
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(source)!).Length);
    }

    [Fact]
    public void Replacing_IsCounted()
    {
        string source = Put("a", 0x48, 0xE2, 0x94, 0x80, 0xFF, 0xF0, 0x9F, 0x98, 0x80);
        Assert.Equal(0, Run(source, _temp.File("b"), "--from", "utf8", "--to", "latin1", "--replace"));
        Assert.Equal("H???"u8.ToArray(), Get("b"));
        Assert.Contains("3 characters became a question mark", _output);
    }

    [Theory]
    [InlineData("--to", "7")]
    [InlineData("--to", "pdf")]
    [InlineData("--from", "")]
    [InlineData("--ends", "cr")]
    public void AWrongWord_IsAMistakeInTheCommand(string option, string value)
    {
        Assert.Equal(2, Run(Put("a", 1), _temp.File("b"), option, value));
        Assert.False(File.Exists(_temp.File("b")));
    }
}
