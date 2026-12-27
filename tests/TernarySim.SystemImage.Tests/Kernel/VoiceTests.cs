using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Kernel;

/// <summary>dos_voice(): a voice belongs to the program that has set it last, and is silent when that program has ended.</summary>
public sealed class VoiceTests
{
    private const string Head = "#include <stdio.h>\n#include <dos.h>\n";

    private static int[] Hertz(ShellSystem system)
    {
        return [.. system.Session.Computer.Sound.Voices.Select(v => v.Frequency)];
    }

    private static void Start(ShellSystem system, string command, params int[] hertz)
    {
        system.Session.Type(command + "\n");
        Assert.True(system.Session.RunUntil(_ => Hertz(system).SequenceEqual(hertz), 50_000_000), string.Join(' ', Hertz(system)) + "\n" + system.Screen);
    }

    [Fact]
    public void Only_the_voices_of_the_program_that_ends_fall_silent()
    {
        ShellSystem system = ShellSystem.Boot(
            (@"C:\T\TWO.EXE", Head + "int main(void) { dos_voice(-1, 200, 0, 9); dos_voice(0, 300, -1, 5); while (1) dos_sleep(1000); }"),
            (@"C:\T\ONE.EXE", Head + "int main(void) { dos_voice(1, 400, 1, 13); dos_voice(-1, 0, 0, 0); while (1) dos_sleep(1000); }"),
            (@"C:\T\TAKE.EXE", Head + "int main(void) { dos_voice(0, 500, 0, 7); dos_sleep(300); return 0; }"),
            (@"C:\T\CRASH.EXE", Head + "int main(void) { dos_voice(0, 600, 0, 7); dos_sleep(300); *(int *)-90000 = 1; return 0; }"),
            (@"C:\T\ODD.EXE", Head + "int main(void) { printf(\"%d %d %d %d\\n\", dos_voice(2, 1, 0, 1), dos_voice(0, -1, 0, 1), dos_voice(0, 1, 2, 1), dos_voice(0, 1, 0, 14)); return 0; }"));
        Assert.Equal("-13 -13 -13 -13", system.Run(@"\t\odd"));
        Start(system, @"\t\two &", 200, 300, 0);
        Start(system, @"\t\one &", 200, 300, 400);
        Assert.Equal(new(400, 13, 1), system.Session.Computer.Sound.Voices[2]);
        Start(system, @"\t\take", 200, 500, 400);
        Start(system, string.Empty, 200, 0, 400);
        Start(system, "kill two", 0, 0, 400);
        Start(system, @"\t\crash", 0, 600, 400);
        Start(system, string.Empty, 0, 0, 400);
        Start(system, "kill one", 0, 0, 0);
    }
}
