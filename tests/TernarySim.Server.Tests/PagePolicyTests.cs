using System.Net.Sockets;
using System.Text;

namespace TernarySim.Server.Tests;

/// <summary>
/// The page that controls the machine and the book have the same address. So the weak policy, with which a script may talk to the machine,
/// is for the files of the app alone, and everything else gets the strict one, whatever the way to it looks like.
/// </summary>
public sealed class PagePolicyTests
{
    private const string App = "connect-src 'self'";

    [Theory]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/lessons/3")]
    [InlineData("/assets/index-COKPFz75.js")]
    public async Task The_app_may_talk_to_the_server(string path)
    {
        await using TestServer server = await StartWithFiles();
        (int status, string policy, _) = await Ask(server, path);
        Assert.Equal(200, status);
        Assert.Contains(App, policy);
    }

    [Theory]
    [InlineData("/book/", 200)]
    [InlineData("/book/1-counting/scale.html", 200)]
    [InlineData("/book/nothing.html", 404)]
    public async Task The_book_may_run_its_own_files_and_ask_for_nothing(string path, int expected)
    {
        await using TestServer server = await StartWithFiles();
        (int status, string policy, _) = await Ask(server, path);
        Assert.Equal(expected, status);
        Assert.Contains("default-src 'none'", policy);
        Assert.Contains("script-src 'self'", policy);
        Assert.Contains("connect-src 'none'", policy);
        Assert.Contains("form-action 'none'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain("unsafe", policy);
    }

    [Theory]
    [InlineData("/icon.svg")]
    [InlineData("/assets/picture.svg")]
    [InlineData("/assets/page.html")]
    [InlineData("/other/page.html")]
    [InlineData("/book/media/scale.svg")]
    [InlineData("/book/theme/book.js")]
    [InlineData("/api/design")]
    [InlineData("/api/nothing")]
    public async Task Everything_else_may_do_nothing_at_all(string path)
    {
        await using TestServer server = await StartWithFiles();
        (_, string policy, _) = await Ask(server, path);
        Assert.StartsWith("default-src 'none'; sandbox;", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain("'self'", policy);
    }

    /// <summary>Other names of a file, most of them for Windows only. None of them may give a page of the book the policy of the app.</summary>
    [Theory]
    [InlineData("/book::$INDEX_ALLOCATION/1-counting/scale.html")]
    [InlineData("/book::%24INDEX_ALLOCATION/1-counting/scale.html")]
    [InlineData("/book%3A%3A$INDEX_ALLOCATION/1-counting/scale.html")]
    [InlineData("/book/1-counting/scale.html::$DATA")]
    [InlineData("/index.html::$DATA")]
    [InlineData("/book./1-counting/scale.html")]
    [InlineData("/book%2E/1-counting/scale.html")]
    [InlineData("/book.../1-counting/scale.html")]
    [InlineData("/book%20/1-counting/scale.html")]
    [InlineData("/book/1-counting/scale.html.")]
    [InlineData("/book/1-counting/scale.html%20")]
    [InlineData("/book/1-counting%C2%A0/scale.html")]
    [InlineData("/book%5C1-counting%5Cscale.html")]
    [InlineData("/book\\1-counting\\scale.html")]
    [InlineData("/assets/..%5Cbook/1-counting/scale.html")]
    [InlineData("/assets%5C..%5Cbook%5C1-counting%5Cscale.html")]
    [InlineData("/%01/../book/scale.html")]
    [InlineData("/book/%01scale.html")]
    [InlineData("/book/%7Fscale.html")]
    [InlineData("/C:/Windows/win.ini")]
    [InlineData("//localhost/c$/Windows/win.ini")]
    public async Task Odd_names_are_not_answered(string path)
    {
        await using TestServer server = await StartWithFiles();
        (int status, string policy, string body) = await Ask(server, path);
        Assert.InRange(status, 400, 404);
        Assert.DoesNotContain(App, policy);
        Assert.DoesNotContain("scale.html", body);
    }

    [Theory]
    [InlineData("/BOOK/1-counting/scale.html")]
    [InlineData("/Book/")]
    [InlineData("/assets/../book/1-counting/scale.html")]
    [InlineData("/assets/%2e%2e/book/1-counting/scale.html")]
    [InlineData("/%62ook/1-counting/scale.html")]
    [InlineData("/ASSETS/page.html")]
    [InlineData("/assets//index-COKPFz75.js")]
    [InlineData("/ASSETS/index-COKPFz75.js")]
    [InlineData("/INDEX.HTML")]
    [InlineData("/assets/nothing.html")]
    [InlineData("/nothing.js")]
    public async Task Another_way_to_write_a_name_never_gives_the_policy_of_the_app(string path)
    {
        await using TestServer server = await StartWithFiles();
        (_, string policy, _) = await Ask(server, path);
        Assert.StartsWith("default-src 'none'", policy);
        Assert.DoesNotContain(App, policy);
    }

    /// <summary>Sends the path as it is. HttpClient would tidy it up first.</summary>
    private static async Task<(int Status, string Policy, string Body)> Ask(TestServer server, string path)
    {
        using TcpClient client = new TcpClient();
        int port = server.Http.BaseAddress!.Port;
        await client.ConnectAsync("127.0.0.1", port);
        NetworkStream stream = client.GetStream();
        await stream.WriteAsync(Encoding.Latin1.GetBytes($"GET {path} HTTP/1.1\r\nHost: localhost:{port}\r\nConnection: close\r\n\r\n"));
        string answer = await new StreamReader(stream, Encoding.Latin1).ReadToEndAsync();
        string head = answer[..answer.IndexOf("\r\n\r\n", StringComparison.Ordinal)];
        string? policy = head.Split("\r\n").SingleOrDefault((string line) => line.StartsWith("Content-Security-Policy: ", StringComparison.OrdinalIgnoreCase));
        return (int.Parse(head.Split(' ')[1]), policy?["Content-Security-Policy: ".Length..] ?? "", answer[head.Length..]);
    }

    /// <summary>Every file contains its own name.</summary>
    private static async Task<TestServer> StartWithFiles()
    {
        TestServer server = await TestServer.Start();
        foreach (string file in (string[])["index.html", "icon.svg", "assets/index-COKPFz75.js", "assets/picture.svg", "assets/page.html", "other/page.html",
            "book/index.html", "book/1-counting/scale.html", "book/media/scale.svg", "book/theme/book.js"])
        {
            string path = Path.Combine(server.Folder, "web", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, file);
        }
        return server;
    }
}
