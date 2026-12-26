using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AppSupport;

public sealed class SendException(string message) : Exception(message);

/// <summary>
/// Builds a report in the format of Report Hub and sends it when the user presses the button.
/// Address and key come from report-hub.json, which is written by the release build and never kept in git.
/// Without that file a report can only be saved.
/// </summary>
public sealed class Feedback
{
    public const int MaxText = 20_000;
    /// <summary>The hub takes 5 pictures of 5 MB and 20 MB in all; a little is left for the headers of the request.</summary>
    public const int MaxPictures = 5, MaxPicture = 5_000_000, MaxReport = 20_000_000;
    private const string PictureFolder = "report-hub/screenshots/";
    private static readonly JsonSerializerOptions Readable = new(Journal.Json) { WriteIndented = true }; // The user reads it too.
    private readonly AppInfo app;
    private readonly Journal journal;
    private readonly HttpClient http;
    private readonly Uri? address;
    private readonly string? key;
    // Asked once: a new failure of this program would end it.
    private readonly Lazy<IReadOnlyList<JournalEvent>> windows;

    public Feedback(AppInfo app, Journal journal, string? settings, HttpMessageHandler? handler = null)
    {
        (this.app, this.journal) = (app, journal);
        http = Support.Http(app, handler, TimeSpan.FromMinutes(2));
        windows = new(() => Failures(app.Asset + ".exe"));
        try
        {
            if (settings == null || !File.Exists(settings)) return;
            using var file = JsonDocument.Parse(File.ReadAllText(settings));
            var url = new Uri(file.RootElement.GetProperty("url").GetString()!);
            var token = file.RootElement.GetProperty("token").GetString()?.Trim();
            // Plain HTTP only reaches this computer: that is how sending is tested.
            if ((url.Scheme == Uri.UriSchemeHttps || url is { Scheme: "http", IsLoopback: true }) && !string.IsNullOrEmpty(token) && !token.Any(char.IsControl))
                (address, key) = (url, token);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
                                          or KeyNotFoundException or InvalidOperationException or UriFormatException or ArgumentNullException) { }
    }

    /// <summary>What Windows has written down about this program; replaced in tests.</summary>
    internal Func<string, IReadOnlyList<JournalEvent>> Failures { get; init; } = Crash.FromWindows;

    public bool CanSend => address != null;

    public static bool Fits(byte[] report) => report.Length <= MaxReport;

    /// <summary>The whole report: the user's words and pictures, versions, outcomes from the journal and failures of this program known to Windows. Nothing else is added.</summary>
    /// <param name="pictures">PNG, JPEG or WebP, in the order of the screen. Names of the files are never sent.</param>
    public byte[] Build(bool problem, string text, string? contact, IReadOnlyList<byte[]>? pictures = null)
    {
        pictures ??= [];
        if (pictures.Count > MaxPictures || pictures.Any(picture => picture.Length > MaxPicture)) throw new ArgumentException("Too many or too big", nameof(pictures));
        var envelope = new
        {
            format = 1, app = app.Id, version = app.Version.Product, build = app.Version.Released ? app.Version.Build : (int?)null,
            kind = problem ? "bug" : "feedback", description = text.Trim(), created_utc = DateTimeOffset.UtcNow,
            contact = string.IsNullOrWhiteSpace(contact) ? null : contact.Trim(), installation_id = InstallationId(),
            source = new { repo = app.Repo, @ref = app.Version.Released ? app.Version.Tag : null, commit = app.Commit },
            platform = new
            {
                os = RuntimeInformation.OSDescription, arch = RuntimeInformation.OSArchitecture.ToString(),
                runtime = RuntimeInformation.FrameworkDescription,
            },
        };
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write("report-hub/envelope.json", JsonSerializer.Serialize(envelope, Readable));
            Write("report-hub/events.jsonl", Crash.Join(journal.Read(), windows.Value));
            for (var i = 0; i < pictures.Count; i++)
            {
                using var entry = zip.CreateEntry($"{PictureFolder}{i + 1:00}.{Extension(pictures[i])}", CompressionLevel.NoCompression).Open();
                entry.Write(pictures[i]);
            }

            void Write(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(content);
            }
        }
        return memory.ToArray();
    }

    /// <summary>The hub looks at the content too, not at the name.</summary>
    private static string Extension(ReadOnlySpan<byte> picture) =>
        picture.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "png"
        : picture.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? "jpg"
        : picture.Length > 12 && picture.StartsWith("RIFF"u8) && picture[8..].StartsWith("WEBP"u8) ? "webp"
        : throw new ArgumentException("Not a picture", nameof(picture));

    /// <summary>Everything the report contains, to be shown before sending. Pictures are only named here.</summary>
    public static string Describe(byte[] report)
    {
        using var zip = new ZipArchive(new MemoryStream(report));
        return string.Join("\n\n", zip.Entries.Select(entry =>
        {
            if (entry.FullName.StartsWith(PictureFolder, StringComparison.Ordinal)) return $"{entry.FullName}\n(картинка, {Math.Max(1, entry.Length / 1000)} КБ)";
            using var reader = new StreamReader(entry.Open());
            var text = reader.ReadToEnd().Trim();
            return $"{entry.FullName}\n{(text == "" ? "(пусто)" : text)}";
        }));
    }

    /// <summary>Keeps the report on this computer. Returns the path of the file.</summary>
    public string Save(byte[] report)
    {
        var folder = Path.Combine(app.DataFolder, "reports");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{app.Asset}-report-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        File.WriteAllBytes(path, report);
        return path;
    }

    public async Task SendAsync(byte[] report)
    {
        if (address == null) throw new InvalidOperationException();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        string? answer = null;
        try { await SendAsync(address, report, code => answer = code); }
        finally
        {
            var good = answer is "200" or "201";
            journal.Add(new JournalEvent(Guid.NewGuid().ToString(), good ? "succeeded" : "failed", "feedback_send", good ? null : new EventError(answer ?? "NoAnswer", null, null),
                Attributes: new() { ["ms"] = JsonSerializer.SerializeToElement(watch.ElapsedMilliseconds) }));
        }
    }

    private async Task SendAsync(Uri address, byte[] report, Action<string> answered)
    {
        using var body = new MultipartFormDataContent();
        var attachment = new ByteArrayContent(report);
        attachment.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        body.Add(attachment, "attachment", $"{app.Id}-report.zip");
        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = body };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        HttpResponseMessage response;
        try { response = await http.SendAsync(request); }
        catch (TaskCanceledException) { throw new SendException("Сервер не ответил вовремя."); }
        catch (HttpRequestException) { throw new SendException("Нет связи с сервером отзывов."); }
        answered($"{(int)response.StatusCode}");
        using (response)
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK or HttpStatusCode.Created: return; // OK means that this report is already there.
                case HttpStatusCode.Unauthorized: throw new SendException("Сервер не принял ключ программы. Поможет обновление.");
                case HttpStatusCode.RequestEntityTooLarge: throw new SendException("Отчёт слишком большой.");
                case HttpStatusCode.TooManyRequests:
                    var wait = response.Headers.RetryAfter?.Delta is { } delay ? $"через {Math.Max(1, Math.Ceiling(delay.TotalMinutes))} мин" : "позже";
                    throw new SendException($"Слишком много сообщений подряд. Попробуйте {wait}.");
                default: throw new SendException($"Сервер отзывов ответил ошибкой (код {(int)response.StatusCode}).");
            }
    }

    private string? InstallationId()
    {
        // A random number made once. It says nothing about the person or the computer.
        var path = Path.Combine(app.DataFolder, "installation-id");
        try
        {
            if (File.Exists(path) && Guid.TryParse(File.ReadAllText(path), out var known)) return known.ToString();
            var made = Guid.NewGuid().ToString();
            Directory.CreateDirectory(app.DataFolder);
            File.WriteAllText(path, made);
            return made;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
