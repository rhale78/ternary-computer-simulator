using System.ComponentModel;
using System.Diagnostics;

namespace TernarySim.Server.Tests;

/// <summary>What happens once when the server starts, on computers of every kind.</summary>
public sealed class ProgramStartTests
{
    /// <summary>A Linux without a desktop has no program that opens a page. The server has to go on all the same.</summary>
    [Fact]
    public void Without_a_browser_the_address_is_said()
    {
        StringWriter said = new StringWriter();
        BrowserStart.Open("http://localhost:5117", said, (ProcessStartInfo _) => throw new Win32Exception(2));
        Assert.Contains("http://localhost:5117", said.ToString());
    }

    [Fact]
    public void With_a_browser_nothing_is_said()
    {
        StringWriter said = new StringWriter();
        ProcessStartInfo? seen = null;
        BrowserStart.Open("http://localhost:5117", said, (ProcessStartInfo start) =>
        {
            seen = start;
            return null;
        });
        Assert.Equal("http://localhost:5117", seen?.FileName);
        Assert.True(seen?.UseShellExecute);
        Assert.Equal("", said.ToString());
    }

    /// <summary>Drive C can hold what is private. On a computer with several users the others must not read them.</summary>
    [Fact]
    public async Task A_new_data_folder_belongs_to_its_user_alone()
    {
        await using TestServer server = await TestServer.Start();
        if (OperatingSystem.IsWindows())
        {
            // There the folder has the rights of the one it lies in.
            return;
        }
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(server.Folder, "data")));
    }
}
