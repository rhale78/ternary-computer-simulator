using System.Net;
using System.Text.Json;
using TernarySim.Hardware;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

public class CircuitApiTests
{
    [Fact]
    public async Task Design_and_cells_describe_the_whole_tree()
    {
        await using TestServer server = await TestServer.Start();
        JsonElement design = await server.Get("/api/design");
        Assert.True(design.GetProperty("gates").GetInt32() > 50);
        Assert.NotEmpty(design.GetProperty("criticalPath").EnumerateArray());
        string top = design.GetProperty("top").GetString()!;

        Queue<string> pending = new Queue<string>([top]);
        HashSet<string> seen = [top];
        while (pending.TryDequeue(out string? name))
        {
            JsonElement cell = (await server.Get("/api/cells?names=" + Uri.EscapeDataString(name)))[0];
            Assert.Equal(name, cell.GetProperty("name").GetString());
            if (cell.GetProperty("kind").GetString() != "module")
            {
                Assert.False(cell.TryGetProperty("nets", out _));
                continue;
            }
            int nets = cell.GetProperty("nets").GetArrayLength();
            foreach (JsonElement instance in cell.GetProperty("instances").EnumerateArray())
            {
                foreach (JsonProperty connection in instance.GetProperty("connections").EnumerateObject())
                {
                    Assert.All(connection.Value.EnumerateArray(), (JsonElement slice) => Assert.InRange(slice[0].GetInt32(), 0, nets - 1));
                }
                string child = instance.GetProperty("cell").GetString()!;
                if (seen.Add(child))
                {
                    pending.Enqueue(child);
                }
            }
        }
        Assert.Contains("SUM", seen);
    }

    [Fact]
    public async Task Gates_carry_their_table()
    {
        await using TestServer server = await TestServer.Start();
        JsonElement cells = await server.Get("/api/cells?names=NTI,nothing,CONS");
        Assert.Equal(2, cells.GetArrayLength());
        JsonElement nti = cells[0];
        Assert.Equal("gate", nti.GetProperty("kind").GetString());
        Assert.Equal([2, 0, 0], nti.GetProperty("table").EnumerateArray().Select((JsonElement e) => e.GetInt32()));
        Assert.Equal("Y", nti.GetProperty("ports")[1].GetProperty("name").GetString());
        Assert.Equal("out", nti.GetProperty("ports")[1].GetProperty("direction").GetString());
    }

    [Fact]
    public void Pins_of_a_chip_say_what_they_are_for()
    {
        CellCatalog catalog = new CellCatalog(Board.Elaborate(new CpuOptions()), new TransistorSource().CountOf);
        CellDto chip = catalog.Describe("InterruptController")!;
        Assert.Contains("last cycle", chip.Ports.Single((PortDto port) => port.Name == "READY").Doc);
        Assert.Null(catalog.Describe("NTI")!.Ports[0].Doc);
        Assert.DoesNotContain("\"doc\"", JsonSerializer.Serialize(catalog.Describe("NTI")!.Ports, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    [Fact]
    public async Task Find_looks_at_names_and_titles()
    {
        await using TestServer server = await TestServer.Start();
        JsonElement found = await server.Get("/api/find?q=adder");
        Assert.InRange(found.GetArrayLength(), 1, 50);
        Assert.Contains("adder", found[0].GetProperty("path").GetString());
        Assert.Equal(0, (await server.Get("/api/find?q=")).GetArrayLength());
    }

    [Fact]
    public async Task Unknown_addresses_answer_with_an_error_object()
    {
        await using TestServer server = await TestServer.Start();
        HttpResponseMessage response = await server.Http.GetAsync("/api/nonsense");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("\"error\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Watching_sends_levels_that_change()
    {
        await using TestServer server = await TestServer.Start();
        string cpu = (await server.Get("/api/design")).GetProperty("cpu").GetString()!;
        using TestSocket socket = await server.Connect();
        JsonElement hello = await socket.NextEvent("hello");
        Assert.Equal(1, hello.GetProperty("version").GetInt32());
        await socket.Send("""{"t":"subscribe","blocks":["status"],"fps":60}""");
        await socket.Send($$"""{"t":"watch","items":[{"id":7,"path":"{{cpu}}","kind":"nets"},{"id":8,"path":"","kind":"activity"}]}""");
        byte[] first = await socket.NextBlock(Block.Nets, 7);
        Assert.All(first, (byte level) => Assert.InRange(level, 0, 4));
        byte[] second = await socket.NextBlock(Block.Nets, 7);
        Assert.Equal(first.Length, second.Length);
        Assert.NotEqual(first, second);
        await socket.NextBlock(Block.Activity, 8, (byte[] p) => BitConverter.ToSingle(p, 0) is > 0 and <= 1);
    }

    [Fact]
    public async Task Watching_a_missing_part_gives_a_notice()
    {
        await using TestServer server = await TestServer.Start();
        using TestSocket socket = await server.Connect();
        await socket.Send("""{"t":"watch","items":[{"id":1,"path":"no/such/part","kind":"nets"}]}""");
        JsonElement notice = await socket.NextEvent("notice");
        Assert.Contains("no/such/part", notice.GetProperty("text").GetString());
    }
}
