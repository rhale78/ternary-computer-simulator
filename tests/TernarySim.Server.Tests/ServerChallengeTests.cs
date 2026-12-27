using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>Faults that need the network but no running system.</summary>
public sealed class ServerChallengeTests
{
    [Theory]
    [InlineData("POST", "/api/compile", "{'language':'c','name':null,'source':null}")]
    [InlineData("POST", "/api/compile", "{'language':'c','name':'CON','source':'int main(void){return 0;}','save':true}")]
    [InlineData("PUT", "/api/breakpoints", "[null]")]
    [InlineData("PUT", "/api/breakpoints", "[{'kind':null}]")]
    [InlineData("PUT", "/api/breakpoints", "[{'kind':'code','condition':null}]")]
    [InlineData("POST", "/api/bench", "{'program':'x','features':[null]}")]
    [InlineData("PUT", "/api/file?path=H:%5CX.TXT", "{}")]
    [InlineData("GET", "/api/disassembly?address=abc", null)]
    public async Task NonsenseIsRefusedWithAReason(string method, string path, string? body)
    {
        await using TestServer server = await TestServer.Start();
        using HttpRequestMessage request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null)
        {
            request.Content = new StringContent(body.Replace('\'', '"'), Encoding.UTF8, "application/json");
        }
        using HttpResponseMessage response = await server.Http.SendAsync(request);
        string text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{(int)response.StatusCode}: {text}");
        Assert.NotEqual("", JsonDocument.Parse(text).RootElement.GetProperty("error").GetString());
    }

    /// <summary>A browser that reads nothing any more must not fill the memory of the server or stay for ever.</summary>
    [Fact]
    public async Task ABrowserThatStopsReadingIsLetGo()
    {
        await using TestServer server = await TestServer.Start();
        using TestSocket deaf = await server.Connect();
        using TestSocket fine = await server.Connect();
        await fine.NextEvent("hello");
        string text = new string('x', 100_000);
        for (int i = 0; i < 500 && await server.Server.Host.Ask(() => server.Server.Host.ClientCount) == 2; i++)
        {
            server.Server.Host.BroadcastNotice("info", text);
            await fine.NextEvent("notice");
        }
        for (int i = 0; i < 100 && await server.Server.Host.Ask(() => server.Server.Host.ClientCount) == 2; i++)
        {
            await Task.Delay(50);
        }
        Assert.Equal(1, await server.Server.Host.Ask(() => server.Server.Host.ClientCount));
        server.Server.Host.BroadcastNotice("info", "still here");
        Assert.Equal("still here", (await fine.NextEvent("notice")).GetProperty("text").GetString());
    }
}

/// <summary>Faults that show only in the running system.</summary>
public sealed class LiveChallengeTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private const string First = """
        #include <stdio.h>
        int counter;
        int step(int x)
        {
            counter = x;
            return x + 1; // here
        }
        int main(void)
        {
            int i;
            for (i = 0; i < 9; i = step(i)) { }
            printf("done %d\n", counter);
            return 0;
        }

        """;

    private async Task Compile(string source)
    {
        JsonElement result = await Read(await fixture.Server.Http.PostAsJsonAsync("/api/compile", new CompileRequest { Name = "FOLLOW", Source = source, Save = true, Optimize = false }));
        Assert.True(result.GetProperty("success").GetBoolean(), result.ToString());
    }

    private static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        return JsonDocument.Parse(text).RootElement;
    }

    private Task<JsonElement> Put(params BreakpointDto[] list)
    {
        return Put(fixture.Server.Http, list);
    }

    private static async Task<JsonElement> Put(HttpClient http, BreakpointDto[] list)
    {
        return await Read(await http.PutAsJsonAsync("/api/breakpoints", list, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    private async Task<JsonElement> Image()
    {
        for (int i = 0; i < 100; i++)
        {
            JsonElement found = (await fixture.Server.Get("/api/images")).EnumerateArray().LastOrDefault((JsonElement e) => e.GetProperty("name").GetString() == "FOLLOW");
            if (found.ValueKind == JsonValueKind.Object && found.GetProperty("functions").GetArrayLength() > 0)
            {
                return found;
            }
            await Task.Delay(50);
        }
        throw new TimeoutException("The program did not appear.");
    }

    private static Task<JsonElement> Stopped(TestSocket socket)
    {
        return socket.NextJson(Block.Status, (JsonElement s) =>
            s.GetProperty("stop").ValueKind == JsonValueKind.Object && s.GetProperty("stop").GetProperty("kind").GetString() == "breakpoint", 30_000);
    }

    /// <summary>
    /// A breakpoint on a line stays on that line when the program is changed, compiled and started again, and its condition
    /// means the variable of the new program.
    /// </summary>
    [Fact]
    public async Task ABreakpointFollowsItsLineIntoTheNextVersion()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen'");
        await Put();
        string first = First;
        int Line(string source)
        {
            return source.Split('\n').ToList().FindIndex((string l) => l.Contains("// here")) + 1;
        }
        await Compile(first);
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\FOLLOW\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("done 8"), 30_000);
        JsonElement image = await Image();
        JsonElement source = await fixture.Server.Get($"/api/source?image={image.GetProperty("id").GetString()}&file=FOLLOW.C");
        int address = source.GetProperty("lines").EnumerateArray().First((JsonElement l) => l.GetProperty("line").GetInt32() == Line(first)).GetProperty("addresses")[0].GetInt32();
        await Put(new BreakpointDto { Kind = "code", Address = address, Condition = "[counter] == 5", File = "FOLLOW.C", Line = Line(first) });

        // More code in front, but the marked line keeps its number because the added statements share one line.
        string second = first.Replace("counter = x;", "counter = x;" + string.Concat(Enumerable.Repeat(" counter = counter + 1; counter = counter - 1;", 50)));
        Assert.Equal(Line(first), Line(second));
        await Compile(second);
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\FOLLOW\n'}");
        JsonElement status = await Stopped(socket);
        Assert.Equal(Line(second), status.GetProperty("where").GetProperty("line").GetInt32());
        Assert.StartsWith("step", status.GetProperty("where").GetProperty("symbol").GetString());
        Assert.Equal(5, (await fixture.Server.Get("/api/evaluate?expression=" + Uri.EscapeDataString("[counter]"))).GetProperty("value").GetDouble());
        JsonElement list = await fixture.Server.Get("/api/breakpoints");
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("error").ValueKind);
        int moved = list[0].GetProperty("address").GetInt32();
        Assert.Equal(moved, status.GetProperty("where").GetProperty("address").GetInt32());
        Assert.NotEqual(address - image.GetProperty("base").GetInt32(), moved - (await Image()).GetProperty("base").GetInt32());
        await Put();
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("done 8"), 30_000);
    }

    /// <summary>The timer of the machine was set for the old clock and the kernel looked only once in 100 ticks for a new one.</summary>
    [Fact]
    public async Task TimeGoesOnAfterAVeryFastClock()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','os'");
        await SystemFixture.Order(socket, "{'t':'clock','hz':1000000000}");
        await Task.Delay(2500);
        await SystemFixture.Order(socket, "{'t':'clock','hz':5000000}");
        async Task<long> UptimeAfter(double seconds)
        {
            // Reading all the time, because frames that wait in the socket are old.
            long last = 0;
            for (DateTime end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end;)
            {
                last = (await socket.NextJson(Block.Os)).GetProperty("uptimeMs").GetInt64();
            }
            return last;
        }
        long before = await UptimeAfter(3);
        long after = await UptimeAfter(2);
        Assert.InRange(after - before, 1200, 2800);
    }

    [Fact]
    public async Task ASnapshotTellsWhichProgramsAreBack()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen'");
        JsonElement saved = await Read(await fixture.Server.Http.PostAsJsonAsync("/api/snapshots", new { name = "programs" }));
        using TestSocket watcher = await fixture.Server.Connect();
        await watcher.NextEvent("hello");
        HttpResponseMessage loaded = await fixture.Server.Http.PostAsync($"/api/snapshots/{saved.GetProperty("id").GetInt64()}/load", null);
        Assert.Equal(HttpStatusCode.NoContent, loaded.StatusCode);
        List<string> kinds = new List<string>();
        while (!kinds.Contains("loaded"))
        {
            kinds.Add((await watcher.NextEvent("program")).GetProperty("kind").GetString()!);
        }
        Assert.Contains("ended", kinds);
    }
}
