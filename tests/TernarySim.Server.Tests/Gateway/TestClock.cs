namespace TernarySim.Server.Tests.Gateway;

/// <summary>Time that passes only when the test says so. Waiting with it ends at once and moves it on.</summary>
internal sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow()
    {
        return Now;
    }

    public override long GetTimestamp()
    {
        return Now.UtcTicks;
    }
}
