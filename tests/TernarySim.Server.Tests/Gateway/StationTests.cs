using System.Net.WebSockets;
using System.Text.Json;
using TernarySim.Core.Binary;
using TernarySim.Machine;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>The gateway as station 14 of the simulated network: with whole servers, whose chips send and receive the frames.</summary>
public class StationTests
{
    private static readonly GatewayRules On = GatewayRules.Default with { On = true };

    [Fact]
    public async Task Without_a_cable_the_machine_is_station_1_as_long_as_the_gateway_is_on()
    {
        await using TestServer server = await TestServer.Start();
        Assert.Equal(0, await NetworkTests.Station(server));
        server.Server.Gateway.Apply(On);
        Assert.Equal(1, await NetworkTests.Station(server));
        JsonElement network = await server.Get("/api/network");
        Assert.Equal(("none", "none", 1), (network.GetProperty("kind").GetString(), network.GetProperty("state").GetString(), network.GetProperty("station").GetInt32()));
        await AssertEcho(server, 1);
        server.Server.Gateway.Apply(GatewayRules.Default);
        Assert.Equal(0, await NetworkTests.Station(server));
    }

    [Fact]
    public async Task Everybody_at_the_switch_reaches_it()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.PlugIn(b, a, 2);
        a.Server.Gateway.Apply(On);
        Assert.Equal(1, await NetworkTests.Station(a));
        await AssertEcho(a, 1);
        await AssertEcho(b, 2);
        // The answer to station 2 was not heard by station 1.
        Assert.Equal(1, (await a.Get("/api/network")).GetProperty("received").GetInt64());
        // Switching it off changes nothing for the network.
        a.Server.Gateway.Apply(GatewayRules.Default);
        Assert.Equal(1, await NetworkTests.Station(a));
        await NetworkTests.Emit(b, 1, 7);
        Assert.Equal(new short[] { 1, 2, 7 }, await NetworkTests.Take(a));
    }

    /// <summary>Only the switch has a gateway: what is set at a plug has no effect as long as it is plugged in.</summary>
    [Fact]
    public async Task The_gateway_of_a_plug_rests()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.PlugIn(b, a, 2);
        b.Server.Gateway.Apply(On);
        Assert.Equal(2, await NetworkTests.Station(b));
        await NetworkTests.Emit(b, 14, 4, 4, 1);
        await NetworkTests.Emit(b, 14, Echo(2)[2..]);
        await NetworkTests.Emit(a, 2, 9);
        Assert.Equal(new short[] { 2, 1, 9 }, await NetworkTests.Take(b));
        Assert.Equal(1, (await b.Get("/api/network")).GetProperty("received").GetInt64());
        // Without the plug it is there again.
        await NetworkTests.Choose(b, """{"kind":"none"}""");
        Assert.Equal(1, await NetworkTests.Station(b));
        await AssertEcho(b, 1);
    }

    /// <summary>A copy that is locked off must not get out through the switch of another one. Machines still reach each other. (Review of 2026-12-26.)</summary>
    [Fact]
    public async Task A_locked_copy_does_not_use_the_gateway_of_another_switch()
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start((ServerOptions o) => o with { NoInternet = true });
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.PlugIn(b, a, 2);
        a.Server.Gateway.Apply(On);
        await NetworkTests.Emit(b, 14, Echo(2)[2..]);
        await NetworkTests.Emit(b, 1, 7);
        Assert.Equal(new short[] { 1, 2, 7 }, await NetworkTests.Take(a));
        await NetworkTests.Emit(a, 2, 9);
        Assert.Equal(new short[] { 2, 1, 9 }, await NetworkTests.Take(b));
        Assert.Equal(1, (await b.Get("/api/network")).GetProperty("received").GetInt64());
    }

    /// <summary>Answers come in while the machine thread is busy with something long.</summary>
    [Fact]
    public async Task Only_256_frames_wait_for_a_machine_that_stands_still()
    {
        await using TestServer server = await TestServer.Start();
        server.Server.Gateway.Apply(On);
        await NetworkTests.Station(server);
        using ManualResetEventSlim standing = new ManualResetEventSlim();
        server.Server.Host.Post(() => standing.Wait(TimeSpan.FromSeconds(20)));
        for (int i = 0; i < 300; i++)
        {
            server.Server.Network.FromGateway([1, 14, 4, 4, 0]);
        }
        standing.Set();
        // The cable keeps 81 of the 256 and drops the others; 44 never got there.
        Assert.Equal(256 - 81, await server.Server.Host.Ask(() => server.Server.Host.Computer.Network.Cable.Dropped));
        Assert.Equal(300 - 81, (await server.Get("/api/network")).GetProperty("errors").GetInt64());
        // Then there is room again.
        server.Server.Network.FromGateway([1, 14, 4, 4, 0]);
        Assert.Equal(256 - 81 + 1, await server.Server.Host.Ask(() => server.Server.Host.Computer.Network.Cable.Dropped));
    }

    [Fact]
    public async Task Off_it_says_nothing()
    {
        await using TestServer a = await TestServer.Start();
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.Emit(a, 14, Echo(1)[2..]);
        a.Server.Gateway.Apply(On);
        a.Server.Gateway.Apply(GatewayRules.Default);
        await NetworkTests.Emit(a, 14, Echo(1)[2..]);
        await Task.Delay(200);
        Assert.Equal(0, (await a.Get("/api/network")).GetProperty("received").GetInt64());
    }

    /// <summary>A program that plugs in and claims to be the gateway is not passed on to anybody, whether the gateway is on or not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nobody_else_can_be_station_14(bool on)
    {
        await using TestServer a = await TestServer.Start();
        await using TestServer b = await TestServer.Start();
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        await NetworkTests.PlugIn(b, a, 2);
        if (on)
        {
            a.Server.Gateway.Apply(On);
        }
        using ClientWebSocket stranger = await NetworkTests.Call(a, 4999, 3);
        foreach (short to in (short[])[0, 1, 2, 14])
        {
            await NetworkTests.Send(stranger, NetworkTests.Checked([to, 14, .. Echo(3)[2..]]));
        }
        // What came after them arrives, so they would have, too.
        await NetworkTests.Send(stranger, NetworkTests.Checked(1, 3, 5));
        await NetworkTests.Send(stranger, NetworkTests.Checked(2, 3, 6));
        Assert.Equal(new short[] { 1, 3, 5 }, await NetworkTests.Take(a));
        Assert.Equal(new short[] { 2, 3, 6 }, await NetworkTests.Take(b));
    }

    /// <summary>The address in a datagram has to be the one of the station that sent it.</summary>
    [Fact]
    public async Task A_station_cannot_speak_for_another()
    {
        await using TestServer a = await TestServer.Start();
        await NetworkTests.Choose(a, """{"kind":"switch"}""");
        a.Server.Gateway.Apply(On);
        using ClientWebSocket caller = await NetworkTests.Call(a, 4999, 2);
        await NetworkTests.Send(caller, NetworkTests.Checked([14, 2, .. Echo(1)[2..]]));
        await NetworkTests.Send(caller, NetworkTests.Checked([14, 2, .. Echo(2)[2..]]));
        byte[] message = new byte[2000];
        WebSocketReceiveResult first = await caller.ReceiveAsync(message, CancellationToken.None);
        short[] frame = [.. Enumerable.Range(0, first.Count / 2).Select((int i) => BitConverter.ToInt16(message, 2 * i))];
        AssertReply(frame[..^1], 2);
        Assert.Equal(0, (await a.Get("/api/network")).GetProperty("received").GetInt64());
    }

    private static async Task AssertEcho(TestServer server, int station)
    {
        await NetworkTests.Emit(server, 14, Echo(station)[2..]);
        AssertReply(await NetworkTests.Take(server), station);
    }

    private static void AssertReply(short[] frame, int station)
    {
        Assert.Equal(new short[] { (short)station, 14, 4, 4 }, frame[..4]);
        Assert.Equal(IpReading.Good, IpPacket.Read(Codings.FromPacked(frame.AsSpan(4)), out IpPacket? packet));
        Assert.Equal((Ip4.Gateway, Ip4.OfStation(station)), (packet!.Source, packet.Destination));
        IcmpMessage answer = IcmpMessage.Read(packet.Content)!;
        Assert.Equal((IcmpMessage.EchoReply, 0x00070001u), (answer.Type, answer.Rest));
        Assert.Equal("hello"u8.ToArray(), answer.Data);
    }

    /// <summary>An echo request from a station to the gateway, without the check.</summary>
    private static short[] Echo(int station)
    {
        byte[] echo = new IcmpMessage(IcmpMessage.EchoRequest, 0, 0x00070001, "hello"u8.ToArray()).Write();
        return [14, (short)station, 4, 4, .. Codings.ToPacked(new IpPacket(IpPacket.Icmp, Ip4.OfStation(station), Ip4.Gateway, 64, echo).Write(1))];
    }
}
