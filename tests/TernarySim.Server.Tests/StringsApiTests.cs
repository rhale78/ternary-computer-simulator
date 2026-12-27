using System.Net;
using System.Text.Json;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>Looking for texts in the memory of the running system.</summary>
public sealed class StringsApiTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    [Fact]
    public async Task TheSystemIsFullOfTexts()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        JsonElement result = await fixture.Server.Get("/api/strings?from=-797161&count=1594323");
        JsonElement[] strings = result.GetProperty("strings").EnumerateArray().ToArray();
        Assert.InRange(strings.Length, 100, 500);
        Assert.InRange(result.GetProperty("total").GetInt32(), strings.Length, 5000);
        Assert.Equal(1594323, result.GetProperty("searched").GetInt32());
        JsonElement one = strings.First((JsonElement s) => s.GetProperty("packing").GetString() == "unicode");
        Assert.Equal(one.GetProperty("text").GetString()!.Length + 1, one.GetProperty("length").GetInt32());

        // Nothing in TernDOS is packed, so everything else is chance.
        int packed = strings.Count((JsonElement s) => s.GetProperty("packing").GetString() != "unicode");
        Assert.True(packed <= 10, string.Join("\n", strings.Where((JsonElement s) => s.GetProperty("packing").GetString() != "unicode")));

        JsonElement some = await fixture.Server.Get("/api/strings?from=-797161&count=1594323&packing=unicode&min=30");
        Assert.All(some.GetProperty("strings").EnumerateArray(), (JsonElement s) => Assert.True(s.GetProperty("length").GetInt32() > 30));
        Assert.Equal(HttpStatusCode.BadRequest, (await fixture.Server.Http.GetAsync("/api/strings?packing=morse")).StatusCode);
    }
}
