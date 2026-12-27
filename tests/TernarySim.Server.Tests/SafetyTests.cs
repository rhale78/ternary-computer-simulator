using System.Net;
using System.Net.WebSockets;
using System.Text;
using TernarySim.Server.Debug;

namespace TernarySim.Server.Tests;

public class SafetyTests
{
    [Fact]
    public async Task Other_websites_cannot_give_orders()
    {
        await using TestServer server = await TestServer.Start();
        await Assert.ThrowsAsync<WebSocketException>(() => server.Connect("http://evil.example"));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(server, HttpMethod.Post, "/api/compile", "http://evil.example"));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(server, HttpMethod.Put, "/api/settings/x", "null"));
        Assert.Equal(HttpStatusCode.Forbidden, await Status(server, HttpMethod.Delete, "/api/file?path=H:%5CA", "http://localhost.evil.example:5173"));
    }

    /// <summary>A foreign page cannot see an answer, but it could make the server read a large file again and again.</summary>
    [Fact]
    public async Task Other_websites_cannot_even_read()
    {
        await using TestServer server = await TestServer.Start((ServerOptions o) => o with { ExtraOrigins = ["http://127.0.0.1:5199"] });
        async Task<HttpStatusCode> Get(string path, string site, string? origin = null)
        {
            HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("Sec-Fetch-Site", site);
            if (origin is not null)
            {
                request.Headers.Add("Origin", origin);
            }
            return (await server.Http.SendAsync(request)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.Forbidden, await Get("/api/files", "cross-site"));
        Assert.Equal(HttpStatusCode.Forbidden, await Get("/api/files", "cross-site", "http://evil.example"));
        Assert.Equal(HttpStatusCode.OK, await Get("/api/files", "cross-site", "http://127.0.0.1:5199"));
        // Our page, the Vite server, and an address typed by the user. A link to the page itself may stand anywhere.
        Assert.Equal(HttpStatusCode.OK, await Get("/api/files", "same-origin"));
        Assert.Equal(HttpStatusCode.OK, await Get("/api/files", "same-site"));
        Assert.Equal(HttpStatusCode.OK, await Get("/api/files", "none"));
        Assert.NotEqual(HttpStatusCode.Forbidden, await Get("/", "cross-site"));
    }

    [Fact]
    public async Task Our_own_pages_can()
    {
        await using TestServer server = await TestServer.Start((ServerOptions o) => o with { ExtraOrigins = ["http://localhost:5199"] });
        string own = $"http://localhost:{server.Http.BaseAddress!.Port}";
        foreach (string origin in (string[])[own, "http://localhost:5173", "http://127.0.0.1:5173", "http://localhost:5199"])
        {
            using TestSocket socket = await server.Connect(origin);
            await socket.NextEvent("hello");
        }
    }

    [Fact]
    public async Task Foreign_host_names_are_refused_even_for_reading()
    {
        await using TestServer server = await TestServer.Start();
        HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "/api/design");
        request.Headers.Host = "rebound.evil.example:5117";
        HttpResponseMessage response = await server.Http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Pages_load_nothing_from_elsewhere_and_cannot_be_framed()
    {
        await using TestServer server = await TestServer.Start();
        foreach (string path in (string[])["/", "/api/design", "/api/nothing"])
        {
            HttpResponseMessage response = await server.Http.GetAsync(path);
            string policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
            // 2026-12-26: only the page of the app may load and run anything; an answer of the API that is opened as a page may not.
            Assert.Contains(path == "/" ? "default-src 'self'" : "default-src 'none'; sandbox", policy);
            Assert.Contains("frame-ancestors 'none'", policy);
            Assert.DoesNotContain("http:", policy);
            Assert.DoesNotContain("https:", policy);
            Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Cross-Origin-Resource-Policy")));
            Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        }
    }

    [Theory]
    [InlineData(@"H:\CON")]
    [InlineData(@"H:\con.txt")]
    [InlineData(@"H:\CONIN$")]
    [InlineData(@"H:\CONOUT$.C")]
    [InlineData("H:\\COM\u00B9")]
    [InlineData(@"H:\A\..\B")]
    [InlineData(@"H:\A.")]
    [InlineData(@"H:\A:B")]
    public void Names_that_mean_something_else_are_no_files(string path)
    {
        string folder = Directory.CreateTempSubdirectory("ternarysim-names-").FullName;
        try
        {
            SharedFolder share = new SharedFolder(folder);
            Assert.Null(share.TryResolve(path));
            Assert.Equal(Path.Combine(share.Root, "CONSOLE.C"), share.TryResolve(@"H:\CONSOLE.C"));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>The page shows files of up to 4 MB, as many as it can save. Larger ones go straight from the disk to a download.</summary>
    [Fact]
    public async Task A_large_file_is_only_for_download()
    {
        await using TestServer server = await TestServer.Start();
        byte[] content = new byte[(4 << 20) + 1];
        content[^1] = 7;
        await File.WriteAllBytesAsync(Path.Combine(server.Folder, "data", "share", "BIG.BIN"), content);
        string query = "/api/file?path=" + Uri.EscapeDataString(@"H:\BIG.BIN");
        HttpResponseMessage shown = await server.Http.GetAsync(query);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, shown.StatusCode);
        Assert.Contains("Download", await shown.Content.ReadAsStringAsync());
        HttpResponseMessage saved = await server.Http.GetAsync(query + "&download=1");
        Assert.Equal(content.Length, saved.Content.Headers.ContentLength);
        Assert.Contains("BIG.BIN", saved.Content.Headers.ContentDisposition?.ToString());
        Assert.Equal(content, await saved.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Huge_messages_end_the_connection()
    {
        await using TestServer server = await TestServer.Start();
        using TestSocket socket = await server.Connect();
        await socket.NextEvent("hello");
        try
        {
            await socket.Send("{\"t\":\"text\",\"text\":\"" + new string('x', 1_100_000) + "\"}");
        }
        catch (WebSocketException)
        {
            return;
        }
        InvalidOperationException closed = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            while (true)
            {
                await socket.Next();
            }
        });
        Assert.Contains("MessageTooBig", closed.Message);
    }

    [Fact]
    public async Task Pages_cannot_leave_the_web_folder()
    {
        await using TestServer server = await TestServer.Start();
        Directory.CreateDirectory(Path.Combine(server.Folder, "web", "assets"));
        File.WriteAllText(Path.Combine(server.Folder, "web", "index.html"), "<p>index</p>");
        File.WriteAllText(Path.Combine(server.Folder, "secret.txt"), "secret");
        Assert.Equal("<p>index</p>", await server.Http.GetStringAsync("/lessons/1"));
        foreach (string path in (string[])["/..%2Fsecret.txt", "/assets/..%2F..%2Fsecret.txt", "/%2E%2E/secret.txt"])
        {
            HttpResponseMessage response = await server.Http.GetAsync(path);
            Assert.DoesNotContain("secret", await response.Content.ReadAsStringAsync());
        }
    }

    private static async Task<HttpStatusCode> Status(TestServer server, HttpMethod method, string path, string origin)
    {
        HttpRequestMessage request = new HttpRequestMessage(method, path)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Origin", origin);
        return (await server.Http.SendAsync(request)).StatusCode;
    }
}
