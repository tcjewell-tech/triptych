using System.Windows;

namespace Triptych;

// The editor, crop guide, library sort and native output share this coordinate system.
internal readonly record struct Framing(Rect Destination, double Scale, double Visible)
{
    public static Rect RectOf(Box b) => new(b.X, b.Y, b.Width, b.Height);

    public static Framing Calculate(Picture photo, int width, int height, Box target, IEnumerable<Box> visible)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        double sx = (double)target.Width / width, sy = (double)target.Height / height;
        if (photo.Mode is WallpaperPosition.Stretch or WallpaperPosition.Tile)
            return new(RectOf(target), photo.Mode == WallpaperPosition.Stretch ? Math.Max(sx, sy) : 1, 1);
        double scale = photo.Mode switch
        {
            WallpaperPosition.Fit => Math.Min(sx, sy),
            WallpaperPosition.Center => 1,
            _ => Math.Max(sx, sy) * Math.Clamp(photo.Zoom, 1, 5)
        };
        var w = width * scale;
        var h = height * scale;
        var x = photo.Mode == WallpaperPosition.Fill ? Math.Clamp(photo.X, 0, 1) : .5;
        var y = photo.Mode == WallpaperPosition.Fill ? Math.Clamp(photo.Y, 0, 1) : .5;
        var dest = new Rect(target.X + (target.Width - w) * x, target.Y + (target.Height - h) * y, w, h);
        double area = 0;
        foreach (var physical in visible)
        {
            var intersection = Rect.Intersect(dest, RectOf(physical));
            if (!intersection.IsEmpty) area += intersection.Width * intersection.Height;
        }
        return new(dest, scale, Math.Clamp(area / (w * h), 0, 1));
    }

    public bool Pan(Picture picture, Box target, double dx, double dy)
    {
        if (picture.Mode != WallpaperPosition.Fill) return false;
        var x = picture.X;
        var y = picture.Y;
        if (Destination.Width - target.Width > .01)
            picture.X = Math.Clamp(x - dx / (Destination.Width - target.Width), 0, 1);
        if (Destination.Height - target.Height > .01)
            picture.Y = Math.Clamp(y - dy / (Destination.Height - target.Height), 0, 1);
        return x != picture.X || y != picture.Y;
    }
}
