using TernarySim.Machine;
using Xunit;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>SYS_HELD: is this key down right now?</summary>
public sealed class HeldKeyTests
{
    private const int Left = 37;
    private const int Up = 38;

    // Prints + and - whenever the arrow left goes down or up, and ends with the arrow up. It never reads a key.
    private const string Watcher = """
        int main(void) {
            int before = 0;
            print("watching\n");
            while (__syscall(SYS_HELD, 38, 0, 0, 0) != 1) {
                int now = __syscall(SYS_HELD, 37, 0, 0, 0);
                if (now != before) print(now ? "+" : "-");
                before = now;
                __syscall(SYS_SLEEP, 10, 0, 0, 0);
            }
            say("\nleft", before);
            while (__syscall(SYS_READKEY, 0, 0, 0, 0)) ;
            return 0;
        }
        """;

    private static TestSystem Watch(out KeyboardDevice keyboard)
    {
        TestSystem system = TestSystem.Boot(("WATCH", Watcher));
        system.Session.Type("watch\n");
        system.Expect("watching");
        keyboard = system.Session.Computer.Keyboard;
        return system;
    }

    [Fact]
    public void AKeyIsHeldFromItsPressToItsRelease()
    {
        TestSystem system = Watch(out KeyboardDevice keyboard);
        for (int i = 0; i < 3; i++)
        {
            keyboard.Press(Left);
            system.Session.RunFor(500_000);
            keyboard.Release(Left);
            system.Session.RunFor(500_000);
        }
        keyboard.Press(Left);
        system.Session.RunFor(500_000);
        keyboard.Press(Up);
        system.Expect("exit=0");
        Assert.Contains("+-+-+-+\nleft=1", system.Screen);
    }

    /// <summary>A key that is held repeats. A game that never reads the queue must not lose the release behind it.</summary>
    [Fact]
    public void ManyRepeatsDoNotHideTheRelease()
    {
        TestSystem system = Watch(out KeyboardDevice keyboard);
        for (int i = 0; i < 200; i++)
        {
            keyboard.Press(Left);
            system.Session.RunFor(20_000);
        }
        keyboard.Release(Left);
        system.Session.RunFor(500_000);
        keyboard.Press(Up);
        system.Expect("exit=0");
        Assert.Contains("+-\nleft=0", system.Screen);
    }

    [Fact]
    public void OnlyTheProgramInFrontHearsAboutKeys()
    {
        TestSystem system = Watch(out KeyboardDevice keyboard);
        system.Session.Press(97, alt: true);
        system.Session.RunFor(500_000);
        keyboard.Press(Left);
        system.Session.RunFor(500_000);
        Assert.DoesNotContain("+", system.Session.ConsoleText(0));
        system.Session.Press(96, alt: true);
        system.Session.RunFor(500_000);
        Assert.Contains("+", system.Session.ConsoleText(0));
        keyboard.Release(Left);
        keyboard.Press(Up);
        system.Expect("exit=0");
    }

    /// <summary>A program in the background may ask, but it must not change what happens to the keys of the one in front.</summary>
    [Fact]
    public void AProgramInTheBackgroundLosesNobodysKeys()
    {
        TestSystem system = TestSystem.Boot(
            ("SPY", """
            int main(void) {
                int seen = 0;
                for (int i = 0; i < 300; i++) { seen |= __syscall(SYS_HELD, 37, 0, 0, 0); __syscall(SYS_SLEEP, 10, 0, 0, 0); }
                return seen;
            }
            """),
            ("FRONT", """
            int main(void) {
                int count = 0;
                print("front\n");
                __syscall(SYS_SLEEP, 1000, 0, 0, 0);
                while (__syscall(SYS_READKEY, 1, 0, 0, 0) != 0 && ++count < 100) ;
                say("got", count);
                return 0;
            }
            """));
        system.Session.Type("spy &\nfront\n");
        system.Expect("front\n");
        for (int i = 0; i < 100; i++)
        {
            system.Session.Computer.Keyboard.Press(Left);
            system.Session.RunFor(20_000);
        }
        system.Expect("got=100");
    }

    [Fact]
    public void ACodeThatNoKeyHasIsRefused()
    {
        TestSystem system = TestSystem.Boot(("BAD", """
            int main(void) { return __syscall(SYS_HELD, 243, 0, 0, 0) + __syscall(SYS_HELD, -1, 0, 0, 0); }
            """));
        system.Session.Type("bad\n");
        system.Expect("exit=-26");
    }
}
