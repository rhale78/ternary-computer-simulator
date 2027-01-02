using TernarySim.Core;
using TernarySim.Machine;

namespace TernarySim.Tests;

/// <summary>What the binary coprocessor has to answer, calculated with the numbers of C#.</summary>
internal static class BinaryOrders
{
    private static readonly uint[] Corners = [0, 1, 2, 3, 31, 32, 0xFF, 0xFFFF, 0x10000, 0x7FFFFFFF, 0x80000000, 0x80000001, 0xFFFFFFFE, 0xFFFFFFFF, 0xAAAAAAAA, 0x55555555, T3.WordMax, 0xEDB88320];

    public static readonly int[] All = [.. Enumerable.Range(BinaryDevice.ToHalf, BinaryDevice.Exchange - BinaryDevice.ToHalf + 1).Where((int order) => order != 0)];

    public static uint Value(Random random)
    {
        return random.Next(4) switch
        {
            0 => Corners[random.Next(Corners.Length)],
            1 => (uint)random.Next(100),
            _ => (uint)random.NextInt64(1L << 32),
        };
    }

    /// <summary>A, the upper half, carry and overflow after an order. The upper half is null where it stays as it was.</summary>
    public static (uint A, uint? High, bool Carry, bool Overflow) Expect(int order, uint a, uint b, uint high)
    {
        int n = (int)(b % 32);
        ulong product = (ulong)a * b;
        int signed = (int)a;
        return order switch
        {
            BinaryDevice.And => (a & b, null, false, false),
            BinaryDevice.Or => (a | b, null, false, false),
            BinaryDevice.Xor => (a ^ b, null, false, false),
            BinaryDevice.Not => (~a, null, false, false),
            BinaryDevice.Add => (a + b, null, (ulong)a + b > uint.MaxValue, (long)signed + (int)b != (int)(a + b)),
            BinaryDevice.Subtract => (a - b, null, a < b, (long)signed - (int)b != (int)(a - b)),
            BinaryDevice.Multiply => ((uint)product, (uint)(product >> 32), false, false),
            BinaryDevice.Divide => b == 0 ? (uint.MaxValue, a, false, false) : (a / b, a % b, false, false),
            BinaryDevice.ShiftLeft => (a << n, null, n > 0 && ((a >> (32 - n)) & 1) > 0, false),
            BinaryDevice.ShiftRight => (a >> n, null, n > 0 && ((a >> (n - 1)) & 1) > 0, false),
            BinaryDevice.ShiftSigned => ((uint)(signed >> n), null, n > 0 && ((a >> (n - 1)) & 1) > 0, false),
            BinaryDevice.Rotate => (uint.RotateLeft(a, n), null, n > 0 && ((a >> (32 - n)) & 1) > 0, false),
            BinaryDevice.Exchange => (high, a, false, false),
            BinaryDevice.ToNumber => (a, null, false, Math.Abs((long)signed) > T3.WordMax),
            BinaryDevice.ToHalf => (uint.RotateLeft(a, 16), null, false, false),
            _ => (a, null, false, false),
        };
    }

    public static uint Crc(uint sum, params byte[] bytes)
    {
        foreach (byte one in bytes)
        {
            sum ^= one;
            for (int i = 0; i < 8; i++)
            {
                sum = (sum & 1) > 0 ? (sum >> 1) ^ BinaryDevice.Polynomial : sum >> 1;
            }
        }
        return sum;
    }

    /// <summary>16 bits as trits, 0 or 1.</summary>
    public static int Coded(uint bits)
    {
        int word = 0;
        for (int i = 15; i >= 0; i--)
        {
            word = (3 * word) + (int)((bits >> i) & 1);
        }
        return word;
    }
}
