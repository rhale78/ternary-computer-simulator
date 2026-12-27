using System.Text.Json;
using TernarySim.Circuits.Export;

namespace TernarySim.Circuits.Tests.Export;

/// <summary>The drawing of a cell as JSON, for programs that make pictures of it (the book's schematics).</summary>
public sealed class TransistorDrawingJsonTests
{
    [Fact]
    public void TheDrawingOfNti_HasItsTwoDevices_AndOneStatePerInput()
    {
        using JsonDocument document = JsonDocument.Parse(TransistorDrawingJson.Write(Gates.Nti));
        JsonElement root = document.RootElement;
        Assert.Equal("NTI", root.GetProperty("cell").GetString());
        Assert.Equal(2, root.GetProperty("devices").GetArrayLength());
        Assert.Equal(3, root.GetProperty("states").GetArrayLength());
        Assert.True(root.GetProperty("width").GetInt32() > 0);
    }

    [Fact]
    public void EveryDevice_ShowsItsKindThresholdAndPlace()
    {
        using JsonDocument document = JsonDocument.Parse(TransistorDrawingJson.Write(Gates.Sti));
        JsonElement devices = document.RootElement.GetProperty("devices");
        Assert.Equal(8, devices.GetArrayLength());
        int high = 0;
        foreach (JsonElement device in devices.EnumerateArray())
        {
            string type = device.GetProperty("type").GetString()!;
            Assert.True(type == "p" || type == "n");
            high += device.GetProperty("threshold").GetString() == "high" ? 1 : 0;
            Assert.InRange(device.GetProperty("x").GetDouble(), 0, document.RootElement.GetProperty("width").GetInt32());
            Assert.InRange(device.GetProperty("y").GetDouble(), 0, document.RootElement.GetProperty("height").GetInt32());
        }
        Assert.Equal(4, high);
    }

    [Fact]
    public void TheStatesOfNti_SayWhichDeviceConductsForEachInput()
    {
        using JsonDocument document = JsonDocument.Parse(TransistorDrawingJson.Write(Gates.Nti));
        JsonElement states = document.RootElement.GetProperty("states");
        // Input order of the table: A = -, 0, +  ->  one conducting device each (the P device for -, the N device for 0 and +).
        for (int index = 0; index < 3; index++)
        {
            Assert.Equal(1, states[index].GetProperty("on").GetArrayLength());
        }
    }
}
