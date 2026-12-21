using System.Text.Json.Serialization;

namespace Triptych;

internal readonly record struct Box(int X, int Y, int Width, int Height)
{
    [JsonIgnore] public int Right => X + Width;
    [JsonIgnore] public int Bottom => Y + Height;
    [JsonIgnore] public string Size => $"{Width} × {Height}";

    public static Box Union(IEnumerable<Box> boxes)
    {
        var all = boxes.ToArray();
        int x = all.Min(b => b.X), y = all.Min(b => b.Y);
        return new(x, y, all.Max(b => b.Right) - x, all.Max(b => b.Bottom) - y);
    }

    public bool Touches(Box other) =>
        ((Right == other.X || other.Right == X) && Math.Max(Y, other.Y) < Math.Min(Bottom, other.Bottom)) ||
        ((Bottom == other.Y || other.Bottom == Y) && Math.Max(X, other.X) < Math.Min(Right, other.Right));

    public bool Overlaps(Box other) => X < other.Right && Right > other.X && Y < other.Bottom && Bottom > other.Y;
}

internal sealed record Display(string Id, int Number, string Name, Box Bounds, string Wallpaper)
{
    public bool Primary => Bounds.X == 0 && Bounds.Y == 0;
    public string Label => $"{Number} · {Name}";
}

internal enum WallpaperPosition { Center, Tile, Stretch, Fit, Fill, Span }

internal sealed record Desktop(IReadOnlyList<Display> Displays, WallpaperPosition Position = WallpaperPosition.Fill,
    bool Slideshow = false, string Color = "#161B22")
{
    public Display? Find(string id) => Displays.FirstOrDefault(d => d.Id == id);
    public Display Primary => Displays.FirstOrDefault(d => d.Primary) ?? Displays[0];

    public bool SameLayout(Desktop other) => other.Displays.Count == Displays.Count &&
        Displays.All(d => other.Find(d.Id)?.Bounds == d.Bounds);

    public bool SameWallpaper(Desktop other, IEnumerable<string> ids) =>
        SameLayout(other) && Position == other.Position && Slideshow == other.Slideshow &&
        Color == other.Color && ids.All(id => Find(id) is { } d &&
            StringComparer.OrdinalIgnoreCase.Equals(d.Wallpaper, other.Find(id)?.Wallpaper));

    public string? BlockReason =>
        Slideshow ? "Windows Slideshow is active. Choose Picture in Windows Background settings before applying." :
        Position == WallpaperPosition.Span ? "Windows is set to Span. Choose Fill in Windows Background settings so Triptych can address each screen." :
        Displays.Any(d => Displays.Any(b => b.Id != d.Id && d.Bounds.Overlaps(b.Bounds)))
            ? "Some displays overlap. Switch Windows to Extend these displays before applying." : null;
}

internal interface IDesktop
{
    Desktop Read();
    void SetWallpaper(string monitorId, string path);
}
