using System.Text.RegularExpressions;
using TernarySim.SystemImage.Tests.Native;
using Xunit.Abstractions;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>The samples RACE, PHILO and THREADS as they come with the system.</summary>
public sealed class ThreadSampleTests(ITestOutputHelper output)
{
    /// <summary>The race is not arranged, so one run may get through. Several in a row do not.</summary>
    [Fact]
    public void Race_loses_additions_until_there_is_a_mutex()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        int losses = 0;
        for (int run = 0; run < 3; run++)
        {
            string text = system.Run("race");
            output.WriteLine(text);
            Assert.Matches(@"with a mutex +100000 additions, counter +100000, \d+ ms: correct", text);
            losses += Regex.IsMatch(text, @"without a mutex +1000000 additions, counter +\d+, \d+ ms: \d+ lost") ? 1 : 0;
        }
        Assert.InRange(losses, 2, 3);
    }

    /// <summary>A lock in two steps lets two threads in now and then. One made of the exchange SWP never does.</summary>
    [Fact]
    public void A_spin_lock_needs_the_exchange()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        int losses = 0;
        for (int run = 0; run < 3; run++)
        {
            string text = system.Run("spin", 2_000_000_000);
            output.WriteLine(text);
            Assert.Matches(@"exchange +counter +36000, +\d+ ms, +\d+ times in vain: correct", text);
            Assert.Matches(@"exchange and yield +counter +36000, +\d+ ms, +\d+ times in vain: correct", text);
            losses += Regex.IsMatch(text, @"look, then close +counter +\d+, +\d+ ms: \d+ lost") ? 1 : 0;
        }
        Assert.InRange(losses, 1, 3);
    }

    [Fact]
    public void Debug_shows_the_exchange_as_the_assembler_writes_it()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\IN.TXT", "E 500000 ,-1783 7 ,-8335 4795 ,-317 ,-1\nU 500000 3\nQ\n"));
        string text = system.Run(@"debug < c:\in.txt");
        output.WriteLine(text);
        Assert.Matches(@"SWP +A, \[X\+7\]\s", text);
        Assert.Matches(@"SWP +B, \[X\]\s", text);
        Assert.Matches(@"SWP +C, \[Y-20000\]\s", text);
    }

    [Fact]
    public void Philosophers_lock_each_other_out_and_ps_says_so()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        system.Session.Type("philo\n");
        long began = system.Session.Computer.Cpu.Cycles;
        Assert.True(system.Session.RunUntilScreenContains("This is a deadlock", 1_000_000_000), system.Screen);
        output.WriteLine($"{(system.Session.Computer.Cpu.Cycles - began) / 5_000_000.0:0.0} s\n{system.Screen}");
        system.Session.Press(KeyMap.F1 + 1, alt: true);
        Assert.True(system.Session.RunUntilScreenContains(@"C:\>"));
        string ps = system.Run("ps");
        output.WriteLine(ps);
        Assert.Matches(@"Deadlock: (\d+ waits for \d+, ){4}\d+ waits for \d+\.", ps.ReplaceLineEndings(" "));
        system.Session.Press(KeyMap.F1, alt: true);
        Assert.True(system.Session.RunUntilScreenContains("This is a deadlock"));
        system.Session.Press('C', '\u0003', ctrl: true);
        Assert.True(system.Session.RunUntil(_ => !system.Screen.Contains("Five philosophers") && system.Screen.TrimEnd().EndsWith('>')), system.Screen);
        Assert.DoesNotContain("PHILO", system.Run("ps"));
    }

    [Fact]
    public void Philosophers_who_take_the_lower_fork_first_eat_for_ever()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        system.Session.Type("philo safe\n");
        Assert.False(system.Session.RunUntilScreenContains("This is a deadlock", 300_000_000), system.Screen);
        output.WriteLine(system.Screen);
        MatchCollection meals = Regex.Matches(system.Screen, @"(\d+) meals");
        Assert.Equal(5, meals.Count);
        Assert.All(meals, meal => Assert.True(int.Parse(meal.Groups[1].Value) > 5));
        system.Session.Press('C', '\u0003', ctrl: true);
        Assert.True(system.Session.RunUntil(_ => !system.Screen.Contains("Five philosophers") && system.Screen.TrimEnd().EndsWith('>')), system.Screen);
    }

    [Fact]
    public void Six_threads_count_all_primes()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        system.Session.Type("threads\n");
        Assert.True(system.Session.RunUntilScreenContains("Press a key", 600_000_000), system.Screen);
        output.WriteLine(system.Screen);
        Assert.Contains("Together they found 5500 primes below 54000", system.Screen);
        Assert.Contains("5500 primes so far", system.Screen);
    }

    /// <summary>The compiler on the machine makes the same of threads as the one of the host.</summary>
    [Fact]
    public void Cc_on_the_machine_compiles_the_samples()
    {
        ShellSystem system = ShellSystem.BootAsShipped();
        foreach (string name in (string[])["race", "philo", "threads", "spin"])
        {
            string text = system.Run($@"cc c:\samples\{name}.c -o c:\t{name[..3]}.exe", 2_000_000_000);
            output.WriteLine(text);
            Assert.DoesNotContain("error", text);
            Assert.DoesNotContain("warning", text);
        }
        Assert.Matches(@"with a mutex +100000 additions, counter +100000, \d+ ms: correct", system.Run(@"c:\trac"));
        system.Session.Type("c:\\tphi\n");
        Assert.True(system.Session.RunUntilScreenContains("This is a deadlock", 1_000_000_000), system.Screen);
    }
}
