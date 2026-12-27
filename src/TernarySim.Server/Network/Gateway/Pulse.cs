using System.Threading.Channels;

namespace TernarySim.Server.Network.Gateway;

/// <summary>One waits until others say that something has changed. What is said while nobody waits is not lost, and counts once.</summary>
internal sealed class Pulse
{
    private readonly Channel<bool> _news = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Set()
    {
        _news.Writer.TryWrite(true);
    }

    public ValueTask<bool> Wait(CancellationToken stop)
    {
        return _news.Reader.ReadAsync(stop);
    }
}
