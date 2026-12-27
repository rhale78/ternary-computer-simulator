using TernarySim.Toolchain.Formats;
using Claim = TernarySim.Toolchain.Tests.C.VariableProbe.Claim;

namespace TernarySim.Toolchain.Tests.C;

/// <summary>
/// Runs a program next to its plain build, where every variable is in memory, and stops both after each statement. Whatever the program
/// says about a variable must be what the plain one has there.
/// </summary>
internal static class VariableComparison
{
    /// <param name="text">The source, with <see cref="VariableProbe.WithCounter"/>.</param>
    /// <param name="quick">The program to check.</param>
    /// <param name="name">For messages.</param>
    /// <param name="most">So many statements are enough.</param>
    /// <returns>How many values the second program knows, of those the plain one has.</returns>
    public static (int Known, int Asked) Compare(string text, VariableProbe quick, string name, int most = int.MaxValue)
    {
        VariableProbe plain = VariableProbe.Compile(text, false);
        int known = 0;
        int asked = 0;
        bool goesOn = true;
        while (goesOn)
        {
            HashSet<Claim> between = [];
            goesOn = NextTick(plain, claims => between.UnionWith(claims), out List<Claim> truth);
            string? wrong = null;
            Dictionary<(string, int, int), HashSet<string?>> values = between.GroupBy(claim => (claim.Function, claim.Depth, claim.Index))
                .ToDictionary(group => group.Key, group => group.Select(claim => claim.Value).ToHashSet());
            bool alsoGoesOn = NextTick(quick, claims =>
            {
                foreach (Claim claim in claims)
                {
                    if (claim.IsKnown && wrong is null && values.TryGetValue((claim.Function, claim.Depth, claim.Index), out HashSet<string?>? possible)
                        && !possible.Contains(claim.Value))
                    {
                        wrong = $"at {quick.Where}: {claim}, but the plain program only had {string.Join(' ', possible)}";
                    }
                }
            }, out List<Claim> claimed);
            Assert.True(goesOn == alsoGoesOn, $"{name}: the two programs do not run alike");
            Assert.True(wrong is null, $"{name}, after {plain.Ticks} statements, {wrong}\n{text}\n{quick.Assembly}");
            if (!goesOn)
            {
                break;
            }
            if (plain.Ticks > most)
            {
                return (known, asked);
            }
            Assert.Equal(truth.Select(claim => (claim.Function, claim.Name)), claimed.Select(claim => (claim.Function, claim.Name)));
            for (int i = 0; i < truth.Count; i++)
            {
                Claim right = truth[i];
                Claim said = claimed[i];
                bool isWrong = said.IsKnown ? said.Value != right.Value : said.Kind == StorageKind.Unset && right.Kind == StorageKind.Constant;
                Assert.False(isWrong, $"{name}, after {plain.Ticks} statements: {said}, but it is {right}\n{text}\n{quick.Assembly}");
                if (right.IsKnown && right.IsVisible)
                {
                    asked++;
                    known += said.IsKnown ? 1 : 0;
                }
            }
        }
        Assert.Equal(plain.Output, quick.Output);
        return (known, asked);
    }

    /// <summary>Runs until the counter changes.</summary>
    /// <param name="probe">The program.</param>
    /// <param name="look">Gets what is said about the running function in front of every instruction.</param>
    /// <param name="claims">What is said about all functions when the statement is over.</param>
    private static bool NextTick(VariableProbe probe, Action<List<Claim>> look, out List<Claim> claims)
    {
        int ticks = probe.Ticks;
        while (true)
        {
            int before = probe.Pc;
            look(probe.Claims(onlyTop: true));
            if (!probe.Step())
            {
                claims = [];
                return false;
            }
            if (probe.Ticks != ticks)
            {
                claims = probe.Claims(before);
                return true;
            }
        }
    }
}
