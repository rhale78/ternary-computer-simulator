using Xunit;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>Big numbers, sets, classes for any type, dates, CSV, check sums and the other helpers of Tercet.</summary>
public class TercetLibraryTests
{
    public static TheoryData<TercetCase> Library => TercetTests.Data("library");

    [Theory]
    [MemberData(nameof(Library), DisableDiscoveryEnumeration = true)]
    public void AProgramPrintsWhatItShould(TercetCase one)
    {
        Assert.Equal(one.Expected, TercetTools.Run(one.Source));
    }

    [Theory]
    [MemberData(nameof(Library), DisableDiscoveryEnumeration = true)]
    public void ACollectionAtEveryAllocationChangesNothing(TercetCase one)
    {
        Assert.Equal(one.Expected, TercetTools.Run(one.Source, restless: true));
    }
}
