using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

public sealed class RestTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private HttpClient Http => fixture.Server.Http;

    private string Share => Path.Combine(fixture.Server.Folder, "data", "share");

    private static StringContent Body(string json)
    {
        return new StringContent(json.Replace('\'', '"'), Encoding.UTF8, "application/json");
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    [Fact]
    public async Task DisassemblyHasLabelsAndSourceLines()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement images = await fixture.Server.Get("/api/images");
        JsonElement kernel = images.EnumerateArray().First((JsonElement i) => i.GetProperty("id").GetString() == "kernel");
        JsonElement function = kernel.GetProperty("functions").EnumerateArray().First((JsonElement f) => f.GetProperty("name").GetString() == "mem_init");
        int address = function.GetProperty("address").GetInt32();
        JsonElement[] lines = (await fixture.Server.Get($"/api/disassembly?address={address}&before=10&count=20")).EnumerateArray().ToArray();
        Assert.Equal(30, lines.Length);
        Assert.Equal(address, lines[10].GetProperty("address").GetInt32());
        Assert.Equal("mem_init", lines[10].GetProperty("label").GetString());
        for (int i = 1; i < lines.Length; i++)
        {
            Assert.Equal(lines[i].GetProperty("address").GetInt32(),
                lines[i - 1].GetProperty("address").GetInt32() + lines[i - 1].GetProperty("trytes").GetArrayLength());
        }
        JsonElement withLine = lines.Skip(10).First((JsonElement l) => l.GetProperty("line").ValueKind == JsonValueKind.Number);
        string file = withLine.GetProperty("file").GetString()!;
        JsonElement source = await fixture.Server.Get("/api/source?image=kernel&file=" + Uri.EscapeDataString(file));
        Assert.Contains("mem_init", source.GetProperty("text").GetString());
        Assert.Contains(source.GetProperty("lines").EnumerateArray(), (JsonElement l) => l.GetProperty("line").GetInt32() == withLine.GetProperty("line").GetInt32());
        HttpResponseMessage missing = await Http.GetAsync("/api/source?image=kernel&file=" + Uri.EscapeDataString(@"..\..\TernarySim.slnx"));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task CompilesSavesAndRunsAProgram()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        string source = "#include <stdio.h>\nint twice(int n)\n{\n    return n + n;\n}\nint main(void)\n{\n    printf(\"answer %d\\n\", twice(21));\n    return 0;\n}\n";
        CompileRequest request = new CompileRequest { Language = "c", Name = "answer.c", Source = source, Save = true };
        JsonElement result = await Json(await Http.PostAsJsonAsync("/api/compile", request));
        Assert.True(result.GetProperty("success").GetBoolean(), result.GetProperty("diagnostics").ToString());
        Assert.Equal(@"H:\ANSWER.EXE", result.GetProperty("savedAs").GetString());
        Assert.Contains("twice", result.GetProperty("assembly").GetString());
        Assert.Contains(result.GetProperty("listing").EnumerateArray(), (JsonElement l) => l.GetProperty("label").GetString() == "twice" && l.GetProperty("line").GetInt32() == 2);
        Assert.True(File.Exists(Path.Combine(Share, "ANSWER.SYM")));
        await SystemFixture.Order(socket, @"{'t':'text','text':'H:\\ANSWER\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nanswer 42 "), 30_000);

        JsonElement wrong = await Json(await Http.PostAsJsonAsync("/api/compile", request with { Source = "int main(void) { return x; }", Save = false }));
        Assert.False(wrong.GetProperty("success").GetBoolean());
        Assert.Contains(wrong.GetProperty("diagnostics").EnumerateArray(), (JsonElement d) => d.GetProperty("isError").GetBoolean());
        HttpResponseMessage badName = await Http.PostAsJsonAsync("/api/compile", request with { Name = "a b?.c" });
        Assert.Equal(HttpStatusCode.BadRequest, badName.StatusCode);
    }

    [Theory]
    [InlineData(@"H:\..\ternarysim.db")]
    [InlineData(@"H:\a\..\..\ternarysim.db")]
    [InlineData(@"H:/../ternarysim.db")]
    [InlineData(@"H:\C:\Windows\win.ini")]
    [InlineData(@"H:\NOTES.TXT:stream")]
    [InlineData(@"H:\NUL")]
    [InlineData(@"H:\.. \ternarysim.db")]
    [InlineData(@"D:\x.txt")]
    [InlineData(@"\\server\share\x")]
    public async Task PathsCannotLeaveTheSharedFolder(string path)
    {
        // The machine is on, when drive C cannot be changed. That is no answer for a path of another drive.
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen'");
        string query = "/api/file?path=" + Uri.EscapeDataString(path);
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.GetAsync(query)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.PutAsync(query, Body("{'text':'x'}"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.DeleteAsync(query)).StatusCode);
    }

    [Fact]
    public async Task FilesOnDriveHComeAndGo()
    {
        using TestSocket socket = await fixture.Server.Connect();
        string query = "/api/file?path=" + Uri.EscapeDataString(@"H:\NOTE.TXT");
        Assert.Equal(HttpStatusCode.NoContent, (await Http.PutAsync(query, Body("{'text':'zażółć'}"))).StatusCode);
        Assert.Equal("zażółć", File.ReadAllText(Path.Combine(Share, "NOTE.TXT")));
        JsonElement change = await socket.NextEvent("filesChanged");
        Assert.StartsWith(@"H:\", change.GetProperty("path").GetString());
        Assert.Equal("zażółć", (await fixture.Server.Get(query)).GetProperty("text").GetString());
        JsonElement list = await fixture.Server.Get("/api/files?path=" + Uri.EscapeDataString(@"H:\"));
        Assert.Contains(list.EnumerateArray(), (JsonElement f) => f.GetProperty("path").GetString() == @"H:\NOTE.TXT");
        Assert.Contains(list.EnumerateArray(), (JsonElement f) => f.GetProperty("name").GetString() == "README.TXT");
        Assert.Equal(HttpStatusCode.NoContent, (await Http.DeleteAsync(query)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Http.GetAsync(query)).StatusCode);
    }

    [Fact]
    public async Task DriveCIsReadOnlyWhileTheMachineIsOn()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        string query = "/api/file?path=" + Uri.EscapeDataString(@"C:\HELLO.TXT");
        HttpResponseMessage refused = await Http.PutAsync(query, Body("{'text':'hi'}"));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        await SystemFixture.Order(socket, "{'t':'power','on':false}");
        await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("powered").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await Http.PutAsync(query, Body("{'text':'hi from outside'}"))).StatusCode);
        Assert.Equal("hi from outside", (await fixture.Server.Get(query)).GetProperty("text").GetString());
        await SystemFixture.Order(socket, "{'t':'power','on':true}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains(@"C:\>"), 60_000);
        await SystemFixture.Order(socket, @"{'t':'text','text':'TYPE C:\\HELLO.TXT\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("hi from outside"), 30_000);
    }

    [Fact]
    public async Task SnapshotBringsMemoryAndDiskBack()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nECHO one > C:\\SNAP.TXT\nECHO before\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nbefore "), 30_000);
        JsonElement snapshot = await Json(await Http.PostAsync("/api/snapshots", Body("{'name':'test'}")));
        Assert.Contains("before", snapshot.GetProperty("preview").GetString());
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nDEL C:\\SNAP.TXT\nECHO after\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nafter "), 30_000);
        long id = snapshot.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.NoContent, (await Http.PostAsync($"/api/snapshots/{id}/load", null)).StatusCode);
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nbefore "), 30_000);
        await SystemFixture.Order(socket, @"{'t':'text','text':'TYPE C:\\SNAP.TXT\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\none"), 30_000);
        Assert.Equal(HttpStatusCode.NoContent, (await Http.DeleteAsync($"/api/snapshots/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Http.PostAsync($"/api/snapshots/{id}/load", null)).StatusCode);
    }

    [Fact]
    public async Task BenchComparesSettings()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement results = await Json(await Http.PostAsync("/api/bench", Body(
            @"{'program':'MEM','features':[{'pipeline':true,'icache':true,'dcache':true,'waitStates':2},{'pipeline':false,'icache':false,'dcache':false,'waitStates':2}]}")));
        long quick = results[0].GetProperty("counters").GetProperty("cycles").GetInt64();
        long slow = results[1].GetProperty("counters").GetProperty("cycles").GetInt64();
        Assert.True(quick > 1000 && slow > quick, $"{quick} and {slow}");
        foreach (JsonElement counters in results.EnumerateArray().Select((JsonElement result) => result.GetProperty("counters")))
        {
            long[] causes = counters.GetProperty("causes").EnumerateArray().Select((JsonElement cause) => cause.GetInt64()).ToArray();
            Assert.Equal(Enum.GetValues<TernarySim.Machine.CycleCause>().Length, causes.Length);
            Assert.Equal(counters.GetProperty("cycles").GetInt64(), causes.Sum());
            Assert.Equal(counters.GetProperty("instructions").GetInt64(), causes[0]);
            Assert.True(counters.GetProperty("branchesTaken").GetInt64() <= counters.GetProperty("branches").GetInt64());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.PostAsync("/api/bench", Body("{'program':'MEM','features':[]}"))).StatusCode);
    }

    [Fact]
    public async Task SettingsProgressAndLabAreKept()
    {
        Assert.Equal("null", await Http.GetStringAsync("/api/settings/theme"));
        Assert.Equal(HttpStatusCode.NoContent, (await Http.PutAsync("/api/settings/theme", Body("{'dark':true}"))).StatusCode);
        Assert.True((await fixture.Server.Get("/api/settings/theme")).GetProperty("dark").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.PutAsync("/api/settings/a%2Fb", Body("1"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.PutAsync("/api/settings/theme", Body("{"))).StatusCode);
        await Http.PutAsync("/api/progress", Body("{'gates':{'step':3,'done':false,'updated':'2026-12-24'}}"));
        Assert.Equal(3, (await fixture.Server.Get("/api/progress")).GetProperty("gates").GetProperty("step").GetInt32());
        await Http.PutAsync("/api/lab", Body("[{'name':'half adder'}]"));
        Assert.Equal(1, (await fixture.Server.Get("/api/lab")).GetArrayLength());
    }

    [Fact]
    public async Task DiagnosticsWithTheOptOutSignalAreDropped()
    {
        string path = Path.Combine(fixture.Server.Folder, "data", "ternarysim.db");
        using Storage.AppDatabase database = new Storage.AppDatabase(path);
        using HttpRequestMessage optedOut = new HttpRequestMessage(HttpMethod.Post, "/api/diagnostics") { Content = Body("{'kind':'secret','text':''}") };
        optedOut.Headers.Add("Sec-GPC", "1");
        Assert.Equal(HttpStatusCode.NoContent, (await Http.SendAsync(optedOut)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Http.PostAsync("/api/diagnostics", Body("{'kind':'start','text':''}"))).StatusCode);
        Assert.Empty(database.ListDiagnostics("secret", 10));
        Assert.Single(database.ListDiagnostics("start", 10));
    }

    [Fact]
    public async Task OversizedBodiesAreRefused()
    {
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Put, "/api/file?path=" + Uri.EscapeDataString(@"H:\BIG.BIN"))
        {
            Content = new ByteArrayContent(new byte[(4 << 20) + 1]),
        };
        // The server refuses by the announced length and hangs up. A client that is still sending then sometimes sees a
        // broken connection instead of the answer, so this one asks before it sends.
        request.Headers.ExpectContinue = true;
        HttpResponseMessage response = await Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.False(File.Exists(Path.Combine(Share, "BIG.BIN")));
    }
}
