namespace TernarySim.Server;

/// <summary>Command line of the server.</summary>
public sealed record ServerOptions
{
    public const int DefaultPort = 5117;

    public const string Usage = """
        TernarySim server
          --port <n>        port on localhost, default 5117
          --data <folder>   disk image, shared folder, database and logs, default data/ in the repository
          --os <folder>     sources of the ternary system, default os/ in the repository
          --web <folder>    built web app, default web/dist in the repository
          --origin <url>    also accept orders from this page address, for a Vite server on another port; may be repeated
          --network         let other computers on the local network watch; only this one keeps control
          --no-internet     lock the internet gateway off for this run, for schools
          --no-browser      do not open the browser
        """;

    /// <summary>0 lets the system choose, which tests use.</summary>
    public int Port { get; init; } = DefaultPort;

    public required string DataFolder { get; init; }

    public required string OsFolder { get; init; }

    public required string WebFolder { get; init; }

    public IReadOnlyList<string> ExtraOrigins { get; init; } = [];

    public bool OpenBrowser { get; init; } = true;

    /// <summary>Other computers on the local network may watch, but change nothing.</summary>
    public bool Network { get; init; }

    /// <summary>The gateway to the internet is locked off until the server ends, whatever is saved and whoever asks.</summary>
    public bool NoInternet { get; init; }

    /// <summary>False leaves out the computer, for tests that only need circuits.</summary>
    public bool WithMachine { get; init; } = true;

    public bool LogToFile { get; init; } = true;

    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>For tests, which must not reach the real network through the gateway. Null for the sockets of this computer.</summary>
    internal Network.Gateway.IHostNetwork? HostNetwork { get; init; }

    public static ServerOptions Parse(string[] args)
    {
        string root = FindRepository();
        ServerOptions options = new ServerOptions
        {
            DataFolder = Path.Combine(root, "data"),
            OsFolder = Path.Combine(root, "os"),
            WebFolder = Path.Combine(root, "web", "dist"),
        };
        List<string> origins = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            string name = args[i];
            if (name == "--no-browser")
            {
                options = options with { OpenBrowser = false };
                continue;
            }
            if (name == "--network")
            {
                options = options with { Network = true };
                continue;
            }
            if (name == "--no-internet")
            {
                options = options with { NoInternet = true };
                continue;
            }
            if (i + 1 >= args.Length)
            {
                throw new ArgumentException($"{name} is unknown or needs a value.");
            }
            string value = args[++i];
            switch (name)
            {
                case "--port":
                    if (!int.TryParse(value, out int port) || port is < 1 or > 65535)
                    {
                        throw new ArgumentException($"'{value}' is not a port number.");
                    }
                    options = options with { Port = port };
                    break;
                case "--data":
                    options = options with { DataFolder = Path.GetFullPath(value) };
                    break;
                case "--os":
                    options = options with { OsFolder = Path.GetFullPath(value) };
                    break;
                case "--web":
                    options = options with { WebFolder = Path.GetFullPath(value) };
                    break;
                case "--origin":
                    origins.Add(value.TrimEnd('/'));
                    break;
                default:
                    throw new ArgumentException($"Unknown option {name}.");
            }
        }
        return options with { ExtraOrigins = origins };
    }

    /// <summary>The folder with TernarySim.slnx above the program or the current folder.</summary>
    private static string FindRepository()
    {
        foreach (string start in (string[])[AppContext.BaseDirectory, Directory.GetCurrentDirectory()])
        {
            DirectoryInfo? folder = new DirectoryInfo(start);
            while (folder is not null)
            {
                if (File.Exists(Path.Combine(folder.FullName, "TernarySim.slnx")))
                {
                    return folder.FullName;
                }
                folder = folder.Parent;
            }
        }
        return Directory.GetCurrentDirectory();
    }
}
