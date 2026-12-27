using TernarySim.Core;

namespace TernarySim.Storage.Tests;

/// <summary>TernDOS stops at paths of 162 characters, but a disk image can hold a directory in every cluster, each inside the one before.</summary>
public sealed class TfsCheckDepthTests
{
    private const int Root = 298;
    private const int Deepest = 19682;

    /// <summary>A disk of directories with one cluster each.</summary>
    private static MemoryDisk Build(IEnumerable<(int Cluster, TfsEntry[] Entries)> directories)
    {
        MemoryDisk disk = new(Deepest + 1);
        TfsVolume.Format(disk, "TREE");
        // The table of clusters: two trytes for each, from sector 1 on. -1 is the end of a chain.
        short[] table = new short[54 * 729];
        for (int i = 0; i < 54; i++)
        {
            disk.ReadSector(1 + i, table.AsSpan(i * 729, 729));
        }
        foreach ((int cluster, TfsEntry[] entries) in directories)
        {
            short[] sector = new short[729];
            for (int i = 0; i < entries.Length; i++)
            {
                entries[i].Write(sector.AsSpan(i * TfsEntry.Length));
            }
            disk.WriteSector(cluster, sector);
            table[cluster * 2] = -1;
            table[(cluster * 2) + 1] = 0;
        }
        for (int i = 0; i < 54; i++)
        {
            disk.WriteSector(1 + i, table.AsSpan(i * 729, 729));
        }
        return disk;
    }

    /// <summary>Each directory holds only the next one. The deepest holds what the test puts there.</summary>
    private static MemoryDisk Nested(params TfsEntry[] deepest)
    {
        return Build(Enumerable.Range(Root, Deepest - Root).Select(cluster => (cluster, new[] { Directory("D", cluster + 1) })).Append((Deepest, deepest)));
    }

    private static TfsEntry Directory(string name, int start)
    {
        return new TfsEntry(name, TfsEntry.DirectoryAttribute, start, 0, default);
    }

    /// <summary>No clusters, but it says that it has some trytes.</summary>
    private static TfsEntry BadFile(string name)
    {
        return new TfsEntry(name, 0, 0, 7, default);
    }

    [Fact]
    public void A_directory_in_every_cluster_is_checked()
    {
        Assert.Empty(TfsVolume.Open(Nested()).Check());
    }

    [Theory]
    [InlineData(Root, "cannot hold files")]
    [InlineData(Root + 1, "cross linked with \\D at")]
    [InlineData(Root + 5000, "cross linked with ...\\D")]
    [InlineData(Deepest, "cross linked with ...\\D")]
    public void A_directory_loop_ends_with_a_report(int target, string expected)
    {
        string problem = Assert.Single(TfsVolume.Open(Nested(Directory("BACK", target))).Check());
        Assert.Contains("\\D\\BACK: ", problem);
        Assert.Contains(expected, problem);
        Assert.Contains($"cluster {target}", problem);
    }

    /// <summary>With full paths, a disk with a problem in every directory would fill the memory of the PC.</summary>
    [Fact]
    public void Reports_from_the_depth_name_only_the_last_directories()
    {
        IReadOnlyList<string> problems = TfsVolume.Open(Nested(Directory("ONE", 0), BadFile("X.TXT"), Directory("TWO", 5))).Check();
        Assert.Equal(3, problems.Count);
        Assert.All(problems, problem => Assert.StartsWith("...\\D\\D\\", problem));
        Assert.All(problems, problem => Assert.InRange(problem.Length, 162, 300));
        Assert.EndsWith("\\D\\ONE: broken directory, it has no cluster.", problems[0]);
        Assert.EndsWith("\\D\\X.TXT: wrong size, 7 trytes in 0 clusters.", problems[1]);
        Assert.EndsWith("\\D\\TWO: points to cluster 5, which cannot hold files.", problems[2]);
    }

    /// <summary>First a whole directory, then what is below it, one subdirectory after the other.</summary>
    [Fact]
    public void Reports_come_in_the_order_of_the_tree()
    {
        MemoryDisk disk = Build([
            (298, [Directory("A", 299), Directory("C", 300), BadFile("X")]),
            (299, [Directory("B", 301), BadFile("X")]),
            (300, [BadFile("X")]),
            (301, [BadFile("X")])]);
        Assert.Equal(["\\X", "\\A\\X", "\\A\\B\\X", "\\C\\X"], TfsVolume.Open(disk).Check().Select(problem => problem[..problem.IndexOf(':')]));
    }
}
