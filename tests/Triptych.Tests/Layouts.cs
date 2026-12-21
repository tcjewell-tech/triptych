using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Triptych.Tests;

internal static partial class Program
{
    private static Desktop Desk(string file) => new([
        new("hp", 3, "HP 24mh", new(-1080,-348,1080,1920), file),
        new("acer", 1, "Acer XB240H A", new(0,0,1920,1080), file),
        new("wide", 2, "Z301C", new(1920,0,2560,1080), file)
    ]);

    private static void Geometry()
    {
        var desktop = Desk("pic");
        var layout = new DesktopLayout();
        layout.FitTo(desktop);
        var scene = new Scene(layout, desktop);
        Check(scene.Bounds == new Box(-1080, -348, 5560, 1920), "Full desktop bounds.");
        var crops = scene.Pieces.Select(p => Framing.Calculate(p.Picture, 3840, 2160, p.Area, p.Visible)).ToArray();
        Check(Math.Abs(crops[0].Visible - .31640625) < .00001, "Portrait visibility.");
        Check(crops[1].Visible == 1 && crops[2].Visible == .75, "4K visibility.");
        var left = scene.Pieces[0];
        crops[0].Pan(left.Picture, left.Area, 50000, 80);
        Check(left.Picture.X == 0 && left.Picture.Y == .5, "Pan bounds.");
        left.Picture.Mode = WallpaperPosition.Fit;
        Check(Framing.Calculate(left.Picture, 3840, 2160, left.Area, left.Visible).Visible == 1, "Fit shows the entire picture.");
        var wide = layout.Screens["wide"].Root;
        wide.Split(Axis.Vertical, 1280, desktop.Displays[2].Bounds);
        wide.Cut!.First.Picture.Dim = 50;
        Check(wide.Cut.Second.Picture.Dim == 0, "Split settings are independent.");
        var (a, b, _) = wide.Cut.Rectangles(new(0, 0, 2559, 1080));
        Check(a.Width == 1280 && a.Right == b.X && b.Width == 1279, "Odd width tiles exactly.");
        Throws<ArgumentOutOfRangeException>(() => wide.Cut.Move(0, a), "Zero-width region was accepted.");
        Throws<InvalidOperationException>(() => layout.Link(desktop, ["hp", "wide"], new() { Path = "pic" }), "Disconnected span.");
        layout.Link(desktop, ["acer", "wide"], new() { Path = "panorama" });
        var linked = layout.Copy();
        var pair = new Scene(linked, desktop).Pieces[1];
        Check(pair.Target == new Box(0, 0, 4480, 1080), "Landscape pair dimensions.");
        var frame = Framing.Calculate(pair.Picture, 3840, 2160, pair.Target, pair.Visible);
        Check(Math.Abs(frame.Scale - 7d / 6) < .00001, "4K enlargement for the pair.");
        layout.Unlink("wide");
        Check(layout.Screens["wide"].Root.Cut?.First.Picture.Dim == 50, "Unlink restores earlier layout.");
        Check(linked.Expand(["wide"], layout).SetEquals(["acer", "wide"]), "Former span expands partial apply.");
        wide.Merge(false);
        Check(wide.Cut == null && wide.Picture.Dim == 0, "Merge keeps selected picture.");
        var disconnected = new Desktop(desktop.Displays.Take(2).ToList());
        Check(new Scene(linked, disconnected).Pieces.Last().Paused, "Pause on disconnect.");
        var hp = layout.Screens["hp"].Root;
        hp.Split(Axis.Horizontal, 960, desktop.Displays[0].Bounds);
        layout.Link(desktop, ["acer", "wide"], new() { Path = "panorama" });
        scene = new Scene(layout, desktop);
        Check(scene.Pieces.Count == 4 && scene.Pieces[1].Area == new Box(-1080, 612, 1080, 960), "Mixed layout.");
        Check(scene.Pieces[2].Picture == scene.Pieces[3].Picture, "Panorama uses one framing.");
        Console.WriteLine("PASS   Display geometry, crops, splits, merge, spans, disconnect and mixed layouts");
    }

    private static string Pattern(string name, int width, int height)
    {
        var pixels = new uint[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[x + y * width] = ExpectedPixel(x, y);
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        var path = Path.Combine(Root, name + ".png");
        Renderer.SavePng(image, path);
        return path;
    }

    private static uint ExpectedPixel(int x, int y) =>
        0xff000000u | (uint)((x & 255) << 16 | ((y & 255) << 8) | ((x + y) & 255));

    private static uint Pixel(BitmapSource image, int x, int y)
    {
        var format = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixel = new uint[1];
        format.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel[0];
    }

    private static void ImagePipeline()
    {
        var path = Pattern("grid", 5560, 1920);
        var desktop = Desk(path);
        var layout = new DesktopLayout();
        layout.FitTo(desktop);
        layout.Link(desktop, ["hp", "acer", "wide"], new Picture { Path = path });
        using var storage = new RenderBatch(new Storage(Root));
        var made = Renderer.Export(layout, desktop, ["hp", "acer", "wide"], storage);
        foreach (var display in desktop.Displays)
        {
            var photo = PhotoReader.Read(made[display.Id]);
            var b = display.Bounds;
            Check(photo.Width == b.Width && photo.Height == b.Height, "Native output size.");
            foreach (var y in new[] { 0, b.Height / 2, b.Height - 1 })
                foreach (var x in new[] { 0, 1, b.Width / 2, b.Width - 2, b.Width - 1 })
                {
                    var expected = ExpectedPixel(b.X + 1080 + x, b.Y + 348 + y);
                    var actual = Pixel(photo.Image, x, y);
                    Check(expected == actual, $"Slice {display.Name} at {x},{y} has {actual:X8} instead of {expected:X8}.");
                }
        }
        layout.Unlink("acer");
        var right = layout.Screens["wide"].Root;
        right.Split(Axis.Vertical, 1203, desktop.Displays[2].Bounds);
        right.Cut!.First.Picture = new() { Matte = "#00FF00" };
        right.Cut.Second.Picture = new() { Matte = "#0000FF" };
        right.Cut.Width = 3;
        right.Cut.Color = "#FF0000";
        var output = PhotoReader.Read(Renderer.Export(layout, desktop, ["wide"], storage)["wide"]);
        Check(Pixel(output.Image, 1201, 0) == 0xff00ff00 && Pixel(output.Image, 1205, 300) == 0xff0000ff, "Split solid fills.");
        Check(Pixel(output.Image, 1202, 15) == 0xffff0000 && Pixel(output.Image, 1204, 700) == 0xffff0000, "Separator width.");
        var portrait = PhotoReader.Read(path, 320);
        Check(portrait.Image.PixelWidth == 320 && portrait.Width == 5560, "Scaled preview preserves original dimensions.");
        var small = PhotoReader.Read(Pattern("small", 13, 7));
        var rotated = PhotoReader.Orient(small.Image, 6);
        Check(rotated.PixelWidth == 7 && rotated.PixelHeight == 13 && Pixel(rotated, 0, 0) == ExpectedPixel(0, 6), "Phone orientation.");
        var meta = new BitmapMetadata("jpg");
        meta.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
        var jpeg = new JpegBitmapEncoder();
        jpeg.Frames.Add(BitmapFrame.Create(small.Image, null, meta, null));
        var phone = Path.Combine(Root, "phone.jpg");
        using (var stream = File.Create(phone)) jpeg.Save(stream);
        var oriented = PhotoReader.Read(phone);
        Check(oriented.Width == 7 && oriented.Height == 13 && oriented.Image.PixelWidth == 7,
            "Real EXIF metadata must affect the rendered image and crop dimensions.");
        var invalid = Path.Combine(Root, "invalid.png");
        File.WriteAllText(invalid, "no image");
        Throws<InvalidDataException>(() => PhotoReader.Read(invalid), "Invalid input was decoded.");
        Console.WriteLine("PASS   Native PNGs, exact pixel coordinates at seams, dividers, reduced previews and image validation");
    }
}
