using System.Net;
using Microsoft.AspNetCore.Http;
using TernarySim.Server.Debug;
using TernarySim.Server.Machine;
using TernarySim.Server.Web;

namespace TernarySim.Server.Tests;

/// <summary>Other computers on the local network may look, and nothing else.</summary>
public class WatchingTests
{
    private const string OwnAddress = "192.168.1.20";
    private const string Neighbour = "192.168.1.77";

    [Theory]
    [InlineData("GET", "/")]
    [InlineData("GET", "/assets/index.js")]
    [InlineData("GET", "/api/design")]
    [InlineData("GET", "/api/cells")]
    [InlineData("GET", "/api/cells/STI/transistors")]
    [InlineData("GET", "/api/disassembly")]
    [InlineData("GET", "/api/breakpoints")]
    [InlineData("GET", "/api/variable")]
    [InlineData("GET", "/ws")]
    public void Neighbour_MayLook(string method, string path)
    {
        Assert.Null(Ask(Neighbour, method, path));
    }

    [Theory]
    [InlineData("GET", "/api/files")]
    [InlineData("GET", "/api/file")]
    [InlineData("PUT", "/api/file")]
    [InlineData("DELETE", "/api/file")]
    [InlineData("POST", "/api/folder")]
    [InlineData("GET", "/api/drive")]
    [InlineData("PUT", "/api/drive")]
    [InlineData("POST", "/api/compile")]
    [InlineData("PUT", "/api/breakpoints")]
    [InlineData("GET", "/api/snapshots")]
    [InlineData("POST", "/api/snapshots/1/load")]
    [InlineData("POST", "/api/bench")]
    [InlineData("POST", "/api/capture")]
    [InlineData("PUT", "/api/settings/x")]
    [InlineData("PUT", "/api/network")]
    [InlineData("GET", "/api/gateway")]
    [InlineData("GET", "/api/gateway/log")]
    [InlineData("PUT", "/api/gateway")]
    [InlineData("GET", "/ws/link")]
    [InlineData("GET", "/ws/network")]
    [InlineData("GET", "/api/something/new")]
    public void Neighbour_MayNotTouch(string method, string path)
    {
        Assert.Contains("only be watched", Ask(Neighbour, method, path));
    }

    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.9")]
    [InlineData("172.31.255.1")]
    [InlineData("192.168.7.7")]
    [InlineData("169.254.3.4")]
    [InlineData("::ffff:192.168.1.77")]
    [InlineData("fe80::1")]
    [InlineData("fd12:3456::1")]
    public void LocalNetworks_AreLetIn(string from)
    {
        Assert.Null(Ask(from, "GET", "/"));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("192.169.0.1")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("2001:db8::1")]
    [InlineData(null)]
    public void TheInternet_IsNot(string? from)
    {
        Assert.Contains("local network", Ask(from, "GET", "/"));
    }

    [Fact]
    public void WithoutTheSwitch_NobodyElseGetsAnything()
    {
        Assert.Contains("answers only", Ask(Neighbour, "GET", "/", network: false));
    }

    [Theory]
    [InlineData("evil.example")]
    [InlineData("localhost")]
    [InlineData("192.168.1.99")]
    [InlineData("THISCOMPUTER.evil.example")]
    [InlineData("THISCOMPUTER.local.evil.example")]
    public void AForeignName_IsRefused(string host)
    {
        // A website whose name was pointed at this computer would otherwise read the machine through the visitor's browser.
        Assert.Contains("not to '", Ask(Neighbour, "GET", "/", host: host.Replace("THISCOMPUTER", Environment.MachineName)));
    }

    [Fact]
    public void TheNameOfTheComputer_IsAccepted()
    {
        Assert.Null(Ask(Neighbour, "GET", "/", host: Environment.MachineName.ToLowerInvariant()));
        Assert.Null(Ask(Neighbour, "GET", "/", host: Environment.MachineName + ".local"));
    }

    [Fact]
    public void APageFromElsewhere_CannotWatch()
    {
        Assert.Contains("not accepted", Ask(Neighbour, "GET", "/ws", origin: "http://evil.example"));
        Assert.Null(Ask(Neighbour, "GET", "/ws", origin: $"http://{OwnAddress}:5117"));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    public void ThisComputer_KeepsControl(string from)
    {
        Assert.Null(Ask(from, "PUT", "/api/file", host: "localhost"));
        Assert.Contains("not to 'evil.example'", Ask(from, "GET", "/", host: "evil.example"));
    }

    [Fact]
    public async Task OnlySourcesOfTheSystem_AreShownToOthers()
    {
        string folder = Directory.CreateTempSubdirectory("ternarysim-watch-").FullName;
        try
        {
            string os = Path.Combine(folder, "os");
            string shared = Path.Combine(folder, "share");
            Directory.CreateDirectory(os);
            Directory.CreateDirectory(shared);
            File.WriteAllText(Path.Combine(os, "hello.c"), "int main;\n");
            File.WriteAllText(Path.Combine(os, "sample.c"), "int sample;\n");
            File.WriteAllText(Path.Combine(shared, "SAMPLE.C"), "int sample;\r\n");
            File.WriteAllText(Path.Combine(shared, "MINE.C"), "int secret;\n");
            SourceStore store = new SourceStore(os, new SharedFolder(shared), () => null);
            Assert.True((await store.Load(@"C:\BIN\HELLO.EXE", "hello.c"))!.IsSystem);
            // A copy of a sample is no secret, a changed one is.
            Assert.True((await store.Load(@"H:\SAMPLE.EXE", "sample.c"))!.IsSystem);
            Assert.False((await store.Load(@"H:\MINE.EXE", "mine.c"))!.IsSystem);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>To the server everybody behind a proxy or a tunnel on this computer looks like this computer, which has control.</summary>
    [Theory]
    [InlineData("X-Forwarded-For", "8.8.8.8")]
    [InlineData("X-Forwarded-Host", "machine.example")]
    [InlineData("X-Real-IP", "8.8.8.8")]
    [InlineData("Forwarded", "for=8.8.8.8")]
    public void WhatComesThroughAProxy_IsRefused(string header, string value)
    {
        Assert.Contains("proxy", Ask("127.0.0.1", "GET", "/", host: "localhost", header: (header, value)));
        Assert.Contains("proxy", Ask("127.0.0.1", "PUT", "/api/file", host: "localhost", header: (header, value), network: false));
        // A neighbour may look only, whatever way it comes. The proxy of a school adds such a header.
        Assert.Null(Ask(Neighbour, "GET", "/", header: (header, value)));
    }

    [Fact]
    public void ManyMayWatch_ButNotAnyNumber()
    {
        ViewerSeats seats = new ViewerSeats(2);
        Assert.True(seats.TryTake());
        Assert.True(seats.TryTake());
        Assert.False(seats.TryTake());
        Assert.False(seats.TryTake());
        seats.Leave();
        Assert.True(seats.TryTake());
        Assert.False(seats.TryTake());
    }

    /// <summary>The message of a fault can name folders of this computer.</summary>
    [Fact]
    public void AFault_IsExplainedToThisComputerOnly()
    {
        Exception fault = new IOException(@"Cannot read C:\Users\someone\x");
        Assert.Equal(fault.Message, Watching.TextOf(fault, IPAddress.Loopback));
        Assert.DoesNotContain("someone", Watching.TextOf(fault, IPAddress.Parse(Neighbour)));
        Assert.DoesNotContain("someone", Watching.TextOf(fault, null));
    }

    private static string? Ask(
        string? from, string method, string path, string host = OwnAddress, string? origin = null, bool network = true, (string Name, string Value)? header = null)
    {
        DefaultHttpContext context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = from is null ? null : IPAddress.Parse(from);
        context.Connection.LocalIpAddress = IPAddress.Parse(OwnAddress);
        context.Connection.LocalPort = 5117;
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.Host = new HostString(host, 5117);
        if (origin is not null)
        {
            context.Request.Headers.Origin = origin;
        }
        if (header is (string name, string value))
        {
            context.Request.Headers[name] = value;
        }
        return new RequestGuard([], network).Check(context.Request);
    }
}
