namespace TernarySim.Server.Network.Gateway;

/// <summary>So and so much in a second, and a reserve that fills up while nothing is used. May be used from any thread.</summary>
internal sealed class Budget
{
    private readonly Lock _gate = new Lock();
    private readonly double _perSecond;
    private readonly double _reserve;
    private readonly TimeProvider _time;
    private double _left;
    private long _filled;

    public Budget(double perSecond, double reserve, TimeProvider time)
    {
        _perSecond = perSecond;
        _reserve = reserve;
        _time = time;
        _left = reserve;
        _filled = time.GetTimestamp();
    }

    /// <summary>For those who are refused when there is not enough.</summary>
    public bool TryTake(double amount)
    {
        lock (_gate)
        {
            Fill();
            if (_left < amount)
            {
                return false;
            }
            _left -= amount;
            return true;
        }
    }

    /// <summary>For those who can wait: takes it in any case.</summary>
    /// <returns>How long to wait before going on, so that the speed is kept.</returns>
    public TimeSpan Take(double amount)
    {
        lock (_gate)
        {
            Fill();
            _left -= amount;
            return _left >= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(-_left / _perSecond);
        }
    }

    private void Fill()
    {
        long now = _time.GetTimestamp();
        _left = Math.Min(_left + (_time.GetElapsedTime(_filled, now).TotalSeconds * _perSecond), _reserve);
        _filled = now;
    }
}
