using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TernarySim.Server.Protocol;
using Xunit.Abstractions;

namespace TernarySim.Server.Tests;

/// <summary>POST /api/capture on the real computer with its operating system.</summary>
public sealed class CaptureApiTests(SystemFixture fixture, ITestOutputHelper output) : IClassFixture<SystemFixture>
{
    private async Task<(HttpStatusCode Status, JsonElement Answer)> Post(string json)
    {
        HttpResponseMessage response = await fixture.Server.Http.PostAsync("/api/capture", new StringContent(json, Encoding.UTF8, "application/json"));
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    private static JsonElement[] Presets()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "TernarySim.slnx")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "web", "src", "scope", "presets.json"))).RootElement.EnumerateArray().ToArray();
    }

    /// <summary>The view offers these with one click, so their wires must exist, and their events must come even while the computer waits at the prompt.</summary>
    [Fact]
    public async Task EveryPresetOfTheViewShowsItsEvent()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement[] presets = Presets();
        Assert.Equal(6, presets.Length);
        foreach (JsonElement preset in presets)
        {
            string id = preset.GetProperty("id").GetString()!;
            // The computer starts with the faster adder, and the view then asks for the other version of an example.
            JsonObject asked = JsonNode.Parse(preset.ToString())!.AsObject();
            if (asked["fastAdder"] is JsonObject other)
            {
                foreach (KeyValuePair<string, JsonNode?> part in other)
                {
                    asked[part.Key] = part.Value?.DeepClone();
                }
            }
            (HttpStatusCode status, JsonElement answer) = await Post(asked.ToJsonString());
            Assert.True(status == HttpStatusCode.OK, $"{id}: {answer}");
            Assert.False(answer.TryGetProperty("missed", out JsonElement missed), $"{id}: {missed}");
            Assert.Equal(preset.GetProperty("cycles").GetInt32(), answer.GetProperty("cycles").GetInt32());
            Assert.Equal(preset.GetProperty("before").GetInt32(), id == "clock" ? 0 : answer.GetProperty("event").GetInt32());
            Assert.Equal(asked["signals"]!.AsArray().Count, answer.GetProperty("signals").GetArrayLength());
            Assert.Contains(answer.GetProperty("signals").EnumerateArray(), (JsonElement s) => s.GetProperty("changes").GetArrayLength() > 2);
            output.WriteLine($"{id}: {answer.GetProperty("eventText")}, {answer.ToString().Length} characters");
        }
    }

    [Theory]
    [InlineData("""{"signals":[{"path":"u1/xyz","port":"A"},{"path":"u1","port":"NOPE"}],"cycles":27}""", "u1/xyz", "NOPE")]
    [InlineData("""{"signals":[null],"cycles":27}""", "empty", "")]
    [InlineData("""{"signals":[{"port":"A"}],"cycles":27}""", "empty", "path")]
    [InlineData("""{"signals":[{"path":"u1"}],"cycles":27}""", "empty", "port")]
    [InlineData("""{"signals":[],"cycles":5}""", "9 to 729", "")]
    [InlineData("""{"signals":[],"cycles":27,"trigger":{"kind":"address","address":"no_such_name"}}""", "no_such_name", "")]
    [InlineData("""{"signals":""", "", "")]
    public async Task WrongRequestsGetAnExplanation(string json, string says, string also)
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        (HttpStatusCode status, JsonElement answer) = await Post(json);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(says, answer.GetProperty("error").GetString());
        Assert.Contains(also, answer.GetProperty("error").GetString());
    }

    /// <summary>With circuits on show and the machine paused, they hold the state. The capture must start from exactly that moment.</summary>
    [Fact]
    public async Task APausedCircuitIsContinuedAndDoesNotMove()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt("'status','screen','pipeline','cpu'");
        CompileRequest busy = new CompileRequest { Name = "SPIN2", Source = "int sum;\nint main(void) { for (int i = 0; ; i++) sum += i * 3; }", Save = true };
        (await fixture.Server.Http.PostAsJsonAsync("/api/compile", busy)).EnsureSuccessStatusCode();
        await SystemFixture.Order(socket, @"{'t':'text','text':'H:\\SPIN2\n'}");
        await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("program").ValueKind == JsonValueKind.Object && s.GetProperty("program").GetProperty("name").GetString() == "SPIN2");
        await SystemFixture.Order(socket, "{'t':'pause'}");
        await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("running").GetBoolean());
        await SystemFixture.Order(socket, "{'t':'step','unit':'cycle'}");
        JsonElement before = await socket.NextJson(Block.Pipeline, (JsonElement p) => p.GetProperty("live").GetBoolean());
        string request = """{"signals":[{"path":"u1/core/fetch","port":"PC"}],"cycles":81}""";
        (_, JsonElement first) = await Post(request);
        (_, JsonElement second) = await Post(request);
        Assert.True(first.GetProperty("ahead").GetBoolean());
        Assert.Equal(first.ToString(), second.ToString());
        int execute = first.GetProperty("stages")[2][0].GetInt32();
        JsonElement stage = before.GetProperty("stages")[2];
        Assert.Equal(stage.GetProperty("valid").GetBoolean(), execute >= 0);
        if (execute >= 0)
        {
            Assert.Equal(stage.GetProperty("address").GetInt32(), first.GetProperty("instructions")[execute].GetProperty("address").GetInt32());
        }
        await SystemFixture.Order(socket, "{'t':'run'}");
        await SystemFixture.Order(socket, "{'t':'key','code':67,'char':0,'down':true,'shift':false,'ctrl':true,'alt':false}");
        await SystemFixture.Order(socket, @"{'t':'text','text':'CLS\nECHO not disturbed\n'}");
        await socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\nnot disturbed "), 60_000);
    }
}
