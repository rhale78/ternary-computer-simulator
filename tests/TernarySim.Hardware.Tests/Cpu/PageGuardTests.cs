using TernarySim.Circuits;
using TernarySim.Hardware.Cpu;
using TernarySim.Hardware.Tests.Datapath;

namespace TernarySim.Hardware.Tests.Cpu;

/// <summary>The page guard alone: nine sets of three, or 27 in the large one, and one trit that says into which group the next entry goes.</summary>
public sealed class PageGuardTests
{
    /// <summary>The set of a page is its number without the upper ten trits. These four share one.</summary>
    private const int Page = 40;
    private static readonly int[] Rivals = [Page, Page + 9, Page - 27, Page + (9 * 1000)];
    private static readonly int[] LargeRivals = [Page, Page + 27, Page - 81, Page + (27 * 1000)];

    private static readonly Lazy<Design>[] Designs = [new(() => Alone(false)), new(() => Alone(true))];

    private static Design Alone(bool large)
    {
        return Design.Elaborate((ModuleDef)Design.Elaborate(T18.Build(new CpuOptions(LargeGuard: large))).Find("core/guard").Cell);
    }

    private static CircuitSimulator Guard(bool large)
    {
        CircuitSimulator sim = new CircuitSimulator(Designs[large ? 1 : 0].Value, (InstanceNode node) => T18.CreateMacro(node)!);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Three_pages_of_a_set_stay_known_and_the_fourth_replaces_the_oldest(bool large)
    {
        CircuitSimulator sim = Guard(large);
        int[] rivals = large ? LargeRivals : Rivals;
        for (int i = 0; i < 3; i++)
        {
            Enter(sim, rivals[i], 1);
            Assert.Equal(rivals.Select((int _, int k) => k <= i ? 1 : -1), rivals.Select((int page) => RightOf(sim, page)));
        }
        Enter(sim, rivals[3], 0);
        Assert.Equal([-1, 1, 1, 0], rivals.Select((int page) => RightOf(sim, page)));
        Enter(sim, rivals[0], 0);
        Assert.Equal([0, -1, 1, 0], rivals.Select((int page) => RightOf(sim, page)));
    }

    [Fact]
    public void Entries_go_round_the_groups_whatever_set_they_belong_to()
    {
        CircuitSimulator sim = Guard(false);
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
    [InlineData(0, 1, false)]
    [InlineData(1, 0, false)]
    [InlineData(0, 1, true)]
    [InlineData(1, 0, true)]
    public void When_a_page_is_there_twice_the_wider_right_counts(int first, int second, bool large)
    {
        CircuitSimulator sim = Guard(large);
        Enter(sim, Page, first);
        Assert.Equal(first, RightOf(sim, Page));
        Enter(sim, Page, second);
        Assert.Equal(1, RightOf(sim, Page));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_right_of_minus_empties_everything_and_leaves_the_turn_where_it_is(bool large)
    {
        CircuitSimulator sim = Guard(large);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nothing_is_refused_when_nobody_asks(bool large)
    {
        CircuitSimulator sim = Guard(large);
        sim.Set("CHECK", -1);
        sim.Set("PAGE", Page);
        sim.Set("ACCESS", -1);
        sim.Settle();
        Assert.Equal((-1, -1), (sim.Get("KNOWN"), sim.Get("REFUSED")));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Random_entries_and_questions_match_a_list_of_the_pages(bool large)
    {
        CircuitSimulator sim = Guard(large);
        Random random = new Random(27);
        int sets = large ? 27 : 9;
        (int Page, int Right, int Frame)?[] entries = new (int, int, int)?[3 * sets];
        int turn = 0;
        int[] seen = new int[3];
        for (int round = 0; round < 4000; round++)
        {
            // Few sets and few tags, so that pages meet, and now and then one from far away.
            int page = random.Next(8) == 0 ? random.Next(-265720, 265721) : random.Next(-1, 2) + (sets * random.Next(-3, 4)) + (large ? 9 * random.Next(-1, 2) : 0);
            if (random.Next(3) == 0)
            {
                int right = random.Next(40) == 0 ? -1 : random.Next(2);
                // The frame first, as the kernel does it.
                int frame = random.Next(-265720, 265721);
                sim.Set("WRITE_FRAME", 1);
                sim.Set("NEW_FRAME", frame);
                sim.Step();
                sim.Set("WRITE_FRAME", -1);
                Enter(sim, page, right);
                if (right < 0)
                {
                    Array.Clear(entries);
                }
                else
                {
                    entries[(sets * turn) + page - (sets * (int)Math.Round(page / (double)sets)) + (sets / 2)] = (page, right, frame);
                    turn = (turn + 1) % 3;
                }
                Assert.Equal(turn - 1, sim.ReadRegister("next"));
            }
            (int Page, int Right, int Frame)[] found = entries.Where(((int Page, int Right, int Frame)? e) => e?.Page == page).Select(((int Page, int Right, int Frame)? e) => e!.Value).ToArray();
            int expected = found.Select(((int Page, int Right, int Frame) e) => e.Right).DefaultIfEmpty(-1).Max();
            Assert.Equal(expected, RightOf(sim, page));
            Assert.True(found.Length == 0 || found[^1].Frame == sim.Get("FRAME"), $"The frame is {sim.Get("FRAME")}.");
            seen[expected + 1]++;
        }
        Assert.All(seen, (int count) => Assert.True(count > 300, string.Join(' ', seen)));
    }
}
