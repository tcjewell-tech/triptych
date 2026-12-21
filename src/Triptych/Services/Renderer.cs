using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Triptych;

internal static class Renderer
{
    public static Color ColorOf(string hex)
    {
        if (hex.Length != 7 || hex[0] != '#' || !hex.Skip(1).All(Uri.IsHexDigit) ||
            !uint.TryParse(hex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint rgb))
            throw new ArgumentException("Use a color in the form #RRGGBB.");
        return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    public static SolidColorBrush Brush(string hex) => new(ColorOf(hex));

    public static void Paint(DrawingContext dc, Picture picture, Photo? source, Box target, Box clip, Box[] visible)
    {
        var bounds = Framing.RectOf(clip);
        dc.PushClip(new RectangleGeometry(bounds));
        dc.DrawRectangle(Brush(picture.Matte), null, bounds);
        if (source != null)
        {
            if (picture.Mode == WallpaperPosition.Tile)
            {
                var tile = new ImageBrush(source.Image)
                {
                    TileMode = TileMode.Tile,
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewport = new Rect(target.X, target.Y, source.Width, source.Height)
                };
                dc.DrawRectangle(tile, null, bounds);
            }
            else
            {
                var crop = Framing.Calculate(picture, source.Width, source.Height, target, visible);
                dc.DrawImage(source.Image, crop.Destination);
            }
        }
        if (picture.Dim > 0)
        {
            dc.PushOpacity(Math.Clamp(picture.Dim / 100d, 0, 1));
            dc.DrawRectangle(Brushes.Black, null, bounds);
            dc.Pop();
        }
        dc.Pop();
    }

    private static RenderTargetBitmap Draw(Box surface, Action<DrawingContext> draw)
    {
        if (surface.Width < 1 || surface.Height < 1 || (long)surface.Width * surface.Height > 135_000_000)
            throw new InvalidOperationException("This span is too large to render. Try fewer displays.");
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new TranslateTransform(-surface.X, -surface.Y));
            draw(dc);
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(surface.Width, surface.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public static void SavePng(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        encoder.Save(stream);
        stream.Flush(true);
    }

    public static string Solid(RenderBatch storage, Display display, string color)
    {
        var path = storage.NewOutput();
        SavePng(Draw(display.Bounds, dc => dc.DrawRectangle(Brush(color), null, Framing.RectOf(display.Bounds))), path);
        return path;
    }

    public static Dictionary<string, string> Export(DesktopLayout layout, Desktop desktop, HashSet<string> ids, RenderBatch storage)
    {
        var outputs = new Dictionary<string, string>();
        var scene = new Scene(layout, desktop);
        foreach (var id in ids)
        {
            if (outputs.ContainsKey(id)) continue;
            var display = desktop.Find(id) ?? throw new InvalidOperationException("A requested display is disconnected.");
            var parts = scene.Pieces.Where(p => p.Display.Id == id).ToArray();
            var first = parts.First();
            if (first.Paused) throw new InvalidOperationException("Reconnect the missing display or unlink this span.");
            if (first.Span is { } group)
            {
                if (!group.Members.All(ids.Contains)) throw new InvalidOperationException("Apply all members of the span together.");
                var photo = PhotoReader.Read(group.Picture.Path);
                var whole = Draw(first.Target, dc => Paint(dc, group.Picture, photo, first.Target, first.Target, first.Visible));
                foreach (var member in group.Members)
                {
                    var area = desktop.Find(member)!.Bounds;
                    var source = new Int32Rect(area.X - first.Target.X, area.Y - first.Target.Y, area.Width, area.Height);
                    var path = storage.NewOutput();
                    SavePng(new CroppedBitmap(whole, source), path);
                    outputs[member] = path;
                }
            }
            else
            {
                var bitmap = Draw(display.Bounds, dc =>
                {
                    var photos = new Dictionary<string, Photo>(StringComparer.OrdinalIgnoreCase);
                    foreach (var part in parts)
                    {
                        string file = part.Picture.Path;
                        if (file.Length > 0 && !photos.ContainsKey(file)) photos[file] = PhotoReader.Read(file);
                        Paint(dc, part.Picture, photos.GetValueOrDefault(file), part.Target, part.Area, part.Visible);
                    }
                    foreach (var edge in scene.Edges.Where(e => e.Display.Id == id && e.Cut.Width > 0))
                        dc.DrawRectangle(Brush(edge.Cut.Color), null, Framing.RectOf(edge.Separator));
                });
                string output = storage.NewOutput();
                SavePng(bitmap, output);
                outputs[id] = output;
            }
        }
        return outputs;
    }
}

internal static class ImagingWorker
{
    // RenderTargetBitmap and WIC objects are created and released on the same STA.
    public static Task<T> Run<T>(Func<T> job)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { result.SetResult(job()); }
            catch (Exception ex) { result.SetException(ex); }
        })
        { IsBackground = true, Name = "Triptych imaging" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }
}
