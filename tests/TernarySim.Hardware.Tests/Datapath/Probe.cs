using TernarySim.Circuits;
using TernarySim.Core;

namespace TernarySim.Hardware.Tests.Datapath;

/// <summary>Shared helpers: test words and a simulator around one module.</summary>
internal static class Probe
{
    public static readonly int[] EdgeWords =
    [
        0, 1, -1, 2, -2, 3, -3, 13, -13, 27, T3.TryteMax, -T3.TryteMax, T3.TryteMax + 1,
        T3.WordMax, -T3.WordMax, T3.WordMax - 1, 1 - T3.WordMax, T3.WordMod / 3, -(T3.WordMod / 3),
        Alternating(1), Alternating(-1),
    ];

    public static CircuitSimulator Simulate(ModuleDef module)
    {
        return new CircuitSimulator(Design.Elaborate(module));
    }

    public static int RandomWord(Random random)
    {
        // Small numbers matter as much as large ones, so pick a random length first.
        int max = (T3.Pow3(random.Next(1, T3.WordTrits + 1)) - 1) / 2;
        return random.Next(-max, max + 1);
    }

    private static int Alternating(int first)
    {
        int value = 0;
        int trit = first;
        for (int i = 0; i < T3.WordTrits; i++)
        {
            value += trit * T3.Pow3(i);
            trit = -trit;
        }
        return value;
    }
}
