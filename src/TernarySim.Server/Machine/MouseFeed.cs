using TernarySim.Machine;

namespace TernarySim.Server.Machine;

/// <summary>
/// The mouse port only knows how things are now. A tap sends press and release at the same moment, and the second would wipe out the
/// first before the machine has looked. So after each change of a button the next one waits until the machine has seen it.
/// </summary>
internal sealed class MouseFeed(MouseDevice mouse)
{
    /// <summary>Cycles that a change of a button stands there at least: a program that is woken by it still has to ask for it. 4 ms at 5 MHz.</summary>
    private const long Hold = 20_000;

    /// <summary>With a slow clock that would be too long for the person at the mouse. The kernel takes over a change in fewer cycles.</summary>
    private const long ShortestHold = 1000;

    /// <summary>Nobody may ever read the events of the mouse, as on the bare machine. So many times the hold is enough then.</summary>
    private const int Patience = 5;
    private const int Most = 243;

    private readonly record struct Position(int Column, int Row, int X, int Y, int Buttons, int Wheel);

    private readonly LinkedList<Position> _waiting = new LinkedList<Position>();
    private long _changedAt;
    private bool _holds;

    public bool IsWaiting => _waiting.Count > 0;

    /// <summary>What waited is over, but the mouse outside is where it is: a button that was let go must not stay down.</summary>
    public void Clear()
    {
        if (_waiting.Last is LinkedListNode<Position> last)
        {
            Show(last.Value, 0);
        }
        _waiting.Clear();
        _holds = false;
    }

    public void Move(int column, int row, int x, int y, int buttons, int wheel, long cycles, double hz)
    {
        Position next = new Position(column, row, x, y, buttons, wheel);
        Feed(cycles, hz);
        if (!IsWaiting && !Holds(cycles, hz))
        {
            Show(next, cycles);
            return;
        }
        // Movements only count for where they end. What a button did, and where, stays as it was.
        int before = _waiting.Last?.Previous?.Value.Buttons ?? mouse.Buttons;
        if (_waiting.Last is LinkedListNode<Position> last && ((last.Value.Buttons == buttons && before == buttons) || _waiting.Count >= Most))
        {
            next = next with { Wheel = last.Value.Wheel + wheel };
            _waiting.RemoveLast();
        }
        _waiting.AddLast(next);
    }

    /// <summary>Shows the machine the next change if it is done with the one before.</summary>
    public void Feed(long cycles, double hz)
    {
        while (_waiting.First is LinkedListNode<Position> first && !Holds(cycles, hz))
        {
            _waiting.RemoveFirst();
            Show(first.Value, cycles);
        }
    }

    private void Show(Position p, long cycles)
    {
        if (p.Buttons != mouse.Buttons)
        {
            _holds = true;
            _changedAt = cycles;
        }
        mouse.Update(p.Column, p.Row, p.X, p.Y, p.Buttons, p.Wheel);
    }

    private bool Holds(long cycles, double hz)
    {
        long hold = hz > 0 ? Math.Clamp((long)(hz / 250), ShortestHold, Hold) : Hold;
        long passed = cycles - _changedAt;
        // After a step back or another machine the cycles may be fewer than they were.
        if (_holds && (passed < 0 || passed >= hold * Patience || (passed >= hold && mouse.Events == 0)))
        {
            _holds = false;
        }
        return _holds;
    }
}
