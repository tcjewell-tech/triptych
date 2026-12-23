using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Triptych;

internal sealed class Storage(string root)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        MaxDepth = 100,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Triptych");
    public string StatePath { get; } = Path.Combine(root, "workspace.json");
    public string Output { get; } = Path.Combine(root, "Wallpapers");
    public string Artwork { get; } = Path.Combine(root, "Artwork");
    public string? Notice { get; private set; }

    public Workspace Load()
    {
        if (!File.Exists(StatePath)) return new Workspace();
        try { return Read(StatePath); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            string preserved = StatePath + ".damaged-" + Guid.NewGuid().ToString("N");
            File.Move(StatePath, preserved);
            if (File.Exists(StatePath + ".bak"))
            {
                try
                {
                    var restored = Read(StatePath + ".bak");
                    // A read-only session may close without another edit. Repair the main file now.
                    Save(restored);
                    Notice = "Opened the last good backup. The damaged settings file has been kept.";
                    return restored;
                }
                catch (Exception error) when (error is JsonException or InvalidDataException) { }
            }
            Notice = "Saved settings couldn't be read. The damaged file has been kept and a new workspace is open.";
            return new Workspace();
        }
    }

    private static Workspace Read(string path)
    {
        var state = JsonSerializer.Deserialize<Workspace>(File.ReadAllBytes(path), Json)
                    ?? throw new InvalidDataException("Missing workspace.");
        if (state.Version != 1) throw new NotSupportedException("This workspace was saved by a different version of Triptych.");
        if (state.Applied == null || state.Profiles == null || state.Library == null || state.LastFiles == null ||
            state.Shortcuts == null || state.Favorites == null || state.LinkNames == null || state.LinkNames.Values.Any(string.IsNullOrWhiteSpace) || state.UnconfirmedFiles == null ||
            state.Library.Any(p => string.IsNullOrWhiteSpace(p?.Path)) || state.Shortcuts.Any(string.IsNullOrWhiteSpace) ||
            state.Profiles.Any(p => string.IsNullOrWhiteSpace(p?.Name)) || state.UnconfirmedFiles.Values.Any(f => f == null))
            throw new InvalidDataException("Incomplete workspace.");
        foreach (var point in new[] { state.Undo, state.Pending }.OfType<RestorePoint>())
        {
            if (point.Before == null || point.After == null || point.Bounds == null || point.Before.Count == 0 ||
                point.Before.Count != point.After.Count || point.Before.Any(p => !point.Bounds.ContainsKey(p.Key) ||
                    !Path.IsPathFullyQualified(p.Value ?? "") || !Path.IsPathFullyQualified(point.After.GetValueOrDefault(p.Key) ?? "")))
                throw new InvalidDataException("Incomplete wallpaper recovery data.");
            ValidateLayout(point.Previous);
        }
        ValidateLayout(state.Applied);
        foreach (var profile in state.Profiles) ValidateLayout(profile.Layout);
        return state;
    }

    private static void ValidateLayout(DesktopLayout layout)
    {
        static bool Color(string? value) => value is { Length: 7 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
        static bool Photo(Picture? p) => p?.Path != null && Color(p.Matte) && Enum.IsDefined(p.Mode) &&
            p.Zoom is >= 1 and <= 5 && p.Dim is >= 0 and <= 100 && p.X is >= 0 and <= 1 && p.Y is >= 0 and <= 1;
        static bool ValidRegion(Region? region, int depth = 0) => region != null && depth <= 20 &&
            (region.Cut is not { } cut ? Photo(region.Picture) :
                Enum.IsDefined(cut.Axis) && cut.Ratio is > 0 and < 1 && cut.Width is >= 0 and <= 100 && Color(cut.Color) &&
                ValidRegion(cut.First, depth + 1) && ValidRegion(cut.Second, depth + 1));
        if (layout?.Screens == null || layout.Panoramas == null || layout.Screens.Values.Any(s => !ValidRegion(s?.Root)))
            throw new InvalidDataException("An incomplete layout was found.");
        var seen = new HashSet<string>();
        foreach (var span in layout.Panoramas)
            if (span?.Members == null || span.Members.Length < 2 || !Photo(span.Picture) ||
                span.Members.Any(m => string.IsNullOrEmpty(m) || !layout.Screens.ContainsKey(m) || !seen.Add(m)))
                throw new InvalidDataException("Invalid monitor group.");
    }

    public void Save(Workspace state)
    {
        Directory.CreateDirectory(root);
        string temp = StatePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, state, Json);
                stream.Flush(true);
            }
            if (File.Exists(StatePath)) File.Replace(temp, StatePath, StatePath + ".bak");
            else File.Move(temp, StatePath);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    // Only remove our own uniquely named renders. A disconnected display may still reference one.
    public void Clean(Workspace state, DesktopLayout draft)
    {
        if (!Directory.Exists(Output)) return;
        try
        {
            var keep = state.ReferencedFiles().Concat(draft.Pictures().Select(p => p.Path))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (File.Exists(StatePath + ".bak")) keep.UnionWith(Read(StatePath + ".bak").ReferencedFiles());
            foreach (var file in Directory.EnumerateFiles(Output, "Triptych-*.png", SearchOption.TopDirectoryOnly))
            {
                if (!keep.Contains(file) && Guid.TryParseExact(Path.GetFileNameWithoutExtension(file)[9..], "N", out _))
                    File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // Explorer may be reading an old image. Retry on a later successful apply.
        }
    }
}

// Until the recovery journal is durable, these files belong only to this render.
// A missing source, disk error or display change must not leave large partial PNGs.
internal sealed class RenderBatch(Storage storage) : IDisposable
{
    private readonly List<string> _files = [];

    public string NewOutput()
    {
        Directory.CreateDirectory(storage.Output);
        var file = Path.Combine(storage.Output, $"Triptych-{Guid.NewGuid():N}.png");
        _files.Add(file);
        return file;
    }

    public void Retain() => _files.Clear();

    public void Dispose()
    {
        foreach (var file in _files)
        {
            try { File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
