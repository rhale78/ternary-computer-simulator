using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using TernarySim.Server.Link;
using TernarySim.Server.Web;
using TernarySim.Storage;

namespace TernarySim.Server.Tests;

/// <summary>The serial link at bad moments: requests while the server starts or stops, calls that fail, lines that never come up.</summary>
public sealed class LinkFaultTests
{
    /// <summary>The higher port, so that the link takes a call from the other side while it calls there itself.</summary>
    private const int Own = 5000;

    private const int Far = 4000;

    [Fact]
    public async Task A_choice_that_comes_before_the_start_is_dialed_only_once()
    {
        await using LinkBench bench = new LinkBench();
        bench.Link.Choose(Cable(Far));
        bench.Link.Start(Own);
        await Until(() => !bench.Pauses.IsEmpty, "a call");
        await Task.Delay(300);
        // Nobody gets past the first pause here, so there are as many pauses as dialers.
        Assert.Single(bench.Pauses);
        Assert.Equal(new string[] { "5000" }, bench.Callers);
        Assert.Equal(Far, (await bench.Status()).Port);

        bench.Link.Choose(new LinkChoice(LinkChoice.None));
        bench.Turns.Release(5);
        await Task.Delay(300);
        Assert.Single(bench.Callers);
    }

    [Fact]
    public async Task A_cable_to_itself_that_was_chosen_before_the_start_is_taken_out_again()
    {
        await using LinkBench bench = new LinkBench();
        bench.Link.Choose(Cable(Own));
        bench.Link.Start(Own);
        await Task.Delay(300);
        LinkStatus status = await bench.Status();
        Assert.Equal(("none", "none"), (status.Kind, status.State));
        Assert.Contains("itself", status.Note);
        Assert.Empty(bench.Callers);
    }

    /// <summary>The start sets the plug to what was saved. A line that was there before would look connected and carry nothing.</summary>
    [Fact]
    public async Task A_call_that_comes_before_the_start_is_told_to_try_again()
    {
        await using LinkBench bench = new LinkBench();
        Task<WebSocket> broken = Task.FromException<WebSocket>(new IOException("The call was accepted."));
        ApiException refusal = await Assert.ThrowsAsync<ApiException>(() => bench.Link.Accept(Call(Far, broken)));
        Assert.Equal(StatusCodes.Status409Conflict, refusal.Status);
        bench.Link.Start(Own);
        await Assert.ThrowsAsync<IOException>(() => bench.Link.Accept(Call(Far, broken)));
    }

    [Fact]
    public async Task A_call_that_fails_in_the_moment_of_the_shutdown_does_not_disturb_it()
    {
        await using LinkBench bench = new LinkBench();
        bench.Answer = (int _, HttpRequestMessage _, CancellationToken _) =>
        {
            bench.Stop.Cancel();
            throw new HttpRequestException(HttpRequestError.ConnectionError);
        };
        bench.Link.Start(Own);
        bench.Link.Choose(Cable(Far));
        await Until(() => !bench.Callers.IsEmpty, "a call");
        await bench.Link.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_line_that_never_came_up_does_not_keep_the_dialer_waiting(bool replacedByAnother)
    {
        await using LinkBench bench = new LinkBench();
        bench.Link.Start(Own);
        bench.Link.Choose(Cable(Far));
        await Until(() => bench.Pauses.Count == 1, "the first call");

        TaskCompletionSource<WebSocket> socket = new TaskCompletionSource<WebSocket>();
        Task call = bench.Link.Accept(Call(Far, socket.Task));
        bench.Turns.Release(5);
        // Now the dialer finds the line of the other side and waits for its end.
        await Task.Delay(300);
        Assert.Single(bench.Callers);
        if (replacedByAnother)
        {
            await Assert.ThrowsAsync<IOException>(() => bench.Link.Accept(Call(Far, Task.FromException<WebSocket>(new IOException("gone")))));
        }
        socket.SetException(new IOException("gone"));
        await Assert.ThrowsAsync<IOException>(() => call);
        await Until(() => bench.Callers.Count >= 2, "another call");
    }

    [Fact]
    public async Task The_pause_between_calls_grows_up_to_a_limit_and_starts_anew_with_a_new_choice()
    {
        await using LinkBench bench = new LinkBench();
        bench.Link.Start(Own);
        bench.Turns.Release(5);
        bench.Link.Choose(Cable(Far));
        await Until(() => bench.Pauses.Count == 6, "six calls");
        Assert.Equal(new double[] { 1, 2, 4, 5, 5, 5 }, bench.Pauses.Select((TimeSpan p) => p.TotalSeconds));

        bench.Link.Choose(Cable(Far + 1));
        await Until(() => bench.Pauses.Count == 7, "a call to the new port");
        Assert.Equal(1, bench.Pauses.Last().TotalSeconds);
    }

    [Fact]
    public async Task The_pause_between_calls_starts_anew_after_a_connection()
    {
        await using LinkBench bench = new LinkBench();
        TestServer far = await TestServer.Start();
        using HttpMessageInvoker real = new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false });
        bench.Answer = (int call, HttpRequestMessage request, CancellationToken stop) =>
            call <= 3 ? throw new HttpRequestException(HttpRequestError.ConnectionError) : real.SendAsync(request, stop);
        bench.Link.Start(Own);
        bench.Turns.Release(3);
        bench.Link.Choose(Cable(far.Http.BaseAddress!.Port));
        await Until(async () => (await bench.Status()).State == "connected", "a connection");
        await far.DisposeAsync();
        await Until(() => bench.Pauses.Count == 4, "the end of the connection");
        Assert.Equal(new double[] { 1, 2, 4, 1 }, bench.Pauses.Select((TimeSpan p) => p.TotalSeconds));
    }

    [Fact]
    public async Task What_a_new_choice_replaces_is_disposed()
    {
        await using LinkBench bench = new LinkBench();
        bench.Link.Start(Own);
        bench.Link.Choose(Cable(Far));
        FieldInfo field = typeof(SerialLink).GetField("_dialing", BindingFlags.Instance | BindingFlags.NonPublic)!;
        CancellationTokenSource first = (CancellationTokenSource)field.GetValue(bench.Link)!;
        bench.Link.Choose(new LinkChoice(LinkChoice.None));
        Assert.True(first.IsCancellationRequested);
        Assert.Throws<ObjectDisposedException>(() => first.Token);
    }

    private static LinkChoice Cable(int port)
    {
        return new LinkChoice(LinkChoice.Cable, port);
    }

    private static Task Until(Func<bool> condition, string what)
    {
        return Until(() => Task.FromResult(condition()), what);
    }

    private static async Task Until(Func<Task<bool>> condition, string what)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < end, $"It waited in vain for {what}.");
            await Task.Delay(20);
        }
    }

    /// <summary>A call from another TernarySim. Whether its WebSocket comes up, and when, is up to the test.</summary>
    private static HttpContext Call(int port, Task<WebSocket> socket)
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Request.Headers["X-TernarySim-Link"] = port.ToString();
        context.Request.Headers["Sec-WebSocket-Protocol"] = "ternarysim-link-1";
        context.Features.Set<IHttpWebSocketFeature>(new Upgrade(socket));
        return context;
    }

    private sealed class Upgrade(Task<WebSocket> socket) : IHttpWebSocketFeature
    {
        public bool IsWebSocketRequest => true;

        public Task<WebSocket> AcceptAsync(WebSocketAcceptContext context)
        {
            return socket;
        }
    }

    /// <summary>A link without a server. The network and the pauses between the calls are in the hands of the test.</summary>
    private sealed class LinkBench : IAsyncDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-link-").FullName;
        private readonly HostBench _machine = new HostBench();
        private readonly AppDatabase _database;

        public LinkBench()
        {
            _database = new AppDatabase(Path.Combine(_folder, "link.db"));
            Link = new SerialLink(_machine.Host, _database, Stop.Token, new Network(this), Pause);
        }

        public SerialLink Link { get; }

        /// <summary>Stands for the server that shuts down.</summary>
        public CancellationTokenSource Stop { get; } = new CancellationTokenSource();

        /// <summary>What becomes of a call, by its number from 1. At first nothing answers.</summary>
        public Func<int, HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Answer { get; set; } =
            (int _, HttpRequestMessage _, CancellationToken _) => throw new HttpRequestException(HttpRequestError.ConnectionError);

        /// <summary>The port that each call gave as its own.</summary>
        public ConcurrentQueue<string> Callers { get; } = new ConcurrentQueue<string>();

        /// <summary>All pauses that have begun.</summary>
        public ConcurrentQueue<TimeSpan> Pauses { get; } = new ConcurrentQueue<TimeSpan>();

        /// <summary>Each pause takes one of these to end.</summary>
        public SemaphoreSlim Turns { get; } = new SemaphoreSlim(0);

        public async Task<LinkStatus> Status()
        {
            Task<LinkStatus> status = Link.Describe();
            _machine.Host.Tick();
            return await status;
        }

        public async ValueTask DisposeAsync()
        {
            await Link.DisposeAsync();
            _machine.Dispose();
            _database.Dispose();
            Directory.Delete(_folder, true);
        }

        private async Task Pause(TimeSpan length, CancellationToken stop)
        {
            Pauses.Enqueue(length);
            await Turns.WaitAsync(stop);
            // A semaphore still lets somebody through who was cancelled a moment before. A real pause does not.
            stop.ThrowIfCancellationRequested();
        }

        private sealed class Network(LinkBench bench) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
            {
                bench.Callers.Enqueue(request.Headers.GetValues("X-TernarySim-Link").Single());
                return bench.Answer(bench.Callers.Count, request, stop);
            }
        }
    }
}
