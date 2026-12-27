using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Win;

/// <summary>
/// Reads the picture of WIN like a person: finds words in it by the drawings of the letters (os/bin/win/art).
/// A word is there when all points of its letters have one colour and the points between them have another.
/// </summary>
internal sealed class WinScreen
{
    public const int Width = 648;
    public const int Height = 486;

    private readonly HeadlessSession _session;
    private readonly Dictionary<char, bool[][]> _plain;
    private readonly Dictionary<char, bool[][]> _bold;
    private readonly Dictionary<char, bool[][]> _cells;

    public WinScreen(HeadlessSession session, string osFolder)
    {
        string art = Path.Combine(osFolder, "bin", "win", "art");
        _session = session;
        _plain = ReadLetters(Path.Combine(art, "letters.txt"), 12, 3);
        _bold = _plain.ToDictionary(p => p.Key, p => p.Key == ' ' ? p.Value : [.. p.Value.Select(Embolden)]);
        _cells = ReadLetters(Path.Combine(art, "cells.txt"), 10, 5);
    }

    public bool IsGraphic => _session.Computer.Video.Mode == 2;

    /// <summary>The colours of all points, row by row, from -13 to 13.</summary>
    public sbyte[] Picture()
    {
        sbyte[] points = new sbyte[Width * Height];
        int start = MemorySystem.VramCentre + _session.Computer.Video.Start;
        for (int i = 0; i < points.Length; i += 3)
        {
            int three = _session.Computer.Memory.ReadTryte(start + (i / 3));
            for (int k = 0; k < 3; k++)
            {
                int low = ((three + 13) % 27 + 27) % 27 - 13;
                points[i + k] = (sbyte)low;
                three = (three - low) / 27;
            }
        }
        return points;
    }

    /// <summary>All places of a word in the letters of the windows, from top to bottom: the middle of it.</summary>
    public List<(int X, int Y)> Find(string text)
    {
        sbyte[] picture = Picture();
        return [.. Find(picture, _plain, text, 12, 2, 9), .. Find(picture, _bold, text, 12, 2, 9)];
    }

    /// <summary>The same in the letters of terminals and notes.</summary>
    public List<(int X, int Y)> FindCells(string text)
    {
        return Find(Picture(), _cells, text, 10, 1, 9);
    }

    private static List<(int X, int Y)> Find(sbyte[] picture, Dictionary<char, bool[][]> font, string text, int height, int firstRow, int lastRow)
    {
        List<(int X, int Y)> ink = [];
        List<(int X, int Y)> paper = [];
        int width = 0;
        foreach (char letter in text)
        {
            bool[][] rows = font[letter];
            for (int y = 0; y <= lastRow; y++)
            {
                for (int x = 0; x < rows[y].Length; x++)
                {
                    if (rows[y][x])
                    {
                        ink.Add((width + x, y));
                    }
                    else if (y >= firstRow)
                    {
                        paper.Add((width + x, y));
                    }
                }
            }
            width += rows[0].Length + 1;
        }
        List<(int X, int Y)> found = [];
        for (int y = 0; y + height <= Height; y++)
        {
            for (int x = 0; x + width <= Width; x++)
            {
                int at = (y * Width) + x;
                sbyte color = picture[at + (ink[0].Y * Width) + ink[0].X];
                if (ink.TrueForAll(p => picture[at + (p.Y * Width) + p.X] == color) && paper.TrueForAll(p => picture[at + (p.Y * Width) + p.X] != color))
                {
                    found.Add((x + (width / 2), y + (height / 2)));
                }
            }
        }
        return found;
    }

    private static bool[] Embolden(bool[] row)
    {
        return [.. Enumerable.Range(0, row.Length + 1).Select(x => (x < row.Length && row[x]) || (x > 0 && row[x - 1]))];
    }

    private static Dictionary<char, bool[][]> ReadLetters(string file, int height, int spaceWidth)
    {
        Dictionary<char, bool[][]> font = new() { [' '] = [.. Enumerable.Range(0, height).Select(_ => new bool[spaceWidth == 3 ? 2 : 5])] };
        string[] lines = File.ReadAllLines(file);
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].StartsWith("= ", StringComparison.Ordinal))
            {
                continue;
            }
            int bar = lines[i].LastIndexOf(" | ", StringComparison.Ordinal);
            string[] names = lines[i][2..bar].Split(' ');
            int top = int.Parse(lines[i][(bar + 3)..], System.Globalization.CultureInfo.InvariantCulture);
            List<string[]> rows = [];
            while (i + 1 < lines.Length && lines[i + 1].Length > 0)
            {
                rows.Add(lines[++i].Split(' ', StringSplitOptions.RemoveEmptyEntries));
            }
            for (int n = 0; n < names.Length; n++)
            {
                bool[][] all = [.. Enumerable.Range(0, height).Select(_ => new bool[rows[0][n].Length])];
                for (int y = 0; y < rows.Count; y++)
                {
                    all[top + y] = [.. rows[y][n].Select(mark => mark == '#')];
                }
                font[names[n][0]] = all;
            }
        }
        return font;
    }
}
