using TernarySim.SystemImage.Tests.Tercet;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>Functions in C beside a Tercet program, on the real kernel: it says which memory the collector has to look through.</summary>
public class TercetInCTests
{
    private static string Run(string program, string c, string until)
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.TCT", program.ReplaceLineEndings("\n")), (@"C:\T\Q.C", c.ReplaceLineEndings("\n")));
        system.Session.Type("CD \\T\nTCT /R P\n");
        system.Expect(until, 3_000_000_000);
        return system.Screen;
    }

    [Fact]
    public void What_C_keeps_in_its_own_memory_stays_alive()
    {
        string screen = Run("""
            use "Q.C"
            for i in 1..40
                push("word {i}", fn() -> i * 1000)
            end for
            var junk = "x"
            for i in 1..300
                junk = "{i}".repeat(200)
            end for
            collect()
            junk = "y".repeat(900)
            say sum_up(), longest()
            say "the end"
            """, """
            #include <stdlib.h>
            #include <string.h>
            struct link { char odd; struct link *next; const char *word; int (*value)(void); };
            static struct link *first;
            void push(const char *word, int (*value)(void))
            {
                struct link *l = malloc(sizeof(struct link));
                l->next = first;
                l->word = word;
                l->value = value;
                first = l;
            }
            int sum_up(void)
            {
                int sum = 0;
                for (struct link *l = first; l; l = l->next) sum += l->value() + strlen(l->word);
                return sum;
            }
            const char *longest(void) { return first->word; }
            """, "the end\n");
        Assert.Contains("820271 word 40", screen);      // 1000 * 820, and 9 words of 6 letters with 31 of 7
    }

    [Fact]
    public void A_thread_of_C_may_not_call_Tercet()
    {
        string screen = Run("""
            use "Q.C"
            say in_a_thread(fn(x: int) -> x + 1)
            """, """
            #include <thread.h>
            static int (*kept)(int);
            static int work(void *unused) { return kept(1); }
            int in_a_thread(int (*f)(int))
            {
                kept = f;
                return thread_join(thread_start(work, 0));
            }
            """, "a thread of C has called");
        Assert.DoesNotContain("exception", screen);
    }

    /// <summary>on write(p[0..9]): the bus watcher U26 tells of everybody who writes there.</summary>
    [Fact]
    public void A_region_of_memory_is_watched_whoever_writes_there()
    {
        string screen = Run("""
            use "Q.C"
            let list = [0, 0, 0, 0, 0]
            let p = @list[0]
            on write(p[1..3]) as w do say "list {event.place} = {event.value}, line {event.line}, by {event.by}"
            list[2] = 5
            list[0] = 1
            p[3] = 6
            set(p, 1, 7)
            for i in 1..30
                list.add(i)
            end for
            list[1] = 8
            let b = buffer(20)
            on write(b[0..19]) do say "buffer {event.place} by {event.by}, more: {event.more}"
            set_tryte(b, 3)
            save("A.TXT", "0123456789")
            read_into(b + 4, 10)
            say b[5] = "1".code()
            erase w
            list[1] = 9
            var n = 0
            let q = @n
            on write(q.value) do
                n += 1
                say "n", event.value
            end on
            set(q, 0, 10)
            say n
            every 100 ms as beat do erase beat
            wait 200 ms
            say "the end"
            """, """
            #include <dos.h>
            void set(int *p, int place, int value) { p[place] = value; }
            void set_tryte(char *p, int place) { p[place] = 9; }
            void read_into(char *p, int count)
            {
                int handle = dos_open("A.TXT", O_READ);
                dos_read(handle, p, count);
                dos_close(handle);
            }
            """, "the end\n");
        string[] expected =
        [
            "list 2 = 5, line 5, by program", "list 3 = 6, line 7, by program", "list 1 = 7, line 8, by program", "list 1 = 8, line 12, by program",
            "buffer 3 by program, more: no", "buffer 1", "yes", "n 10", "11", "the end"
        ];
        string[] lines = [.. screen[screen.IndexOf("TCT /R", StringComparison.Ordinal)..].Split('\n').Skip(1).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.Contains(":\\"))];
        Assert.True(lines.Length == expected.Length && lines.Zip(expected).All(pair => pair.First.StartsWith(pair.Second)), screen);
    }

    /// <summary>The collector looks through the memory of the program, and there are its own notes from the last time.</summary>
    [Fact]
    public void Objects_that_nobody_has_are_given_back_with_C_in_the_program()
    {
        string screen = Run("""
            use "Q.C"
            class Thing
                let n: int
                var other: Thing? = nothing
                new(n)
            end class
            var erased = 0
            on erased(o) as Thing do erased += 1
            fun make(n: int)
                let t = Thing(n)
                let u = Thing(n)
                t.other = u
                u.other = t
            end fun
            for i in 1..200
                make(i)
            end for
            for i in 1..5
                collect()
            end for
            wait 100 ms
            say "erased", erased, "the end"
            stop
            """, "int nothing_at_all(void) { return 0; }", "the end\n");
        int erased = int.Parse(System.Text.RegularExpressions.Regex.Match(screen, "erased ([0-9]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(erased, 320, 400);               // 398 without C. The collector takes every number that looks like an address for one
    }

    [Fact]
    public void Watched_regions_come_and_go()
    {
        string screen = Run("""
            use "Q.C"
            let a = buffer(9)
            let b = buffer(9)
            fun for_a_while(n: int)
                let c = buffer(9)
                on write(c[0..8]) do say "c", n, event.place
                c[n] = 1
            end fun
            on write(b[1]) do say "b", event.value
            for i in 1..5
                for_a_while(i)
                collect()
            end for
            on write(a[1]) as w do say "a", event.value
            w.pause()
            a[1] = 1
            b[1] = 2
            w.resume()
            a[1] = 3
            b[1] = 4
            both(a, b)
            erase w
            let list = [1, 2, 3, 4]
            let p = @list[0]
            on write(p[2..3]) do say "list", event.place, event.value
            list.remove(0)
            list.pop()
            list.pop()
            list.clear()
            list.add(5)
            list.add(6)
            list.add(7)
            list[2] = 8
            say "the end"
            """, "void both(char *a, char *b) { a[1] = 5; b[1] = 6; }", "the end\n");
        string[] lines = [.. screen[screen.IndexOf("TCT /R", StringComparison.Ordinal)..].Split('\n').Skip(1).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.Contains(":\\"))];
        Assert.Equal("c 1 1/c 2 2/c 3 3/c 4 4/c 5 5/b 2/a 3/b 4/a 5/list 2 4/list 2 7/list 2 8/the end", string.Join('/', lines));
    }

    [Fact]
    public void What_the_bus_watcher_cannot_do_is_told()
    {
        string screen = Run("""
            use "Q.C"
            let b = buffer(9)
            on write(b[0]) do say "written {event.value}"
            on write(b[2]) do pass
            on write(b[4]) do pass
            try
                on write(b[6]) do pass
            catch e
                say e
            end try
            try
                on write(b[8..9]) do pass
            catch e
                say e
            end try
            b[0] = 7
            say "the last line"
            """, "int nothing(void) { return 0; }", "the last line\nC:\\T>");
        Assert.Contains("written 7", screen);
        Assert.Contains("the bus watcher knows only three places, and all are taken", screen);
        Assert.Contains("the pointer shows to place 9", screen);
    }

    /// <summary>When the RAM is full, the kernel gives blocks of the upper RAM. The collector has no pages there.</summary>
    [Fact]
    public void A_program_that_fills_the_memory_gets_an_error_and_goes_on()
    {
        string screen = Run("""
            use "Q.C"
            let all: list of list of int = []
            var small: list of text = []
            keep(9)
            try
                for i in 1..9
                    all.add(list(60_000, i))
                end for
                say "no error"
            catch e
                say "first:", e
            end try
            try
                for i in 1..200_000
                    small.add("text number {i}")
                end for
                say "no error"
            catch e
                say "second:", e
            end try
            var sum = 0
            for l in all
                sum += l[0] + l[59_999]
            end for
            say "sum", sum = all.length * (all.length + 1), small[0], look()
            say "the end"
            """, """
            #include <dos.h>
            static int *there;
            void keep(int n) { there = dos_alloc(900000); there[400000] = n; }
            int look(void) { return there[400000]; }
            """, "the end\n");
        Assert.Matches("first: .*memory", screen);
        Assert.Matches("second: .*memory", screen);
        Assert.Contains("sum yes text number 1 9", screen);
    }

    /// <summary>The kernel tells the stretches of memory of a program, without the page that guards the stack of a thread.</summary>
    [Fact]
    public void The_kernel_tells_what_belongs_to_a_program()
    {
        ShellSystem system = ShellSystem.Boot((@"C:\T\P.C", """
            #include <stdio.h>
            #include <stdlib.h>
            #include <dos.h>
            #include <thread.h>
            static int here = 1;
            static int rest(void *unused) { dos_sleep(5000); return 0; }
            int main(void)
            {
                int local;
                int from = 0;
                int length;
                int found = 0;
                int sum = 0;
                char *large = dos_alloc(5000);
                thread_start(rest, NULL);
                while ((from = __syscall(SYS_OWNMEMORY, from, (int)&length, 0, 0)) > 0) {
                    int places[3] = { (int)&here, (int)&local, (int)large + 4999 };
                    for (int i = 0; i < 3; i++) found += places[i] >= from && places[i] < from + length;
                    for (int i = 0; i < length; i++) sum += ((char *)from)[i];
                    from += length - 1;
                }
                {   /* between the RAM and the upper RAM, at their ends, and behind everything */
                    int places[6] = { 797161, 797162, 1000000, 2391484, 7174453, 193710244 };
                    int wrong = 0;
                    for (int i = 0; i < 6; i++) {
                        int next = __syscall(SYS_OWNMEMORY, places[i], (int)&length, 0, 0);
                        wrong += next > 0 && (next <= places[i] || next < 2391485) || next < 0 && i < 5;
                    }
                    printf("wrong %d\n", wrong);
                }
                printf("found %d, error %d, %s\n", found, __syscall(SYS_OWNMEMORY, 0, -500, 0, 0), sum == 1 ? "" : "read");
                dos_exit(0);
            }
            """.ReplaceLineEndings("\n")));
        system.Session.Type("CD \\T\nCC P.C\nP\n");
        system.Expect("found 3, error -", 3_000_000_000);
        Assert.Contains("read", system.Screen);
        Assert.Contains("wrong 0", system.Screen);
    }
}
