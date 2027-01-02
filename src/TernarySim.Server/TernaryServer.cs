using System.Net;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Serilog;
using TernarySim.Hardware;
using TernarySim.Machine;
using TernarySim.Server.Circuits;
using TernarySim.Server.Debug;
using TernarySim.Server.Link;
using TernarySim.Server.Machine;
using TernarySim.Server.Network;
using TernarySim.Server.Network.Gateway;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;
using TernarySim.Storage;
using TernarySim.SystemImage;

namespace TernarySim.Server;

/// <summary>Everything the program consists of, put together by hand.</summary>
public sealed class TernaryServer : IAsyncDisposable
{
    public const long MaxBodyBytes = FileStore.MaxShown;

    /// <summary>Pages on other computers. Enough for some classes at once.</summary>
    private const int MostViewers = 100;

    /// <summary>The carry-select adder makes the clock limit a fifth higher for a sixth more transistors. The switch is in Hardware.</summary>
    private const bool StartsWithFastAdder = true;

    private readonly Serilog.Core.Logger _log;
    private readonly ServerOptions _options;
    private readonly Services _services;
    private readonly SerialLink _link;
    private readonly VirtualNetwork _network;
    private readonly GatewayControl _gateway;
    private readonly RunningCopies _copies = new RunningCopies();
    private Task _boot = Task.CompletedTask;

    private TernaryServer(
        WebApplication app, Services services, SerialLink link, VirtualNetwork network, GatewayControl gateway, ServerOptions options, Serilog.Core.Logger log)
    {
        App = app;
        _link = link;
        _network = network;
        _gateway = gateway;
        _services = services;
        _options = options;
        _log = log;
    }

    public WebApplication App { get; }

    public MachineHost Host => _services.Host;

    internal VirtualNetwork Network => _network;

    /// <summary>For tests: runs right before the server listens.</summary>
    internal Action? Starting { get; set; }

    internal InternetGateway Gateway => _gateway.Gateway;

    /// <summary>For example http://localhost:5117. Known after the start.</summary>
    public string Address
    {
        get
        {
            string bound = App.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            return $"http://localhost:{new Uri(bound).Port}";
        }
    }

    public static TernaryServer Create(ServerOptions options)
    {
        MakeDataFolder(options.DataFolder);
        LoggerConfiguration logging = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
            // It logs a failed start with its stack before Program can explain it in one line.
            .MinimumLevel.Override("Microsoft.Extensions.Hosting.Internal.Host", Serilog.Events.LogEventLevel.Fatal);
        if (options.LogToFile)
        {
            logging = logging.WriteTo.Console().WriteTo.File(
                Path.Combine(options.DataFolder, "logs", "ternarysim-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7);
        }
        Serilog.Core.Logger log = logging.CreateLogger();

        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        builder.Host.UseSerilog(log);
        builder.WebHost.ConfigureKestrel((Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions kestrel) =>
        {
            kestrel.Limits.MaxRequestBodySize = MaxBodyBytes;
            if (options.Port == 0)
            {
                kestrel.Listen(IPAddress.Loopback, 0);
            }
            else if (options.Network)
            {
                kestrel.ListenAnyIP(options.Port);
            }
            else
            {
                kestrel.ListenLocalhost(options.Port);
            }
        });
        // Refused parameters then come through AnswerRefusals like every other refusal, with a reason.
        builder.Services.Configure((RouteHandlerOptions routes) => routes.ThrowOnBadRequest = true);
        WebApplication app = builder.Build();
        Microsoft.Extensions.Logging.ILogger machineLog = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Machine");

        SharedFolder share = new SharedFolder(Path.Combine(options.DataFolder, "share"));
        WriteReadMe(share.Root);
        HostFolder hostFiles = new HostFolder(share.Root);
        DriveC drive = new DriveC();
        SourceStore sources = new SourceStore(options.OsFolder, share, () => drive.Store, SystemSetup.SystemFolder(options.DataFolder));
        ITransistorSource transistors = new TransistorSource();
        Computer computer = new Computer(new ComputerOptions { HostFiles = hostFiles, Time = options.Time });
        FastEngine engine = new FastEngine(computer);
        Func<CircuitSet> PrepareCircuits(CpuOptions cpu)
        {
            CellCatalog catalog = new CellCatalog(Board.Elaborate(cpu), transistors.CountOf);
            return () => new CircuitSet(new GateCircuit(computer, cpu, engine.Breakpoints), catalog);
        }
        CircuitSet circuits;
        if (options.WithMachine)
        {
            circuits = PrepareCircuits(new CpuOptions(StartsWithFastAdder))();
        }
        else
        {
            DemoCircuit demo = new DemoCircuit();
            circuits = new CircuitSet(demo, new CellCatalog(demo.Simulator.Design, transistors.CountOf));
        }
        string build = typeof(TernaryServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
        AppDatabase database = new AppDatabase(Path.Combine(options.DataFolder, "ternarysim.db"));
        MachineHost host = new MachineHost(new HostParts(
            computer, engine, circuits, transistors, sources, new HostText(share.Root, build), options.Time, machineLog)
        {
            PrepareCircuits = options.WithMachine ? PrepareCircuits : null,
            FastAdder = options.WithMachine && StartsWithFastAdder,
            CloseFiles = hostFiles.CloseAll,
            Clock = KeptClock.Read(database),
            KeepClock = (KeptClock clock) => clock.Write(database),
        });
        ShareWatcher watcher = new ShareWatcher(
            share, (string path) => host.Broadcast(new FilesChangedEvent("filesChanged", path), WireJson.Default.FilesChangedEvent));
        Services services = new Services(options, host, drive, share, hostFiles, sources, database, watcher, machineLog);

        RequestGuard guard = new RequestGuard(options.ExtraOrigins, options.Network);
        app.UseExceptionHandler(ReportError);
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        app.Use(guard.Invoke);
        app.Use(AnswerRefusals);
        DesignApi.Map(app, () => host.Circuits.Catalog, transistors, host.DescribeDesign);
        DebugApi.Map(app, services);
        CaptureApi.Map(app, host);
        FileStore files = new FileStore(share, drive, host);
        FilesApi.Map(app, files);
        BareApi.Map(app, services, files);
        CompileApi.Map(app, options, share);
        SnapshotApi.Map(app, services);
        DriveApi.Map(app, services);
        StoreApi.Map(app, database);
        SerialLink link = new SerialLink(host, database, app.Lifetime.ApplicationStopping);
        LinkApi.Map(app, link);
        VirtualNetwork network = new VirtualNetwork(host, database, app.Lifetime.ApplicationStopping) { NoInternet = options.NoInternet };
        NetworkApi.Map(app, network);
        GatewayControl gateway = MakeGateway(app, network, database, options);
        GatewayApi.Map(app, gateway);
        ViewerSeats seats = new ViewerSeats(MostViewers);
        app.Map("/ws", (HttpContext context) => Talk(context, host, seats, app.Lifetime.ApplicationStopping));
        app.MapFallback("/api/{**rest}", () => DesignApi.Problem(StatusCodes.Status404NotFound, "There is nothing at this address."));
        PageFiles.Map(app, options.WebFolder);
        return new TernaryServer(app, services, link, network, gateway, options, log);
    }

    public async Task Start()
    {
        // Before anybody can connect. A port the system chooses is known only afterwards; the gateways of others then cut what was quicker.
        _copies.Announce([.. _options.Port != 0 ? [_options.Port] : Array.Empty<int>(), .. PortsOf(_options.ExtraOrigins)]);
        Starting?.Invoke();
        try
        {
            await App.StartAsync();
        }
        catch
        {
            _copies.Dispose();
            throw;
        }
        if (_options.Port == 0)
        {
            _copies.Announce([new Uri(Address).Port]);
        }
        Host.Start();
        _log.Information("TernarySim answers at {Address} with its data in {Folder}", Address, _options.DataFolder);
        _link.Start(new Uri(Address).Port);
        _network.Start(new Uri(Address).Port);
        _gateway.Start();
        if (_options.WithMachine)
        {
            _boot = Task.Run(Boot);
        }
    }

    /// <summary>Builds the system if needed and switches the machine on. Pages are served in the meantime.</summary>
    private void Boot()
    {
        try
        {
            Host.SetIdleReason("The system is being prepared. The first time takes a little longer.");
            SystemSetup setup = new SystemSetup(_options.OsFolder, _options.DataFolder, SystemBuilder.Build);
            InstalledSystem? system = setup.Prepare(out string? problem);
            if (problem is not null)
            {
                _log.Warning("{Problem}", problem);
                Host.Announce(system is null ? "error" : "warning", problem);
            }
            if (system is null)
            {
                // Everybody sees this text. The reason, which can name files, was announced to this computer.
                Host.SetIdleReason("There is no system to start.");
                return;
            }
            BufferedDisk disk = new BufferedDisk(system.DiskPath, _services.Log);
            disk.Failed += (string text) => Host.BroadcastNotice("error", text);
            _services.Drive.Insert(disk);
            Host.Install(system, disk);
            _log.Information("The machine is on, with drive C from {Path} ({State})", system.DiskPath, system.Rebuilt ? "system built anew" : "system unchanged");
        }
        catch (Exception e)
        {
            _log.Error(e, "The system could not be started");
            Host.SetIdleReason("The system could not be started.");
            Host.Announce("error", "The system could not be started: " + e.Message);
        }
    }

    /// <summary>
    /// Ends all parts, even if one of them fails: a fault in the cable must not leave the machine running and its disk open.
    /// The first failure is thrown at the end.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        Func<Task>[] parts =
        [
            () => App.StopAsync(TimeSpan.FromSeconds(3)),
            () => _link.DisposeAsync().AsTask(),
            () => Gateway.DisposeAsync().AsTask(),
            () => _network.DisposeAsync().AsTask(),
            () => _boot,
            () =>
            {
                Host.Dispose();
                return Task.CompletedTask;
            },
            () =>
            {
                _services.Dispose();
                return Task.CompletedTask;
            },
            () => App.DisposeAsync().AsTask(),
            () =>
            {
                // Not before the port is closed.
                _copies.Dispose();
                return Task.CompletedTask;
            },
            () => _log.DisposeAsync().AsTask(),
        ];
        ExceptionDispatchInfo? failure = null;
        foreach (Func<Task> end in parts)
        {
            try
            {
                await end();
            }
            catch (Exception e)
            {
                _log.Error(e, "A part of the server did not end properly");
                failure ??= ExceptionDispatchInfo.Capture(e);
            }
        }
        failure?.Throw();
    }

    /// <summary>The way out for programs in the machine. It is off until the user switches it on.</summary>
    private static GatewayControl MakeGateway(WebApplication app, VirtualNetwork network, AppDatabase database, ServerOptions options)
    {
        IHostNetwork outside = options.HostNetwork ?? new HostNetwork();
        // The port is known only when the server listens, and nothing can be switched on before that.
        int OwnPort() => new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First()).Port;
        GatewayPolicy policy = new GatewayPolicy(outside.IsOwnAddress, (int port) => port == RequestGuard.DevelopmentPort || port == OwnPort() || network.Partners.Contains(port) || RunningCopies.Has(port), options.Time);
        GatewayLog log = new GatewayLog(options.Time);
        InternetGateway gateway = new InternetGateway(
            outside, policy, log, network.FromGateway, network.SetGateway, options.Time,
            app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Gateway"));
        network.Rewired += () => gateway.CutAll("The network was plugged in differently.");
        return new GatewayControl(gateway, policy, log, network, database, options.NoInternet);
    }

    /// <summary>On Linux and macOS a new one is closed to other users of the computer: drive C can hold private keys. (2026-12-26)</summary>
    private static void MakeDataFolder(string folder)
    {
        if (OperatingSystem.IsWindows() || Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder);
            return;
        }
        Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static IEnumerable<int> PortsOf(IEnumerable<string> origins)
    {
        foreach (string origin in origins)
        {
            if (Uri.TryCreate(origin, UriKind.Absolute, out Uri? address) && address.Port > 0)
            {
                yield return address.Port;
            }
        }
    }

    private static void WriteReadMe(string folder)
    {
        string path = Path.Combine(folder, "README.TXT");
        if (!File.Exists(path) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            File.WriteAllText(path, ReadMe);
        }
    }

    private const string ReadMe = """
        This folder is drive H: of the ternary computer.

        Whatever you put here can be used inside the machine at once, and files that the machine
        writes to H: appear here. For example, save a C program here as HELLO.C and type

            CC H:\HELLO.C
            H:\HELLO

        Text files are normal UTF-8 text. Programs (.EXE) are for the ternary processor only;
        your own computer cannot run them.

        """;

    private static async Task Talk(HttpContext context, MachineHost host, ViewerSeats seats, CancellationToken stop)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new ErrorDto("This address speaks WebSocket."), WireJson.Default.ErrorDto);
            return;
        }
        bool isViewer = !Web.Watching.IsThisComputer(context.Connection.RemoteIpAddress);
        if (isViewer && !seats.TryTake())
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new ErrorDto($"{MostViewers} pages are watching already. Try again later."), WireJson.Default.ErrorDto);
            return;
        }
        try
        {
            using System.Net.WebSockets.WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
            ClientSession client = new ClientSession(socket, host.Wake) { IsViewer = isViewer };
            host.Connect(client);
            try
            {
                await client.Run((ClientMessage message) => host.Receive(client, message), stop);
            }
            finally
            {
                host.Disconnect(client);
            }
        }
        finally
        {
            if (isViewer)
            {
                seats.Leave();
            }
        }
    }

    /// <summary>Requests that cannot be fulfilled are ordinary answers and do not belong into the log.</summary>
    private static async Task AnswerRefusals(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (Exception e) when (e is ApiException or BadHttpRequestException && !context.Response.HasStarted)
        {
            context.Response.StatusCode = e is ApiException refused ? refused.Status : ((BadHttpRequestException)e).StatusCode;
            await context.Response.WriteAsJsonAsync(new ErrorDto(e.Message), WireJson.Default.ErrorDto);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Nobody is waiting for the answer any more.
        }
    }

    private static void ReportError(IApplicationBuilder app)
    {
        app.Run(async (HttpContext context) =>
        {
            Exception? error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new ErrorDto(Web.Watching.TextOf(error, context.Connection.RemoteIpAddress)), WireJson.Default.ErrorDto);
        });
    }
}
