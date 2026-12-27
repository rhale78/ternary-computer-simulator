namespace TernarySim.Toolchain.Asm;

/// <summary>Finds the word somebody probably meant.</summary>
internal static class Suggestions
{
    /// <summary>The closest candidate, or null when nothing is close. Case differences count as nothing.</summary>
    public static string? Nearest(string word, IEnumerable<string> candidates)
    {
        int best = word.Length <= 2 ? 1 : word.Length <= 4 ? 2 : 3;
        string? result = null;
        foreach (string candidate in candidates)
        {
            if (Math.Abs(candidate.Length - word.Length) >= best)
            {
                continue;
            }
            int distance = Distance(word, candidate);
            if (distance < best)
            {
                best = distance;
                result = candidate;
            }
        }
        return result;
    }

    /// <summary>Edit distance where swapping two neighbours counts as one mistake.</summary>
    private static int Distance(string a, string b)
    {
        int[,] table = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++)
        {
            table[i, 0] = i;
        }
        for (int j = 0; j <= b.Length; j++)
        {
            table[0, j] = j;
        }
        for (int i = 1; i <= a.Length; i++)
        {
            for (int j = 1; j <= b.Length; j++)
            {
                int change = Same(a[i - 1], b[j - 1]) ? 0 : 1;
                int distance = Math.Min(Math.Min(table[i - 1, j] + 1, table[i, j - 1] + 1), table[i - 1, j - 1] + change);
                if (i > 1 && j > 1 && Same(a[i - 1], b[j - 2]) && Same(a[i - 2], b[j - 1]))
                {
                    distance = Math.Min(distance, table[i - 2, j - 2] + 1);
                }
                table[i, j] = distance;
            }
        }
        return table[a.Length, b.Length];
    }

    private static bool Same(char a, char b)
    {
        return char.ToLowerInvariant(a) == char.ToLowerInvariant(b);
    }
}
