using TernarySim.Toolchain.C;

namespace TernarySim.Toolchain.Tests.C;

public class PreprocessorTests
{
    [Fact]
    public void Macros_with_and_without_arguments()
    {
        CProgram.ExpectMain("10 9 7 25 3 2", """
            show(TEN); show(SQUARE(1 + 2)); show(MAX(3, MAX(7, 2))); show(TWICE(SQUARE)(5)); show(EMPTY 3); show(COUNT(1, 2));
            """, """
            #define TEN (5 + \
                         5)
            #define SQUARE(x) ((x) * (x))
            #define MAX(a, b) ((a) > (b) ? (a) : (b))
            #define TWICE(f) f
            #define EMPTY
            #define COUNT(a, b) sizeof(#a #b) - 1
            """);
    }

    [Fact]
    public void Strings_and_joined_names()
    {
        CProgram.ExpectMain("x+1 \"q\" 12 7", """
            puts(TEXT(x+1) " "); puts(TEXT("q") " "); show(JOIN(1, 2)); int ab = 7; show(JOIN(a, b));
            """, """
            #define TEXT(x) #x
            #define JOIN(a, b) a ## b
            """);
    }

    [Fact]
    public void A_macro_does_not_expand_itself()
    {
        CProgram.ExpectMain("6", "show(f(2));", """
            int f(int n) { return n + 3; }
            #define f(x) (1 + f(x))
            """);
    }

    [Fact]
    public void Variable_macro_arguments()
    {
        CProgram.ExpectMain("6", "show(CALL(add, 1, 2, 3));", """
            #define CALL(f, ...) f(__VA_ARGS__)
            int add(int a, int b, int c) { return a + b + c; }
            """);
    }

    [Fact]
    public void Conditions()
    {
        CProgram.ExpectMain("1 2 3 4 5", """
            #if defined(A) && A > 2 && !defined B
                show(1);
            #else
                show(-1);
            #endif
            #ifdef B
                show(-2);
            #elif A == 3
                show(2);
            #elif 1
                show(-2);
            #else
                show(-2);
            #endif
            #ifndef B
            #  if 0
            #    if 1
                   show(-3);
            #    endif
            #  else
                   show(3);
            #  endif
            #endif
            #undef A
            #if A
                show(-4);
            #else
                show(4);
            #endif
            #if (1 ? 2 : 0) == 2 && (7 @ 1) == 1 || nothing
                show(5);
            #endif
            """, "#define A 3");
    }

    [Fact]
    public void File_line_and_the_system_name()
    {
        CompilerOutput output = CProgram.Compile("int a = __LINE__;\n\nint b = __LINE__; char *c = __FILE__;\nint d = __TERNDOS__ + 1;\n");
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        Assert.Matches(@"(?s)\na:\s+\.type word\s+\.word\s+1\s.*\nb:\s+\.type word\s+\.word\s+3\s", output.Assembly);
        Assert.Contains("\"test.c\"", output.Assembly);
    }

    [Fact]
    public void Headers_are_found_through_the_loader()
    {
        List<string> asked = [];
        CompilerOutput output = CProgram.Compile(
            "#include <one.h>\n#include \"one.h\"\nint main() { return ONE; }",
            true,
            (name, from) =>
            {
                asked.Add($"{name} from {from}");
                return new SourceText("lib/" + name, "#ifndef ONE\n#define ONE 1\nint guard;\n#endif\n");
            });
        Assert.True(output.Success, string.Join('\n', output.Diagnostics));
        Assert.Equal("one.h from test.c", asked[0]);
    }

    [Fact]
    public void Defines_from_the_options()
    {
        CompilerOutput output = TernCompiler.Compile(new SourceText("a.c", "int n = SIZE * 2;"), new CompilerOptions { Defines = new Dictionary<string, string> { ["SIZE"] = "20 + 1" } });
        Assert.Contains(".word 22", System.Text.RegularExpressions.Regex.Replace(output.Assembly, " +", " "));
    }
}
