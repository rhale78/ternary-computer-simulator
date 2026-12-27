using System.Globalization;

namespace TernarySim.Server.Network.Gateway;

/// <summary>
/// The ports of this computer that lead to the page of some TernarySim. Whoever reaches such a page has control of that copy, so the gateway must
/// not lead there. Every copy holds a named mutex for each of its ports as long as it runs; nothing has to be sent to a port to find out.
/// </summary>
internal sealed class RunningCopies : IDisposable
{
    private readonly List<Mutex> _held = new List<Mutex>();

    /// <summary>Whether a copy has said that this port is one of its own.</summary>
    public static bool Has(int port)
    {
        try
        {
            if (!Mutex.TryOpenExisting(NameOf(port), out Mutex? found))
            {
                return false;
            }
            found.Dispose();
            return true;
        }
        catch (Exception)
        {
            // Mostly there is one that belongs to another user of this computer. Whatever it is: what cannot be read is closed.
            return true;
        }
    }

    public void Announce(IEnumerable<int> ports)
    {
        foreach (int port in ports.Distinct())
        {
            try
            {
                _held.Add(new Mutex(false, NameOf(port)));
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
            {
                // The name is there already and belongs to another user, which says the same.
            }
        }
    }

    public void Dispose()
    {
        foreach (Mutex mutex in _held)
        {
            mutex.Dispose();
        }
        _held.Clear();
    }

    /// <summary>Global: for all users who are logged on to this computer.</summary>
    private static string NameOf(int port)
    {
        return "Global\\TernarySim-port-" + port.ToString(CultureInfo.InvariantCulture);
    }
}
