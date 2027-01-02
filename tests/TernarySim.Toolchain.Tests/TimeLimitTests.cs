namespace TernarySim.Toolchain.Tests;

/// <summary>On a loaded computer all threads of the pool may be busy for minutes. A limit must not wait for one of them.</summary>
public sealed class TimeLimitTests
{
    [Fact]
    public void The_time_ends_without_a_thread_of_the_pool()
    {
        using TimeLimit limit = new TimeLimit(TimeSpan.FromMilliseconds(50));
        using ManualResetEventSlim cancelled = new ManualResetEventSlim();
        bool ofThePool = true;
        using CancellationTokenRegistration _ = limit.Token.Register(() =>
        {
            ofThePool = Thread.CurrentThread.IsThreadPoolThread;
            cancelled.Set();
        });
        Assert.True(cancelled.Wait(TimeSpan.FromSeconds(30)));
        Assert.False(ofThePool);
        Assert.True(limit.IsOver);
    }

    [Fact]
    public void Work_that_is_done_in_time_is_not_cancelled()
    {
        CancellationToken token;
        using (TimeLimit limit = new TimeLimit(TimeSpan.FromMinutes(5)))
        {
            token = limit.Token;
            Assert.False(limit.IsOver);
        }
        Assert.False(token.IsCancellationRequested);
    }

    [Fact]
    public void Somebody_else_can_end_the_work_earlier()
    {
        using CancellationTokenSource other = new CancellationTokenSource();
        using TimeLimit limit = new TimeLimit(TimeSpan.FromMinutes(5), other.Token);
        other.Cancel();
        Assert.True(limit.Token.IsCancellationRequested);
        Assert.False(limit.IsOver);
    }
}
