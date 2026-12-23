using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace Triptych;

/// <summary>Fetches one catalog picture when the user asks for it and keeps it for later use.</summary>
internal sealed class Downloads(string folder, HttpMessageHandler? handler = null)
{
    private readonly HttpClient _http = new(handler ?? new HttpClientHandler())
    {
        DefaultRequestHeaders = { { "User-Agent", "Triptych/1.0" } }
    };

    public async Task<string> GetAsync(Artwork work, ArtFile choice, IProgress<string> progress, CancellationToken cancel)
    {
        bool zip = choice.Url.EndsWith(".zip", StringComparison.Ordinal);
        var path = Path.Combine(folder, FileName(work, choice) + (zip ? ".jpg" : Path.GetExtension(choice.Url)));
        if (await Task.Run(() => Readable(path), cancel)) return path;

        // Fixed names let the next attempt overwrite anything left by a crash.
        string part = path + ".part", picture = zip ? path + ".unzipped" : part;
        try
        {
            Directory.CreateDirectory(folder);
            await Fetch(work, choice, part, progress, cancel);
            await Task.Run(() =>
            {
                if (zip) Unzip(part, picture);
                _ = PhotoReader.Read(picture, 64);
                cancel.ThrowIfCancellationRequested();
                File.Move(picture, path, overwrite: true);
            }, cancel);
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or HttpIOException || ex is OperationCanceledException && !cancel.IsCancellationRequested)
        {
            throw new IOException($"Couldn’t download {work.Title}. Check your internet connection and try again, or use View artwork to save it yourself.", ex);
        }
        finally
        {
            foreach (var file in new[] { part, picture })
            {
                try { File.Delete(file); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
    }

    // Museum titles repeat and can hold any character, so search results also carry their record number.
    internal static string FileName(Artwork work, ArtFile choice)
    {
        var title = string.Concat(work.Title.Split(Path.GetInvalidFileNameChars()));
        if (work.Online) title = $"{(title.Length > 80 ? title[..80] : title).Trim()} ({work.Key})";
        return $"{title} {choice.Width}x{choice.Height}";
    }

    private static bool Readable(string path)
    {
        if (!File.Exists(path)) return false;
        try { _ = PhotoReader.Read(path, 64); return true; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    private async Task Fetch(Artwork work, ArtFile choice, string part, IProgress<string> progress, CancellationToken cancel)
    {
        using var response = await _http.GetAsync(choice.Url, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var source = await response.Content.ReadAsStreamAsync(cancel);
        await using var target = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None);
        var buffer = new byte[256 * 1024];
        long done = 0, shown = -1;
        for (int read; (read = await source.ReadAsync(buffer, cancel)) > 0;)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancel);
            done += read;
            if (done >> 20 == shown) continue;
            shown = done >> 20;
            progress.Report($"Downloading {work.Title}…  {shown}{(total is { } size ? $" of {Math.Max(1, size >> 20)}" : "")} MB");
        }
    }

    private static void Unzip(string archive, string picture)
    {
        using var zip = ZipFile.OpenRead(archive);
        var entry = zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("The downloaded ZIP file has no JPEG inside.");
        entry.ExtractToFile(picture, overwrite: true);
    }
}
