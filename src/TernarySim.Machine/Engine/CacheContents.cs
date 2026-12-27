namespace TernarySim.Machine;

/// <summary>What the caches and the branch predictor remember. A snapshot leaves it out.</summary>
/// <param name="Instructions">Addresses of the trytes in the instruction cache.</param>
/// <param name="Data">Addresses of the trytes in the data cache.</param>
/// <param name="Branches">The branch history, index = low three trits of PC + 13.</param>
public sealed record CacheContents(int[] Instructions, int[] Data, sbyte[] Branches);
