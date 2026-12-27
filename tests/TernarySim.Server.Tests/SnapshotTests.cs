using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TernarySim.Server.Protocol;
using TernarySim.Storage;

namespace TernarySim.Server.Tests;

/// <summary>What the dialog "Saved moments" needs: a way back, standing still after loading, other names.</summary>
public sealed class SnapshotTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private HttpClient Http => fixture.Server.Http;

    private static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    private static async Task Show(TestSocket socket, string word)
    {
        await SystemFixture.Order(socket, "{'t':'text','text':'CLS\\nECHO " + word + "\\n'}");
        await Shown(socket, word);
    }

    private static Task<byte[]> Shown(TestSocket socket, string word)
    {
        return socket.NextBlock(Block.Screen, 0, (byte[] b) => SystemFixture.ScreenText(b).Contains("\n" + word + " "), 30_000);
    }

    private async Task<JsonElement[]> List()
    {
        return (await fixture.Server.Get("/api/snapshots")).EnumerateArray().ToArray();
    }

    private async Task<JsonElement[]> Automatic()
    {
        return (await List()).Where((JsonElement s) => s.GetProperty("automatic").GetBoolean()).ToArray();
    }

    private Task<HttpResponseMessage> Load(JsonElement snapshot, object request)
    {
        return Http.PostAsJsonAsync($"/api/snapshots/{snapshot.GetProperty("id").GetInt64()}/load", request);
    }

    [Fact]
    public async Task LoadingStandsStillAndKeepsTheMomentThatIsLeft()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await Show(socket, "first");
        JsonElement first = await Read(await Http.PostAsJsonAsync("/api/snapshots", new { name = "first" }));
        Assert.False(first.GetProperty("automatic").GetBoolean());
        await Show(socket, "second");

        JsonElement left = await Read(await Load(first, new { keep = "Before loading first", run = false }));
        Assert.True(left.GetProperty("automatic").GetBoolean());
        Assert.Equal("Before loading first", left.GetProperty("name").GetString());
        Assert.Contains("\nsecond\n", left.GetProperty("preview").GetString());
        await Shown(socket, "first");
        JsonElement status = await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("running").GetBoolean());
        Assert.True(status.GetProperty("powered").GetBoolean());
        long cycles = status.GetProperty("cycles").GetInt64();
        await Task.Delay(300);
        JsonElement same = await Read(await Http.PostAsJsonAsync("/api/snapshots", new { name = "still first" }));
        Assert.Contains("\nfirst\n", same.GetProperty("preview").GetString());

        // Back again, and on: the moment that was left ran.
        JsonElement leftAgain = await Read(await Load(left, new { keep = "Before going back", run = true }));
        await Shown(socket, "second");
        JsonElement running = await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("running").GetBoolean());
        Assert.True(running.GetProperty("cycles").GetInt64() > cycles);
        await Show(socket, "third");
        // A second load must not take away the way back from the first one. The user's own are not touched.
        Assert.Equal(
            [leftAgain.GetProperty("id").GetInt64(), left.GetProperty("id").GetInt64()],
            (await Automatic()).Take(2).Select((JsonElement s) => s.GetProperty("id").GetInt64()));
        string?[] names = (await List()).Select((JsonElement s) => s.GetProperty("name").GetString()).ToArray();
        Assert.Contains("first", names);
        Assert.Contains("still first", names);
    }

    [Fact]
    public async Task ASnapshotCanGetAnotherName()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement saved = await Read(await Http.PostAsJsonAsync("/api/snapshots", new { name = "old name" }));
        string path = $"/api/snapshots/{saved.GetProperty("id").GetInt64()}";
        JsonElement renamed = await Read(await Http.PutAsJsonAsync(path, new { name = "  new name " }));
        Assert.Equal("new name", renamed.GetProperty("name").GetString());
        Assert.Equal(saved.GetProperty("created").GetString(), renamed.GetProperty("created").GetString());
        Assert.Contains(await List(), (JsonElement s) => s.GetProperty("name").GetString() == "new name");
        Assert.Equal(200, (await Read(await Http.PutAsJsonAsync(path, new { name = new string('x', 300) }))).GetProperty("name").GetString()!.Length);
        Assert.Equal(HttpStatusCode.BadRequest, (await Http.PutAsJsonAsync(path, new { name = "  " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Http.PutAsJsonAsync("/api/snapshots/999999", new { name = "x" })).StatusCode);

        // An automatic one with a name of its own belongs to the user and is not replaced by the next.
        JsonElement left = await Read(await Load(saved, new { keep = "automatic", run = true }));
        JsonElement mine = await Read(await Http.PutAsJsonAsync($"/api/snapshots/{left.GetProperty("id").GetInt64()}", new { name = "mine" }));
        Assert.False(mine.GetProperty("automatic").GetBoolean());
        await Read(await Load(saved, new { keep = "automatic", run = true }));
        Assert.Contains(await List(), (JsonElement s) => s.GetProperty("name").GetString() == "mine");
    }

    [Fact]
    public async Task WhatCannotBeLoadedLeavesNothingBehind()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement good = await Read(await Http.PostAsJsonAsync("/api/snapshots", new { name = "good" }));
        long[] before = (await List()).Select((JsonElement s) => s.GetProperty("id").GetInt64()).ToArray();
        long damaged;
        using (AppDatabase database = new AppDatabase(Path.Combine(fixture.Server.Folder, "data", "ternarysim.db")))
        {
            damaged = database.AddSnapshot("damaged", "", [1, 2, 3, 4, 5]);
        }
        HttpResponseMessage refused = await Http.PostAsJsonAsync($"/api/snapshots/{damaged}/load", new { keep = "x", run = false });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Http.DeleteAsync($"/api/snapshots/{damaged}")).StatusCode);
        Assert.Equal(before, (await List()).Select((JsonElement s) => s.GetProperty("id").GetInt64()));

        // A machine that is off has no moment to keep, and then nothing is loaded either.
        await SystemFixture.Order(socket, "{'t':'power','on':false}");
        await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("powered").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await Load(good, new { keep = "x", run = false })).StatusCode);
        Assert.Equal(before, (await List()).Select((JsonElement s) => s.GetProperty("id").GetInt64()));
        Assert.Equal(HttpStatusCode.NoContent, (await Load(good, new { run = false })).StatusCode);
        JsonElement on = await socket.NextJson(Block.Status, (JsonElement s) => s.GetProperty("powered").GetBoolean());
        Assert.False(on.GetProperty("running").GetBoolean());
    }
    [Fact]
    public async Task TwoBrowsersLoadingAtOnceBothGetTheirAnswer()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement saved = await Read(await Http.PostAsJsonAsync("/api/snapshots", new { name = "shared" }));
        for (int i = 0; i < 3; i++)
        {
            HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 4).Select((int n) => Load(saved, new { keep = $"left by {n}", run = true })));
            foreach (HttpResponseMessage answer in answers)
            {
                await Read(answer);
            }
            Assert.Equal(3, (await Automatic()).Length);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await Load(saved, new { keep = " " })).StatusCode);
    }

    [Fact]
    public async Task AMomentOfThePresentSystemLeavesTheSystemFilesAlone()
    {
        // Building again would take away what the user changed in C:\SAMPLES or C:\LIB, and there is no reason to.
        using TestSocket socket = await fixture.ConnectAtPrompt();
        string stamp = Path.Combine(fixture.Server.Folder, "data", "system", "stamp.txt");
        File.WriteAllText(stamp, "of the present system");
        JsonElement saved = await Read(await Http.PostAsJsonAsync("/api/snapshots", new { name = "same system" }));
        Assert.Equal(HttpStatusCode.NoContent, (await Load(saved, new { })).StatusCode);
        Assert.Equal("of the present system", File.ReadAllText(stamp));
    }

    [Fact]
    public async Task TheNextStartBringsTheSystemFilesUpToDateAgain()
    {
        // Drive C goes back with the system files of that time. The stamp says they are the newest, so it must go.
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement saved = await Read(await Http.PostAsJsonAsync("/api/snapshots", new { name = "before an update" }));
        string stamp = Path.Combine(fixture.Server.Folder, "data", "system", "stamp.txt");
        File.WriteAllText(stamp, "of a newer system");
        Assert.Equal(HttpStatusCode.NoContent, (await Load(saved, new { })).StatusCode);
        Assert.False(File.Exists(stamp));
    }
}
