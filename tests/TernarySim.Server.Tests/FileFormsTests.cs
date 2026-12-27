using System.Net;
using System.Text;
using System.Text.Json;
using TernarySim.Core.Binary;
using TernarySim.Server.Protocol;
using TernarySim.Server.Web;

namespace TernarySim.Server.Tests;

/// <summary>Files that cross the border between browser and drives as text, as bytes, or as .TRB.</summary>
public sealed class FileFormsTests(SystemFixture fixture) : IClassFixture<SystemFixture>
{
    private static readonly short[] Any = [-9841, 9841, 0, -1, 300];

    [Theory]
    [InlineData(null, TransferForm.ByName)]
    [InlineData("text", TransferForm.Text)]
    [InlineData("bytes", TransferForm.Bytes)]
    [InlineData("trits", TransferForm.Trits)]
    public void The_forms_have_names(string? name, TransferForm form)
    {
        Assert.Equal(form, FileForms.Parse(name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("byname")]
    [InlineData("1")]
    [InlineData("TEXT,BYTES")]
    [InlineData("hex")]
    public void Other_names_are_refused(string name)
    {
        Assert.Equal(400, Assert.Throws<ApiException>(() => FileForms.Parse(name)).Status);
    }

    /// <summary>What the name promises is kept when it can be. Otherwise the file comes as .TRB, and nothing is cut.</summary>
    [Fact]
    public void What_does_not_fit_its_name_comes_as_trits()
    {
        FileBytes bytes = FileForms.FromDisk(@"C:\X.DAT", [0, 128, 255], TransferForm.ByName);
        Assert.Equal("bytes", bytes.Form);
        Assert.Equal([0, 128, 255], bytes.Bytes);
        FileBytes text = FileForms.FromDisk(@"C:\X.TXT", [322, 10], TransferForm.ByName);
        Assert.Equal("text", text.Form);
        Assert.Equal("ł\n", Encoding.UTF8.GetString(text.Bytes));
        FileBytes program = FileForms.FromDisk(@"C:\X.EXE", [-1], TransferForm.ByName);
        Assert.Equal("trytes", program.Form);
        Assert.Equal([255, 255], program.Bytes);
        Assert.Equal([233, 0], FileForms.FromDisk(@"C:\X", [233, 0], TransferForm.ByName).Bytes);
        foreach (string path in (string[])[@"C:\X.DAT", @"C:\X.TXT", @"C:\X"])
        {
            FileBytes other = FileForms.FromDisk(path, Any, TransferForm.ByName);
            Assert.Equal("trits", other.Form);
            Assert.Equal(Any, TritFile.Read(other.Bytes, out _));
        }
    }

    [Fact]
    public void A_form_that_was_asked_for_fits_or_is_refused()
    {
        Assert.Equal([65, 66], FileForms.FromDisk(@"C:\X.EXE", [65, 66], TransferForm.Bytes).Bytes);
        Assert.Equal([0xC5, 0x82], FileForms.FromDisk(@"C:\X.DAT", [322], TransferForm.Text).Bytes);
        Assert.Equal(Any, TritFile.Read(FileForms.FromDisk(@"C:\X.DAT", Any, TransferForm.Trits).Bytes, out _));
        Assert.Equal(422, Assert.Throws<ApiException>(() => FileForms.FromDisk(@"C:\X.DAT", [256], TransferForm.Bytes)).Status);
        Assert.Equal(422, Assert.Throws<ApiException>(() => FileForms.FromDisk(@"C:\X.DAT", [-1], TransferForm.Bytes)).Status);
        Assert.Equal(422, Assert.Throws<ApiException>(() => FileForms.FromDisk(@"C:\X.TXT", [-1], TransferForm.Text)).Status);
    }

    [Fact]
    public void Bytes_become_trytes_in_every_form()
    {
        byte[] polish = Encoding.UTF8.GetBytes("ł\r\n");
        Assert.Equal([322, 10], FileForms.ToDisk(@"C:\X.TXT", polish, TransferForm.ByName));
        Assert.Equal([0xC5, 0x82, 13, 10], FileForms.ToDisk(@"C:\X.TXT", polish, TransferForm.Bytes));
        Assert.Equal([0xC5, 0x82, 13, 10], FileForms.ToDisk(@"C:\X.DAT", polish, TransferForm.ByName));
        Assert.Equal([322, 10], FileForms.ToDisk(@"C:\X.DAT", polish, TransferForm.Text));
        Assert.Equal([-1], FileForms.ToDisk(@"C:\X.EXE", [255, 255], TransferForm.ByName));
        Assert.Equal(Any, FileForms.ToDisk(@"C:\X.TXT", TritFile.Write(Any), TransferForm.Trits));
        // No text, whatever the name says. The same rule as on drive H.
        Assert.Equal([0xFF, 0, 1], FileForms.ToDisk(@"C:\X", [0xFF, 0, 1], TransferForm.ByName));
    }

    [Fact]
    public void Damaged_content_is_refused()
    {
        byte[] good = TritFile.Write(Any);
        byte[] bent = [.. good];
        bent[^1] ^= 1;
        foreach (byte[] bad in (byte[][])[[], good[..15], good[..^1], [.. good, 0], bent])
        {
            Assert.Equal(422, Assert.Throws<ApiException>(() => FileForms.ToDisk(@"C:\X", bad, TransferForm.Trits)).Status);
        }
        Assert.Equal(422, Assert.Throws<ApiException>(() => FileForms.ToDisk(@"C:\X", [0xC5], TransferForm.Text)).Status);
        Assert.Equal(422, Assert.Throws<ApiException>(() => FileForms.ToDisk(@"C:\X.TXT", Encoding.UTF8.GetBytes("\U0001F600"), TransferForm.ByName)).Status);
        Assert.Equal(400, Assert.Throws<ApiException>(() => FileForms.ToDisk(@"C:\X.EXE", [1], TransferForm.ByName)).Status);
        Assert.Equal(400, Assert.Throws<ApiException>(() => FileForms.ToDisk(@"C:\X.EXE", [0xFF, 0x7F], TransferForm.ByName)).Status);
        Assert.Equal(400, Assert.Throws<ApiException>(() => FileForms.ToDisk(@"C:\X.EXE", [0, 0x80], TransferForm.ByName)).Status);
    }

    [Fact]
    public async Task Drive_H_gives_and_takes_the_forms()
    {
        string share = Path.Combine(fixture.Server.Folder, "data", "share");
        Task<HttpResponseMessage> Get(string name, string more)
        {
            return fixture.Server.Http.GetAsync($@"/api/file?path=H:\{name}{more}");
        }
        async Task<HttpStatusCode> Put(string name, string more, byte[] body)
        {
            return (await fixture.Server.Http.PutAsync($@"/api/file?path=H:\{name}{more}", new ByteArrayContent(body))).StatusCode;
        }
        File.WriteAllBytes(Path.Combine(share, "F.TXT"), Encoding.UTF8.GetBytes("ł\r\n"));
        File.WriteAllBytes(Path.Combine(share, "F.TRB"), TritFile.Write([65, 10]));
        File.WriteAllBytes(Path.Combine(share, "BAD.TRB"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(share, "LATIN.TXT"), [0xE9, 65]);

        HttpResponseMessage trits = await Get("F.TXT", "&form=trits&download=1");
        Assert.Equal("F.TXT.TRB", trits.Content.Headers.ContentDisposition!.FileNameStar ?? trits.Content.Headers.ContentDisposition.FileName);
        Assert.Equal("trits", trits.Headers.GetValues("X-File-Form").Single());
        Assert.Equal([322, 10], TritFile.Read(await trits.Content.ReadAsByteArrayAsync(), out _));
        Assert.Equal("A\n", await (await Get("F.TRB", "&form=text&download=1")).Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Get("BAD.TRB", "&form=text&download=1")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Get("F.TXT", "&form=bytes")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get("F.TXT", "&form=hex")).StatusCode);

        // The editor must not get a text that it would store with question marks in it.
        JsonElement latin = JsonDocument.Parse(await (await Get("LATIN.TXT", "")).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(JsonValueKind.Null, latin.GetProperty("text").ValueKind);
        Assert.Equal("bytes", latin.GetProperty("form").GetString());
        Assert.Equal("trits", JsonDocument.Parse(await (await Get("F.TRB", "")).Content.ReadAsStringAsync()).RootElement.GetProperty("form").GetString());

        // Drive H keeps what it gets, but a form is a promise.
        Assert.Equal(HttpStatusCode.NoContent, await Put("NEW.TRB", "&form=trits", TritFile.Write(Any)));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Put("NEW.TRB", "&form=trits", [1, 2, 3]));
        Assert.Equal(TritFile.Write(Any), File.ReadAllBytes(Path.Combine(share, "NEW.TRB")));
    }

    [Fact]
    public async Task Drive_C_gives_and_takes_the_forms()
    {
        using TestSocket socket = await fixture.ConnectAtPrompt();
        await SystemFixture.Order(socket, "{'t':'power','on':false}");
        await socket.NextJson(Block.Status, (JsonElement s) => !s.GetProperty("powered").GetBoolean());
        const string Query = @"/api/file?path=C:\F.DAT";
        HttpResponseMessage put = await fixture.Server.Http.PutAsync(Query + "&form=trits", new ByteArrayContent(TritFile.Write(Any)));
        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        HttpResponseMessage back = await fixture.Server.Http.GetAsync(Query + "&download=1");
        Assert.Equal("trits", back.Headers.GetValues("X-File-Form").Single());
        Assert.Equal(Any, TritFile.Read(await back.Content.ReadAsByteArrayAsync(), out _));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await fixture.Server.Http.GetAsync(Query + "&form=bytes")).StatusCode);
        // A damaged file changes nothing.
        put = await fixture.Server.Http.PutAsync(Query + "&form=trits", new ByteArrayContent([1, 2]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, put.StatusCode);
        Assert.Equal("trits", (await fixture.Server.Get(Query)).GetProperty("form").GetString());
    }
}
