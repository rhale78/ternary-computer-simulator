using System.Collections.Immutable;
using Microsoft.AspNetCore.StaticFiles;

namespace TernarySim.Server.Web;

/// <summary>
/// The built web app and the book. The page of the app controls the machine, so its policy lets scripts talk to this server. Since
/// 2026-12-26 only a short list of files gets that policy, and everything else a strict one: before, the policy was chosen by comparing
/// paths, and Windows has many ways to write the same path.
/// </summary>
public static class PageFiles
{
    private static readonly FileExtensionContentTypeProvider Types = new FileExtensionContentTypeProvider();

    /// <summary>What Vite makes for the app. A drawing or a page in the same folder is not on the list.</summary>
    private static readonly ImmutableHashSet<string> AssetEndings = [".js", ".css", ".woff2"];

    public static void Map(WebApplication app, string folder)
    {
        // The web app may be built while the server runs, so its folder is looked up again for every request.
        // The pattern matters: without one, MapFallback skips every address that looks like a file name.
        app.MapFallback("{*path}", (HttpContext context) => Answer(context, Path.GetFullPath(folder)));
    }

    /// <summary>
    /// Names that mean a different file than they say, or none: streams and drives (":"), "\", signs nobody sees, dots and blanks at the
    /// end, which Windows leaves out. No file of the app or the book is called like that.
    /// </summary>
    internal static bool IsOdd(string path)
    {
        if (!path.StartsWith('/') || path.Any((char c) => c is ':' or '\\' || char.IsControl(c)))
        {
            return true;
        }
        string[] names = path[1..].Split('/');
        return names[..^1].Contains("") || names.Any((string name) => name.EndsWith('.') || (name.Length > 0 && char.IsWhiteSpace(name[^1])));
    }

    private static async Task Answer(HttpContext context, string folder)
    {
        string path = context.Request.Path.Value ?? "/";
        if (IsOdd(path))
        {
            await Say(context, NoSuchFilePage);
            return;
        }
        string name = path[1..];
        string index = Path.Combine(folder, "index.html");
        if (name.Equals("book", StringComparison.OrdinalIgnoreCase) || name.StartsWith("book/", StringComparison.OrdinalIgnoreCase))
        {
            await AnswerBook(context, folder, name);
        }
        else if (IsAsset(folder, name))
        {
            // Vite puts a content hash into the names under assets, so those files never change.
            context.Response.Headers.ContentSecurityPolicy = RequestGuard.AppPolicy;
            await Send(context, Path.Combine(folder, name), "public, max-age=31536000, immutable");
        }
        else if (name.Length > 0 && name != "index.html" && File.Exists(Path.Combine(folder, name)))
        {
            await Send(context, Path.Combine(folder, name), "no-cache");
        }
        else if (File.Exists(index) && (name == "index.html" || !Path.HasExtension(name)))
        {
            // An address inside of the app
            context.Response.Headers.ContentSecurityPolicy = RequestGuard.AppPolicy;
            await Send(context, index, "no-cache");
        }
        else if (File.Exists(index))
        {
            // 2026-12-27: said "not built" before, with the policy of the app. On Linux, where /INDEX.HTML is no file, this is its answer, too.
            await Say(context, NoSuchFilePage);
        }
        else
        {
            context.Response.Headers.ContentSecurityPolicy = RequestGuard.AppPolicy;
            await Say(context, NotBuiltPage);
        }
    }

    /// <summary>The names in the folder are the list, letter by letter.</summary>
    private static bool IsAsset(string folder, string name)
    {
        string assets = Path.Combine(folder, "assets");
        return name.StartsWith("assets/", StringComparison.Ordinal) && AssetEndings.Contains(Path.GetExtension(name)) && Directory.Exists(assets)
            && Directory.EnumerateFiles(assets).Any((string file) => Path.GetFileName(file).Equals(name["assets/".Length..], StringComparison.Ordinal));
    }

    private static async Task AnswerBook(HttpContext context, string folder, string name)
    {
        string file = Path.Combine(folder, name);
        if (File.Exists(Path.Combine(file, "index.html")))
        {
            if (!name.EndsWith('/'))
            {
                // Links in the page count from its folder.
                context.Response.Redirect(new PathString($"/{name}/").ToUriComponent());
                return;
            }
            file = Path.Combine(file, "index.html");
        }
        bool isPage = file.EndsWith(".html", StringComparison.Ordinal);
        if (isPage || !File.Exists(file))
        {
            context.Response.Headers.ContentSecurityPolicy = RequestGuard.BookPolicy;
        }
        if (File.Exists(file))
        {
            await Send(context, file, "no-cache");
            return;
        }
        await Say(context, File.Exists(Path.Combine(folder, "book", "index.html")) ? NoSuchPageOfTheBook : NoBookPage);
    }

    private static async Task Send(HttpContext context, string file, string cache)
    {
        Types.TryGetContentType(file, out string? type);
        context.Response.Headers.CacheControl = cache;
        context.Response.ContentType = type switch
        {
            null => "application/octet-stream",
            "text/html" => "text/html; charset=utf-8",
            _ => type,
        };
        await context.Response.SendFileAsync(file);
    }

    private static Task Say(HttpContext context, string page)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        context.Response.ContentType = "text/html; charset=utf-8";
        return context.Response.WriteAsync(page);
    }

    private const string NoSuchFilePage = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><title>Not here</title></head>
        <body><p>There is no file with such a name here.</p></body></html>
        """;

    private const string NoSuchPageOfTheBook = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>Not in the book</title>
        <link rel="stylesheet" href="/book/theme/book.css"></head>
        <body>
        <main><h1>There is no such page in the book</h1>
        <p><a href="/book/">To the first page of the book</a></p></main>
        </body></html>
        """;

    private const string NoBookPage = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>The book is not built yet</title></head>
        <body>
        <h1>The book is not built yet</h1>
        <p>It is made together with the web page. End TernarySim with Ctrl+C and start it once like this:</p>
        <ul><li>Windows: <code>start.cmd -Rebuild</code></li><li>Linux and macOS: <code>./start.sh -Rebuild</code></li></ul>
        <p>Then open <a href="/book/">the book</a> again. The same texts are in the folder <code>docs/book</code>.</p>
        </body></html>
        """;

    private const string NotBuiltPage = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><title>TernarySim</title>
        <style>body{font:16px/1.6 system-ui,sans-serif;max-width:42rem;margin:4rem auto;padding:0 1rem;background:#14161a;color:#e6e6e6}code{background:#262a31;padding:.15rem .4rem;border-radius:4px}</style>
        </head>
        <body>
        <h1>The server is running, but this page is not here</h1>
        <p>If you expected the web app, build it once:</p>
        <p><code>cd web</code><br><code>npm ci</code><br><code>npm run build</code></p>
        <p>Then reload this page. While you work on the web app, <code>npm run dev</code> serves it at
        <a style="color:#8ab4f8" href="http://localhost:5173">http://localhost:5173</a> and talks to this server.</p>
        </body></html>
        """;
}
