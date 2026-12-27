using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>
/// Host names that TernDOS cannot hold are listed under an alias. A program may keep one for a long time while people add
/// and remove files on the PC, so it must never come to mean another file.
/// </summary>
public sealed class HostAliasTests : IDisposable
{
    // Different names with the same alias, found by trying.
    private const string Twin = "note 16451.txt";
    private const string OtherTwin = "note 24685.txt";

    private readonly TempFolder _temp = new();
    private readonly HostFolder _host;

    public HostAliasTests()
    {
        _host = new HostFolder(_temp.Path);
    }

    public void Dispose()
    {
        _host.Dispose();
        _temp.Dispose();
    }

    private void Make(string name)
    {
        File.WriteAllText(_temp.File(name), name);
    }

    private List<string> List(string path = "")
    {
        List<string> names = [];
        short[] entry = new short[TfsEntry.Length];
        for (int i = 0; _host.List(path, i, entry) == 1; i++)
        {
            names.Add(TfsEntry.Read(entry).Name);
        }
        return names;
    }

    private string StatName(string path)
    {
        short[] entry = new short[TfsEntry.Length];
        Assert.Equal(0, _host.Stat(path, entry));
        return TfsEntry.Read(entry).Name;
    }

    private string ReadAll(string path)
    {
        int handle = _host.Open(path, 0, false);
        Assert.True(handle > 0, $"open gave {handle}");
        short[] buffer = new short[100];
        int count = _host.Read(handle, buffer);
        Assert.Equal(0, _host.Close(handle));
        return TryteText.Decode(buffer.AsSpan(0, count));
    }

    /// <summary>Whatever a program tries with this path, it is refused and no file changes.</summary>
    private void AssertRefused(string path)
    {
        Dictionary<string, string> before = Directory.GetFiles(_temp.Path).ToDictionary(file => file, file => File.ReadAllText(file));
        for (int mode = 0; mode <= 2; mode++)
        {
            Assert.Equal(HostError.Denied, _host.Open(path, mode, true));
        }
        Assert.Equal(HostError.Denied, _host.Stat(path, new short[TfsEntry.Length]));
        Assert.Equal(HostError.Denied, _host.Delete(path));
        Assert.Equal(HostError.Denied, _host.Rename(path, "new"));
        Assert.Equal(HostError.Denied, _host.MakeDirectory(path));
        Assert.Equal(HostError.Denied, _host.RemoveDirectory(path));
        Assert.Equal(before, Directory.GetFiles(_temp.Path).ToDictionary(file => file, file => File.ReadAllText(file)));
    }

    [Fact]
    public void An_alias_stays_with_its_file_when_others_appear()
    {
        Make("report draft b.txt");
        string alias = Assert.Single(List());
        Make("report draft a.txt");
        Make("report draft.txt");
        Assert.Equal("report draft b.txt", ReadAll(alias));
        Assert.Equal(alias, StatName(alias));
        Assert.Equal(0, _host.Delete(alias));
        Assert.Equal(["report draft a.txt", "report draft.txt"], Directory.GetFiles(_temp.Path).Select(file => Path.GetFileName(file)).Order());
    }

    [Fact]
    public void An_alias_of_a_file_that_is_gone_finds_nothing()
    {
        Make("report draft b.txt");
        string alias = Assert.Single(List());
        File.Delete(_temp.File("report draft b.txt"));
        Make("report draft a.txt");
        Assert.Equal(HostError.NotFound, _host.Open(alias, 0, false));
        Assert.Equal(HostError.NotFound, _host.Open(alias, 2, false));
        Assert.Equal(HostError.NotFound, _host.Delete(alias));
        Assert.Equal(HostError.NotFound, _host.Rename(alias, "new"));
        Assert.Equal("report draft a.txt", File.ReadAllText(_temp.File("report draft a.txt")));
    }

    /// <summary>The digits are part of what programs may remember, so they are the same on every computer and in every version.</summary>
    [Theory]
    [InlineData("report draft a.txt", "repor~9pbefk.txt")]
    [InlineData("report draft b.txt", "repor~my2hjx.txt")]
    [InlineData("A very long file name.txt", "A_ver~7pkfz6.txt")]
    [InlineData("my notes", "my_notes~wfeb7d")]
    [InlineData(".a long dot file", "~338rh1.a_lo")]
    [InlineData("a.b.c.d.e.f.g.h.i.tar.gz", "a_b_c_~hyv4zf.gz")]
    public void An_alias_depends_on_the_whole_name_and_nothing_else(string name, string alias)
    {
        Assert.Equal(alias, HostFolder.AliasOf(name));
        Make(name);
        Assert.Equal([alias], List());
        Assert.Equal(name, ReadAll(alias));
        Assert.Equal(name, ReadAll(alias.ToUpperInvariant()));
        Assert.Equal(alias, StatName(alias.ToUpperInvariant()));
        Assert.Equal(alias, StatName(name));
    }

    /// <summary>An alias goes through the same checks as every other name, so it must not look like CON.X or end in a dot.</summary>
    [Theory]
    [InlineData("con.tar.something long.gz")]
    [InlineData("aux.long name without a type")]
    [InlineData("a name that ends in a dot.")]
    [InlineData("name. . .")]
    [InlineData("...............................")]
    [InlineData("                    ")]
    [InlineData("\u65E5\u672C\u8A9E.\u30D5\u30A1\u30A4\u30EB")]
    [InlineData("x.a type of many characters")]
    [InlineData("no type but a very long name")]
    [InlineData("com1 of a kind")]
    [InlineData("a:b*c?d")]
    public void An_alias_is_a_name_that_programs_can_use(string name)
    {
        string alias = HostFolder.AliasOf(name);
        Assert.True(TfsEntry.IsValidName(alias), alias);
        Assert.Equal(HostError.NotFound, _host.Stat(alias, new short[TfsEntry.Length]));
        Assert.Equal(HostError.NotFound, _host.Delete(alias));
    }

    [Fact]
    public void Two_files_with_the_same_alias_are_both_refused()
    {
        string alias = HostFolder.AliasOf(Twin);
        Assert.Equal(alias, HostFolder.AliasOf(OtherTwin));
        Make(Twin);
        Make(OtherTwin);
        Assert.Equal([alias, alias], List());
        AssertRefused(alias);
        Assert.Equal(Twin, ReadAll(Twin));

        // The person at the PC has taken one away, so the alias is clear again.
        File.Delete(_temp.File(Twin));
        Assert.Equal(OtherTwin, ReadAll(alias));
    }

    [Fact]
    public void A_file_that_is_really_called_like_an_alias_is_refused_too()
    {
        string alias = HostFolder.AliasOf(Twin);
        Make(alias);
        Assert.Equal(alias, ReadAll(alias));
        Make(Twin);
        AssertRefused(alias);
        AssertRefused(alias.ToUpperInvariant());
        File.Delete(_temp.File(alias));
        Assert.Equal(Twin, ReadAll(alias));
    }

    [Fact]
    public void Folders_have_aliases_too()
    {
        string folder = "my long folder name";
        Directory.CreateDirectory(_temp.File(folder));
        Make(Path.Combine(folder, "a long file name.txt"));
        string path = Assert.Single(List());
        path += "\\" + Assert.Single(List(path));
        Assert.Equal(Path.Combine(folder, "a long file name.txt"), ReadAll(path));
        Assert.Equal(0, _host.Rename(path, "short.txt"));
        Assert.Equal(0, _host.RemoveDirectory(HostFolder.AliasOf(folder)));
        Assert.Equal(["short.txt"], Directory.GetFileSystemEntries(_temp.Path).Select(file => Path.GetFileName(file)));
    }

    [Fact]
    public void Ordinary_names_with_a_tilde_are_themselves()
    {
        Make("old~1.txt");
        Assert.Equal(["old~1.txt"], List());
        Assert.Equal("old~1.txt", ReadAll("OLD~1.TXT"));
        int handle = _host.Open("new~1.txt", 1, false);
        Assert.Equal(0, _host.Close(handle));
        Assert.Equal(0, _host.MakeDirectory("dir~1"));
        Assert.Equal(["dir~1", "new~1.txt", "old~1.txt"], List());
    }
}
