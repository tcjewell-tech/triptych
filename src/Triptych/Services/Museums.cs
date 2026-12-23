using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace Triptych;

/// <summary>Searches the open collections of The Met and the Cleveland Museum of Art on request.</summary>
internal sealed partial class Museums(HttpMessageHandler? handler = null)
{
    public static readonly Gallery[] Searchable = [Catalog.Met, Catalog.Cleveland];

    // The Met blocks an address for a while after a burst of requests.
    private const int MetRecords = 24, ClevelandRecords = 40, AtOnce = 4;
    // PhotoReader refuses larger pictures.
    private const long MaxPixels = 180_000_000;
    private static readonly string[] Flat = ["Painting", "Print", "Drawing", "Photograph"];
    private readonly HttpClient _http = new(handler ?? new HttpClientHandler())
    {
        Timeout = TimeSpan.FromSeconds(30),
        DefaultRequestHeaders = { { "User-Agent", "Triptych/1.0" } }
    };

    private sealed record MetPage(int Total, int[]? ObjectIDs);
    private sealed record MetObject(bool IsPublicDomain, string? PrimaryImage, string? PrimaryImageSmall, string? Title,
        string? ArtistDisplayName, string? Culture, string? Classification);
    private sealed record ClevelandPage(ClevelandInfo? Info, ClevelandWork[]? Data);
    private sealed record ClevelandInfo(int Total);
    private sealed record ClevelandWork(int Id, string? Title, string? Type, string[]? Culture, ClevelandCreator[]? Creators, ClevelandImages? Images,
        [property: JsonPropertyName("accession_number")] string? Accession);
    private sealed record ClevelandCreator(string? Name);
    private sealed record ClevelandImages(ClevelandFile? Web, ClevelandFile? Print, ClevelandFile? Full);
    private sealed record ClevelandFile(string? Url, string? Width, string? Height, string? Filesize);

    // Pages count from zero. More says whether the museum has records after this page.
    public Task<(Artwork[] Works, bool More)> SearchAsync(Gallery museum, string query, int page, CancellationToken cancel) =>
        museum == Catalog.Met ? SearchMet(query, page, cancel) : SearchCleveland(query, page, cancel);

    private async Task<(Artwork[], bool)> SearchMet(string query, int page, CancellationToken cancel)
    {
        const string api = "https://collectionapi.metmuseum.org/public/collection/";
        MetPage? list = null;
        // The Met answers "0 results" when its own search times out. The same request often works moments later.
        for (int attempt = 0; attempt < 3 && list?.ObjectIDs is not { Length: > 0 }; attempt++)
            list = await _http.GetFromJsonAsync<MetPage>($"{api}v1.1/search?hasImages=true&offset={page * MetRecords}&limit={MetRecords}&q={Uri.EscapeDataString(query)}", cancel);
        // An earlier page promised more records, so an empty one is a timeout.
        if (page > 0 && list?.ObjectIDs is not { Length: > 0 }) throw new IOException("The Met returned an empty page.");
        // The Met serves only the first 10,000 results.
        bool more = Math.Min(list?.Total ?? 0, 10_000 - MetRecords) > (page + 1) * MetRecords;
        var works = await Collect(list?.ObjectIDs ?? [], async id =>
        {
            var item = await _http.GetFromJsonAsync<MetObject>($"{api}v1/objects/{id}", cancel);
            if (item is not { IsPublicDomain: true } || !IsFlat(item.Classification) ||
                Trusted(item.PrimaryImage, "images.metmuseum.org") is not { } original ||
                Trusted(item.PrimaryImageSmall, "images.metmuseum.org") is not { } small) return null;
            if (await Measure(original, cancel) is not { } file) return null;
            return Found($"met-{id}", Catalog.Met, item.Title, First(item.ArtistDisplayName, item.Culture),
                $"https://www.metmuseum.org/art/collection/search/{id}", query, [file], await Thumbnail(small, cancel));
        }, cancel);
        return (works, more);
    }

    private async Task<(Artwork[], bool)> SearchCleveland(string query, int page, CancellationToken cancel)
    {
        const string host = "openaccess-cdn.clevelandart.org";
        var list = await _http.GetFromJsonAsync<ClevelandPage>("https://openaccess-api.clevelandart.org/api/artworks/?cc0=1&has_image=1" +
            $"&skip={page * ClevelandRecords}&limit={ClevelandRecords}&fields=id,title,type,culture,creators,images,accession_number&q={Uri.EscapeDataString(query)}", cancel);
        var works = await Collect((list?.Data ?? []).Where(w => IsFlat(w.Type) && w.Accession != null), async item =>
        {
            var files = new[] { item.Images?.Print, item.Images?.Full }.Select(f =>
                int.TryParse(f?.Width, out int w) && int.TryParse(f.Height, out int h) && w > 0 && h > 0 && (long)w * h <= MaxPixels &&
                // Some records leave the file size blank.
                Trusted(f.Url, host) is { } url ? new ArtFile(url, w, h, long.TryParse(f.Filesize, out long bytes) ? bytes : 0) : null).OfType<ArtFile>().ToArray();
            if (files.Length == 0 || Trusted(item.Images?.Web?.Url, host) is not { } small) return null;
            return Found($"cma-{item.Id}", Catalog.Cleveland, item.Title, First(item.Creators?.FirstOrDefault()?.Name, item.Culture?.FirstOrDefault()),
                $"https://www.clevelandart.org/art/{Uri.EscapeDataString(item.Accession!)}", query, files, await Thumbnail(small, cancel));
        }, cancel);
        return (works, (list?.Info?.Total ?? 0) > (page + 1) * ClevelandRecords);
    }

    // One bad record must not lose the rest. If every record fails, the museum is blocking or offline.
    private static async Task<Artwork[]> Collect<T>(IEnumerable<T> items, Func<T, Task<Artwork?>> read, CancellationToken cancel)
    {
        var source = items.ToArray();
        var works = new Artwork?[source.Length];
        int failed = 0;
        await Parallel.ForEachAsync(Enumerable.Range(0, source.Length),
            new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = cancel }, async (i, _) =>
        {
            try { works[i] = await read(source[i]); }
            catch (Exception) when (!cancel.IsCancellationRequested) { Interlocked.Increment(ref failed); }
        });
        var found = works.OfType<Artwork>().Where(w => Catalog.Works.All(known => known.Url != w.Url)).ToArray();
        if (found.Length == 0 && failed > 0) throw new IOException("The museum returned no readable records.");
        return found;
    }

    // The query is the only keyword. It keeps each result listed while that search is active.
    private static Artwork Found(string key, Gallery museum, string? title, string credit, string url, string query, ArtFile[] files, BitmapSource thumbnail)
    {
        title = Markup().Replace(title ?? "", "").Trim();
        return new(key, museum, title.Length == 0 ? "Untitled" : title.Length > 120 ? title[..119] + "…" : title, credit, url, query, files, Thumbnail: thumbnail);
    }

    private static string First(params string?[] names) => names.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? "Artist unknown";
    private static bool IsFlat(string? type) => type != null && Flat.Any(f => type.StartsWith(f, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Markup();

    private static string? Trusted(string? url, string host) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host == host &&
        Path.GetExtension(uri.AbsolutePath).ToLowerInvariant() is ".jpg" or ".jpeg" or ".tif" ? new Uri(url!).AbsoluteUri : null;

    private async Task<BitmapSource> Thumbnail(string url, CancellationToken cancel)
    {
        using var stream = new MemoryStream(await _http.GetByteArrayAsync(url, cancel));
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }

    // The Met doesn't list pixel sizes. Read them from the start of the JPEG and leave the rest.
    private async Task<ArtFile?> Measure(string url, CancellationToken cancel)
    {
        using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancel);
        return await JpegSize(stream, cancel) is { } size && (long)size.Width * size.Height <= MaxPixels
            ? new ArtFile(url, size.Width, size.Height, response.Content.Headers.ContentLength ?? 0) : null;
    }

    internal static async Task<(int Width, int Height)?> JpegSize(Stream stream, CancellationToken cancel)
    {
        var data = new byte[65536];
        await stream.ReadExactlyAsync(data.AsMemory(0, 2), cancel);
        if (data[0] != 0xFF || data[1] != 0xD8) return null;
        for (int segment = 0; segment < 100; segment++)
        {
            await stream.ReadExactlyAsync(data.AsMemory(0, 4), cancel);
            int marker = data[1], length = (data[2] << 8 | data[3]) - 2;
            if (data[0] != 0xFF || length < 0) return null;
            await stream.ReadExactlyAsync(data.AsMemory(0, length), cancel);
            // Frame headers are C0 to CF, except the C4, C8 and CC tables.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC) && length >= 5)
                return (data[3] << 8 | data[4], data[1] << 8 | data[2]);
        }
        return null;
    }
}
