using System.Text.RegularExpressions;
using TernarySim.Machine;

namespace TernarySim.SystemImage.Tests.Basic;

/// <summary>The small games among the BASIC samples, played with keys as a person would.</summary>
public sealed class GameTests
{
    private const int Left = 37;
    private const int Up = 38;
    private const int Right = 39;
    private const int Down = 40;
    private const int Escape = 27;

    private static BasicSystem Start(string name, string first, string typed = "")
    {
        string source = File.ReadAllText(Path.Combine(BasicSystem.SampleFolder, name + ".BAS"));
        BasicSystem system = BasicSystem.Boot((@"C:\T\S.BAS", source));
        system.Session.Type("CLS\nBASIC S.BAS\n" + typed);
        return system.Expect(first, 200_000_000);
    }

    /// <summary>The nine numbers of TILES, 0 for the gap.</summary>
    private static int[] Tiles(BasicSystem system)
    {
        string[] lines = system.Screen.Split('\n');
        return [.. Enumerable.Range(0, 9).Select((int i) =>
        {
            string line = lines[4 + (4 * (i / 3))].PadRight(80);
            return int.Parse(line.Substring(5 + (8 * (i % 3)), 7).Trim());
        })];
    }

    /// <summary>Solves the puzzle by looking ahead, and so shows that shuffled tiles can always be ordered.</summary>
    [Fact]
    public void Tiles_can_be_solved()
    {
        BasicSystem system = Start("TILES", "Moves 0");
        system.Session.RunFor(2_000_000);
        int[] tiles = Tiles(system);
        Assert.Equal(Enumerable.Range(0, 9), tiles.Order());
        foreach (int key in Solve(string.Concat(tiles)))
        {
            system.Press(key);
        }
        system.Expect("In order, after").Expect("C:\\T>");
    }

    private static List<int> Solve(string start)
    {
        Dictionary<string, (string Before, int Key)> seen = new() { [start] = ("", 0) };
        Queue<string> open = new([start]);
        while (open.TryDequeue(out string? now) && now != "123456780")
        {
            int gap = now.IndexOf('0', StringComparison.Ordinal);
            foreach ((int key, int from) in new[] { (Left, gap % 3 < 2 ? gap + 1 : gap), (Up, gap < 6 ? gap + 3 : gap), (Right, gap % 3 > 0 ? gap - 1 : gap), (Down, gap > 2 ? gap - 3 : gap) })
            {
                char[] next = now.ToCharArray();
                (next[gap], next[from]) = (next[from], next[gap]);
                if (seen.TryAdd(new string(next), (now, key)))
                {
                    open.Enqueue(new string(next));
                }
            }
        }
        List<int> keys = [];
        for (string at = "123456780"; at != start; at = seen[at].Before)
        {
            keys.Insert(0, seen[at].Key);
        }
        return keys;
    }

    /// <summary>The caravan is steered to three travellers. The third one brings a rock.</summary>
    [Fact]
    public void A_caravan_grows_and_ends_at_the_border()
    {
        BasicSystem system = Start("CARAVAN", "Travellers 0");
        (int X, int Y) before = (0, 0);
        for (int turn = 0; turn < 1500 && !system.Screen.Contains("Travellers 3", StringComparison.Ordinal); turn++)
        {
            string[] lines = [.. system.Screen.Split('\n').Select((string l) => l.PadRight(80))];
            (int X, int Y) Place(char c)
            {
                int y = Array.FindIndex(lines, 0, 22, (string l) => l.Contains(c, StringComparison.Ordinal));
                return (y < 0 ? -1 : lines[y].IndexOf(c, StringComparison.Ordinal), y);
            }
            (int X, int Y) head = Place('@');
            (int X, int Y) goal = Place('&');
            if (head.Y >= 0 && goal.Y >= 0 && head != before)        // one key for each step
            {
                // Nobody can turn round on the spot: first a step to the side, away from the border.
                (int dx, int dy) = (Math.Sign(goal.X - head.X), Math.Sign(goal.Y - head.Y));
                (int wasX, int wasY) = (Math.Sign(head.X - before.X), Math.Sign(head.Y - before.Y));
                int across = head.Y > 10 ? Up : Down;
                int along = head.X > 30 ? Left : Right;
                int key = dx != 0 ? wasX == -dx ? across : dx < 0 ? Left : Right : wasY == -dy ? along : dy < 0 ? Up : Down;
                system.Session.Press(key);
                before = head;
            }
            system.Session.RunFor(200_000);
        }
        Assert.True(system.Screen.Contains("Travellers 3", StringComparison.Ordinal), system.Screen);
        Assert.Contains("#", system.Screen);
        system.Expect("The caravan has ended with", 200_000_000).Expect("C:\\T>");
    }

    /// <summary>Digs up all of the first garden except the moles, which the test finds in the numbers as far as they tell it.</summary>
    [Fact]
    public void The_first_place_is_safe_and_the_garden_can_be_left()
    {
        foreach (string garden in new[] { "1", "2" })
        {
            BasicSystem system = Start("MOLES", "Arrow keys", garden + "\n");
            system.Press(32, ' ');
            system.Session.RunFor(20_000_000);
            Match left = Regex.Match(system.Screen, @"(\d+) places to dig");
            Assert.True(left.Success, system.Screen);
            Assert.InRange(int.Parse(left.Groups[1].Value), 0, 93);
            // Only a place that is not dug yet can have a flag. How much the first dig has opened is chance.
            for (int i = 0; i < 200 && !system.Screen.Contains("  <", StringComparison.Ordinal); i++)
            {
                system.Press(i % 12 == 11 ? Up : i / 12 % 2 == 0 ? Left : Right);
                if (i == 100)
                {
                    Enumerable.Range(0, 8).ToList().ForEach((int _) => system.Press(Down));
                }
            }
            system.Press('F', 'f');
            Assert.Matches(@"M<", system.Screen);
            system.Press('F', 'f');
            Assert.Matches(@"H<", system.Screen);
            system.Press('F', 'f');
            system.Press(Escape, '\u001b');
            system.Expect("The moles stay where they are.").Expect("C:\\T>");
            Assert.Equal(garden == "1" ? 0 : 7, Regex.Count(system.Screen, " H"));
        }
    }
}
