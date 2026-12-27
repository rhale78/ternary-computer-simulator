namespace TernarySim.Server.Web;

/// <summary>How many other computers may watch at the same time. Each one costs time for its pictures, and nobody has to say who they are.</summary>
internal sealed class ViewerSeats(int seats)
{
    private int _taken;

    public bool TryTake()
    {
        if (Interlocked.Increment(ref _taken) <= seats)
        {
            return true;
        }
        Interlocked.Decrement(ref _taken);
        return false;
    }

    public void Leave()
    {
        Interlocked.Decrement(ref _taken);
    }
}
