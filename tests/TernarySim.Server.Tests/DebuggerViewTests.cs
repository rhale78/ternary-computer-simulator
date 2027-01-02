using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>What the code, cache and file views ask for beyond plain stepping.</summary>
public sealed class DebuggerViewTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    [Fact]
    public async Task ATraceSaysWhatWasThereBefore()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','trace'");
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nDIR\n'}");
        // A single block may come from a loop that writes no memory.
        bool register = false;
        bool memory = false;
        await socket.NextJson(Block.Trace, (JsonElement t) =>
        {
            string[] changes = [.. t.GetProperty("entries").EnumerateArray().Select((JsonElement e) => e.GetProperty("changes").GetString()!)];
            register |= changes.Any((string c) => Regex.IsMatch(c, @"^(A|B|X|SP) -?\d+ to -?\d+"));
            memory |= changes.Any((string c) => Regex.IsMatch(c, @"\[-?\d+\] -?\d+ to -?\d+"));
            return register && memory;
        }, 10_000);
    }

    [Fact]
    public async Task StepsInTheCircuitsAreTracedToo()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','trace','pipeline'");
        await SystemFixture.Order(socket, "{'t':'pause'}");
        await SystemFixture.Order(socket, @"{'t':'text','text':'X'}");
        await SystemFixture.Order(socket, "{'t':'step','unit':'instruction','count':600}");
        // The pause may fall into a loop that never touches the stack, so this waits for the first call after it.
        bool pushed = false;
        bool signed = false;
        await socket.NextJson(Block.Trace, (JsonElement t) =>
        {
            string[] changes = [.. t.GetProperty("entries").EnumerateArray().Select((JsonElement e) => e.GetProperty("changes").GetString()!)];
            pushed |= changes.Any((string c) => Regex.IsMatch(c, @"^SP -?\d+ to -?\d+"));
            signed |= changes.Any((string c) => Regex.IsMatch(c, @"sign [-0+] to [-0+]"));
            return pushed && signed;
        }, 10_000);
        await SystemFixture.Order(socket, "{'t':'run'}");
    }

    [Fact]
    public async Task ThePipelineSaysWhichAddressesTheCachesAnswered()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','pipeline'");
        CompileRequest busy = new CompileRequest { Name = "BUSY", Source = "int sum;\nint main(void) { for (int i = 0; ; i++) sum += i * 3; }", Save = true, Optimize = false };
        (await fixture.Server.Http.PostAsJsonAsync("/api/compile", busy)).EnsureSuccessStatusCode();
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\BUSY\n'}");
        JsonElement pipeline = await socket.NextJson(Block.Pipeline, (JsonElement p) =>
            p.GetProperty("cacheUses").EnumerateArray().Any((JsonElement u) => u.GetProperty("cache").GetInt32() == 1)
            && p.GetProperty("cacheUses").EnumerateArray().Any((JsonElement u) => u.GetProperty("cache").GetInt32() == 0 && u.GetProperty("hit").GetBoolean()), 20_000);
        Assert.All(pipeline.GetProperty("cacheUses").EnumerateArray(), (JsonElement u) => Assert.NotEqual(0, u.GetProperty("address").GetInt32()));
        await SystemFixture.Order(socket, "{'t':'key','code':67,'char':0,'down':true,'shift':false,'ctrl':true,'alt':false}");
    }

    [Fact]
    public async Task AForwardNamesTheRegisterThatTheInstructionReads()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','pipeline'");
        CompileRequest loads = new CompileRequest { Name = "LOADS", Source = "int list[9];\nint main(void) { int sum = 0; for (int i = 0; ; i = (i + 1) % 9) { sum += list[i]; list[i] = sum; } }", Save = true };
        (await fixture.Server.Http.PostAsJsonAsync("/api/compile", loads)).EnsureSuccessStatusCode();
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\LOADS\n'}");
        int seen = 0;
        await socket.NextJson(Block.Pipeline, (JsonElement p) =>
        {
            string text = p.GetProperty("stages")[2].GetProperty("text").GetString()!;
            foreach (JsonElement forward in p.GetProperty("forwards").EnumerateArray())
            {
                string register = forward.GetProperty("register").GetString()!;
                bool written = Regex.IsMatch(text, $@"^(LD|LDT|MOV) {register},(?!.*\b{register}\b)");
                bool read = !written && (Regex.IsMatch(text, $@"\b{register}\b") || (register == "SP" && Regex.IsMatch(text, "^(PUSH|POP|CALL|RET)")));
                Assert.True(read, $"{text} does not read {register}");
                seen += text.Contains('[') ? 1 : 0;
            }
            return seen >= 5;
        }, 30_000);
        await SystemFixture.Order(socket, "{'t':'key','code':67,'char':0,'down':true,'shift':false,'ctrl':true,'alt':false}");
    }

    [Fact]
    public async Task AMissSaysWhichAddressHeldThePlace()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','pipeline'");
        // The two words lie 2 * 2187 trytes apart, so they push each other out of the data cache.
        CompileRequest rivals = new CompileRequest { Name = "RIVALS", Source = "int list[2188];\nint main(void) { int sum = 0; for (;;) { sum += list[0] + list[2187]; list[1] = sum; } }", Save = true };
        (await fixture.Server.Http.PostAsJsonAsync("/api/compile", rivals)).EnsureSuccessStatusCode();
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nH:\\RIVALS\n'}");
        static bool Taken(JsonElement use) => use.GetProperty("held").ValueKind == JsonValueKind.Number;
        JsonElement pipeline = await socket.NextJson(Block.Pipeline, (JsonElement p) => p.GetProperty("cacheUses").EnumerateArray().Any(Taken), 20_000);
        Assert.All(pipeline.GetProperty("cacheUses").EnumerateArray().Where(Taken), (JsonElement use) =>
        {
            Assert.False(use.GetProperty("hit").GetBoolean());
            int apart = use.GetProperty("held").GetInt32() - use.GetProperty("address").GetInt32();
            Assert.NotEqual(0, apart);
            Assert.InRange(((apart % 2187) + 2187) % 2187, 0, 1);
        });
        await SystemFixture.Order(socket, "{'t':'key','code':67,'char':0,'down':true,'shift':false,'ctrl':true,'alt':false}");
    }

    [Fact]
    public async Task FoldersCanBeMadeOnDriveH()
    {
        string query = "?path=" + Uri.EscapeDataString(@"H:\GAMES");
        StringContent nothing = new StringContent("{}", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.NoContent, (await fixture.Server.Http.PostAsync("/api/folder" + query, nothing)).StatusCode);
        Assert.Empty((await fixture.Server.Get("/api/files" + query)).EnumerateArray());
        Assert.Equal(HttpStatusCode.Conflict, (await fixture.Server.Http.PostAsync("/api/folder" + query, nothing)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await fixture.Server.Http.DeleteAsync("/api/file" + query)).StatusCode);
    }

    [Fact]
    public async Task DisassemblyNeverRunsOverALabel()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement kernel = (await fixture.Server.Get("/api/images")).EnumerateArray().Single((JsonElement i) => i.GetProperty("id").GetString() == "kernel");
        int start = kernel.GetProperty("base").GetInt32();
        HashSet<int> seen = new HashSet<int>();
        while (start < kernel.GetProperty("base").GetInt32() + kernel.GetProperty("size").GetInt32())
        {
            foreach (JsonElement line in (await fixture.Server.Get($"/api/disassembly?address={start}&count=2000")).EnumerateArray())
            {
                seen.Add(line.GetProperty("address").GetInt32());
                start = line.GetProperty("address").GetInt32() + line.GetProperty("trytes").GetArrayLength();
            }
        }
        int[] labels = kernel.GetProperty("functions").EnumerateArray().Select((JsonElement f) => f.GetProperty("address").GetInt32()).ToArray();
        Assert.DoesNotContain(labels, (int label) => !seen.Contains(label));
    }
}
