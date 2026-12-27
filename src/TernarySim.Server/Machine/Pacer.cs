namespace TernarySim.Server.Machine;

/// <summary>Turns passing time into clock cycles that are due.</summary>
public sealed class Pacer
{
    /// <summary>Time that could not be used is forgotten beyond this, so the machine never races to catch up.</summary>
    private const double MaxDebtSeconds = 0.05;

    /// <summary>With a slow clock a cycle that comes a little late must not make the following ones late as well.</summary>
    private const double MaxSlowDebt = 1.5;

    private double _hz = 1;
    private double _last;
    private double _credit;

    /// <param name="hz">Cycles per second, more than 0.</param>
    /// <param name="now">Seconds on any steady clock.</param>
    public void Start(double hz, double now)
    {
        _hz = hz;
        _last = now;
        _credit = 0;
    }

    /// <summary>Cycles that should have run by now and have not.</summary>
    public long Due(double now)
    {
        _credit = Math.Min(_credit + ((now - _last) * _hz), Math.Max(MaxSlowDebt, MaxDebtSeconds * _hz));
        _last = now;
        return Math.Max(0, (long)Math.Floor(_credit + 1e-6));
    }

    /// <summary>Reports cycles that ran. More than were due makes the next ones wait.</summary>
    public void Used(long cycles)
    {
        _credit -= cycles;
    }

    /// <summary>Drops an advance: cycles that ran ahead of time need not be waited for.</summary>
    public void Forgive()
    {
        _credit = Math.Max(0, _credit);
    }

    /// <summary>Seconds until this many more cycles are due.</summary>
    public double UntilNext(long cycles = 1)
    {
        return Math.Max(0, (cycles - _credit) / _hz);
    }
}
