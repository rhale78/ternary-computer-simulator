using TernarySim.Server.Debug;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;

namespace TernarySim.Server.Tests;

/// <summary>Sources sent to /api/compile: what they can read, and how long they can keep the server busy.</summary>
public sealed class CompileLimitTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("ternarysim-compile-").FullName;
    private readonly string _library;
    private readonly SharedFolder _share;

    public CompileLimitTests()
    {
        _library = Path.Combine(_folder, "os", "lib");
        Directory.CreateDirectory(_library);
        File.WriteAllText(Path.Combine(_library, "crt0.asm"), "_start: NOP\n");
        File.WriteAllText(Path.Combine(_library, "good.h"), "#define GOOD 1\n");
        File.WriteAllText(Path.Combine(_folder, "secret.txt"), "PASSWORD hunter2\n");
        _share = new SharedFolder(Path.Combine(_folder, "share"));
    }

    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    private static CompileRequest Request(string language, string source)
    {
        return new CompileRequest { Language = language, Name = "x." + language, Source = source };
    }

    [Theory]
    [InlineData("c", "#include \"{0}\"\nint main() {{ return 0; }}")]
    [InlineData("c", "#include <{0}>\nint main() {{ return 0; }}")]
    [InlineData("asm", ".include \"{0}\"\nmain: NOP")]
    public void A_source_reads_nothing_but_the_library(string language, string source)
    {
        string secret = Path.Combine(_folder, "secret.txt").Replace('\\', '/');
        string relative = Path.GetRelativePath(Environment.CurrentDirectory, secret).Replace('\\', '/');
        foreach (string path in (string[])[secret, "../../secret.txt", relative, "//localhost/" + secret.Replace(':', '$'), "good.h/../../../secret.txt"])
        {
            CompileResult result = CompileApi.Compile(Request(language, string.Format(source, path)), _library, _share);
            Assert.False(result.Success);
            string messages = string.Join('\n', result.Diagnostics.Select((DiagnosticDto d) => d.Message));
            // In <//name> the two slashes start a comment, so there is no name at all.
            Assert.True(messages.Contains("annot find the") || messages.Contains("#include needs"), messages);
            Assert.DoesNotContain("PASSWORD", messages);
        }
    }

    [Fact]
    public void A_source_still_reads_the_library()
    {
        CompileResult result = CompileApi.Compile(Request("c", "#include \"good.h\"\nint main() { return GOOD; }"), _library, _share);
        Assert.True(result.Success, string.Join('\n', result.Diagnostics.Select((DiagnosticDto d) => d.Message)));
    }

    /// <summary>
    /// While a source is compiled to its end, the same one is given up four times after one second. However busy the computer is, it is so for both:
    /// giving up four times has to be done long before the whole work. (It was not when the optimizer did not look whether it should stop.)
    /// </summary>
    /// <remarks>2026-12-26: 15 seconds on the clock were the limit before, and a busy computer took longer.</remarks>
    [Fact]
    public async Task A_source_that_takes_too_long_is_given_up()
    {
        string loops = string.Concat(Enumerable.Repeat("for (i = 0; i < n; i++) { s += p[i]; }\n", 800));
        string functions = string.Concat(Enumerable.Range(0, 8).Select((int i) => $"int f{i}(int *p, int n) {{ int i; int s = 0;\n{loops}return s; }}\n"));
        CompileRequest request = Request("c", functions + "int main() { return 0; }");
        using CancellationTokenSource enough = new CancellationTokenSource();
        Task<CompileResult> whole = new CompileQueue(TimeSpan.FromHours(1)).Run(request, _library, _share, enough.Token);
        for (int i = 0; i < 4; i++)
        {
            CompileResult result = await new CompileQueue(TimeSpan.FromSeconds(1)).Run(request, _library, _share, CancellationToken.None);
            Assert.False(result.Success);
            Assert.Contains("took longer than 1 second", Assert.Single(result.Diagnostics).Message);
            Assert.False(whole.IsCompleted, $"The whole work was done before the source was given up {i + 1} times.");
        }
        await enough.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => whole);
    }

    [Fact]
    public async Task A_request_that_was_given_up_ends_the_work()
    {
        using CancellationTokenSource gone = new CancellationTokenSource();
        gone.Cancel();
        CompileRequest request = Request("c", "int main() { return 0; }");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CompileQueue(TimeSpan.FromSeconds(30)).Run(request, _library, _share, gone.Token));
    }

    [Fact]
    public async Task A_source_has_a_largest_size()
    {
        CompileRequest request = Request("c", new string(' ', CompileQueue.MaxSource + 1));
        ApiException refusal = await Assert.ThrowsAsync<ApiException>(() => new CompileQueue(TimeSpan.FromSeconds(30)).Run(request, _library, _share, CancellationToken.None));
        Assert.Equal(400, refusal.Status);
        Assert.Contains("1,000,000 characters", refusal.Message);
    }
}
