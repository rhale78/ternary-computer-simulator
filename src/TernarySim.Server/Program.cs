using TernarySim.Server;

if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine(ServerOptions.Usage);
    return 0;
}
ServerOptions options;
try
{
    options = ServerOptions.Parse(args);
}
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message);
    Console.Error.WriteLine(ServerOptions.Usage);
    return 2;
}
await using TernaryServer server = TernaryServer.Create(options);
try
{
    await server.Start();
}
catch (IOException e)
{
    Console.Error.WriteLine($"Port {options.Port} cannot be used: {e.Message}");
    Console.Error.WriteLine("Another TernarySim may already be running. Choose a different port with --port.");
    return 1;
}
Console.WriteLine($"TernarySim is running at {server.Address}  (Ctrl+C stops it)");
if (options.OpenBrowser)
{
    BrowserStart.Open(server.Address, Console.Out);
}
await server.App.WaitForShutdownAsync();
return 0;
