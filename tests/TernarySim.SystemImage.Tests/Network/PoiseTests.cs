using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Shell;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>C:\SAMPLES\POISE.C: a game for two computers, one player against the machine, or two at one keyboard.</summary>
public sealed class PoiseTests
{
    private const int Escape = 27;

    /// <summary>The sample, translated here, because the ones on the disk have no names of variables with them.</summary>
    private static readonly Lazy<AssemblyOutput> Game = new(() => ProgramBuilder.Build(
        [new SourceText("poise.c", File.ReadAllText(Path.Combine(LibraryHost.OsFolder, "samples", "POISE.C")))], Path.Combine(LibraryHost.OsFolder, "lib")));

    private static ShellSystem Boot()
    {
        Assert.True(Game.Value.Success, string.Join('\n', Game.Value.Diagnostics));
        return ShellSystem.BootWithProgram(@"C:\T\POISE.EXE", Game.Value);
    }

    /// <summary>One computer with the game in front, and what the test may know of it: the variables of the program.</summary>
    private sealed class Player
    {
        private int _base;

        public Player(ShellSystem system)
        {
            System = system;
            system.Session.Computer.System.ProgramEvent += (ProgramNotice notice) =>
            {
                if (notice.Kind == ProgramEventKind.Loaded && notice.Path.Contains("POISE", StringComparison.OrdinalIgnoreCase))
                {
                    _base = notice.LoadBase;
                }
            };
        }

        public ShellSystem System { get; }

        public int Read(string name, int index = 0)
        {
            int at = Game.Value.Symbols.Find(name)!.Value;
            return System.Session.Computer.Memory.ReadWord(_base + at + (2 * index));
        }

        public int[] Places => [.. Enumerable.Range(0, 4).Select((int i) => Read("places", i))];

        /// <summary>Chooses a weight with its number and a place with an arrow.</summary>
        public void Move((int Weight, int Place) move)
        {
            System.Session.Press('1' + move.Weight, (char)('1' + move.Weight));
            System.Session.Press(move.Place < 0 ? 37 : move.Place > 0 ? 39 : 40);
        }
    }

    private static int Value(IReadOnlyList<int> places)
    {
        return places[0] + (3 * places[1]) + (9 * places[2]) + (27 * places[3]);
    }

    /// <summary>The next step of the shortest way to the balance that visits no position twice.</summary>
    private static (int Weight, int Place) Next(int[] places, int stone, HashSet<int> seen)
    {
        Queue<(int[] At, (int, int)? First)> open = new([(places, null)]);
        HashSet<int> known = [.. seen];
        while (open.TryDequeue(out (int[] At, (int, int)? First) now))
        {
            if (Value(now.At) == stone)
            {
                return now.First!.Value;
            }
            for (int weight = 0; weight < 4; weight++)
            {
                for (int place = -1; place <= 1; place++)
                {
                    int[] then = [.. now.At];
                    then[weight] = place;
                    if (known.Add(Value(then)))
                    {
                        open.Enqueue((then, now.First ?? (weight, place)));
                    }
                }
            }
        }
        throw new InvalidOperationException("There is no way.");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void TwoComputersPlayToTheEnd(int lostEvery)
    {
        NetworkGroup group = new(Boot(), Boot());
        int frames = 0;
        group.Disturb = (short[] frame) => lostEvery > 0 && ++frames % lostEvery == 0 ? null : frame;
        Player host = new(group.Stations[0]);
        Player guest = new(group.Stations[1]);
        host.System.Session.Type("\\t\\poise /w\n");
        group.Expect(1, "POISE 1");
        guest.System.Session.Type("\\t\\poise 1\n");
        group.RunUntil(() => host.System.Session.Computer.Video.Mode != 0 && guest.System.Session.Computer.Video.Mode != 0 && guest.Read("stone") > 0);
        int stone = guest.Read("stone");
        Assert.Equal(stone, host.Read("stone"));
        HashSet<int> seen = [0];
        int moves = 0;
        while (Value(host.Places) != stone)
        {
            Assert.Equal(host.Places, guest.Places);
            Player turn = moves % 2 == 0 ? guest : host;            // who comes begins
            group.RunUntil(() => turn.Read("moves") == moves && turn.Read("mine") == 1);
            turn.Move(Next(host.Places, stone, seen));
            moves++;
            group.RunUntil(() => host.Read("moves") == moves && guest.Read("moves") == moves);
            seen.Add(Value(host.Places));
        }
        foreach (Player player in new[] { host, guest })
        {
            group.RunUntil(() => player.Read("over") == 1);
            player.System.Session.Press(Escape, (char)27);
        }
        bool isGuest = moves % 2 == 1;
        group.Expect(1, isGuest ? "The other one has balanced it" : "You have balanced it");
        group.Expect(2, isGuest ? "You have balanced it" : "The other one has balanced it");
        group.Expect(1, $"The stone weighs {stone}.");
    }

    [Fact]
    public void AgainstTheMachine_ForbiddenMovesAreRefusedAndItAnswers()
    {
        ShellSystem system = Boot();
        Player player = new(system);
        system.Session.Type("\\t\\poise\n");
        Assert.True(system.Session.RunUntil(_ => system.Session.Computer.Video.Mode != 0 && player.Read("mine") == 1, 100_000_000), system.Screen);
        player.Move((0, 0));                                        // it lies there already
        system.Session.RunFor(5_000_000);
        Assert.Equal(0, player.Read("moves"));
        player.Move((0, 1));
        Assert.True(system.Session.RunUntil(_ => player.Read("moves") == 2, 100_000_000));
        int stone = player.Read("stone");
        Assert.InRange(stone, 1, 40);
        Assert.NotEqual(1, Value(player.Places));
        system.Session.Press(Escape, (char)27);
        system.Expect("Nobody has balanced it");
        system.Expect($"The stone weighs {stone}.");
    }

    [Fact]
    public void WhenTheOtherOneIsGone_TheGameSaysSo()
    {
        NetworkGroup group = new(Boot(), Boot());
        Player host = new(group.Stations[0]);
        host.System.Session.Type("\\t\\poise /w\n");
        group.Expect(1, "POISE 1");
        group.Stations[1].Session.Type("\\t\\poise 1\n");
        group.RunUntil(() => host.System.Session.Computer.Video.Mode != 0);
        group.Disturb = (short[] _) => null;
        group.Expect(1, "The other computer does not answer any more", 800_000_000);
        // Nobody waits there, and nobody is called so.
        Assert.Contains("Nobody here is called berta", group.Run(1, "\\t\\poise berta"));
    }
}
