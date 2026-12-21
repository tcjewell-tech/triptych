using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Triptych;

internal sealed record Photo(BitmapSource Image, int Width, int Height)
{
    public Framing For(Piece piece) => Framing.Calculate(piece.Picture, Width, Height, piece.Target, piece.Visible);
}

internal static class PhotoReader
{
    public const string Filter = "Pictures|*.jpg;*.jpeg;*.jfif;*.png;*.webp;*.bmp;*.tif;*.tiff|All files|*.*";

    public static Photo Read(string path, int longestSide = 0)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path) || path.StartsWith(@"\\"))
            throw new IOException("Choose a photo saved on a local drive.");
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            int width = frame.PixelWidth, height = frame.PixelHeight;
            if (width <= 0 || height <= 0 || (long)width * height > 180_000_000)
                throw new InvalidDataException("Use a picture up to 180 megapixels.");
            int orientation = Orientation(frame);
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            if (longestSide > 0 && Math.Max(width, height) > longestSide)
            {
                if (width >= height) bitmap.DecodePixelWidth = longestSide;
                else bitmap.DecodePixelHeight = longestSide;
            }
            bitmap.EndInit();
            bitmap.Freeze();
            BitmapSource image = Orient(bitmap, orientation);
            return orientation is >= 5 and <= 8 ? new(image, height, width) : new(image, width, height);
        }
        catch (FileNotFoundException) { throw new FileNotFoundException("Photo not found. Choose Locate to reconnect it.", path); }
        catch (DirectoryNotFoundException) { throw new FileNotFoundException("The photo folder is unavailable. Choose Locate to reconnect it.", path); }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or COMException or InvalidOperationException)
        {
            var detail = System.IO.Path.GetExtension(path).Equals(".webp", StringComparison.OrdinalIgnoreCase)
                ? "Windows couldn't read this WebP. Check the WebP Image Extensions or choose a JPEG or PNG."
                : "Windows couldn't decode this picture. Choose another file or save it as JPEG or PNG.";
            throw new InvalidDataException(detail, ex);
        }
    }

    private static int Orientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata metadata)
                foreach (var key in new[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}", "/eXIf/ifd/{ushort=274}" })
                    if (metadata.ContainsQuery(key) && metadata.GetQuery(key) is ushort value) return value;
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or COMException or FileFormatException)
        {
            // Some decoders don't expose EXIF. The image itself can still be useful.
        }
        return 1;
    }

    internal static BitmapSource Orient(BitmapSource image, int orientation)
    {
        if (orientation is < 2 or > 8) return image;
        var matrix = orientation switch
        {
            2 => new Matrix(-1, 0, 0, 1, 0, 0),
            3 => new Matrix(-1, 0, 0, -1, 0, 0),
            4 => new Matrix(1, 0, 0, -1, 0, 0),
            5 => new Matrix(0, 1, 1, 0, 0, 0),
            6 => new Matrix(0, 1, -1, 0, 0, 0),
            7 => new Matrix(0, -1, -1, 0, 0, 0),
            _ => new Matrix(0, -1, 1, 0, 0, 0)
        };
        var oriented = new TransformedBitmap(image, new MatrixTransform(matrix));
        oriented.Freeze();
        return oriented;
    }
}

// Only the editor holds this cache. Full-size exports re-open originals on a worker thread.
internal sealed class PreviewCache
{
    private sealed record Entry(DateTime Modified, Photo? Image, string? Error);
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public Photo? Get(string path) =>
        _entries.TryGetValue(path, out var entry) ? entry.Image : null;

    public string? Error(string path) =>
        _entries.TryGetValue(path, out var entry) ? entry.Error : null;

    public void Refresh(Scene scene)
    {
        var required = scene.Pieces.Select(p => p.Picture.Path).Where(p => p.Length != 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in _entries.Keys.Where(k => !required.Contains(k)).ToArray()) _entries.Remove(key);
        foreach (var path in required)
        {
            try
            {
                var modified = File.GetLastWriteTimeUtc(path);
                if (_entries.TryGetValue(path, out var entry) && modified == entry.Modified && entry.Image != null) continue;
                _entries[path] = new(modified, PhotoReader.Read(path, 1280), null);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                _entries[path] = new(default, null, ex.Message);
            }
        }
    }
}
