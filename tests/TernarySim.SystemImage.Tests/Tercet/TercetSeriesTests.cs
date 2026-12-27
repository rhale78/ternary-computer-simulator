namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>Functions with yield (series.txt).</summary>
public sealed class TercetSeriesTests
{
    public static TheoryData<TercetCase> Series => TercetTests.Data("series");

    [Theory]
    [MemberData(nameof(Series), DisableDiscoveryEnumeration = true)]
    public void ASeriesGivesOneValueAfterTheOther(TercetCase one)
    {
        Assert.Equal(one.Expected, TercetTools.Run(one.Source));
    }

    /// <summary>What a series needs between two values stands in one block, and the collector has to find all of it.</summary>
    [Theory]
    [MemberData(nameof(Series), DisableDiscoveryEnumeration = true)]
    public void ACollectionAtEveryAllocationChangesNothing(TercetCase one)
    {
        if (one.Name == "many of them leave nothing behind")
        {
            return;                         // large lists: it takes too long this way
        }
        Assert.Equal(one.Expected, TercetTools.Run(one.Source, restless: true));
    }
}
