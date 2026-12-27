using TernarySim.Server.Debug;

namespace TernarySim.Server.Machine;

/// <summary>
/// Reads the symbols of programs that were loaded, and looks a few times more whether they came or changed later. Any
/// program can report as many loads as it likes, so there is one worker for all of them and a short list, not a task for each.
/// </summary>
/// <param name="read">Reads and passes on the symbols, unless their text is still the known one. Gives back what marks the text known now.</param>
internal sealed class SymbolWatch(Func<ProgramImage, string?, string?> read) : IDisposable
{
    /// <summary>As many as the debugger keeps in its list; the oldest is given up for a new one.</summary>
    public const int MostPrograms = DebugInfo.MaxImages;

    /// <summary>
    /// When the symbols of a program are read again, in milliseconds after the time before. The kernel writes changed files
    /// back half a second to five seconds late, so right after CC the disk can still hold no symbols or old ones.
    /// </summary>
    private static readonly int[] Checks = [1000, 2000, 4000];

    private sealed class Entry
    {
        public required ProgramImage Image { get; init; }

        public required int Pid { get; init; }

        public string? Known { get; set; }

        /// <summary>Number of the check in <see cref="Checks"/> that comes next.</summary>
        public int Next { get; set; }

        public long DueAt { get; set; }
    }

    private readonly Lock _gate = new Lock();
    private readonly List<Entry> _entries = new List<Entry>();
    private readonly SemaphoreSlim _news = new SemaphoreSlim(0);
    private bool _working;
    private bool _stopped;

    /// <summary>Starts with this program. An earlier one with the same process number is gone, so it is not followed any more.</summary>
    /// <param name="image">The program.</param>
    /// <param name="pid">Its process number.</param>
    /// <param name="known">What marks the text that was read already.</param>
    /// <param name="isRead">The first reading has been done. Otherwise it is done at once.</param>
    public void Follow(ProgramImage image, int pid, string? known, bool isRead)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }
            _entries.RemoveAll((Entry e) => e.Pid == pid);
            if (_entries.Count >= MostPrograms)
            {
                _entries.RemoveAt(0);
            }
            long now = Environment.TickCount64;
            _entries.Add(new Entry { Image = image, Pid = pid, Known = known, DueAt = isRead ? now + Checks[0] : now });
            if (!_working)
            {
                _working = true;
                _ = Task.Run(Work);
            }
            else if (_news.CurrentCount == 0)
            {
                _news.Release();
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _stopped = true;
            _entries.Clear();
            _news.Release();
        }
    }

    /// <summary>Runs as long as there is something to look at.</summary>
    private async Task Work()
    {
        while (true)
        {
            Entry? entry;
            long wait;
            lock (_gate)
            {
                entry = _entries.MinBy((Entry e) => e.DueAt);
                if (entry is null)
                {
                    _working = false;
                    return;
                }
                wait = entry.DueAt - Environment.TickCount64;
            }
            if (wait > 0)
            {
                await _news.WaitAsync((int)wait);
                continue;
            }
            string? known = read(entry.Image, entry.Known);
            lock (_gate)
            {
                entry.Known = known;
                if (entry.Next < Checks.Length)
                {
                    entry.DueAt = Environment.TickCount64 + Checks[entry.Next++];
                }
                else
                {
                    _entries.Remove(entry);
                }
            }
        }
    }
}
