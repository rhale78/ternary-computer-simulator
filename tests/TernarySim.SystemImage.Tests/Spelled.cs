using TernarySim.Storage;

namespace TernarySim.SystemImage.Tests;

/// <summary>
/// Files that a program in the machine has written to drive H. It may write their names in small letters; Linux then finds them under no other
/// spelling, and a test that asks for P.EXE has to look for p.exe, too.
/// </summary>
internal static class Spelled
{
    /// <param name="names">The way from the folder, in any spelling. What does not exist stays as it is.</param>
    public static string Below(string folder, params string[] names)
    {
        return names.Aggregate(folder, (string place, string name) => Path.Combine(place, HostFolder.SpellingOf(place, name)));
    }
}
