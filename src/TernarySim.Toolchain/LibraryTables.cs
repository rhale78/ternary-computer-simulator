using System.Text;

namespace TernarySim.Toolchain;

/// <summary>
/// Tables for the shared library NUMBERS. A complete program works them out when it needs them (__bits_ready in os/lib/binnum.c, __sha_tables in binsum.c):
/// that is shorter than 15,000 trytes in its file. In a shared library they would be variables then, and every program would have its own. So there they are
/// constants, and a line <c>tables</c> in the plan puts them in. A test compares them with what those two functions write.
/// </summary>
public static class LibraryTables
{
    /// <summary>As __SHA_SUMS in os/lib/internal.h.</summary>
    private const int Sums = 1800;

    private const int PerLine = 24;

    public static string Source()
    {
        StringBuilder text = new("; made by LibraryTables.cs\n        .text\n");
        foreach ((string name, int[] values) in Tables())
        {
            text.Append("        .func ").Append(name).Append('\n').Append(name).Append(":\n");
            foreach (int[] line in values.Chunk(PerLine))
            {
                text.Append("        .tryte ").AppendJoin(", ", line).Append('\n');
            }
            text.Append("        .endfunc\n");
        }
        return text.ToString();
    }

    public static IReadOnlyList<(string Name, int[] Values)> Tables()
    {
        // A byte with one bit in each trit, and back.
        int[] coded = new int[256];
        int[] plain = new int[3281];
        for (int i = 1; i < coded.Length; i++)
        {
            coded[i] = (coded[i / 2] * 3) + (i % 2);
            plain[coded[i]] = i;
        }
        // The value of 8 trits that are the sum of two bits; the first digit counts 1, as the lowest bit does.
        int[] sums = new int[6561];
        int size = 1;
        for (int bit = 1; bit < 256; bit *= 2)
        {
            for (int i = 0; i < size; i++)
            {
                sums[size + i] = sums[i] + bit;
                sums[(2 * size) + i] = sums[i] + (2 * bit);
            }
            size *= 3;
        }
        int[] numbers = [.. Enumerable.Range(0, Sums)];
        return
        [
            ("__coded", coded), ("__plain", plain), ("__sha_sums", sums),
            ("__sha_code", [.. numbers.Select(i => coded[i % 256])]), ("__sha_low", [.. numbers.Select(i => i % 256)]), ("__sha_carry", [.. numbers.Select(i => i / 256)]),
        ];
    }
}
