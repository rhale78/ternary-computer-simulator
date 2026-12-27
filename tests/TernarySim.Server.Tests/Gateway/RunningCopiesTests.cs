using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using TernarySim.Server.Network.Gateway;

namespace TernarySim.Server.Tests.Gateway;

/// <summary>How the copies on this computer tell each other which ports are theirs.</summary>
public class RunningCopiesTests
{
    [Fact]
    public async Task A_port_is_known_as_long_as_its_server_runs()
    {
        int port = FreePort();
        Assert.False(RunningCopies.Has(port));
        await using (await TestServer.Start((ServerOptions o) => o with { Port = port }))
        {
            Assert.True(RunningCopies.Has(port));
        }
        Assert.False(RunningCopies.Has(port));
    }

    /// <summary>With a fixed port it is told before the server listens, so a start that fails has to take it back.</summary>
    [Fact]
    public async Task A_failed_start_leaves_nothing_behind()
    {
        using TcpListener other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        int port = ((IPEndPoint)other.LocalEndpoint).Port;
        string folder = Directory.CreateTempSubdirectory("ternarysim-copies-").FullName;
        await using TernaryServer server = TernaryServer.Create(new ServerOptions
        {
            Port = port, DataFolder = folder, OsFolder = folder, WebFolder = folder, OpenBrowser = false, LogToFile = false, WithMachine = false,
        });
        bool wasTold = false;
        server.Starting = () => wasTold = RunningCopies.Has(port);
        await Assert.ThrowsAnyAsync<IOException>(server.Start);
        Assert.True(wasTold);
        Assert.False(RunningCopies.Has(port));
    }

    /// <summary>What cannot be read counts as a copy.</summary>
    [WindowsFact]
    [SupportedOSPlatform("windows")]
    public void What_may_not_be_read_is_closed()
    {
        int port = FreePort();
        MutexSecurity nobody = new MutexSecurity();
        nobody.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), MutexRights.FullControl, AccessControlType.Deny));
        using Mutex locked = MutexAcl.Create(false, $"Global\\TernarySim-port-{port}", out bool _, nobody);
        Assert.True(RunningCopies.Has(port));
    }

    private static int FreePort()
    {
        using TcpListener unused = new TcpListener(IPAddress.Loopback, 0);
        unused.Start();
        return ((IPEndPoint)unused.LocalEndpoint).Port;
    }
}
