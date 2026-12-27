using System.Net;

namespace TernarySim.Server.Tests;

/// <summary>The built web app as a browser asks for it: the page, its scripts and styles, and addresses inside the app.</summary>
public sealed class WebAppTests
{
    [Theory]
    [InlineData("/", "index.html", "text/html; charset=utf-8", "no-cache")]
    [InlineData("/lessons/3", "index.html", "text/html; charset=utf-8", "no-cache")]
    [InlineData("/icon.svg", "icon.svg", "image/svg+xml", "no-cache")]
    [InlineData("/assets/index-COKPFz75.js", "assets/index-COKPFz75.js", "text/javascript", "public, max-age=31536000, immutable")]
    [InlineData("/assets/index-DJQiuia4.css", "assets/index-DJQiuia4.css", "text/css", "public, max-age=31536000, immutable")]
    public async Task Every_file_of_the_web_app_arrives(string address, string file, string type, string cache)
    {
        await using TestServer server = await StartWithWebApp();
        HttpResponseMessage response = await server.Http.GetAsync(address);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(file, await response.Content.ReadAsStringAsync());
        Assert.Equal(type, response.Content.Headers.ContentType?.ToString());
        Assert.Equal(cache, response.Headers.GetValues("Cache-Control").Single());
    }

    [Theory]
    [InlineData("/assets/old-12345678.js")]
    [InlineData("/missing.svg")]
    [InlineData("/api/nothing")]
    public async Task A_missing_file_is_not_answered_with_the_page(string address)
    {
        await using TestServer server = await StartWithWebApp();
        HttpResponseMessage response = await server.Http.GetAsync(address);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("index.html", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/book/", "book/index.html")]
    [InlineData("/book/index.html", "book/index.html")]
    [InlineData("/book/1-counting/", "book/1-counting/index.html")]
    [InlineData("/book/1-counting/scale.html", "book/1-counting/scale.html")]
    [InlineData("/BOOK/1-counting/scale.html", "book/1-counting/scale.html")]
    public async Task The_book_comes_with_a_policy_of_its_own(string address, string file)
    {
        await using TestServer server = await StartWithWebApp();
        HttpResponseMessage response = await server.Http.GetAsync(address);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // Upper case is the same place on Windows only.
            Assert.False(OperatingSystem.IsWindows());
            return;
        }
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(file, await response.Content.ReadAsStringAsync());
        AssertBookPolicy(response);
    }

    [Theory]
    [InlineData("/book/nothing.html")]
    [InlineData("/book/nothing/")]
    [InlineData("/book/nothing")]
    public async Task A_missing_page_of_the_book_is_not_answered_with_the_app(string address)
    {
        await using TestServer server = await StartWithWebApp();
        HttpResponseMessage response = await server.Http.GetAsync(address);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("href=\"/book/\"", await response.Content.ReadAsStringAsync());
        AssertBookPolicy(response);
    }

    [Theory]
    [InlineData("/book", "/book/")]
    [InlineData("/book/1-counting", "/book/1-counting/")]
    public async Task A_folder_of_the_book_gets_its_slash_so_that_links_in_it_work(string address, string now)
    {
        await using TestServer server = await StartWithWebApp();
        HttpResponseMessage response = await server.Http.GetAsync(address);
        Assert.Equal(now, response.RequestMessage?.RequestUri?.AbsolutePath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_book_the_page_says_how_to_make_it()
    {
        await using TestServer server = await StartWithWebApp();
        Directory.Delete(Path.Combine(server.Folder, "web", "book"), recursive: true);
        HttpResponseMessage response = await server.Http.GetAsync("/book/");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        string text = await response.Content.ReadAsStringAsync();
        Assert.Contains("start.cmd -Rebuild", text);
        Assert.Contains("start.sh -Rebuild", text);
        AssertBookPolicy(response);
    }

    /// <summary>
    /// The book has texts that strangers may propose, and the address of the page that controls the machine. A program that got into
    /// it could not run, and could reach nothing.
    /// </summary>
    private static void AssertBookPolicy(HttpResponseMessage response)
    {
        string policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        string[] rules = policy.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("default-src 'none'", rules);
        Assert.Contains("script-src 'self'", rules);
        Assert.Contains("style-src 'self'", rules);
        Assert.Contains("connect-src 'none'", rules);
        Assert.Contains("form-action 'none'", rules);
        Assert.Contains("frame-ancestors 'none'", rules);
        Assert.Contains("base-uri 'none'", rules);
        Assert.DoesNotContain("unsafe", policy);
        Assert.DoesNotContain("http", policy);
        Assert.DoesNotContain("data:", policy);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Cross-Origin-Resource-Policy")));
    }

    /// <summary>A web app in which every file contains its own name.</summary>
    private static async Task<TestServer> StartWithWebApp()
    {
        TestServer server = await TestServer.Start();
        string web = Path.Combine(server.Folder, "web");
        Directory.CreateDirectory(Path.Combine(web, "assets"));
        Directory.CreateDirectory(Path.Combine(web, "book", "1-counting"));
        Directory.CreateDirectory(Path.Combine(web, "book", "theme"));
        foreach (string file in (string[])["index.html", "icon.svg", "assets/index-COKPFz75.js", "assets/index-DJQiuia4.css",
            "book/index.html", "book/1-counting/index.html", "book/1-counting/scale.html", "book/theme/book.js"])
        {
            await File.WriteAllTextAsync(Path.Combine(web, file), file);
        }
        return server;
    }
}
