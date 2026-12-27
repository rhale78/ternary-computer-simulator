using System.Numerics;
using TernarySim.Core;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>wide.h and bits.h on the machine, against BigInteger and the binary operators of C#.</summary>
public sealed class WideLibraryTests
{
    private static readonly BigInteger WordBase = BigInteger.Pow(3, 18);

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Arithmetic_IsExact(int words)
    {
        Random random = new Random(words);
        BigInteger limit = (BigInteger.Pow(WordBase, words) - 1) / 2;
        List<BigInteger> numbers = [limit, 1, -limit, -1, limit, limit, limit, -limit, 0, 7, 5, limit, -100, 7, 100, -7];
        while (numbers.Count < 60)
        {
            numbers.Add(Any(random, random.Next(1, words + 1)));
        }
        string output = Run($$"""
            #define W {{words}}
            int n[] = { {{string.Join(", ", numbers.SelectMany((BigInteger value) => Words(value, words)))}} };
            void show(const int *a) { char text[100]; printf("%s ", wide_text(text, a, W)); }
            int main(void) {
                for (int i = 0; i < {{numbers.Count}}; i += 2) {
                    const int *a = n + i * W, *b = a + W;
                    int r[W], q[W], back[W];
                    char text[100];
                    int carry = wide_add(r, a, b, W); show(r); printf("%d ", carry);
                    carry = wide_sub(r, a, b, W); show(r); printf("%d ", carry);
                    carry = wide_mul(r, a, b, W); show(r); printf("%d ", carry);
                    if (wide_divide(q, r, a, b, W)) { show(q); show(r); } else printf("- - ");
                    wide_read(back, wide_text(text, a, W), W);
                    printf("%d %d\n", wide_compare(a, b, W), wide_compare(a, back, W));
                }
                return 0;
            }
            """);
        string[] lines = output.TrimEnd('\n').Split('\n');
        Assert.Equal(numbers.Count / 2, lines.Length);
        for (int i = 0; i < lines.Length; i++)
        {
            (BigInteger a, BigInteger b) = (numbers[2 * i], numbers[(2 * i) + 1]);
            BigInteger product = Wrap(a * b, words);
            string quotient = b.IsZero ? "- -" : $"{BigInteger.Divide(a, b)} {BigInteger.Remainder(a, b)}";
            Assert.Equal(
                $"{Wrap(a + b, words)} {Carry(a + b, words)} {Wrap(a - b, words)} {Carry(a - b, words)} {product} {(product == a * b ? 0 : 1)} {quotient} {a.CompareTo(b)} 0",
                lines[i]);
        }
    }

    [Fact]
    public void Text_IsRead()
    {
        string output = Run("""
            int main(void) {
                int a[2];
                char text[100];
                printf("%d ", wide_read(a, "-75047317648499520", 2)); printf("%s\n", wide_text(text, a, 2));
                printf("%d ", wide_read(a, "12x", 2)); printf("%s\n", wide_text(text, a, 2));
                printf("%d %d ", wide_read(a, "", 2), wide_read(a, "75047317648499561", 2));
                wide_set(a, -5, 2); wide_neg(a, a, 2); printf("%s", wide_text(text, a, 2));
                return 0;
            }
            """);
        Assert.Equal("18 -75047317648499520\n2 12\n0 0 5", output);
    }

    [Fact]
    public void BinaryLogic_IsTheOneOfOtherComputers()
    {
        Random random = new Random(6);
        List<int> numbers = [0, 262_143, 1, 131_072, 0x2AAAA, 0x15555, -1, 255, -131_072, 77];
        while (numbers.Count < 100)
        {
            numbers.Add(random.Next(-131_072, 262_144));
        }
        string output = Run($$"""
            int n[] = { {{string.Join(", ", numbers)}} };
            int main(void) {
                for (int i = 0; i < {{numbers.Count}}; i += 2) {
                    int a = bits(n[i]), b = bits(n[i + 1]);
                    printf("%d %d %d %d ", a, bits_int(a), bits_int(a & b), bits_int(a | b));
                    printf("%d %d ", bits_int(bits_xor(a, b)), bits_int(bits_not(a, 18)));
                    printf("%d %d %d ", bits_int(a >> 3), bits_int((a & BITS(9)) << 9), bits_signed(a & BITS(8), 8));
                    printf("%d %d %d\n", int_and(n[i], n[i + 1]), int_or(n[i], n[i + 1]), int_xor(n[i], n[i + 1]));
                }
                return 0;
            }
            """);
        string[] lines = output.TrimEnd('\n').Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            int a = numbers[2 * i] & 0x3FFFF;
            int b = numbers[(2 * i) + 1] & 0x3FFFF;
            Assert.Equal(
                $"{Coded(a)} {a} {a & b} {a | b} {a ^ b} {~a & 0x3FFFF} {a >> 3} {(a & 511) << 9} {(sbyte)a} {a & b} {a | b} {a ^ b}",
                lines[i]);
        }
    }

    private static int Coded(int number)
    {
        int coded = 0;
        for (int place = 1; number != 0; number >>= 1)
        {
            coded += (number & 1) * place;
            place *= 3;
        }
        return coded;
    }

    private static BigInteger Any(Random random, int words)
    {
        BigInteger value = 0;
        for (int i = 0; i < words; i++)
        {
            value = (value * WordBase) + random.Next(-T3.WordMax, T3.WordMax + 1);
        }
        return value;
    }

    private static IEnumerable<BigInteger> Words(BigInteger value, int words)
    {
        for (int i = 0; i < words; i++)
        {
            BigInteger low = Wrap(value, 1);
            yield return low;
            value = (value - low) / WordBase;
        }
    }

    private static BigInteger Wrap(BigInteger value, int words)
    {
        return value - (Carry(value, words) * BigInteger.Pow(WordBase, words));
    }

    /// <summary>How often the range of these words fits into the value, rounded to the nearest.</summary>
    private static BigInteger Carry(BigInteger value, int words)
    {
        BigInteger range = BigInteger.Pow(WordBase, words);
        BigInteger half = (range - 1) / 2;
        return value.Sign >= 0 ? (value + half) / range : -((-value + half) / range);
    }

    private static string Run(string source)
    {
        return LibraryHost.Run("#include <stdio.h>\n#include <wide.h>\n#include <bits.h>\n" + source, 2_000_000_000).Output;
    }
}
