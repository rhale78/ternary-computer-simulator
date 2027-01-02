using System.Net.Http.Json;
using System.Text.Json;
using TernarySim.Server.Protocol;
using Xunit.Abstractions;

namespace TernarySim.Server.Tests;

/// <summary>The gate engine behind the web protocol.</summary>
public sealed class CircuitRunTests(SystemFixture fixture, ITestOutputHelper output) : IClassFixture<SystemFixture>
{
    private static string Kind(JsonElement status)
    {
        return status.GetProperty("engineNow").GetString()!;
    }

    [Fact]
    public async Task WatchingAFastMachineShowsRealMomentsAndDisturbsNothing()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','pipeline','caches','stats'");
        await SystemFixture.Order(socket, "{'t':'watch','items':[{'id':7,'path':'u1/core','kind':'nets'}]}");
        byte[] nets = await socket.NextBlock(Block.Nets, 7);
        Assert.All(nets, (byte level) => Assert.InRange(level, 0, 4));
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => Kind(s) == "mixed");
        Assert.InRange(status.GetProperty("circuitShare").GetDouble(), 0, 0.5);
        CompileRequest busy = new CompileRequest { Name = "SPIN", Source = "int sum;\nint main(void) { for (int i = 0; ; i++) sum += i * 3; }", Save = true };
        (await fixture.Server.Http.PostAsJsonAsync("/api/compile", busy)).EnsureSuccessStatusCode();
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\SPIN\n'}");
        JsonElement pipeline = await socket.NextJson(Block.Pipeline, (JsonElement p) =>
            p.GetProperty("live").GetBoolean() && p.GetProperty("stages").EnumerateArray().Count((JsonElement s) => s.GetProperty("valid").GetBoolean()) >= 3);
        Assert.NotEqual(0, pipeline.GetProperty("history").GetArrayLength());
        output.WriteLine(pipeline.ToString()[..Math.Min(1500, pipeline.ToString().Length)]);
        status = await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("program").ValueKind == JsonValueKind.Object
            && s.GetProperty("program").GetProperty("name").GetString() == "SPIN" && s.GetProperty("actualHz").GetDouble() > 0);
        output.WriteLine($"busy, watched: {status.GetProperty("actualHz")} Hz, share {status.GetProperty("circuitShare")}");
        await SystemFixture.Order(socket, "{'t':'key','code':67,'char':0,'down':true,'shift':false,'ctrl':true,'alt':false}");
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nECHO still fine\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nstill fine "), 60_000);
        await SystemFixture.Order(socket, "{'t':'subscribe','fps':30,'blocks':['caches']}");
        Assert.Equal(3 * 729 * 2 * 2, (await socket.NextBlock(Block.Cache, 0)).Length);
        JsonElement design = await fixture.Server.Get("/api/design");
        output.WriteLine(design.ToString()[..500]);
        Assert.Equal("u1", design.GetProperty("cpu").GetString());
        Assert.True(design.GetProperty("gateHz").GetDouble() > 100);
    }

    [Fact]
    public async Task TheMomentNamesAPartOfTheCpu()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen'");
        JsonElement design = await fixture.Server.Get("/api/design");
        Assert.True(design.GetProperty("gateHz").GetDouble() > 100);
        Assert.True(design.GetProperty("transistorHz").GetDouble() > 100);
        await SystemFixture.Order(socket, "{'t':'pause'}");
        // ADD A, 30 at address 90000 with A = 12.
        TernarySim.Toolchain.Asm.AssemblyOutput code = TernarySim.Toolchain.Asm.Assembler.Assemble(
            [new TernarySim.Toolchain.SourceText("x.asm", "_start:\n    ADD A, 30\n    ST [500], A\n")], new TernarySim.Toolchain.Asm.AssemblerOptions { AbsoluteBase = 90000 });
        await SystemFixture.Order(socket, "{'t':'setMemory','address':90000,'values':[" + string.Join(',', code.Program!.Image) + "]}");
        await SystemFixture.Order(socket, "{'t':'setRegister','name':'A','value':12}");
        await SystemFixture.Order(socket, "{'t':'setRegister','name':'PC','value':90000}");
        JsonElement where = (await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("where").GetProperty("address").GetInt32() == 90000)).GetProperty("where");
        Assert.Equal("ADD A, 30", where.GetProperty("text").GetString());
        Assert.Equal("12 + 30 = 42", where.GetProperty("unitText").GetString());
        Assert.Equal("u1/core/execute/alu/adder", where.GetProperty("unit").GetString());
        await SystemFixture.Order(socket, "{'t':'step','unit':'instruction'}");
        where = (await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("where").GetProperty("text").GetString()!.StartsWith("ST"))).GetProperty("where");
        Assert.Equal("u1/core/memory", where.GetProperty("unit").GetString());
        Assert.Equal("writes word 42 at 500 to RAM", where.GetProperty("busText").GetString());
        await SystemFixture.Order(socket, "{'t':'power','on':false}");
        await SystemFixture.Order(socket, "{'t':'power','on':true}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => !SystemFixture.ScreenText(b).Contains(@"C:\>"), 30_000);
    }

    /// <summary>The features as after the start. The tests share one server, and come in any order.</summary>
    private async Task Restore()
    {
        using TestSocket socket = await fixture.Server.Connect();
        await SystemFixture.Order(socket, "{'t':'subscribe','fps':30,'blocks':['status']}");
        await SystemFixture.Order(socket, "{'t':'engine','mode':'auto'}");
        await SystemFixture.Order(socket, "{'t':'features'}");
        for (int i = 0; i < 600; i++)
        {
            if ((await fixture.Server.Get("/api/design")).GetProperty("top").GetString() == "TERN1Fast")
            {
                return;
            }
            await Task.Delay(100);
        }
        Assert.Fail("The circuits of the start did not come back.");
    }

    /// <summary>An order for the features without any means those of the start.</summary>
    [Fact]
    public async Task TheComputerStartsWithTheFasterAdder()
    {
        await Restore();
        JsonElement design = await fixture.Server.Get("/api/design");
        Assert.Equal("TERN1Fast", design.GetProperty("top").GetString());
    }

    [Fact]
    public async Task ChangingTheAdderRebuildsTheCircuit()
    {
        await Restore();
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen'");
        string before = (await fixture.Server.Get("/api/design")).GetProperty("hash").GetString()!;
        await SystemFixture.Order(socket, "{'t':'watch','items':[{'id':3,'path':'u1/core/execute/alu/adder','kind':'nets'}]}");
        int size = (await socket.NextBlock(Block.Nets, 3)).Length;
        await SystemFixture.Order(socket, "{'t':'features','features':{'pipeline':true,'forwarding':true,'prediction':true,'icache':true,'dcache':true,'waitStates':1,'fastAdder':false}}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("designHash").GetString() != before, 60_000);
        Assert.Equal(1, status.GetProperty("features").GetProperty("waitStates").GetInt32());
        await SystemFixture.Order(socket, "{'t':'watch','items':[{'id':3,'path':'u1/core/execute/alu/adder','kind':'nets'}]}");
        Assert.NotEqual(size, (await socket.NextBlock(Block.Nets, 3)).Length);
        await SystemFixture.Order(socket, "{'t':'features','features':{'pipeline':true,'forwarding':true,'prediction':true,'icache':true,'dcache':true,'waitStates':2,'fastAdder':true}}");
        await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("designHash").GetString() == before, 60_000);
    }

    [Fact]
    public async Task ASlowClockRunsEntirelyInTheCircuits()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','pipeline'");
        await SystemFixture.Order(socket, "{'t':'clock','hz':200}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => Kind(s) == "gates" && s.GetProperty("actualHz").GetDouble() > 0);
        status = await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("actualHz").GetDouble() is > 150 and < 250);
        Assert.Equal(1, status.GetProperty("circuitShare").GetDouble());
    }

    [Theory]
    [InlineData("gates", false, false)]
    [InlineData("transistors", false, true)]
    [InlineData("gates", true, true)]
    [InlineData("transistors", true, false)]
    public async Task CircuitsAloneCanWorkTheKeyboard(string mode, bool fastAdder, bool largeCache)
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        string features = "{'t':'features','features':{'pipeline':true,'forwarding':true,'prediction':true,'icache':true,'dcache':true,'waitStates':2,'fastAdder':" + (fastAdder ? "true" : "false")
            + ",'largeCache':" + (largeCache ? "true" : "false") + "}}";
        await SystemFixture.Order(socket, features);
        await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("features").GetProperty("fastAdder").GetBoolean() == fastAdder, 60_000);
        await SystemFixture.Order(socket, "{'t':'text','text':'CLS\\n'}");
        await Task.Delay(300);
        await SystemFixture.Order(socket, "{'t':'engine','mode':'" + mode + "'}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => Kind(s) == mode, 60_000);
        await SystemFixture.Order(socket, "{'t':'text','text':'R'}");
        string screen = "";
        try
        {
            await socket.NextBlock(Block.Screen, 0, (byte[] b) => (screen = SystemFixture.ScreenText(b)).Contains(@"C:\>R"), 15_000);
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException)
        {
            async Task<byte[]> Fresh(string name, byte block)
            {
                using TestSocket second = await fixture.Server.Connect();
                await SystemFixture.Order(second, "{'t':'subscribe','fps':30,'blocks':['" + name + "']}");
                return await second.NextBlock(block, 0);
            }
            byte[] fresh = await Fresh("screen", Block.Screen);
            string os = System.Text.Encoding.UTF8.GetString(await Fresh("os", Block.Os));
            string cpu = System.Text.Encoding.UTF8.GetString(await Fresh("cpu", Block.Cpu));
            throw new Xunit.Sdk.XunitException($"No R. Last screen seen: [{screen.Trim()}]\nFRESH [{SystemFixture.ScreenText(fresh).Trim()}] header {string.Join(',', Enumerable.Range(0, 8).Select((int i) => BitConverter.ToInt16(fresh, 2 * i)))}\nOS {os}\nCPU {cpu}");
        }
        await SystemFixture.Order(socket, "{'t':'key','code':8,'char':8,'down':true,'shift':false,'ctrl':false,'alt':false}");
        await SystemFixture.Order(socket, "{'t':'engine','mode':'auto'}");
    }

    [Fact]
    public async Task ClockPhasesAdvanceOneByOne()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','pipeline'");
        await SystemFixture.Order(socket, "{'t':'pause'}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("running").GetBoolean());
        long cycle = status.GetProperty("cycles").GetInt64();
        foreach ((int phase, int passed) in ((int, int)[])[(1, 0), (2, 1), (3, 1), (0, 1), (1, 1), (2, 2)])
        {
            await SystemFixture.Order(socket, "{'t':'step','unit':'phase'}");
            await socket.NextJson(Block.Status, (JsonElement s) =>
                s.GetProperty("phase").GetInt32() == phase && s.GetProperty("cycles").GetInt64() == cycle + passed, 5000);
        }
        await SystemFixture.Order(socket, "{'t':'step','unit':'cycle','count':10}");
        await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("cycles").GetInt64() is long c && c >= cycle + 11, 5000);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await SystemFixture.Order(socket, "{'t':'text','text':'CLS\\nECHO goes on\\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\ngoes on "), 60_000);
    }
}
