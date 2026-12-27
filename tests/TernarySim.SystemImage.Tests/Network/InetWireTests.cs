using System.Text.Json;
using TernarySim.SystemImage.Tests.Shell;

namespace TernarySim.SystemImage.Tests.Network;

/// <summary>os/kernel/inetwire.c alone: the packing, the check sums and the look at a datagram that has arrived.</summary>
public sealed class InetWireTests
{
    private static readonly string[] Reasons = ["", "length", "version", "sum", "fragment"];

    /// <summary>The file has no includes but its own header, so it can be part of a program.</summary>
    private static string Run(IEnumerable<int> data, string body)
    {
        string folder = Path.Combine(LibraryHost.OsFolder, "kernel");
        string source = $$"""
            #include <stdio.h>
            #include <string.h>
            #include <stdlib.h>
            {{File.ReadAllText(Path.Combine(folder, "inetwire.h"))}}
            {{File.ReadAllText(Path.Combine(folder, "inetwire.c")).Replace("#include \"inetwire.h\"", "")}}
            const char data[] = { {{string.Join(", ", data.Append(0))}} };
            char room[ROOM + 9], back[ROOM + 9];
            int main(void) {
                const char *p = data;
                {{body}}
                printf("done");
                return 0;
            }
            """;
        (string output, int code) = LibraryHost.Run(source, 400_000_000);
        Assert.Equal(0, code);
        return output;
    }

    /// <summary>A length as two trytes, because a tryte ends at 9841.</summary>
    private static int[] Two(int n)
    {
        return [n / 256, n % 256];
    }

    [Fact]
    public void Sums()
    {
        List<int> data = [];
        List<JsonElement> all = InetCases.All("sums");
        foreach (JsonElement item in all)
        {
            data.AddRange([.. Two(item.GetProperty("sum").GetInt32()), .. InetCases.Counted(InetCases.Bytes(item))]);
        }
        Assert.Equal("done", Run(data, $$"""
            for (int i = 0; i < {{all.Count}}; i++) {
                int sum = wire_fold(wire_sum(0, p + 3, p[2]));
                if (sum != wire_get(p)) printf("%d: %d\n", i, sum);
                p += 3 + p[2];
            }
            """));
    }

    [Fact]
    public void Packing()
    {
        List<int> data = [];
        List<JsonElement> all = InetCases.All("packed");
        foreach (JsonElement item in all)
        {
            int[] trytes = [.. item.GetProperty("trytes").EnumerateArray().Select(t => t.GetInt32())];
            data.AddRange([.. InetCases.Counted(InetCases.Bytes(item)), trytes.Length, .. trytes]);
        }
        Assert.Equal("done", Run(data, $$"""
            for (int i = 0; i < {{all.Count}}; i++) {
                const char *trytes = p + 2 + p[0];
                int count = p[1 + p[0]];
                int n = wire_unpack(room, trytes, count);
                if (n != p[0] || memcmp(room, p + 1, n)) printf("%d: unpack %d\n", i, n);
                memset(room, 77, sizeof(room));
                memcpy(room, p + 1, p[0]);
                n = wire_pack(back, room, p[0]);
                if (n != count || memcmp(back, trytes, n)) printf("%d: pack %d\n", i, n);
                p = trytes + count;
            }
            """));
    }

    /// <summary>Whatever is in a frame, nothing is written behind the room.</summary>
    [Fact]
    public void Damaged_packing_is_refused()
    {
        Assert.Equal("-1 -1 -1 -1 -1 -1 -1 0 7 done", Run([], """
            static char bad[][6] = { { 1, 1, 1, 1 }, { 1, 0 }, { 1, 1, 1, 1, -3298 }, { 0, 0 }, { 1, -3292 }, { 2, -3298 }, { 1, 1, 1, -3299, -3298, 0 } };
            static char length[] = { 4, 2, 5, 2, 2, 2, 6 };
            for (int i = 0; i < 7; i++) printf("%d ", wire_unpack(room, bad[i], length[i]));
            printf("%d ", wire_unpack(room, "\0", 1));
            memset(back, 0, 9);
            back[0] = back[1] = back[2] = back[3] = 1;
            printf("%d ", wire_unpack(room, back, 5));
            room[ROOM] = 55;
            srand(3);
            for (int i = 0; i < 300; i++) {
                int count = rand() % 360, n;
                for (int k = 0; k < count; k++) back[k] = i % 2 ? 1 + rand() % 9841 : rand() % 19683 - 9841;
                if (count) back[count - 1] = i % 5 ? -3299 + rand() % 9 : 0;
                n = wire_unpack(room, back, count);
                if (n < -1 || n > ROOM || room[ROOM] != 55) printf("%d: %d\n", i, n);
                for (int k = 0; k < n; k++) if (room[k] < 0 || room[k] > 255) { printf("no byte\n"); break; }
            }
            """));
    }

    [Fact]
    public void Good_datagrams_are_read_and_written_again()
    {
        List<int> data = [];
        List<JsonElement> all = InetCases.All("good");
        foreach (JsonElement item in all)
        {
            byte[] bytes = InetCases.Bytes(item);
            byte[] payload = InetCases.Bytes(item, "payload");
            int length = item.TryGetProperty("udp", out JsonElement udp) ? 8 + InetCases.Bytes(udp, "data").Length : payload.Length;
            int same = bytes.Length == 20 + payload.Length && length == payload.Length && !item.GetProperty("name").GetString()!.StartsWith("UDP without a", StringComparison.Ordinal) ? 1 : 0;
            data.AddRange([.. Two(bytes.Length), .. bytes.Select(b => (int)b), .. Two(length), item.GetProperty("protocol").GetInt32(), item.GetProperty("ttl").GetInt32(),
                .. InetCases.Address(item.GetProperty("from").GetString()!), .. InetCases.Address(item.GetProperty("to").GetString()!), .. Two(item.GetProperty("id").GetInt32()), same]);
        }
        Assert.Equal("done", Run(data, $$"""
            for (int i = 0; i < {{all.Count}}; i++) {
                struct heard h;
                int count = wire_get(p), result;
                memcpy(room, p + 2, count);
                p += 2 + count;
                result = wire_read(room, count, &h);
                if (result != WIRE_GOOD || h.length != wire_get(p) || h.protocol != p[2] || h.ttl != p[3] || memcmp(h.from, p + 4, 8))
                    printf("%d: %d, %d bytes\n", i, result, h.length);
                if (p[14]) {
                    memcpy(back + IPHEAD, h.body, h.length);
                    if (h.protocol != 99) { wire_put(back + IPHEAD + (h.protocol == P_ICMP ? 2 : h.protocol == P_UDP ? 6 : 16), 4711); wire_seal(h.from, h.to, h.protocol, back + IPHEAD, h.length); }
                    wire_head(back, h.from, h.to, h.protocol, h.ttl, wire_get(p + 12), h.length);
                    wire_put(back + 6, wire_get(room + 6));
                    wire_put(back + 10, 0);
                    wire_put(back + 10, wire_fold(wire_sum(0, back, IPHEAD)));
                    if (memcmp(back, room, count)) printf("%d: written differently\n", i);
                }
                p += 15;
            }
            """));
    }

    [Fact]
    public void Damaged_ones_are_seen()
    {
        List<int> data = [];
        List<JsonElement> all = [.. InetCases.All("dropped"), .. InetCases.All("tooLong")];
        foreach (JsonElement item in all)
        {
            byte[] bytes = InetCases.Bytes(item);
            int why = item.TryGetProperty("why", out JsonElement reason) ? Array.IndexOf(Reasons, reason.GetString()) : 5;
            data.AddRange([why, .. Two(bytes.Length), .. bytes.Select(b => (int)b)]);
        }
        Assert.Equal("done", Run(data, $$"""
            for (int i = 0; i < {{all.Count}}; i++) {
                struct heard h;
                int count = wire_get(p + 1), result;
                for (int k = 0; k < ROOM; k++) room[k] = 255;
                memcpy(room, p + 3, count);
                result = wire_read(room, count, &h);
                if (result != p[0]) printf("%d: %d and not %d\n", i, result, p[0]);
                p += 3 + count;
            }
            """));
    }

    [Fact]
    public void Ways_and_sources()
    {
        List<int> data = [];
        List<JsonElement> all = InetCases.All("ways");
        foreach (JsonElement item in all)
        {
            string way = item.GetProperty("way").GetString()!;
            int number = way switch { "itself" => -1, "nowhere" => -2, "everybody" => 0, _ => int.Parse(way.Split(' ')[1]) };
            data.AddRange([.. InetCases.Address(item.GetProperty("to").GetString()!), number]);
        }
        Assert.Equal("1 0 0 0 1 1 0 0 0 0 done", Run(data, $$"""
            static char from[][5] = { { 10, 18, 0, 3, 3 }, { 10, 18, 0, 3, 4 }, { 8, 8, 8, 8, 3 }, { 10, 18, 0, 3, 14 }, { 10, 18, 0, 254, 14 }, { 8, 8, 8, 8, 14 },
                { 127, 0, 0, 1, 14 }, { 0, 0, 0, 0, 14 }, { 255, 255, 255, 255, 14 }, { 10, 18, 0, 255, 14 } };
            for (int i = 0; i < {{all.Count}}; i++) {
                int way = wire_way(p, 2);
                if (way != p[4]) printf("%d: %d\n", i, way);
                p += 5;
            }
            for (int i = 0; i < 10; i++) printf("%d ", wire_fits(from[i], from[i][4]));
            """));
    }
}
