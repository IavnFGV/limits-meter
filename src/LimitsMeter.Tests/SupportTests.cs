using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using AppSupport;

namespace LimitsMeter.Tests;

public sealed class SupportTests : IDisposable
{
    private const string Key = "secret-upload-key";
    private readonly string folder = Directory.CreateTempSubdirectory("app-support-").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    private sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            if (request.Content != null) await request.Content.LoadIntoBufferAsync();
            return answer(request);
        }
    }

    private AppInfo App(int build = 5) => new("sample", "owner/sample", "Sample", folder, new BuildVersion(0, 2, 0, build), null);

    private string Settings(string url = "https://hub.example/v1/reports")
    {
        var path = Path.Combine(folder, "report-hub.json");
        File.WriteAllText(path, JsonSerializer.Serialize(new { url, token = Key }));
        return path;
    }

    private static string Release(string tag, bool draft = false, string? asset = null) => JsonSerializer.Serialize(new
    {
        draft, prerelease = false, tag_name = tag, body = "Что нового", published_at = "2026-12-15T10:00:00Z",
        html_url = "https://evil.example/", assets = new[] { new { name = asset ?? $"Sample-{tag[1..]}-win-x64-setup.exe", state = "uploaded" } },
    });

    private async Task<UpdateChecker> Check(HttpStatusCode code, string body, int build = 5)
    {
        var checker = new UpdateChecker(App(build), new Fake(_ => new(code) { Content = new StringContent(body) }));
        await checker.CheckAsync();
        return checker;
    }

    [Fact]
    public async Task NewestReleaseIsChosenByNumberAndLinksAreOurOwn()
    {
        var body = $"[{Release("v0.2.0-build.0009")},{Release("v0.2.0-build.0010")},{Release("v9.0.0-build.0001", draft: true)}," +
                   $"{Release("v8.0.0-build.0001", asset: "other.zip")},{Release("nightly")}]";
        var checker = await Check(HttpStatusCode.OK, body);
        Assert.Equal(UpdateState.Available, checker.State);
        Assert.Equal("v0.2.0-build.0010", checker.Newest!.Version.Tag);
        Assert.Equal("https://github.com/owner/sample/releases/download/v0.2.0-build.0010/Sample-0.2.0-build.0010-win-x64-setup.exe",
            checker.Newest.Download.ToString());
        Assert.Equal(UpdateState.Latest, (await Check(HttpStatusCode.OK, body, build: 10)).State);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "{}", UpdateState.NoReleases)]
    [InlineData(HttpStatusCode.OK, "[]", UpdateState.NoReleases)]
    [InlineData(HttpStatusCode.Forbidden, "{}", UpdateState.Failed)]
    [InlineData(HttpStatusCode.OK, "<html>", UpdateState.Failed)]
    [InlineData(HttpStatusCode.OK, "{}", UpdateState.Failed)]
    [InlineData(HttpStatusCode.OK, "[{}]", UpdateState.NoReleases)]
    public async Task BadAnswersBecomeStates(HttpStatusCode code, string body, UpdateState expected) =>
        Assert.Equal(expected, (await Check(code, body)).State);

    [Fact]
    public async Task ReportHoldsOnlyWhatWasPromisedAndTheKeyStaysInTheHeader()
    {
        var journal = new Journal(App());
        journal.Add(new JournalEvent("a", "failed", "speech", new EventError("ValueError", "плохо", "Traceback")));
        HttpRequestMessage? sent = null;
        byte[]? body = null;
        var feedback = new Feedback(App(), journal, Settings(), new Fake(request =>
        {
            (sent, body) = (request, request.Content!.ReadAsByteArrayAsync().Result);
            return new(HttpStatusCode.Created);
        }));
        var report = feedback.Build(true, "  Не работает  ", " ");
        await feedback.SendAsync(report);
        Assert.Equal($"Bearer {Key}", sent!.Headers.Authorization!.ToString());
        Assert.NotNull(sent.Content!.Headers.ContentLength);
        Assert.True(body.AsSpan().IndexOf(report) > 0);
        using var zip = new ZipArchive(new MemoryStream(report));
        Assert.Equal(["report-hub/envelope.json", "report-hub/events.jsonl"], zip.Entries.Select(entry => entry.FullName));
        var texts = zip.Entries.Select(entry => new StreamReader(entry.Open(), Encoding.UTF8).ReadToEnd()).ToList();
        Assert.DoesNotContain(texts, text => text.Contains(Key));
        var envelope = JsonDocument.Parse(texts[0]).RootElement;
        Assert.Equal("Не работает", envelope.GetProperty("description").GetString());
        Assert.Equal("v0.2.0-build.0005", envelope.GetProperty("source").GetProperty("ref").GetString());
        Assert.False(envelope.TryGetProperty("contact", out _));
        Assert.Equal("ValueError", JsonDocument.Parse(texts[1]).RootElement.GetProperty("error").GetProperty("type").GetString());
        var again = JsonDocument.Parse(new StreamReader(new ZipArchive(new MemoryStream(feedback.Build(false, "x", null)))
            .Entries[0].Open()).ReadToEnd()).RootElement;
        Assert.Equal(envelope.GetProperty("installation_id").GetString(), again.GetProperty("installation_id").GetString());
    }

    [Fact]
    public void PicturesGoInTheOrderOfTheScreenAndWithoutTheirNames()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1], jpg = [0xFF, 0xD8, 0xFF, 2], webp = [.. "RIFF0000WEBPVP8 "u8];
        var feedback = new Feedback(App(), new Journal(App()), Settings());
        var report = feedback.Build(true, "", null, [jpg, png, webp]);
        using var zip = new ZipArchive(new MemoryStream(report));
        Assert.Equal(["01.jpg", "02.png", "03.webp"], zip.Entries.Skip(2).Select(entry => entry.FullName["report-hub/screenshots/".Length..]));
        using var second = new MemoryStream();
        zip.Entries[3].Open().CopyTo(second);
        Assert.Equal(png, second.ToArray());
        Assert.Equal("", JsonDocument.Parse(zip.Entries[0].Open()).RootElement.GetProperty("description").GetString());
        Assert.Contains("02.png\n(картинка, 1 КБ)", Feedback.Describe(report));

        Assert.Throws<ArgumentException>(() => feedback.Build(true, "", null, [[1, 2, 3]]));
        Assert.Throws<ArgumentException>(() => feedback.Build(true, "", null, Enumerable.Repeat(png, 6).ToArray()));
        var big = new byte[Feedback.MaxPicture];
        png.CopyTo(big, 0);
        Assert.Throws<ArgumentException>(() => feedback.Build(true, "", null, [[.. big, 0]]));
        Assert.True(Feedback.Fits(feedback.Build(true, "", null, [big, big, big])));
        Assert.False(Feedback.Fits(feedback.Build(true, "", null, [big, big, big, big])));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, null)]
    [InlineData(HttpStatusCode.Unauthorized, "ключ")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "большой")]
    [InlineData(HttpStatusCode.TooManyRequests, "позже")]
    [InlineData(HttpStatusCode.BadGateway, "502")]
    [InlineData(HttpStatusCode.Found, "302")]
    public async Task AnswersOfTheHubAreExplained(HttpStatusCode code, string? expected)
    {
        var feedback = new Feedback(App(), new Journal(App()), Settings(), new Fake(_ => new(code)));
        var error = await Record.ExceptionAsync(() => feedback.SendAsync([1]));
        if (expected == null) Assert.Null(error);
        else Assert.Contains(expected, Assert.IsType<SendException>(error).Message);
    }

    [Fact]
    public void WithoutASafeAddressTheReportCanOnlyBeSaved()
    {
        Assert.False(new Feedback(App(), new Journal(App()), null).CanSend);
        Assert.False(new Feedback(App(), new Journal(App()), Settings("http://hub.example/v1/reports")).CanSend);
        Assert.True(new Feedback(App(), new Journal(App()), Settings()).CanSend);
        Assert.True(new Feedback(App(), new Journal(App()), Settings("http://127.0.0.1:8000/v1/reports")).CanSend);
        File.WriteAllText(Path.Combine(folder, "report-hub.json"), "{\"url\": null}");
        Assert.False(new Feedback(App(), new Journal(App()), Path.Combine(folder, "report-hub.json")).CanSend);
    }

    [Fact]
    public void JournalIsShortAndHandBuildsHaveNoNumber()
    {
        var journal = new Journal(App(build: 0));
        for (var i = 0; i < 510; i++) journal.Add(new JournalEvent($"{i}", "succeeded", "call"));
        var lines = journal.Read().Trim().Split('\n');
        Assert.Equal(500, lines.Length);
        Assert.DoesNotContain("\"build\"", lines[^1]);
        Assert.Equal("509", JsonDocument.Parse(lines[^1]).RootElement.GetProperty("id").GetString());
    }
}
