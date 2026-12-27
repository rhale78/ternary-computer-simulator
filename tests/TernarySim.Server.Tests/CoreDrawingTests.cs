using System.Text.Json;
using TernarySim.Hardware;
using TernarySim.Server.Circuits;
using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

/// <summary>The page comes with a finished drawing of the processor core. It only helps while it shows the core that Hardware builds.</summary>
public class CoreDrawingTests
{
    [Fact]
    public void The_drawing_that_comes_with_the_page_shows_this_core()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "TernarySim.slnx")))
        {
            root = Path.GetDirectoryName(root)!;
        }
        JsonElement drawn = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "web", "src", "explorer", "layout", "core.fixture.json"))).RootElement;
        CellCatalog catalog = new CellCatalog(Board.Elaborate(new CpuOptions(true)), new TransistorSource().CountOf);
        string name = drawn.GetProperty("core").GetProperty("name").GetString()!;
        JsonElement core = Json(catalog.Describe(name)!);
        const string Help = "The core has changed. Start the server and run 'node tools/core-drawing.mjs http://localhost:5200' in the web folder.";
        foreach (string part in (string[])["ports", "nets", "portNets", "instances"])
        {
            Assert.True(JsonElement.DeepEquals(core.GetProperty(part), drawn.GetProperty("core").GetProperty(part)), $"{part}: {Help}");
        }

        // The boxes in the drawing get their shape from what is in them, down to the gates.
        SortedDictionary<string, string> sizes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        Queue<string> open = new Queue<string>([name]);
        while (open.TryDequeue(out string? next))
        {
            CellDto cell = catalog.Describe(next)!;
            if (cell.Instances is null || !sizes.TryAdd(next, $"{cell.Instances.Length} {cell.Nets!.Length}"))
            {
                continue;
            }
            foreach (string child in cell.Instances.Select((InstanceDto i) => i.Cell).Distinct())
            {
                open.Enqueue(child);
            }
        }
        string[] now = [.. sizes.Select((KeyValuePair<string, string> s) => $"{s.Key} {s.Value}")];
        string[] then = drawn.TryGetProperty("sizes", out JsonElement list) ? [.. list.EnumerateArray().Select((JsonElement e) => e.GetString()!)] : [];
        Assert.True(now.SequenceEqual(then), $"{string.Join(", ", now.Except(then).Take(5))}: {Help}");
    }

    private static JsonElement Json(CellDto cell)
    {
        return JsonDocument.Parse(JsonSerializer.Serialize(cell, WireJson.Default.CellDto)).RootElement;
    }
}
