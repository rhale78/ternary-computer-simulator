using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Tests.Datapath;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>The page guard alone: nine sets of three, and one trit that says into which group the next entry goes.</summary>
public sealed class PageGuardTests
{
    /// <summary>The set of a page is its number without the upper ten trits. These four share one.</summary>
    private const int Page = 40;
    private static readonly int[] Rivals = [Page, Page + 9, Page - 27, Page + (9 * 1000)];

    private static readonly Lazy<ModuleDef> Module = new(() => (ModuleDef)Design.Elaborate(T18.Build(new CpuOptions())).Find("core/guard").Cell);

    private static CircuitSimulator Guard()
    {
        CircuitSimulator sim = Probe.Simulate(Module.Value);
        sim.Set("CHECK", 1);
        sim.Set("WRITE", -1);
        sim.Set("RST", 1);
        sim.Step();
        sim.Set("RST", -1);
        return sim;
    }

    private static void Enter(CircuitSimulator sim, int page, int right)
    {
        sim.Set("WRITE", 1);
        sim.Set("NEW_PAGE", page);
        sim.Set("NEW_RIGHT", right);
        sim.Step();
        sim.Set("WRITE", -1);
    }

    /// <summary>-1 when nobody holds the page, 0 when it may be read, 1 when it may be written as well.</summary>
    private static int RightOf(CircuitSimulator sim, int page)
    {
        sim.Set("PAGE", page);
        sim.Set("ACCESS", -1);
        sim.Settle();
        (int known, int writeRefused) = (sim.Get("KNOWN"), sim.Get("REFUSED"));
        sim.Set("ACCESS", 1);
        sim.Settle();
        Assert.Equal(known, sim.Get("KNOWN"));
        Assert.Equal(-known, sim.Get("REFUSED"));
        Assert.True(known > 0 || writeRefused > 0);
        return known < 0 ? -1 : writeRefused > 0 ? 0 : 1;
    }

    [Fact]
    public void Three_pages_of_a_set_stay_known_and_the_fourth_replaces_the_oldest()
    {
        CircuitSimulator sim = Guard();
        for (int i = 0; i < 3; i++)
        {
            Enter(sim, Rivals[i], 1);
            Assert.Equal(Rivals.Select((int _, int k) => k <= i ? 1 : -1), Rivals.Select((int page) => RightOf(sim, page)));
        }
        Enter(sim, Rivals[3], 0);
        Assert.Equal([-1, 1, 1, 0], Rivals.Select((int page) => RightOf(sim, page)));
        Enter(sim, Rivals[0], 0);
        Assert.Equal([0, -1, 1, 0], Rivals.Select((int page) => RightOf(sim, page)));
    }

    [Fact]
    public void Entries_go_round_the_groups_whatever_set_they_belong_to()
    {
        CircuitSimulator sim = Guard();
        Assert.Equal(-1, sim.ReadRegister("next"));
        foreach ((string group, int page, int next) in new[] { ("minus", 5, 0), ("zero", -3, 1), ("plus", 1, -1), ("minus", 2, 0) })
        {
            Enter(sim, page, 1);
            int set = page - (9 * (int)Math.Round(page / 9.0)) + 4;
            Assert.Equal(1 + (3 * (int)Math.Round(page / 9.0)), sim.ReadRegister($"group_{group}/entry{set}"));
            Assert.Equal(next, sim.ReadRegister("next"));
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void When_a_page_is_there_twice_the_wider_right_counts(int first, int second)
    {
        CircuitSimulator sim = Guard();
        Enter(sim, Page, first);
        Assert.Equal(first, RightOf(sim, Page));
        Enter(sim, Page, second);
        Assert.Equal(1, RightOf(sim, Page));
    }

    [Fact]
    public void A_right_of_minus_empties_everything_and_leaves_the_turn_where_it_is()
    {
        CircuitSimulator sim = Guard();
        for (int page = -20; page < 20; page++)
        {
            Enter(sim, page, 1);
        }
        int next = sim.ReadRegister("next");
        Assert.Equal(0, next);
        Enter(sim, 7, -1);
        Assert.Equal(next, sim.ReadRegister("next"));
        Assert.All(Enumerable.Range(-20, 40), (int page) => Assert.Equal(-1, RightOf(sim, page)));
    }

    [Fact]
    public void Nothing_is_refused_when_nobody_asks()
    {
        CircuitSimulator sim = Guard();
        sim.Set("CHECK", -1);
        sim.Set("PAGE", Page);
        sim.Set("ACCESS", -1);
        sim.Settle();
        Assert.Equal((-1, -1), (sim.Get("KNOWN"), sim.Get("REFUSED")));
    }

    [Fact]
    public void Random_entries_and_questions_match_a_list_of_27_pages()
    {
        CircuitSimulator sim = Guard();
        Random random = new Random(27);
        (int Page, int Right)?[] entries = new (int, int)?[27];
        int turn = 0;
        int[] seen = new int[3];
        for (int round = 0; round < 4000; round++)
        {
            // Few sets and few tags, so that pages meet, and now and then one from far away.
            int page = random.Next(8) == 0 ? random.Next(-265720, 265721) : random.Next(-1, 2) + (9 * random.Next(-3, 4));
            if (random.Next(3) == 0)
            {
                int right = random.Next(40) == 0 ? -1 : random.Next(2);
                Enter(sim, page, right);
                if (right < 0)
                {
                    Array.Clear(entries);
                }
                else
                {
                    entries[(9 * turn) + page - (9 * (int)Math.Round(page / 9.0)) + 4] = (page, right);
                    turn = (turn + 1) % 3;
                }
                Assert.Equal(turn - 1, sim.ReadRegister("next"));
            }
            int expected = entries.Where(((int Page, int Right)? e) => e?.Page == page).Select(((int Page, int Right)? e) => e!.Value.Right).DefaultIfEmpty(-1).Max();
            Assert.Equal(expected, RightOf(sim, page));
            seen[expected + 1]++;
        }
        Assert.All(seen, (int count) => Assert.True(count > 300, string.Join(' ', seen)));
    }
}
