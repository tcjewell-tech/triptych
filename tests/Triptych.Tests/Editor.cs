using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Triptych.Tests;

internal static partial class Program
{
    private static void Editor(string[] args)
    {
        var app = new App { Testing = true, ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        string? folder = null;
        int index = Array.IndexOf(args, "--visuals");
        if (index >= 0)
        {
            folder = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(folder);
        }

        var images = new[]
        {
            Sample("Morning mist",1080,1920,"#398697","#FFE9BB","#164959"),
            Sample("Late light in the highlands",2560,1440,"#AA6E80","#FFD0A1","#303852"),
            Sample("Moon over the sound",2560,1080,"#2A3D76","#E0A7BE","#142649")
        };
        var template = Desk("");
        var desk = new FakeDesktop(template with { Displays = template.Displays.Select((d, i) => d with { Wallpaper = images[i] }).ToList() });
        var session = new EditorSession(desk, new Storage(Path.Combine(Root, "editor")));
        var window = new MainWindow(session, false);
        var root = window.Shell;
        var original = session.Draft.Copy();
        void Capture(string name, int width = 1160, int height = 790)
        {
            Layout(root, width, height);
            Check(window.Map.ActualHeight >= 150 && window.Map.ActualWidth > 700, "The display map didn't lay out.");
            Check(window.ChooseButton.ActualWidth > 75 && window.ApplyButton.ActualHeight >= 30, "Missing core controls.");
            if (folder != null) Screenshot(root, Path.Combine(folder, name + ".png"));
        }
        Capture("desktop");
        VerifyScreenMenu(window, folder);
        CheckDiscover(window, desk, session, folder);
        VerifyDialogs(window, session, images, folder);
        Check(window.Map.Selected?.Display.Id == "acer" && !window.ApplyButton.IsEnabled, "Default primary display.");
        window.Dimmer.Value = 37;
        Check(session.Draft.Screens["acer"].Root.Picture.Dim == 37 && session.Dirty().SetEquals(["acer"]), "Editor dim scope.");
        Click(window.FitButton);
        Check(!window.Zoom.IsEnabled && session.Draft.Screens["acer"].Root.Picture.Mode == WallpaperPosition.Fit, "Fit disables zoom.");
        Click(window.FillButton);
        window.Zoom.Value = 150;
        Check(session.Draft.Screens["acer"].Root.Picture.Zoom == 1.5 && window.ZoomValue.Text == "150%", "Slider zoom.");
        Click(window.VerticalSplit);
        Check(window.Map.Scene!.Pieces.Count == 4 && window.CutSlider.Value == 960, "Editor splits.");
        window.CutSlider.Value = 821;
        Check(window.Map.Selected!.Area.Width == 821, "Live divider update.");
        window.ChooseFile(images[0]);
        Check(session.Data.Library.Single().Path == images[0], "Explicit local file enters library.");
        Click(window.HorizontalSplit);
        Check(window.Map.Scene!.Pieces.Count == 5 && window.Map.Selected!.Area.Height == 540, "Nested horizontal split.");
        Capture("nested", 1000, 700);
        Capture("small", 894, 562);
        Check(desk.Writes.Count == 0, "Editor browsing must leave Windows untouched.");
        Check(window.EditorScroll.ScrollableHeight < 1, "Smallest window requires scrolling.");
        window.Close();

        session.Load(original);
        session.Draft.Screens["hp"].Root.Split(Axis.Horizontal, 875, desk.Live.Displays[0].Bounds);
        session.Draft.Screens["hp"].Root.Cut!.Second.Picture.Path = images[2];
        var panorama = Sample("Sunset over the highlands", 5120, 1440, "#975A80", "#FFD29A", "#24335B");
        session.Update(data => { data.RememberPhoto(images[2]); data.RememberPhoto(panorama); });
        session.Draft.Link(desk.Live, ["acer", "wide"], new Picture { Path = panorama });
        window = new MainWindow(session, false);
        root = window.Shell;
        Capture("mixed");
        Check(window.UnlinkButton.IsVisible || window.UnlinkButton.Visibility == Visibility.Visible, "Linked controls.");
        Click(window.UnlinkButton);
        Check(session.Draft.Panoramas.Count == 0 && session.Draft.Screens["hp"].Root.Cut != null, "Unlink preserved independent split.");
        VerifyApply(window, desk, session);
        window.Close();
        session.Load(original);
        session.Draft.Link(desk.Live, ["hp", "acer", "wide"], new Picture { Path = images[2] });
        window = new MainWindow(session, false);
        root = window.Shell;
        Capture("full-span");
        Check(!window.VerticalSplit.IsEnabled && window.Map.Selected!.Target.Width == 5560, "Spanned editor.");
        window.Close();
        if (args.Contains("--windows"))
        {
            var live = new EditorSession(new WindowsDesktop(), new Storage(Path.Combine(Root, "live-read-only")));
            var actual = new MainWindow(live, false);
            Layout(actual.Shell, 1160, 790);
            Check(!actual.ApplyButton.IsEnabled && live.Dirty().Count == 0, "Windows first run should be clean.");
            Check(actual.Map.Scene!.Pieces.Count == live.Snapshot.Displays.Count, "Windows map target count.");
            actual.Sections.SelectedItem = actual.DiscoverTab;
            Layout(actual.Shell, 1160, 790);
            var choices = actual.Discover.Targets.Items.Cast<DiscoverTarget>().ToArray();
            Check(live.Snapshot.Displays.All(d => choices.Any(t => t.Piece?.Display.Id == d.Id && t.Bounds == d.Bounds)),
                "Discover must offer each screen with its actual Windows coordinates.");
            Check(actual.Discover.Target?.Bounds == live.Snapshot.Primary.Bounds && !live.HasEdits,
                "Discover must start on the primary display without editing the desktop.");
            actual.Close();
        }
        app.Shutdown();
        Console.WriteLine("PASS   Native WPF editor, selection, crop controls, nested splits, preview and linked layouts");
    }

    private static void VerifyScreenMenu(MainWindow window, string? folder)
    {
        var menu = window.CreateScreenMenu();
        // Model popup font inheritance without opening a native window or capturing the mouse.
        menu.FontFamily = window.ScreenMenu.FontFamily;
        menu.FontSize = window.ScreenMenu.FontSize;
        menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Layout(menu, (int)Math.Ceiling(menu.DesiredSize.Width), (int)Math.Ceiling(menu.DesiredSize.Height));
        var rows = menu.Items.Cast<MenuItem>().ToArray();
        if (folder != null) Screenshot(menu, Path.Combine(folder, "screen-menu.png"));
        Check(rows.Length == 2 && rows[0].IsEnabled && !rows[1].IsEnabled, "Unexpected display menu options.");
        foreach (var row in rows)
        {
            var label = (TextBlock)row.Header;
            Check(label.ActualWidth > 0 && label.FontFamily.Equals(SystemFonts.MenuFontFamily) && label.FontSize == SystemFonts.MenuFontSize,
                $"Display menu label used {label.FontFamily} instead of the Windows menu font.");
        }
    }

    private static void VerifyApply(MainWindow window, FakeDesktop desk, EditorSession session)
    {
        var old = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            Check(window.ApplyButton.IsEnabled, "UI apply should be enabled.");
            Click(window.ApplyButton);
            PumpUntil(() => window.Shell.IsEnabled);
            Check(desk.Writes.SequenceEqual(["hp"]) && session.Dirty().Count == 0, "Apply used incorrect physical targets.");
            Check(window.UndoButton.IsEnabled && !window.ApplyButton.IsEnabled, "Apply and restore control state.");
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
    }

    private static void PumpUntil(Func<bool> done)
    {
        var loop = new DispatcherFrame();
        var deadline = DateTime.UtcNow.AddSeconds(12);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        timer.Tick += (_, _) => { if (done() || DateTime.UtcNow > deadline) loop.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(loop);
        timer.Stop();
        Check(done(), "The WPF dispatcher did not complete the operation.");
    }

    private static void VerifyDialogs(MainWindow owner, EditorSession session, string[] files, string? folder)
    {
        // Create a native handle without showing any windows or using the real desktop's wallpaper.
        _ = new WindowInteropHelper(owner).EnsureHandle();
        var oldContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            session.Update(data => { foreach (string path in files) data.RememberPhoto(path); });
            var gallery = new PhotoLibrary(owner, session, DiscoverTarget.FromPiece(owner.Map.Selected!, session.Snapshot));
            gallery.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            PumpUntil(() => gallery.Gallery.Items.Count == files.Length);
            var body = (FrameworkElement)gallery.Content;
            Layout(body, 808, 630);
            Check(gallery.Filter.ActualWidth > 200, "Library filter width.");
            Check(gallery.Use.IsEnabled, "Library selection.");
            Check(((LibraryTile)gallery.Gallery.Items[0]).Visible == 1, "Best fit sorting.");
            if (folder != null) Screenshot(body, Path.Combine(folder, "library.png"));
            gallery.Filter.Text = "mist";
            Check(gallery.Gallery.Items.Count == 1 && ((LibraryTile)gallery.Gallery.SelectedItem!).Path == files[0], "Library filtering.");
            Click(gallery.Remove);
            Check(File.Exists(files[0]) && session.Data.Library.Count == 2, "Library removal touched the original.");
            gallery.Close();
            session.Update(d => d.Library.Clear());
            var modal = new Prompt(owner, "Save a profile", "Keep display choices together.");
            var field = modal.TextField("Name", "Weekend");
            var panel = (FrameworkElement)modal.Content;
            Layout(panel, 450, 242);
            Check(field.ActualWidth > 200 && modal.Accept.IsDefault, "Prompt editor and default action.");
            if (folder != null) Screenshot(panel, Path.Combine(folder, "prompt.png"));
            modal.Close();
        }
        finally { SynchronizationContext.SetSynchronizationContext(oldContext); }
    }

    private static void Layout(FrameworkElement view, int width, int height)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Screenshot(FrameworkElement view, string path)
    {
        var inset = view.Margin;
        var bitmap = new RenderTargetBitmap((int)(view.ActualWidth + inset.Left + inset.Right),
            (int)(view.ActualHeight + inset.Top + inset.Bottom), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        if (File.Exists(path)) throw new IOException("Use an empty directory to capture test images.");
        Renderer.SavePng(bitmap, path);
    }

    // Synthetic test scenes make differences in crop and dimming visible without reading personal photos.
    private static string Sample(string name, int width, int height, string top, string light, string dark)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var sky = new LinearGradientBrush(Renderer.ColorOf(top), Renderer.ColorOf(light), 90);
            dc.DrawRectangle(sky, null, new Rect(0, 0, width, height));
            var r = Math.Min(width, height) * .13;
            dc.DrawEllipse(Renderer.Brush(light), null, new Point(width * .63, height * .38), r, r);
            var random = new Random(width + height);
            for (int layer = 0; layer < 5; layer++)
            {
                var range = new StreamGeometry();
                using (var context = range.Open())
                {
                    context.BeginFigure(new Point(0, height), true, true);
                    for (int x = 0; x <= 40; x++)
                    {
                        var y = .48 + .092 * layer + .075 * Math.Sin(x * .39 + layer * 2) + .05 * random.NextDouble();
                        context.LineTo(new(width * x / 40d, height * y), true, false);
                    }
                    context.LineTo(new(width, height), true, false);
                }
                dc.PushOpacity(.28 + .175 * layer);
                dc.DrawGeometry(Renderer.Brush(dark), null, range);
                dc.Pop();
            }
        }
        var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        var path = Path.Combine(Root, name + ".png");
        Renderer.SavePng(result, path);
        return path;
    }
}
