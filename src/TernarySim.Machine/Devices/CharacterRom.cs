using System.Globalization;
using TernarySim.Core;

namespace TernarySim.Machine;

/// <summary>
/// The character generator of the video controller: each character is sixteen rows of nine trits, - for a dark dot, 0 for half and + for full.
/// </summary>
public static partial class CharacterRom
{
    public const int Width = 9;
    public const int Height = 16;

    /// <summary>The box that stands for every character without a drawing.</summary>
    private const int Unknown = 0xfffd;

    private const string Digits = "MNPQRSTUVWXYZ0123456789ABCD";

    /// <summary>By code point, which is a tryte, from -9841 on.</summary>
    private static readonly short[][] Rows = Build();

    /// <summary>One row of a character, top row 0; the leftmost dot is in the highest trit.</summary>
    public static int Row(int character, int row)
    {
        return Rows[character + T3.TryteMax][row];
    }

    private static short[][] Build()
    {
        Dictionary<int, short[]> drawn = new Dictionary<int, short[]>();
        foreach (string line in Font.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            short[] rows = new short[Height];
            for (int i = 0; i < 3 * Height; i++)
            {
                rows[i / 3] = (short)((rows[i / 3] * 27) + Digits.IndexOf(line[5 + i]) - 13);
            }
            drawn.Add(int.Parse(line.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture), rows);
        }
        return Enumerable.Range(-T3.TryteMax, T3.TryteMod).Select((int code) => drawn.GetValueOrDefault(code, drawn[Unknown])).ToArray();
    }
}
