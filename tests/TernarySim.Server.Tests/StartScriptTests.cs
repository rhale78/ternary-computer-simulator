using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace TernarySim.Server.Tests;

/// <summary>
/// start.ps1 on Windows and start.sh elsewhere, in a folder of their own with a blank in its name and with stand-ins for dotnet, node and npm
/// that write down how they were called. Both scripts have the same options and say the same things.
/// </summary>
public sealed class StartScriptTests : IDisposable
{
    private readonly string _temp = Directory.CreateTempSubdirectory("tern start ").FullName;
    private readonly string _tools;
    private readonly string _root;
    private readonly int _port = FreePort();

    public StartScriptTests()
    {
        _tools = Path.Combine(_temp, "tools");
        _root = Path.Combine(_temp, "a copy");
        string repository = Repository();
        Directory.CreateDirectory(_tools);
        Directory.CreateDirectory(Path.Combine(_root, "web", "src"));
        Directory.CreateDirectory(Path.Combine(_root, "web", "public"));
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        Directory.CreateDirectory(Path.Combine(_root, "tools", "book"));
        foreach (string name in (string[])["start.ps1", "start.sh", "global.json"])
        {
            File.Copy(Path.Combine(repository, name), Path.Combine(_root, name));
        }
        foreach (string name in (string[])["index.html", "package.json", "package-lock.json"])
        {
            File.WriteAllText(Path.Combine(_root, "web", name), "{}");
        }
        Tool("dotnet", "11.0.101");
        Tool("node", "v24.1.0");
        Tool("npm", "11.0.0");
    }

    private string Calls => File.Exists(Path.Combine(_temp, "calls.txt")) ? File.ReadAllText(Path.Combine(_temp, "calls.txt")).Replace("\"", "") : "";

    public void Dispose()
    {
        Directory.Delete(_temp, true);
    }

    [Fact]
    public void The_first_start_fetches_builds_and_runs()
    {
        (int code, string text) = Start("-NoBrowser");
        Assert.True(code == 0, text);
        string web = Path.Combine(_root, "web");
        Assert.Contains($"npm --prefix {web} ci", Calls);
        Assert.Contains($"npm --prefix {web} run --silent build", Calls);
        Assert.Contains($"dotnet run --project {Path.Combine(_root, "src", "TernarySim.Server")} -c Release -- --port {_port} --no-browser", Calls.Replace('/', Path.DirectorySeparatorChar));
        Assert.DoesNotContain("--network", Calls);
        Assert.DoesNotContain("--no-internet", Calls);
    }

    [Fact]
    public void The_gateway_can_be_locked_off()
    {
        UpToDate();
        (int code, string text) = Start("-NoBrowser", "-NoInternet");
        Assert.True(code == 0, text);
        Assert.Contains("--no-internet", Calls);
        Assert.Contains("cannot reach the internet", text);
    }

    /// <summary>The running one may have been started without the lock. Whoever asks for it must not believe that it is there.</summary>
    [Fact]
    public async Task A_running_one_is_not_taken_for_a_locked_one()
    {
        await using TestServer server = await TestServer.Start((ServerOptions o) => o with { Port = _port });
        (int code, string text) = Start("-NoBrowser", "-NoInternet");
        Assert.Equal(1, code);
        Assert.Contains("already", text);
        Assert.Contains("-NoInternet", text);
    }

    [Fact]
    public void What_is_up_to_date_is_not_built_again()
    {
        UpToDate();
        Assert.Equal(0, Start("-NoBrowser").Code);
        Assert.DoesNotContain("npm --prefix", Calls);
        Assert.Equal(0, Start("-NoBrowser", "-Rebuild", "-Network").Code);
        Assert.Contains("run --silent build", Calls);
        Assert.DoesNotContain(" ci ", Calls);
        Assert.Contains("--network", Calls);
    }

    /// <summary>The book is built together with the page, from the texts in docs.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_missing_book_or_a_changed_text_is_built(bool isMissing)
    {
        UpToDate();
        if (isMissing)
        {
            File.Delete(Path.Combine(_root, "web", "dist", "book", "index.html"));
        }
        else
        {
            string text = Path.Combine(_root, "docs", "new.md");
            File.WriteAllText(text, "# New");
            File.SetLastWriteTimeUtc(text, DateTime.UtcNow.AddMinutes(2));
        }
        Assert.Equal(0, Start("-NoBrowser").Code);
        Assert.Contains("run --silent build", Calls);
    }

    /// <summary>After an update of the sources the packages may be other ones.</summary>
    [Fact]
    public void Changed_packages_are_fetched_again()
    {
        UpToDate();
        File.SetLastWriteTimeUtc(Path.Combine(_root, "web", "package-lock.json"), DateTime.UtcNow.AddMinutes(5));
        Assert.Equal(0, Start("-NoBrowser").Code);
        Assert.Contains(" ci ", Calls);
    }

    [Theory]
    [InlineData("dotnet")]
    [InlineData("node")]
    [InlineData("npm")]
    public void A_missing_tool_is_named(string tool)
    {
        Remove(tool);
        (int code, string text) = Start("-NoBrowser");
        Assert.Equal(1, code);
        Assert.Contains(tool + " was not found", text);
        Assert.Contains("https://", text);
    }

    /// <summary>Every SDK of .NET 11 will do, also of a later feature band; dotnet itself decides it with global.json.</summary>
    [Fact]
    public void Every_SDK_of_the_same_version_fits()
    {
        string settings = File.ReadAllText(Path.Combine(_root, "global.json"));
        Assert.Contains("\"version\": \"11.0.100\"", settings);
        Assert.Contains("\"rollForward\": \"latestFeature\"", settings);
    }

    [Fact]
    public void An_SDK_that_is_too_old_is_said()
    {
        Tool("dotnet", "", 1);
        (int code, string text) = Start("-NoBrowser");
        Assert.Equal(1, code);
        Assert.Contains(".NET SDK 11.0", text);
        Assert.DoesNotContain("11.0.1", text);
        Assert.Contains("https://dotnet.microsoft.com", text);
    }

    [Theory]
    [InlineData("v18.20.0")]
    [InlineData("v22.11.0")]
    public void A_Node_that_is_too_old_is_said(string version)
    {
        Tool("node", version);
        (int code, string text) = Start("-NoBrowser");
        Assert.Equal(1, code);
        Assert.Contains(version, text);
        Assert.Contains("22.12", text);
    }

    [Theory]
    [InlineData("v22.12.0")]
    [InlineData("v26.0.1")]
    public void Other_Nodes_will_do(string version)
    {
        Tool("node", version);
        Assert.Equal(0, Start("-NoBrowser").Code);
    }

    /// <summary>In WSL the shell also finds the programs of Windows. That npm fetches the packages of Windows and cannot build in a folder of Linux.</summary>
    [Fact]
    public void The_npm_of_Windows_is_refused_in_Linux()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        File.WriteAllText(Path.Combine(_tools, "npm.cmd"), "");
        (int code, string text) = Start("-NoBrowser");
        Assert.Equal(1, code);
        Assert.Contains("npm that was found belongs to Windows", text);
        Assert.DoesNotContain("npm --prefix", Calls);
    }

    /// <summary>The port belongs to a program that says nothing about TernarySim, so its page is not opened.</summary>
    [Fact]
    public void A_port_that_is_taken_is_said()
    {
        using TcpListener other = new TcpListener(IPAddress.Loopback, _port);
        other.Start();
        (int code, string text) = Start("-NoBrowser");
        Assert.Equal(1, code);
        Assert.Contains($"port {_port}", text);
        Assert.Contains("-Port", text);
        Assert.DoesNotContain("dotnet run", Calls);
    }

    [Fact]
    public async Task A_TernarySim_that_runs_already_is_recognised()
    {
        await using TestServer server = await TestServer.Start((ServerOptions o) => o with { Port = _port });
        (int code, string text) = Start("-NoBrowser");
        Assert.True(code == 0, text);
        Assert.Contains("already", text);
        Assert.DoesNotContain("dotnet run", Calls);
    }

    /// <summary>start.sh also takes the way of writing options that is usual there.</summary>
    [Fact]
    public void Options_can_have_two_dashes_in_the_shell()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        UpToDate();
        Assert.Equal(0, Run("bash", [Path.Combine(_root, "start.sh"), "--port", $"{_port}", "--no-browser", "--network", "--no-internet"]).Code);
        Assert.Contains($"--port {_port} --network --no-internet --no-browser", Calls);
        Assert.Equal(2, Run("bash", [Path.Combine(_root, "start.sh"), "--nonsense"]).Code);
        Assert.Equal(2, Run("bash", [Path.Combine(_root, "start.sh"), "--port", "many"]).Code);
        Assert.Equal(0, Run("bash", [Path.Combine(_root, "start.sh"), "--help"]).Code);
    }

    private (int Code, string Text) Start(params string[] options)
    {
        string[] all = ["-Port", $"{_port}", .. options];
        return OperatingSystem.IsWindows()
            ? Run("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(_root, "start.ps1"), .. all])
            : Run("bash", [Path.Combine(_root, "start.sh"), .. all]);
    }

    private (int Code, string Text) Run(string program, string[] arguments)
    {
        string system = OperatingSystem.IsWindows()
            ? Environment.SystemDirectory + ";" + Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0")
            : Basics();
        string full = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", program) : "/bin/" + program;
        ProcessStartInfo start = new ProcessStartInfo(full, arguments)
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = _temp,
        };
        start.Environment["PATH"] = _tools + Path.PathSeparator + system;
        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string text = process.StandardOutput.ReadToEnd() + errors.Result;
        process.WaitForExit();
        // The console may break a sentence anywhere.
        return (process.ExitCode, string.Join(' ', text.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>A folder with the commands of the system that the script needs, so that a dotnet or node in /usr/bin is not found.</summary>
    private string Basics()
    {
        string folder = Path.Combine(_temp, "basics");
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
            foreach (string name in (string[])["sh", "bash", "cat", "curl", "dirname", "find", "grep", "head", "hostname", "sed", "tr", "uname"])
            {
                string? real = ((string[])["/usr/bin/", "/bin/"]).Select((string place) => place + name).FirstOrDefault(File.Exists);
                if (real is not null)
                {
                    File.CreateSymbolicLink(Path.Combine(folder, name), real);
                }
            }
        }
        return folder;
    }

    /// <summary>A stand-in that writes down its arguments and answers the question for its version.</summary>
    private void Tool(string name, string version, int code = 0)
    {
        string calls = Path.Combine(_temp, "calls.txt");
        if (OperatingSystem.IsWindows())
        {
            string question = $"@if \"%~1\"==\"--version\" (\r\n@echo {version}\r\n@exit /b {code}\r\n)\r\n";
            File.WriteAllText(Path.Combine(_tools, name + ".cmd"), $"{question}@echo {name} %*>>\"{calls}\"\r\n");
            return;
        }
        string file = Path.Combine(_tools, name);
        File.WriteAllText(file, $"#!/bin/sh\nif [ \"$1\" = --version ]; then echo '{version}'; exit {code}; fi\necho \"{name} $*\" >> '{calls}'\n");
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private void Remove(string name)
    {
        File.Delete(Path.Combine(_tools, name + (OperatingSystem.IsWindows() ? ".cmd" : "")));
    }

    private void UpToDate()
    {
        foreach (string name in (string[])["node_modules/.package-lock.json", "dist/index.html", "dist/book/index.html"])
        {
            string file = Path.Combine(_root, "web", name);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "TernarySim");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        }
    }

    private static string Repository()
    {
        DirectoryInfo? folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TernarySim.slnx")))
        {
            folder = folder.Parent;
        }
        return folder?.FullName ?? throw new DirectoryNotFoundException("The tests do not run inside the repository.");
    }

    private static int FreePort()
    {
        using TcpListener unused = new TcpListener(IPAddress.Loopback, 0);
        unused.Start();
        return ((IPEndPoint)unused.LocalEndpoint).Port;
    }
}
