using Xunit;

namespace TernarySim.SystemImage.Tests.Shell;

/// <summary>strlike, strtrim and strreplace of string.h. BASIC, TB and Tercet use the same matcher.</summary>
public sealed class TextPatternTests
{
    private static string Run(string body)
    {
        return LibraryHost.Run("#include <stdio.h>\n#include <string.h>\nint main(void) {\n" + body + "\nreturn 0; }").Output;
    }

    [Theory]
    [InlineData("LETTER.TXT", "*.TXT", 1)]
    [InlineData("LETTER.TXT", "*.BAS", 0)]
    [InlineData("", "", 1)]
    [InlineData("", "*", 1)]
    [InlineData("", "?", 0)]
    [InlineData("a", "", 0)]
    [InlineData("abc", "a?c", 1)]
    [InlineData("abc", "a?", 0)]
    [InlineData("12-3", "##-#", 1)]
    [InlineData("1a-3", "##-#", 0)]
    [InlineData("banana", "*an*an*", 1)]
    [InlineData("banana", "*an*an*an*", 0)]
    [InlineData("banana", "b*na", 1)]
    [InlineData("aaab", "*ab", 1)]
    [InlineData("k7", "[a-z][0-9]", 1)]
    [InlineData("K7", "[a-z][0-9]", 0)]
    [InlineData("K7", "[!a-z][0-9]", 1)]
    [InlineData("-", "[a-]", 1)]
    [InlineData("5*3", "#[*]#", 1)]
    [InlineData("5+3", "#[*]#", 0)]
    [InlineData("]", "[]]", 1)]
    [InlineData("[x", "[x", 1)]
    [InlineData("x", "[x", 0)]
    public void APatternFitsOrDoesNot(string text, string pattern, int expected)
    {
        Assert.Equal(expected.ToString(), Run($"printf(\"%d\", strlike(\"{text}\", \"{pattern}\"));"));
    }

    [Fact]
    public void ManyStarsTakeNoLongTime()
    {
        string output = LibraryHost.Run("""
            #include <stdio.h>
            #include <string.h>
            char text[730];
            int main(void) { memset(text, 'a', 729); printf("%d", strlike(text, "*a*a*a*a*a*a*a*a*b")); return 0; }
            """, maxCycles: 2_000_000).Output;
        Assert.Equal("0", output);
    }

    [Fact]
    public void TrimTakesBlanksOffBothEnds()
    {
        Assert.Equal("[a b][][x]", Run("""
            char a[20] = "  a b \t\n"; char b[20] = "   "; char c[20] = "x";
            printf("[%s][%s][%s]", strtrim(a), strtrim(b), strtrim(c));
            """));
    }

    /// <summary>19,683 times 19,683 characters are more than a word can count: the length stops at the largest number.</summary>
    [Fact]
    public void ALengthThatNoWordCanHoldStaysAtTheLargestNumber()
    {
        Assert.Equal("1 [bbb] 1", LibraryHost.Run("""
            #include <stdio.h>
            #include <string.h>
            #include <limits.h>
            char from[19684]; char new[19684]; char to[4];
            int main(void) {
                memset(from, 'a', 19683); memset(new, 'b', 19683);
                int n = strreplace(to, from, "a", new, sizeof(to));
                printf("%d [%s]", n == INT_MAX, to);
                n = strreplace(NULL, from, "a", new, 0);           /* only counts, and must not touch address 0 */
                printf(" %d", n == INT_MAX);
                return 0;
            }
            """, maxCycles: 20_000_000).Output);
    }

    [Fact]
    public void ReplaceSaysHowLongTheResultIsAndNeverWritesTooMuch()
    {
        Assert.Equal("one, two, three 15|aXa 3|abc 3|nothing 7|12 6|", Run("""
            char to[30]; int n;
            n = strreplace(to, "one;two;three", ";", ", ", sizeof(to)); printf("%s %d|", to, n);
            n = strreplace(to, "abba", "bb", "X", sizeof(to)); printf("%s %d|", to, n);
            n = strreplace(to, "abc", "", "X", sizeof(to)); printf("%s %d|", to, n);
            n = strreplace(to, "nothing", "z", "X", sizeof(to)); printf("%s %d|", to, n);
            to[3] = 'z';
            n = strreplace(to, "xxx", "x", "12", 3); printf("%s %d|", to, n);
            """));
    }
}
