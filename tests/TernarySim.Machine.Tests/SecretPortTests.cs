using TernarySim.Core;
using TernarySim.Isa;

namespace TernarySim.Machine.Tests;

/// <summary>Port 97 gives numbers that nobody can guess, for keys. The numbers of port 101 are for games: whoever sees one knows all that follow.</summary>
public sealed class SecretPortTests
{
    private const int Secret = 97;

    [Fact]
    public void Two_machines_with_the_same_seed_have_different_secrets()
    {
        Computer one = new Computer(new ComputerOptions { RandomSeed = 5 });
        Computer two = new Computer(new ComputerOptions { RandomSeed = 5 });
        Assert.Equal(Read(one, 101), Read(two, 101));
        Assert.Empty(Read(one, Secret).Intersect(Read(two, Secret)));
    }

    [Fact]
    public void Every_word_can_come()
    {
        int[] words = Read(new Computer(new ComputerOptions()), Secret, 20_000);
        Assert.All(words, (int word) => Assert.InRange(word, -T3.WordMax, T3.WordMax));
        for (int trit = 0; trit < 18; trit++)
        {
            foreach (int value in new[] { -1, 0, 1 })
            {
                Assert.InRange(words.Count((int word) => T3.GetTrit(word, trit) == value), 6_200, 7_140);
            }
        }
    }

    [Fact]
    public void After_a_step_back_the_same_numbers_come_again_and_then_new_ones()
    {
        Computer computer = Program(6);
        FastEngine engine = new FastEngine(computer) { Recording = true };
        int[] first = Steps(engine, computer, 4);
        for (int i = 0; i < 3; i++)
        {
            Assert.True(engine.StepBack());
        }
        int[] again = Steps(engine, computer, 5);
        Assert.Equal(first[1..], again[..3]);
        Assert.Empty(first.Intersect(again[3..]));
        Assert.Equal(2, again[3..].Distinct().Count());
    }

    [Fact]
    public void Another_way_after_a_step_back_gives_new_numbers()
    {
        Computer computer = Program(12);
        FastEngine engine = new FastEngine(computer) { Recording = true };
        int[] first = Steps(engine, computer, 4);
        engine.StepBack();
        engine.StepBack();
        computer.Cpu.Pc = 1010;
        int[] other = Steps(engine, computer, 2);
        Assert.True(!first.Intersect(other).Any(), $"{string.Join(" ", first)} | {string.Join(" ", other)} | {computer.Cpu.Pc} {computer.Cpu.Cause}");
    }

    /// <summary>Or two keys would be the same, because somebody went back to a saved moment.</summary>
    [Fact]
    public void A_saved_moment_never_brings_a_secret_back()
    {
        Computer computer = Program(6);
        FastEngine engine = new FastEngine(computer) { Recording = true };
        Steps(engine, computer, 1);
        byte[] saved = Snapshot.Save(computer);
        int[] first = Steps(engine, computer, 3);
        engine.StepBack();
        Snapshot.Restore(computer, saved);
        Assert.Empty(first.Intersect(Steps(engine, computer, 3)));
    }

    [Fact]
    public void The_page_does_not_show_a_secret_as_the_last_random_number()
    {
        Computer computer = new Computer(new ComputerOptions());
        Assert.DoesNotContain(computer.System.LastRandom, Read(computer, Secret));
    }

    private static int[] Read(Computer computer, int port, int count = 8)
    {
        return [.. Enumerable.Range(0, count).Select((int _) => computer.ReadPort(port))];
    }

    private static Computer Program(int reads)
    {
        Computer computer = new Computer(new ComputerOptions());
        Asm asm = new Asm(computer.Memory, 1000);
        for (int i = 0; i < reads; i++)
        {
            asm.I(Op.In, Asm.A, 0, Secret);
        }
        asm.R(Op.Hlt);
        computer.Cpu.Pc = 1000;
        return computer;
    }

    private static int[] Steps(FastEngine engine, Computer computer, int count)
    {
        int[] values = new int[count];
        for (int i = 0; i < count; i++)
        {
            engine.Step();
            values[i] = computer.Cpu.Registers[Asm.A + 4];
        }
        return values;
    }
}
