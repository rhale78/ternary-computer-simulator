using System.Net.Http.Json;
using System.Text.Json;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>Stepping and breakpoints on a small C program in the running system.</summary>
public sealed class DebuggerTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private const string Source = """
        #include <stdio.h>
        int total;
        int add(int a, int b)
        {
            int sum = a + b;
            printf("");
            return sum;
        }
        int main(void)
        {
            for (int i = 1; i <= 3; i++) {
                total = add(total, i);
            }
            printf("total %d\n", total);
            return 0;
        }
        """;

    /// <summary>Starts the program once to learn its address, then again with a breakpoint at a line of add.</summary>
    private async Task<TestSocket> StopIn(string function)
    {
        TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','cpu'");
        await SystemFixture.Order(socket, "{'t':'record','on':false}");
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'reset'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => !SystemFixture.ScreenText(b).Contains(@"C:\>"), 30_000);
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains(@"C:\>"), 60_000);
        (await fixture.Server.Http.PostAsJsonAsync("/api/compile", new CompileRequest { Name = "STEPS", Source = Source, Save = true, Optimize = false })).EnsureSuccessStatusCode();
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\STEPS\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("total 6"), 30_000);
        int address = 0;
        for (int i = 0; i < 50 && address == 0; i++)
        {
            await Task.Delay(50);
            JsonElement images = await fixture.Server.Get("/api/images");
            JsonElement image = images.EnumerateArray().Last((JsonElement e) => e.GetProperty("name").GetString() == "STEPS");
            address = image.GetProperty("functions").EnumerateArray().Where((JsonElement f) => f.GetProperty("name").GetString() == function)
                .Select((JsonElement f) => f.GetProperty("address").GetInt32()).FirstOrDefault();
        }
        await Put([new BreakpointDto { Kind = "code", Address = address }]);
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\STEPS\n'}");
        await socket.NextJson(Block.Status, (JsonElement s) =>
            s.GetProperty("stop").ValueKind == JsonValueKind.Object && s.GetProperty("stop").GetProperty("kind").GetString() == "breakpoint", 30_000);
        return socket;
    }

    private async Task<JsonElement> Put(BreakpointDto[] list)
    {
        HttpResponseMessage response = await fixture.Server.Http.PutAsJsonAsync("/api/breakpoints", list, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        string text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        return JsonDocument.Parse(text).RootElement;
    }

    /// <summary>Steps one instruction and waits on the same socket: a request over HTTP could be answered before the step.</summary>
    private static async Task<int> StepAwayFrom(TestSocket socket, int address)
    {
        await SystemFixture.Order(socket, "{'t':'step','unit':'instruction'}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) =>
            !s.GetProperty("running").GetBoolean() && s.GetProperty("where").GetProperty("address").GetInt32() != address, 10_000);
        return status.GetProperty("where").GetProperty("address").GetInt32();
    }

    private static async Task<JsonElement> StepTo(TestSocket socket, string unit, int line)
    {
        await SystemFixture.Order(socket, "{'t':'step','unit':'" + unit + "'}");
        JsonElement last = default;
        try
        {
            JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) =>
            {
                last = s;
                JsonElement found = s.GetProperty("where").GetProperty("line");
                return !s.GetProperty("running").GetBoolean() && found.ValueKind == JsonValueKind.Number && found.GetInt32() == line;
            }, 5000);
            return status.GetProperty("where");
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"'{unit}' did not lead to line {line} but to {last}");
        }
    }

    [Fact]
    public async Task StepsThroughSourceLines()
    {
        using TestSocket socket = await StopIn("add");
        JsonElement stack = await fixture.Server.Get("/api/stack");
        Assert.Equal("add", stack[0].GetProperty("function").GetString());
        Assert.Equal("main", stack[1].GetProperty("function").GetString());
        Assert.Equal(12, stack[1].GetProperty("line").GetInt32());
        Assert.Equal("[0,1]", stack[0].GetProperty("arguments").ToString());

        JsonElement where = await StepTo(socket, "line", 5);
        if (where.GetProperty("source").ValueKind == JsonValueKind.Null)
        {
            // The text is read in the background and follows on its own.
            where = (await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("where").GetProperty("source").ValueKind == JsonValueKind.String))
                .GetProperty("where");
        }
        Assert.Equal("int sum = a + b;", where.GetProperty("source").GetString());
        Assert.Equal("add", where.GetProperty("symbol").GetString()!.Split('.')[0]);
        await StepTo(socket, "line", 6);
        await StepTo(socket, "line", 7);
        stack = await fixture.Server.Get("/api/stack");
        Assert.Equal("[0,1]", stack[0].GetProperty("arguments").ToString());
        await StepTo(socket, "out", 12);
        JsonElement value = await fixture.Server.Get("/api/evaluate?expression=" + Uri.EscapeDataString("A * 10 + 5"));
        Assert.Equal(15, value.GetProperty("value").GetDouble());
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("total 6"), 30_000);
    }

    [Fact]
    public async Task StepsIntoACalledFunction()
    {
        using TestSocket socket = await StopIn("add");
        await Put([]);
        await StepTo(socket, "out", 12);
        await StepTo(socket, "line", 11);
        await StepTo(socket, "line", 12);
        await SystemFixture.Order(socket, "{'t':'step','unit':'into'}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) =>
            !s.GetProperty("running").GetBoolean() && s.GetProperty("where").GetProperty("line").GetInt32() != 12, 5000);
        Assert.Equal("add", status.GetProperty("where").GetProperty("symbol").GetString()!.Split('.')[0]);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("total 6"), 30_000);
    }

    /// <summary>Behind the last line comes no other one. The machine must not run on for ever in search of it.</summary>
    [Fact]
    public async Task ALineStepOutOfTheProgramEndsWithIt()
    {
        using TestSocket socket = await StopIn("main");
        await Put([]);
        List<string> stops = new List<string>();
        for (int i = 0; i < 40 && !stops.Contains("The program ended"); i++)
        {
            await SystemFixture.Order(socket, "{'t':'step','unit':'line'}");
            JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) =>
                !s.GetProperty("running").GetBoolean() && s.GetProperty("stop").ValueKind == JsonValueKind.Object, 10_000);
            stops.Add(status.GetProperty("stop").GetProperty("text").GetString()!);
        }
        Assert.Equal("The program ended", stops[^1]);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("total 6"), 30_000);
    }

    /// <summary>A breakpoint where a step has just ended must not swallow the next step.</summary>
    [Fact]
    public async Task ABreakpointWhereAStepEndedDoesNotHoldTheMachine()
    {
        using TestSocket socket = await StopIn("add");
        await Put([]);
        int start = (await fixture.Server.Get("/api/evaluate?expression=PC")).GetProperty("value").GetInt32();
        int here = await StepAwayFrom(socket, start);
        await Put([new BreakpointDto { Kind = "code", Address = here }]);
        await StepAwayFrom(socket, here);
        JsonElement list = await fixture.Server.Get("/api/breakpoints");
        Assert.Equal(0, list[0].GetProperty("hits").GetInt32());
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("total 6"), 30_000);
    }

    [Fact]
    public async Task StepsBackAfterRecording()
    {
        using TestSocket socket = await StopIn("add");
        await SystemFixture.Order(socket, "{'t':'record','on':true}");
        JsonElement before = await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("recording").GetBoolean());
        int address = before.GetProperty("where").GetProperty("address").GetInt32();
        await SystemFixture.Order(socket, "{'t':'step','unit':'instruction','count':25}");
        await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("where").GetProperty("address").GetInt32() != address);
        await SystemFixture.Order(socket, "{'t':'step','unit':'back','count':25}");
        await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("where").GetProperty("address").GetInt32() == address);
        await SystemFixture.Order(socket, "{'t':'record','on':false}");
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'run'}");
    }

    [Fact]
    public async Task BreakpointsCountCheckConditionsAndReportMistakes()
    {
        using TestSocket socket = await StopIn("add");
        JsonElement list = await fixture.Server.Get("/api/breakpoints");
        Assert.Equal(1, list[0].GetProperty("hits").GetInt32());
        int id = list[0].GetProperty("id").GetInt32();
        int address = list[0].GetProperty("address").GetInt32();
        list = await Put(
        [
            new BreakpointDto { Id = id, Kind = "code", Address = address },
            new BreakpointDto { Kind = "code", Address = address, Condition = "A >>> (" },
            new BreakpointDto { Kind = "nonsense" },
        ]);
        Assert.Equal(id, list[0].GetProperty("id").GetInt32());
        Assert.Equal(1, list[0].GetProperty("hits").GetInt32());
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("error").ValueKind);
        Assert.NotEqual("", list[1].GetProperty("error").GetString());
        Assert.Contains("nonsense", list[2].GetProperty("error").GetString());

        // total changes when main stores the result of the first call.
        await Put([new BreakpointDto { Kind = "change", Address = await SymbolAddress("total"), Length = 2 }]);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextJson(Block.Status, (JsonElement s) =>
            s.GetProperty("stop").ValueKind == JsonValueKind.Object && s.GetProperty("stop").GetProperty("kind").GetString() == "watchpoint");
        Assert.Equal(1, (await fixture.Server.Get("/api/evaluate?expression=" + Uri.EscapeDataString("[total]"))).GetProperty("value").GetDouble());
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'run'}");
    }

    /// <summary>The kernel has a variable called total as well, and it runs while the program is not there.</summary>
    [Fact]
    public async Task NamesInAConditionBelongToTheProgramOfTheBreakpoint()
    {
        using TestSocket socket = await StopIn("add");
        int address = (await fixture.Server.Get("/api/breakpoints"))[0].GetProperty("address").GetInt32();
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("total 6"), 30_000);
        await Task.Delay(300);
        await Put([new BreakpointDto { Kind = "code", Address = address, Condition = "[total] == 3" }]);
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\STEPS\n'}");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) =>
            !s.GetProperty("running").GetBoolean() && s.GetProperty("stop").GetProperty("kind").GetString() == "breakpoint", 30_000);
        JsonElement stack = await fixture.Server.Get("/api/stack");
        Assert.Equal("[3,3]", stack[0].GetProperty("arguments").ToString());
        Assert.Equal(1, (await fixture.Server.Get("/api/breakpoints"))[0].GetProperty("hits").GetInt32());
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'run'}");
    }

    [Fact]
    public async Task BreakpointsWorkWhileCircuitsAreWatched()
    {
        using TestSocket socket = await StopIn("add");
        await SystemFixture.Order(socket, "{'t':'watch','items':[{'id':1,'path':'u1/core','kind':'nets'}]}");
        for (int i = 2; i <= 3; i++)
        {
            await SystemFixture.Order(socket, "{'t':'run'}");
            int hits = i;
            JsonElement list = default;
            for (int wait = 0; wait < 100 && (list.ValueKind == JsonValueKind.Undefined || list[0].GetProperty("hits").GetInt32() < hits); wait++)
            {
                await Task.Delay(30);
                list = await fixture.Server.Get("/api/breakpoints");
            }
            Assert.Equal(hits, list[0].GetProperty("hits").GetInt32());
        }
        await Put([]);
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("total 6"), 30_000);
    }

    private async Task<int> SymbolAddress(string name)
    {
        JsonElement value = await fixture.Server.Get("/api/evaluate?expression=" + name);
        return (int)value.GetProperty("value").GetDouble();
    }
}
