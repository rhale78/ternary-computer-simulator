using System.Text.RegularExpressions;
using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>DRIFT and WEAVE. Both show all they know on the screen, so the tests play from what they see there.</summary>
public sealed class ToyTests
{
    private const int Esc = 27, Enter = 13, Left = 37, Up = 38, Right = 39, Down = 40;

    private sealed record River(int[][] Currents, bool[][] Rocks, int[] Lights, int Start, int Harbour, int Turned, int Needed)
    {
        public int Width => Currents[0].Length;
    }

    private static River Look(ShellSystem system)
    {
        string[] lines = system.Screen.Split('\n');
        Match title = Regex.Match(lines[0], @"turned (\d+), needed (\d+)");
        Assert.True(title.Success, system.Screen);
        string[] rows = [.. lines.Skip(3).TakeWhile(l => l.Contains('│'))];
        int left = rows[0].IndexOf('│') + 1;
        int width = (rows[0].LastIndexOf('│') - left) / 3;
        string Cell(string row, int c) => row.Substring(left + (3 * c), 3);
        int[][] currents = [.. rows.Select(r => Enumerable.Range(0, width).Select(c => "<v>".IndexOf(Cell(r, c)[1]) - 1).ToArray())];
        bool[][] rocks = [.. rows.Select(r => Enumerable.Range(0, width).Select(c => Cell(r, c) == "###").ToArray())];
        int[] lights = [.. rows.Select(r => Enumerable.Range(0, width).ToList().FindIndex(c => Cell(r, c)[0] == '*'))];
        return new River(currents, rocks, lights, (lines[2].IndexOf('B') - left) / 3, (lines[3 + rows.Length].IndexOf('H') - left) / 3,
            int.Parse(title.Groups[1].Value), int.Parse(title.Groups[2].Value));
    }

    private static int Turn(int current, int by) => ((current + by + 4) % 3) - 1;

    /// <summary>The turn for every row on a way with the fewest turned rows, or null.</summary>
    private static int[]? Solve(River river)
    {
        Dictionary<int, int[]> ways = new() { [river.Start] = [] };
        for (int r = 0; r < river.Currents.Length; r++)
        {
            Dictionary<int, int[]> next = [];
            foreach ((int c, int[] way) in ways)
            {
                if (river.Rocks[r][c] || (river.Lights[r] >= 0 && river.Lights[r] != c))
                {
                    continue;
                }
                for (int by = -1; by <= 1; by++)
                {
                    int to = c + Turn(river.Currents[r][c], by);
                    int[] longer = [.. way, by];
                    if (to >= 0 && to < river.Width && (!next.TryGetValue(to, out int[]? other) || longer.Count(x => x != 0) < other.Count(x => x != 0)))
                    {
                        next[to] = longer;
                    }
                }
            }
            ways = next;
        }
        return ways.GetValueOrDefault(river.Harbour);
    }

    private static void Press(ShellSystem system, params int[] keys)
    {
        foreach (int key in keys)
        {
            system.Session.Press(key);
        }
        system.Session.RunFor(4_000_000 * (keys.Length + 1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(9)]
    [InlineData(40)]
    public void Every_river_has_a_way_and_the_number_is_right(int level)
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type($"drift {level}\n");
        system.Expect("Esc Leave");
        for (int i = 0; i < 3; i++)
        {
            Assert.Contains($"level {level + i} ", system.Screen);
            River river = Look(system);
            int[]? way = Solve(river);
            Assert.True(way != null, system.Screen);
            Assert.Equal(way.Count(t => t != 0), river.Needed);
            Assert.True(river.Needed >= 2, system.Screen);
            Assert.Equal(0, river.Turned);
            // Without a turn the boat does not arrive.
            Press(system, Enter);
            system.Session.RunFor(40_000_000);
            Assert.DoesNotContain("in the harbour", system.Screen);
            foreach (int turn in way)
            {
                Press(system, turn == 0 ? [Down] : [turn > 0 ? Right : Left, Down]);
            }
            Assert.Equal(river.Needed, Look(system).Turned);
            system.Session.Press(Enter);
            system.Expect("in the harbour");
            Press(system, Enter);
        }
        Press(system, Esc);
        system.Expect(@"C:\>");
    }

    [Fact]
    public void Turning_a_row_goes_in_a_circle()
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type("drift\n");
        system.Expect("Esc Leave");
        River before = Look(system);
        Press(system, Right);
        River after = Look(system);
        Assert.Equal(before.Currents[0].Zip(before.Rocks[0], (t, rock) => rock ? -2 : Turn(t, 1)), after.Currents[0]);
        Assert.Equal(before.Currents[1], after.Currents[1]);
        Press(system, Right);
        Assert.Equal(1, Look(system).Turned);
        Press(system, Right);
        Assert.Equal(before.Currents[0], Look(system).Currents[0]);
        Assert.Equal(0, Look(system).Turned);
        Press(system, Down, Left, Down, Right);
        Assert.Equal(2, Look(system).Turned);
        system.Session.Type("u");
        Press(system, Up);
        Assert.Equal(before.Currents[1], Look(system).Currents[1]);
        Press(system, Esc);
        system.Expect(@"C:\>");
        Assert.Contains("HELP DRIFT", system.Run("drift 0"));
        Assert.Contains("HELP DRIFT", system.Run("drift x"));
        Assert.Contains("needs a screen", system.Run("drift | more"));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(-299)]
    [InlineData(1093)]
    public void Every_line_follows_from_the_one_above(int rule)
    {
        ShellSystem system = ShellSystem.Boot();
        system.Session.Type($"weave {rule}\n");
        system.Expect("Esc Leave");
        system.Session.RunFor(60_000_000);
        system.Session.Type("p");
        system.Session.RunFor(10_000_000);
        string[] lines = [.. system.Screen.Split('\n').Take(23).Select(l => l.PadRight(80))];
        Assert.True(lines.Count(l => l.Trim().Length > 0) > 10, system.Screen);
        for (int y = 1; y < lines.Length; y++)
        {
            int[] old = [.. lines[y - 1].Select(c => "░ █".IndexOf(c) - 1)];
            string right = string.Concat(Enumerable.Range(0, 80).Select(x => "░ █"[T3.GetTrit(rule, old[(x + 79) % 80] + old[x] + old[(x + 1) % 80] + 3) + 1]));
            Assert.Equal(right, lines[y]);
        }
        Assert.Contains($"rule {rule} ", system.Screen);
        system.Session.Type("-");
        system.Session.RunFor(10_000_000);
        Assert.Contains($"rule {-rule} ", system.Screen);
        Press(system, Esc);
        system.Expect(@"C:\>");
        Assert.Contains("HELP WEAVE", system.Run("weave 1094"));
        Assert.Contains("needs a screen", system.Run("weave | more"));
    }
}
