using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TernarySim.Server.Protocol;
using TernarySim.Storage;
using TernarySim.Toolchain;
using TernarySim.Toolchain.Asm;

namespace TernarySim.Server.Tests;

/// <summary>The way from the dialog to the bare machine and back, with the real system.</summary>
public sealed class BareApiTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private HttpClient Http => fixture.Server.Http;

    private async Task<JsonElement> Load(object request)
    {
        HttpResponseMessage response = await Http.PostAsJsonAsync("/api/bare", request);
        string text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
        return JsonDocument.Parse(text).RootElement;
    }

    [Fact]
    public async Task AProgramRunsAloneAndTernDosGoesOnAfterwards()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await SystemFixture.Order(socket, "{'t':'text','text':'CLS\\nECHO BEFORE\\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nBEFORE "), 30_000);

        JsonElement samples = await fixture.Server.Get("/api/bare/samples");
        Assert.Equal(["ADD.ASM", "SUM.ASM", "HELLO.ASM", "DMA.ASM", "BLINK.ASM", "PAGES.ASM"], samples.EnumerateArray().Select((JsonElement s) => s.GetProperty("name").GetString()));
        Assert.Equal("Adds two numbers", samples[0].GetProperty("title").GetString());

        JsonElement loaded = await Load(new { name = "MY.ASM", text = samples[2].GetProperty("text").GetString() });
        Assert.True(loaded.GetProperty("success").GetBoolean());
        JsonElement program = loaded.GetProperty("program");
        Assert.True(program.GetProperty("wasOn").GetBoolean());
        await SystemFixture.Order(socket, "{'t':'run'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("Hello from a bare machine!"), 30_000);

        JsonElement image = (await fixture.Server.Get("/api/images")).EnumerateArray().Single((JsonElement i) => i.GetProperty("path").GetString() == @"BARE\MY.ASM");
        JsonElement source = await fixture.Server.Get($"/api/source?image={image.GetProperty("id").GetString()}&file=MY.ASM");
        Assert.Contains("SCREEN", source.GetProperty("text").GetString());

        // What cannot work on a machine without a system says so and changes nothing.
        Assert.Equal(HttpStatusCode.Conflict, (await Http.PostAsJsonAsync("/api/snapshots", new { name = "x" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Http.PostAsJsonAsync("/api/bare/leave", new { })).StatusCode);
        await SystemFixture.Order(socket, "{'t':'text','text':'ECHO AFTER\\n'}");
        await socket.NextBlock(
            Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b) is string s && s.Contains("\nBEFORE ") && s.Contains("\nAFTER "), 30_000);
    }

    /// <summary>The memory view shows numbers as numbers and texts as texts, because the program says what stands where.</summary>
    [Fact]
    public async Task ThePageLearnsWhatStandsInTheDataOfAProgram()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await Load(new
        {
            name = "TYPES.ASM",
            address = "1000",
            text = "_start: HLT\n .data\nsum: .word 1\nlist: .word 2, 3\n .tryte 9\n .float 0.5\n .bss\npeople: .type 3, char, 4, word\n .space 18\n",
        });
        JsonElement image = (await fixture.Server.Get("/api/images")).EnumerateArray().Single((JsonElement i) => i.GetProperty("path").GetString() == @"BARE\TYPES.ASM");
        int data = image.GetProperty("functions").EnumerateArray().Single((JsonElement f) => f.GetProperty("name").GetString() == "sum").GetProperty("address").GetInt32();
        Assert.Equal(
            [$"sum {data}: 1 x word 1", $"list {data + 2}: 1 x word 2", $"- {data + 7}: 1 x float 1", $"people {data + 9}: 3 x char 4 word 1"],
            image.GetProperty("data").EnumerateArray().Select((JsonElement d) =>
                $"{d.GetProperty("name").GetString() ?? "-"} {d.GetProperty("address").GetInt32()}: {d.GetProperty("repeat").GetInt32()} x "
                + string.Join(' ', d.GetProperty("groups").EnumerateArray().Select((JsonElement g) => $"{g.GetProperty("kind").GetString()} {g.GetProperty("count").GetInt32()}"))));
        Assert.Equal(HttpStatusCode.NoContent, (await Http.PostAsJsonAsync("/api/bare/leave", new { })).StatusCode);
    }

    [Fact]
    public async Task MistakesAreListedAndNothingChanges()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement result = await Load(new { name = "BAD.ASM", text = "_start: NOP\n MOVE A, 1\n" });
        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Equal(2, result.GetProperty("diagnostics")[0].GetProperty("line").GetInt32());
        Assert.Contains((await fixture.Server.Get("/api/images")).EnumerateArray(), (JsonElement i) => i.GetProperty("id").GetString() == "kernel");
        Assert.False((await Load(new { text = "NOP", address = "nowhere" })).GetProperty("success").GetBoolean());
    }

    [Fact]
    public async Task FilesAndNumbersCanBeLoaded()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await Http.PutAsJsonAsync(@"/api/file?path=H:\ONE.TXT", new { text = "2000: 0 0" });
        Assert.Equal(2000, (await Load(new { path = @"H:\ONE.TXT" })).GetProperty("program").GetProperty("start").GetInt32());

        const string source = "_start: MOV A, there\n HLT\nthere: .word 5\n";
        AssemblyOutput built = Assembler.Assemble([new SourceText("TWO.ASM", source)], new AssemblerOptions());
        byte[] program = TryteFile.ToBytes(built.Program!.ToTrytes());
        await Http.PutAsJsonAsync(@"/api/file?path=H:\TWO.EXE", new { base64 = Convert.ToBase64String(program) });
        await Http.PutAsJsonAsync(@"/api/file?path=H:\TWO.SYM", new { text = built.Symbols!.ToText() });
        await Http.PutAsJsonAsync(@"/api/file?path=H:\TWO.ASM", new { text = source });
        JsonElement two = (await Load(new { path = @"H:\TWO.EXE", address = "5000" })).GetProperty("program");
        Assert.Equal((@"H:\TWO.EXE", 5000), (two.GetProperty("path").GetString(), two.GetProperty("base").GetInt32()));
        JsonElement line = (await fixture.Server.Get("/api/disassembly?address=5000&count=1"))[0];
        Assert.Equal("MOV A, there", line.GetProperty("text").GetString());
        Assert.Equal(1, line.GetProperty("line").GetInt32());

        Assert.Equal(1000, (await Load(new { name = "three.exe", base64 = Convert.ToBase64String(program) })).GetProperty("program").GetProperty("base").GetInt32());
        string base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("HLT"));
        Assert.True((await Load(new { name = "four.asm", base64 })).GetProperty("success").GetBoolean());
        await Http.PostAsJsonAsync("/api/bare/leave", new { });
    }
}
