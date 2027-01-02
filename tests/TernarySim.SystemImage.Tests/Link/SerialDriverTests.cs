using TernarySim.Machine;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Link;

/// <summary>os/kernel/serial.c: the serial port as the device COM1, with one owner, queues and errors that are counted.</summary>
public sealed class SerialDriverTests
{
    private const string Head = """
        #include <stdio.h>
        #include <stdlib.h>
        #include <string.h>
        #include <dos.h>
        static char data[20000];
        static struct serialinfo info;

        """;

    private static ShellSystem Boot(SerialPlug plug, params (string Name, string Body)[] programs)
    {
        ShellSystem system = ShellSystem.Boot([.. programs.Select(p => ($@"C:\T\{p.Name}.EXE", Head + p.Body))]);
        LinkPair.CableOf(system).Plug = plug;
        return system;
    }

    private static SerialPort ChipOf(ShellSystem system)
    {
        return system.Session.Computer.Serial;
    }

    [Fact]
    public void Every_tryte_arrives_and_in_the_right_order()
    {
        const string sender = """
            int main(void) {
                int h = dos_open("COM1", O_RDWR);
                for (int i = 0; i < 19683; i++) data[i] = i - 9841;
                printf("sent %d\n", dos_write(h, data, 19683));
                return dos_close(h);
            }
            """;
        const string receiver = """
            int main(void) {
                int h = dos_open("com1", O_READ), n = 0, wrong = 0;
                printf("ready\n");
                while (n < 19683) {
                    int got = dos_serialrecv(h, data, 500, 2000);
                    if (got <= 0) break;
                    for (int i = 0; i < got; i++) wrong += data[i] != n++ - 9841;
                }
                dos_serialinfo(&info);
                printf("got %d, wrong %d, damaged %d, lost %d, full %d.\n", n, wrong, info.damaged, info.lost, info.full);
                return 0;
            }
            """;
        LinkPair pair = new(Boot(SerialPlug.Cable, ("S", sender)), Boot(SerialPlug.Cable, ("R", receiver)));
        pair.Right.Session.Type("\\t\\r\n");
        pair.Expect(pair.Right, "ready");
        pair.Left.Session.Type("\\t\\s\n");
        pair.Expect(pair.Right, "full");
        Assert.Contains("got 19683, wrong 0, damaged 0, lost 0, full 0.", pair.Right.Screen);
        Assert.Contains("sent 19683", pair.Left.Screen);
    }

    [Fact]
    public void Reading_waits_as_long_as_it_was_told()
    {
        ShellSystem system = Boot(SerialPlug.Loopback, ("W", """
            int main(void) {
                int h = dos_open("COM1", O_RDWR), t, a, b;
                t = dos_millis(); a = dos_serialrecv(h, data, 9, 0); printf("none %d %d\n", a, dos_millis() - t < 10);
                t = dos_millis(); a = dos_serialrecv(h, data, 9, 200); t = dos_millis() - t; printf("late %d %d\n", a, t >= 190 && t < 230);
                dos_write(h, "abc", 3);
                dos_sleep(20);
                a = dos_serialrecv(h, data, 2, 0); b = dos_read(h, data + 2, 9);
                printf("%d %d %.3s\n", a, b, data);
                printf("bad %d %d %d\n", dos_serialrecv(h, data, 0, 0), dos_serialrecv(1, data, 1, 0), dos_serialset(h, 26, 0));
                return 0;
            }
            """));
        Assert.Equal("none 0 1\nlate 0 1\n2 1 abc\nbad -13 -4 -13", system.Run(@"\t\w"));
    }

    [Fact]
    public void The_port_has_one_owner()
    {
        ShellSystem system = Boot(SerialPlug.None, ("ONE", """
            int main(int argc, char **argv) {
                char *a[3];
                int h, pid;
                if (argc > 1) {
                    dos_serialinfo(&info);
                    printf("second %d, owner %d, plug %d\n", dos_open("COM1", O_RDWR), info.pid == atoi(argv[1]), info.plug);
                    return 0;
                }
                h = dos_open("COM1", O_RDWR);
                itoa(dos_getpid(), data, 10);
                a[0] = "ONE"; a[1] = data; a[2] = NULL;
                pid = dos_spawn("C:\\T\\ONE.EXE", a, SPAWN_FOREGROUND, NULL);
                dos_wait(pid);
                dos_close(h);
                dos_serialinfo(&info);
                printf("free %d, again %d\n", info.pid, dos_open("COM1", O_RDWR) >= 0);
                return 0;
            }
            """));
        Assert.Equal("second -5, owner 1, plug -1\nfree 0, again 1", system.Run(@"\t\one"));
        Assert.False(ChipOf(system).State.InterruptOn);
        Assert.Contains("denied", Boot(SerialPlug.None, ("HOLD", """
            int main(void) { dos_open("COM1", O_RDWR); return system("copy c:\\autoexec.bat com1"); }
            """)).Run(@"\t\hold"), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Killed with a full queue: what was still to be sent is forgotten, and the port is free at once.</summary>
    [Fact]
    public void A_program_that_is_killed_while_it_sends_leaves_the_port()
    {
        ShellSystem system = Boot(SerialPlug.Cable, ("SEND", """
            int main(void) { int h = dos_open("COM1", O_RDWR); dos_serialset(h, 2187, 0); while (1) dos_write(h, data, 20000); }
            """), ("NEXT", """
            int main(void) {
                int t, h;
                dos_serialinfo(&info);
                printf("queue %d\n", info.unsent > 700);
                system("kill send");
                t = dos_millis();
                while ((h = dos_open("COM1", O_RDWR)) < 0 && dos_millis() - t < 3000) dos_sleep(10);
                dos_serialinfo(&info);
                printf("open %d soon %d, rate %d, queue %d.\n", h >= 0, dos_millis() - t < 100, info.rate, info.unsent);
                dos_write(h, "xyz", 3);
                return 0;
            }
            """));
        system.Session.Type("\\t\\send &\n");
        system.Session.RunFor(20_000_000);
        Assert.Contains("queue 1\n", system.Run(@"\t\next") + "\n");
        Assert.Contains("open 1 soon 1, rate 81, queue 0.", system.Screen);
        List<short> sent = [];
        while (LinkPair.CableOf(system).TryTakeSent(out short tryte))
        {
            sent.Add(tryte);
        }
        Assert.Equal([0, (short)'x', (short)'y', (short)'z'], sent.TakeLast(4));
        Assert.Equal(0, LinkPair.CableOf(system).Damaged);
    }

    [Fact]
    public void A_program_that_waits_for_the_line_can_be_stopped()
    {
        ShellSystem system = Boot(SerialPlug.Cable, ("R", """
            int main(void) { int h = dos_open("COM1", O_READ); printf("reads\n"); return dos_read(h, data, 9); }
            """));
        system.Session.Type("\\t\\r\n");
        system.Expect("reads");
        system.Session.Press('C', ctrl: true);
        system.Expect("^C");
        Assert.Contains("1 file", system.Run("copy c:\\autoexec.bat com1"));
    }

    [Fact]
    public void What_does_not_fit_and_what_is_damaged_is_counted()
    {
        ShellSystem system = Boot(SerialPlug.Cable, ("FULL", """
            int main(void) {
                int h = dos_open("COM1", O_READ), n, wrong = 0;
                printf("ready\n");
                do { dos_sleep(100); dos_serialinfo(&info); } while (info.received < 2990);
                dos_sleep(100);
                n = dos_serialrecv(h, data, 20000, 0);
                for (int i = 0; i < n; i++) wrong += data[i] != i;
                dos_serialinfo(&info);
                printf("%d waited, %d wrong, damaged %d, lost %d, full %d, left %d.\n", n, wrong, info.damaged, info.lost, info.full, info.waiting);
                return 0;
            }
            """));
        SerialCable cable = LinkPair.CableOf(system);
        system.Session.Type("\\t\\full\n");
        system.Expect("ready");
        for (int i = 0; i < 3000; i++)
        {
            cable.Receive(i);
            if (i >= 2400 && i % 60 == 0)
            {
                cable.ReceiveFrame(SerialCable.Frame(5) + 3);       // the check trit does not fit any more
            }
        }
        system.Expect("left");
        Assert.Contains("2187 waited, 0 wrong, damaged 10, lost 0, full 813, left 0.", system.Screen);
    }

    /// <summary>Both directions at once and the disk, the screen and the keyboard as well: the chip never has to drop anything.</summary>
    [Fact]
    public void Nothing_is_lost_while_the_computer_works()
    {
        ShellSystem system = Boot(SerialPlug.Loopback, ("BUSY", """
            int main(void) {
                int h = dos_open("COM1", O_RDWR), n = 0, wrong = 0, got;
                for (int i = 0; i < 14580; ) {
                    dos_write(h, data + i, 486);
                    i += 486;
                    while (n < i) {
                        got = dos_serialrecv(h, data, 500, 1000);
                        if (got <= 0) { dos_serialinfo(&info); printf("stuck after %d, lost %d\n", i, info.lost); return 1; }
                        for (int k = 0; k < got; k++) wrong += data[k] != 0;
                        n += got;
                    }
                }
                dos_serialinfo(&info);
                printf("%d back, %d wrong, damaged %d, lost %d, full %d.\n", n, wrong, info.damaged, info.lost, info.full);
                return 0;
            }
            """));
        system.Session.Type("\\t\\busy > c:\\t\\busy.txt &\n");
        for (int i = 0; i < 6; i++)
        {
            system.Session.Type("copy c:\\bin\\calc.exe c:\\t\\a.exe\ndir c:\\bin\ntype c:\\readme.txt\n");
        }
        system.Session.RunUntil(_ => system.Session.KeysWaiting == 0, 400_000_000);
        system.Session.RunFor(100_000_000);
        system.Session.Type("\n");                 // the shell tells about the end of BUSY before its next prompt
        system.Session.RunFor(1_000_000);
        Assert.Contains("14580 back, 0 wrong, damaged 0, lost 0, full 0.", system.Run(@"type c:\t\busy.txt"));
    }

    /// <summary>The kernel borrows a counter of U17 as the clock of the sender. A program that wants the counter gets it, and the rest goes out.</summary>
    [Fact]
    public void Sending_does_not_keep_the_counters_from_programs()
    {
        ShellSystem system = Boot(SerialPlug.Loopback, ("C", """
            int main(void) {
                int h = dos_open("COM1", O_RDWR), n = 0, got, t;
                dos_write(h, data, 700);
                for (int i = -1; i <= 1; i++) printf("%d", __syscall(SYS_COUNTSTART, i, 50000, 0, 0));
                t = dos_millis();
                while (n < 700 && (got = dos_serialrecv(h, data, 700, 1000)) > 0) n += got;
                printf(" %d back, wait %d\n", n, __syscall(SYS_COUNTWAIT, 0, 1000, 0, 0));
                for (int i = -1; i <= 1; i++) __syscall(SYS_COUNTSTOP, i, 0, 0, 0);
                t = dos_millis();
                dos_write(h, data, 700);
                for (n = 0; n < 700 && (got = dos_serialrecv(h, data, 700, 1000)) > 0; ) n += got;
                t = dos_millis() - t;
                printf("%d in %s ms\n", n, t < 160 ? "less than 160" : "too many");
                return 0;
            }
            """));
        Assert.Equal("000 700 back, wait 1\n700 in less than 160 ms", system.Run(@"\t\c"));
        for (int channel = -1; channel <= 1; channel++)
        {
            Assert.Equal(0, system.Session.Computer.Counters.State[channel + 1].Mode);
        }
    }

    [Fact]
    public void Many_rounds_of_different_lengths_come_back_complete()
    {
        ShellSystem system = Boot(SerialPlug.Loopback, ("M", """
            int main(void) {
                static char back[800];
                int h = dos_open("COM1", O_RDWR), got, n, bad = 0;
                for (int round = 0; round < 60; round++) {
                    int length = 1 + round * 37 % 731;
                    for (int i = 0; i < length; i++) data[i] = round * 100 + i;
                    dos_write(h, data, length);
                    for (n = 0; n < length && (got = dos_serialrecv(h, back + n, 800 - n, 100)) > 0; ) n += got;
                    if (n == length && memcmp(data, back, n) == 0) continue;
                    if (bad++ > 4) break;
                    for (got = 0; got < n && data[got] == back[got]; got++) { }
                    dos_serialinfo(&info);
                    printf("round %d: %d of %d, right up to %d; sent %d, received %d, damaged %d, lost %d, full %d\n", round, n, length, got,
                           info.sent, info.received, info.damaged, info.lost, info.full);
                }
                printf("done\n");
                return 0;
            }
            """));
        string text = system.Run(@"\t\m");
        Assert.True(text == "done", text);
    }
}
