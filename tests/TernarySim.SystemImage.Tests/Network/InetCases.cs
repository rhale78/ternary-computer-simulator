using System.Runtime.CompilerServices;
using System.Text.Json;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>tests/shared/inet-cases.json, the datagrams that the machine and the gateway share.</summary>
internal static class InetCases
{
    private static readonly JsonElement Cases = Load();

    public static List<JsonElement> All(string part)
    {
        return [.. Cases.GetProperty(part).EnumerateArray()];
    }

    public static JsonElement Good(string name)
    {
        return All("good").Single(item => item.GetProperty("name").GetString() == name);
    }

    public static byte[] Bytes(JsonElement item, string name = "hex")
    {
        return Convert.FromHexString(item.GetProperty(name).GetString()!);
    }

    /// <summary>The numbers of a C array: first how many bytes, then the bytes.</summary>
    public static IEnumerable<int> Counted(byte[] bytes)
    {
        return bytes.Select(b => (int)b).Prepend(bytes.Length);
    }

    public static IEnumerable<int> Address(string text)
    {
        return text.Split('.').Select(int.Parse);
    }

    private static JsonElement Load([CallerFilePath] string here = "")
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "shared", "inet-cases.json"))).RootElement;
    }
}
