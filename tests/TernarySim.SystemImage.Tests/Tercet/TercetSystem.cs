using System.Globalization;
using TernarySim.Machine;
using TernarySim.Storage;
using TernarySim.SystemImage.Tests.Native;
using TernarySim.Toolchain.Formats;

namespace TernarySim.SystemImage.Tests.Tercet;

/// <summary>
/// Runs a program behind the real prompt, with time, pins, keys and files. Between its source and "----" may stand "~~~~" and lines
/// that say what happens outside: "see text" waits for that text, "pin 9 -1" sets a level, "type abc\n" and "key 38" press keys, "down 38" and "up 38" do one half of that,
/// "mouse 10 5 1 0" is column, row, buttons and wheel, "pixel 50 100 1" the mouse in a picture, "run 500" lets that many milliseconds pass, "break" is Ctrl+C, "plug Loopback" is about the serial port, where "serial abc\n" and "noise" come in. "start echo x| A" as the first line starts it in another way.
/// </summary>
internal static class TercetSystem
{
    private const long Limit = 300_000_000;

    public static string Run(SystemBuildResult image, NativeMachine machine, string text)
    {
        int middle = text.IndexOf("\n~~~~\n", StringComparison.Ordinal);
        string source = middle < 0 ? text : text[..(middle + 1)];
        string[] script = middle < 0 ? [] : text[(middle + 6)..].Split('\n', StringSplitOptions.RemoveEmptyEntries);
        machine.MaxCycles = 3_000_000_000;
        machine.Write(@"C:\T\A.TCT", source);
        NativeRun compiled = machine.Run(@"C:\BIN\TCT.EXE", "A.TCT");
        if (compiled.ExitCode != 0)
        {
            return compiled.Output.TrimEnd('\n');
        }
        HeadlessSession session = Boot(image, machine.Read(@"C:\T\A.EXE"));
        session.Type("cls\n");
        if (!session.RunUntil(_ => session.KeysWaiting == 0 && session.Screen.Trim() == @"C:\T>", Limit))
        {
            return "The machine has not started:\n" + session.Screen;
        }
        string start = "A";
        if (script.Length > 0 && script[0].StartsWith("start ", StringComparison.Ordinal))
        {
            start = script[0][6..];
            script = script[1..];
        }
        session.Type(start + "\n");
        session.RunUntil(_ => session.KeysWaiting == 0 && session.Screen.Trim() != @"C:\T>", Limit);       /* or the first prompt looks like the end */
        foreach (string line in script)
        {
            string[] words = line.Split(' ', 2);
            switch (words[0])
            {
                case "see":
                    if (!session.RunUntilScreenContains(words[1], Limit))
                    {
                        return $"'{words[1]}' was not to be seen:\n" + session.Screen.TrimEnd();
                    }
                    break;
                case "pin":
                    string[] values = words[1].Split(' ');
                    session.Computer.Header[int.Parse(values[0], CultureInfo.InvariantCulture)] = int.Parse(values[1], CultureInfo.InvariantCulture);
                    break;
                case "pulses":      /* so many at the pin IN of a counter */
                    int[] pulses = [.. words[1].Split(' ').Select(int.Parse)];
                    for (int i = 0; i < pulses[1]; i++)
                    {
                        session.Computer.Header[PinHeader.Pins + 1 + pulses[0]] = 1;
                        session.RunFor(5000);
                        session.Computer.Header[PinHeader.Pins + 1 + pulses[0]] = -1;
                        session.RunFor(5000);
                    }
                    break;
                case "type":
                    session.Type(words[1].Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\t", "\t", StringComparison.Ordinal));
                    break;
                case "key":
                    session.Press(int.Parse(words[1].Split(' ')[0], CultureInfo.InvariantCulture), alt: words[1].EndsWith(" alt", StringComparison.Ordinal),
                        ctrl: words[1].EndsWith(" ctrl", StringComparison.Ordinal));
                    break;
                case "down":
                    session.Computer.Keyboard.Press(int.Parse(words[1], CultureInfo.InvariantCulture));
                    session.RunFor(500_000);
                    break;
                case "up":
                    session.Computer.Keyboard.Release(int.Parse(words[1], CultureInfo.InvariantCulture));
                    session.RunFor(500_000);
                    break;
                case "mouse":
                    int[] at = [.. words[1].Split(' ').Select(int.Parse)];
                    session.Computer.Mouse.Update(at[0], at[1], at[0] * 8, at[1] * 16, at[2], at[3]);
                    break;
                case "pixel":       /* the mouse in a picture: column and row in pixels, buttons */
                    int[] point = [.. words[1].Split(' ').Select(int.Parse)];
                    session.Computer.Mouse.Update(0, 0, point[0], point[1], point[2]);
                    break;
                case "run":
                    session.RunFor(5000L * int.Parse(words[1], CultureInfo.InvariantCulture));
                    break;
                case "plug":        /* into the serial port: Loopback, Cable, None */
                    session.Computer.Serial.Cable.Plug = Enum.Parse<SerialPlug>(words[1]);
                    break;
                case "hear":        /* the voice in the middle: hertz, side, volume */
                    int[] tone = [.. words[1].Split(' ').Select(int.Parse)];
                    if (!session.RunUntil(s => s.Computer.Sound.Voices[1] is VoiceState v && v.Frequency == tone[0] && v.Side == tone[1] && v.Volume == tone[2], Limit))
                    {
                        return $"'{words[1]}' was not to be heard: {session.Computer.Sound.Voices[1]}\n" + session.Screen.TrimEnd();
                    }
                    break;
                case "serial":      /* something comes in there */
                    foreach (char c in words[1].Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\r", "\r", StringComparison.Ordinal).Replace("\\e", "\u001b", StringComparison.Ordinal))
                    {
                        session.Computer.Serial.Cable.Receive((short)c);
                    }
                    break;
                case "noise":       /* a character with a wrong check */
                    session.Computer.Serial.Cable.ReceiveFrame(SerialCable.Frame(65) + 27);
                    break;
                case "break":
                    session.Press('C', 'c', ctrl: true);
                    break;
                default:
                    return "This is no order for the machine: " + line;
            }
        }
        bool ended = session.RunUntil(_ => session.KeysWaiting == 0 && ("\n" + session.Screen.TrimEnd()).EndsWith("\nC:\\T>", StringComparison.Ordinal), Limit);
        string screen = session.Screen.TrimEnd();
        int first = screen.StartsWith(@"C:\T>" + start, StringComparison.Ordinal) ? screen.IndexOf('\n') + 1 : 0;       /* windows leave an empty screen */
        if (ended && first > screen.Length - 6)
        {
            return "";
        }
        return ended ? screen[first..^6].TrimEnd('\n') : "The program has not ended:\n" + screen;
    }

    /// <summary>The part of the time in which the processor works, once the program has written "ready" and gone to sleep.</summary>
    public static double Load(SystemBuildResult image, NativeMachine machine, string source, long settle = 2_500_000)
    {
        HeadlessSession session = Ready(image, machine, source);
        session.RunFor(settle);
        long asleep = session.Engine.Statistics.CyclesFor(CycleCause.Asleep);
        long cycles = session.Computer.Cpu.Cycles;
        session.RunFor(20_000_000);
        return 1.0 - ((double)(session.Engine.Statistics.CyclesFor(CycleCause.Asleep) - asleep) / (session.Computer.Cpu.Cycles - cycles));
    }

    /// <summary>Cycles from a change of pin 9 to the text "seen" on the screen.</summary>
    public static long Delay(SystemBuildResult image, NativeMachine machine, string source)
    {
        HeadlessSession session = Ready(image, machine, source);
        session.RunFor(3_333_333);
        long cycles = session.Computer.Cpu.Cycles;
        session.Computer.Header[9] = 1;
        while (!session.Screen.Contains("seen", StringComparison.Ordinal) && session.Computer.Cpu.Cycles - cycles < Limit)
        {
            session.RunFor(500);
        }
        return session.Computer.Cpu.Cycles - cycles;
    }

    private static HeadlessSession Ready(SystemBuildResult image, NativeMachine machine, string source)
    {
        machine.Write(@"C:\T\A.TCT", source);
        NativeRun compiled = machine.Run(@"C:\BIN\TCT.EXE", "A.TCT");
        if (compiled.ExitCode != 0)
        {
            throw new InvalidOperationException(compiled.Output);
        }
        HeadlessSession session = Boot(image, machine.Read(@"C:\T\A.EXE"));
        session.Type("A\n");
        if (!session.RunUntilScreenContains("ready", Limit))
        {
            throw new InvalidOperationException(session.Screen);
        }
        return session;
    }

    private static HeadlessSession Boot(SystemBuildResult image, short[] program)
    {
        MemoryDisk disk = new(image.Disk.SectorCount);
        short[] sector = new short[729];
        for (int i = 0; i < image.Disk.SectorCount; i++)
        {
            image.Disk.ReadSector(i, sector);
            disk.WriteSector(i, sector);
        }
        TfsVolume volume = TfsVolume.Open(disk);
        volume.WriteText(@"C:\AUTOEXEC.BAT", "@PATH C:\\BIN\n@CD C:\\T\n");
        volume.MakeDirectory(@"C:\T");
        volume.WriteFile(@"C:\T\A.EXE", program);
        return new HeadlessSession(image.Rom, disk);
    }
}
