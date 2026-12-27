using System.Text;
using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.SystemImage;

/// <summary>Boots the machine without a browser, for tests and the command line. Not thread-safe.</summary>
public sealed class HeadlessSession
{
    /// <summary>Cycles between two looks at the keyboard queue and the condition: a tenth of a timer tick.</summary>
    private const long Slice = 5_000;

    /// <summary>
    /// Offset of the text page of console 0 from the centre of video memory; the pages stand at its upper end, so that a fine picture fits in
    /// one piece below them. PAGES in os/kernel/console.c is the same number.
    /// </summary>
    public const int TextPages = 75_452;

    /// <summary>From one text page to the next.</summary>
    public const int TextPageSize = 4374;

    private readonly Queue<KeyPress> _typed = new();
    private readonly StringBuilder _log = new();

    /// <param name="upperRam">False for the smaller machine without the upper RAM.</param>
    /// <param name="time">Drives the clock and the frame counter of the machine; without it they follow the real time, however fast the machine runs.</param>
    public HeadlessSession(short[] rom, ISectorStore disk, IHostFiles? hostFiles = null, TimeProvider? time = null, bool upperRam = true)
    {
        Computer = new Computer(new ComputerOptions { Rom = rom, Disk = disk, HostFiles = hostFiles, Time = time ?? TimeProvider.System, UpperRam = upperRam });
        Computer.System.DebugText += text => _log.Append(text);
        Engine = new FastEngine(Computer);
    }

    private readonly record struct KeyPress(int Code, int Character, bool Shift, bool Ctrl, bool Alt);

    public Computer Computer { get; }

    public FastEngine Engine { get; }

    /// <summary>What the kernel wrote to the DEBUG port.</summary>
    public string Log => _log.ToString();

    /// <summary>Keys that the machine has not taken yet.</summary>
    public int KeysWaiting => _typed.Count + Computer.Keyboard.Count;

    /// <summary>Set when the machine was switched off.</summary>
    public bool PoweredOff { get; private set; }

    /// <summary>How often the machine has restarted itself.</summary>
    public int Restarts { get; private set; }

    /// <summary>The 25 lines of the visible text page, without the spaces at their ends.</summary>
    public string Screen => ReadPage(Computer.Video.Start);

    /// <summary>The text of console 0, 1 or 2, visible or not.</summary>
    public string ConsoleText(int console)
    {
        return ReadPage(TextPages + (TextPageSize * console));
    }

    /// <summary>Queues text for the keyboard. \n is Enter; keys are fed as fast as the machine takes them.</summary>
    public void Type(string text)
    {
        foreach (char c in text)
        {
            (int code, int character, bool shift) = KeyMap.For(c);
            _typed.Enqueue(new KeyPress(code, character, shift, false, false));
        }
    }

    public void Press(int keyCode, char character = '\0', bool shift = false, bool ctrl = false, bool alt = false)
    {
        _typed.Enqueue(new KeyPress(keyCode, character, shift, ctrl, alt));
    }

    /// <returns>True when the condition came true; false when the cycles ran out or the machine was switched off.</returns>
    public bool RunUntil(Func<HeadlessSession, bool> condition, long maxCycles = 400_000_000)
    {
        long end = Computer.Cpu.Cycles + maxCycles;
        while (!condition(this))
        {
            if (PoweredOff || Computer.Cpu.Cycles >= end)
            {
                return false;
            }
            FeedKeyboard();
            long before = Computer.Cpu.Cycles;
            StopReason reason = Engine.Run(Math.Min(Slice, end - before));
            if (reason == StopReason.PowerOff)
            {
                PoweredOff = true;
            }
            else if (reason == StopReason.Reset)
            {
                Restarts++;
                Computer.Reset();
                end = Computer.Cpu.Cycles + maxCycles;
            }
            else if (reason == StopReason.Halted && Computer.Cpu.Cycles == before && KeysWaiting == 0)
            {
                return condition(this);     // nothing inside the machine will ever happen again
            }
        }
        return true;
    }

    public bool RunUntilScreenContains(string text, long maxCycles = 400_000_000)
    {
        return RunUntil(session => session.Screen.Contains(text, StringComparison.Ordinal), maxCycles);
    }

    /// <summary>Lets the machine run for a while without waiting for anything.</summary>
    public void RunFor(long cycles)
    {
        RunUntil(_ => false, cycles);
    }

    /// <summary>One key at a time, and only when the last one was taken, so that nothing is ever lost.</summary>
    private void FeedKeyboard()
    {
        if (_typed.Count > 0 && Computer.Keyboard.Count == 0)
        {
            KeyPress key = _typed.Dequeue();
            Computer.Keyboard.Press(key.Code, key.Character, key.Shift, key.Ctrl, key.Alt);
        }
    }

    private string ReadPage(int start)
    {
        StringBuilder screen = new();
        StringBuilder line = new();
        for (int row = 0; row < VideoDevice.Rows; row++)
        {
            line.Clear();
            for (int column = 0; column < VideoDevice.Columns; column++)
            {
                int cell = MemorySystem.VramCentre + start + (2 * ((row * VideoDevice.Columns) + column));
                int character = Computer.Memory.ReadTryte(cell);
                line.Append(character >= 32 ? (char)character : ' ');
            }
            screen.Append(line.ToString().TrimEnd()).Append('\n');
        }
        return screen.ToString();
    }
}
