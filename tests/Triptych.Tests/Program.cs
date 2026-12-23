using System.IO;

namespace Triptych.Tests;

internal static partial class Program
{
    private static int _checks;
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "Triptych.Tests-" + Guid.NewGuid().ToString("N"));

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++;
    }

    private static void Throws<T>(Action action, string message) where T : Exception
    {
        try { action(); }
        catch (T) { _checks++; return; }
        throw new InvalidOperationException(message);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Directory.CreateDirectory(Root);
        try
        {
            Geometry();
            ImagePipeline();
            Transactions();
            if (args.Contains("--windows")) ReadWindows();
            if (args.Contains("--online")) { CheckLiveArtwork(); CheckLiveMuseums(); }
            Editor(args);
            Console.WriteLine($"PASS   {_checks} checks");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL after {_checks} checks. {ex}");
            return 1;
        }
        finally
        {
            if (Path.GetDirectoryName(Root) == Path.TrimEndingDirectorySeparator(Path.GetTempPath()) &&
                Path.GetFileName(Root).StartsWith("Triptych.Tests-", StringComparison.Ordinal))
                Directory.Delete(Root, recursive: true);
        }
    }

    private static void ReadWindows()
    {
        var desktop = new WindowsDesktop().Read();
        Check(desktop.Displays.Select(d => d.Id).Distinct().Count() == desktop.Displays.Count, "Device paths must be unique.");
        Check(desktop.Displays.Count(d => d.Primary) == 1, "Primary monitor was not detected.");
        Console.WriteLine($"Mode {desktop.Position}, slideshow {desktop.Slideshow}, background {desktop.Color}");
        foreach (var d in desktop.Displays)
            Console.WriteLine($"{d.Label}: {d.Bounds.Size} at ({d.Bounds.X},{d.Bounds.Y}), primary {d.Primary}, wallpaper {(d.Wallpaper == "" ? "solid" : File.Exists(d.Wallpaper) ? "available" : "unavailable")}");
    }
}
