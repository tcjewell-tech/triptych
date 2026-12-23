using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Triptych.Tests;

internal static partial class Program
{
    private static void CheckDiscover(MainWindow window, FakeDesktop desk, EditorSession session, string? folder)
    {
        window.Sections.SelectedItem = window.DiscoverTab;
        var discover = window.Discover;
        void Capture(string name, int width = 1160, int height = 790)
        {
            Layout(window.Shell, width, height);
            if (discover.Feature.Visibility == Visibility.Visible)
            {
                Check(discover.Feature.ActualHeight < discover.BrowseScroll.ViewportHeight - 54, "Featured art and buttons should fit on the first screen.");
                Check(discover.PinWork.TranslatePoint(new Point(discover.PinWork.ActualWidth, 0), discover.Feature).X <= discover.Feature.ActualWidth,
                    "A narrow window clipped the Save link action.");
            }
            if (folder != null) Screenshot(window.Shell, Path.Combine(folder, name + ".png"));
        }
        void Visit(string name) => discover.Places.Children.OfType<RadioButton>()
            .Single(b => AutomationProperties.GetName(b) == name).IsChecked = true;
        void Match(int width, int height) => discover.Targets.SelectedItem = discover.Targets.Items.Cast<DiscoverTarget>()
            .Single(t => t.Bounds.Width == width && t.Bounds.Height == height);

        Capture("discover");
        Check(discover.Visibility == Visibility.Visible && window.EditorScroll.Visibility == Visibility.Collapsed, "Discover tab didn't open.");
        Check(discover.Selection?.Work.Key == "wave" && discover.Target?.Piece?.Display.Id == "acer", "The selected monitor drives initial recommendations.");
        Check(discover.Targets.Items.Count == 6, "Expected three screens, two pairs, and a full span.");
        var firstTile = (ContentPresenter)discover.Works.ItemContainerGenerator.ContainerFromIndex(0);
        var firstPick = (Recommendation)firstTile.Content;
        Click((Button)VisualTreeHelper.GetChild(firstTile, 0));
        Check(discover.Selection?.Work == firstPick.Work && discover.Works.Items.Count == Catalog.Works.Length - 1,
            "Choosing a thumbnail failed to promote it to the main preview.");
        Match(1080, 1920);
        Check(discover.Selection?.Work.Key == "shower", "Wrong portrait recommendation.");
        Capture("portrait", 894, 562);
        Match(2560, 1080);
        Check(discover.Selection?.Work.Key == "mist", "Wrong ultrawide pick.");
        Capture("wide");
        Match(4480, 1080);
        Check(discover.Selection?.Work.Key == "atacama", "Wrong landscape pair.");
        Click(discover.ToggleCrop);
        Check(discover.FeatureImage.ImageSource is DrawingImage, "Crop must follow the selected layout.");
        Capture("pair");
        Match(5560, 1920);
        Check(discover.Selection?.Work.Key == "paranal", "Wrong full panorama.");
        var crop = (DrawingImage)discover.FeatureImage.ImageSource;
        var bounds = crop.Drawing.Bounds;
        Check(bounds.Contains(new Rect(-1080, -348, 5560, 1920)) && bounds.Width < 5600 && bounds.Height < 1960,
            "The full crop must enclose every screen including the offset portrait display.");
        var physicalArea = discover.Target!.Visible.Sum(b => (double)b.Width * b.Height);
        var paint = discover.Selection!.Frame.Destination;
        Check(Math.Abs(discover.Selection.Frame.Visible - physicalArea / (paint.Width * paint.Height)) < 1e-6,
            "The visible percentage must exclude gaps between the monitors.");
        Capture("panorama");
        Click(discover.ToggleCrop);
        Match(1920, 1080);
        Visit("DeviantArt");
        Capture("deviant");
        Visit("National Gallery of Art");
        Capture("gallery");
        Click(discover.PinGallery);
        Click(discover.PinWork);
        Visit("WallpaperFusion");
        Bookmark(discover, Catalog.Fusion.Links[0]);
        Bookmark(discover, Catalog.Fusion.Links[1]);
        Visit("Saved links");
        Capture("saved");
        Check(discover.Links.Children.Count == 3 && discover.Selection?.Work.Key == "breeze", "Saved artwork and gallery links.");
        session.Update(data => data.Favorites["acer"] = discover.Selection!.Work.Url);
        var reopened = new EditorSession(desk, new Storage(Path.Combine(Root, "editor")));
        Check(Catalog.Fusion.Links.All(l => reopened.Data.Shortcuts.Contains(l.Url)), "WallpaperFusion choices did not persist separately.");
        Check(Catalog.Fusion.Links.Select(l => Catalog.Caption(l.Url)).Distinct().Count() == 2, "WallpaperFusion links have ambiguous labels.");
        reopened.Update(data => data.SetShortcut(Catalog.Fusion.Links[0].Url, true));
        Check(reopened.Data.Shortcuts.Count(s => s == Catalog.Fusion.Links[0].Url) == 1, "Saved a duplicate shortcut.");
        Click(discover.PinWork);
        Check(!session.Data.Favorites.ContainsKey("acer"), "Removed bookmark left a stale display default.");
        foreach (var link in Catalog.Fusion.Links.Append(Catalog.National.Links.Single())) Bookmark(discover, link);
        Check(discover.Empty.Visibility == Visibility.Visible, "Removing the last bookmark should show the empty state.");
        Click(discover.Reset);
        Check(discover.Selection != null, "Browse from the saved-links empty state.");
        Visit("For your display");
        discover.Query.Text = "MONET";
        Check(discover.Works.Items.Count == 1 && discover.Selection?.Work.Credit == "Claude Monet", "Search by artist.");
        discover.Resolution.SelectedIndex = (int)SizeFilter.EightK;
        Check(discover.Empty.Visibility == Visibility.Visible && discover.Feature.Visibility == Visibility.Collapsed, "Incompatible search and resolution.");
        Click(discover.Reset);
        discover.Query.Text = "ohashi";
        Check(discover.Selection?.Work.Key == "shower", "Accent-insensitive search.");
        Click(discover.ClearSearch);
        discover.Query.Text = "DeviantArt";
        Check(discover.Links.Children.Count == 3 && discover.Selection == null, "Search for a community.");
        Click(discover.ClearSearch);
        discover.Resolution.SelectedIndex = (int)SizeFilter.Native;
        Check(discover.Selection?.Frame.Scale <= 1 && discover.Works.Items.Cast<Recommendation>().All(item => item.Frame.Scale <= 1),
            "Native-size filter leaked a smaller image.");
        foreach (var (filter, width, height) in new[] { (SizeFilter.FourK, 3840, 2160), (SizeFilter.SixK, 5760, 3240), (SizeFilter.EightK, 7680, 4320) })
        {
            discover.Resolution.SelectedIndex = (int)filter;
            var expected = Catalog.Works.Where(w => (w.Width >= width && w.Height >= height) || (w.Height >= width && w.Width >= height));
            var actual = discover.Works.Items.Cast<Recommendation>().Prepend(discover.Selection!).Select(r => r.Work);
            Check(expected.ToHashSet().SetEquals(actual), $"The {filter} filter mishandled a source resolution or orientation.");
        }
        discover.Resolution.SelectedIndex = (int)SizeFilter.All;
        Check(!session.HasEdits && desk.Writes.Count == 0 && session.Data.Library.Count == 0,
            "Discover must not change the draft, desktop, or library while browsing.");
        window.Sections.SelectedItem = window.EditorTab;
        CheckCatalogActions(window, session);
        CheckDiscoverEdits(desk);
        CheckArtworkDownloads(desk, folder);
        CheckMuseumSearch(desk, folder);
        Console.WriteLine("PASS   Discover galleries, artwork, saved links, filters, splits and panorama previews");
    }

    private static DockPanel LinkPanel(DiscoverView view, Destination link) =>
        (DockPanel)view.Links.Children.OfType<Border>().Single(b => link.Equals(b.Tag)).Child;

    private static void Bookmark(DiscoverView view, Destination link) =>
        Click(LinkPanel(view, link).Children.OfType<Button>().Single(b => b.ToolTip as string != link.Url));

    private static void CheckCatalogActions(MainWindow owner, EditorSession session)
    {
        // Keep this instance separate from the app shell. Both events are captured by the test.
        var view = new DiscoverView();
        var opened = new List<string>();
        view.Browse += opened.Add;
        DiscoverTarget? chosen = null;
        view.Choose += target => chosen = target;
        view.ShowFor(session, owner.Map.Scene!, owner.Map.Selected!);
        Check(Catalog.Galleries.Length == 12 && Catalog.Galleries.Sum(g => g.Links.Length) == 15, "Missing gallery destinations.");
        Check(Catalog.Works.Length >= 18 && Catalog.Works.Select(w => w.Key).Distinct().Count() == Catalog.Works.Length, "Preview catalog keys.");
        Check(opened.Count == 0 && chosen == null, "Discovery opened an external resource automatically.");
        foreach (var gallery in Catalog.Galleries)
        {
            view.Places.Children.OfType<RadioButton>().Single(b => AutomationProperties.GetName(b) == gallery.Name).IsChecked = true;
            Check(view.Heading.Text == gallery.Name, "Incorrect active gallery heading.");
            if (gallery.Links.Length == 1) Click(view.GalleryLink);
            else foreach (var link in gallery.Links)
                Click(LinkPanel(view, link).Children.OfType<Button>().Single(b => b.ToolTip as string == link.Url));
        }
        Check(opened.SequenceEqual(Catalog.Galleries.SelectMany(g => g.Links).Select(l => l.Url)), "Incorrect gallery routing.");
        view.Places.Children.OfType<RadioButton>().First().IsChecked = true;
        foreach (var work in Catalog.Works)
        {
            view.Query.Text = work.Title;
            Check(view.Selection?.Work == work, $"Cannot find {work.Key} by title.");
            var bitmap = (BitmapSource)view.FeatureImage.ImageSource;
            Check(bitmap.PixelWidth > 0 && Math.Abs(((double)bitmap.PixelWidth / bitmap.PixelHeight) / ((double)work.Width / work.Height) - 1) < .012,
                $"Missing or distorted embedded preview for {work.Key}.");
            Click(view.ArtworkLink);
            Check(opened.Last() == work.Url, $"Wrong source for {work.Key}.");
        }
        Check(opened.Distinct().Count() == 15 + Catalog.Works.Length, "Duplicate destinations.");
        Check(opened.All(url => WebLinks.Parse(url, false) == url), "All Discover links must be canonical HTTPS URLs.");
        Check(chosen == null && session.Data.Library.Count == 0, "Opening a page selected a local file.");
        Click(view.ChooseLocal);
        Check(chosen == view.Target, "Local photo request lost the target.");
    }

    private static void CheckDiscoverEdits(FakeDesktop desk)
    {
        var session = new EditorSession(desk, new Storage(Path.Combine(Root, "discover-edits")));
        var hp = session.Draft.Screens["hp"].Root;
        hp.Split(Axis.Horizontal, 901, desk.Live.Displays[0].Bounds);
        session.Draft.Screens["wide"].Root.Picture.Dim = 33;
        var window = new MainWindow(session, false);
        window.Sections.SelectedItem = window.DiscoverTab;
        var view = window.Discover;
        var bottom = view.Targets.Items.Cast<DiscoverTarget>().Single(t => t.Key == "hp|B");
        Check(bottom.Bounds.Height == 1019 && bottom.Visible.Single() == bottom.Bounds, "Missing split target.");
        var picked = Pattern("local-pick", 170, 130);
        view.Targets.SelectedItem = bottom;
        view.Query.Text = "monet";
        window.Sections.SelectedItem = window.EditorTab;
        window.Sections.SelectedItem = window.DiscoverTab;
        Check(view.Target?.Key == bottom.Key && view.Query.Text == "monet", "Lost Discover state during a round trip.");
        Throws<FileNotFoundException>(() => window.PreviewLocalFile(bottom, Path.Combine(Root, "not-found.jpg")), "Missing photo accepted.");
        Check(session.Data.Library.Count == 0 && window.Map.Selected?.Display.Id == "acer", "Failed import mutated the library or selection.");
        window.PreviewLocalFile(bottom, picked);
        Check(window.Sections.SelectedItem == window.EditorTab && window.Map.Selected?.Key == bottom.Key, "Local picture didn't return to the correct region.");
        Check(hp.Cut!.Second.Picture.Path == picked && hp.Cut.First.Picture.Path != picked, "Discover must only replace the chosen split region.");
        window.Map.Multi.UnionWith(["acer", "wide"]);
        window.Sections.SelectedItem = window.DiscoverTab;
        Check(view.Target?.Bounds.Width == 4480 && view.Target.ProposedSpan?.Length == 2, "Ctrl-selected screens did not open as a span.");
        Check(session.Draft.Panoramas.Count == 0 && desk.Writes.Count == 0, "Previewing a span applied it.");
        window.PreviewLocalFile(view.Target!, picked);
        Check(window.Map.Selected?.Span?.Members.Length == 2 && session.Draft.Group("hp") == null, "Proposed span failed.");
        window.Sections.SelectedItem = window.DiscoverTab;
        Check(view.Targets.Items.Count == 3 && view.Target?.ProposedSpan == null && view.Target?.Bounds.Width == 4480, "Active span should appear once alongside the two independent regions.");
        Check(view.Target?.SourceKey == "acer|wide" && view.Target?.CanUse == true, "Active span didn't preserve its source preference.");
        var disconnected = desk.Live with { Displays = desk.Live.Displays.Where(d => d.Id != "wide").ToList() };
        var paused = new Scene(session.Draft, disconnected).Pieces.Single(p => p.Display.Id == "acer");
        Check(!DiscoverTarget.FromPiece(paused, disconnected).CanUse, "A paused span must not accept a new photo.");
        window.Sections.SelectedItem = window.EditorTab;
        Click(window.UnlinkButton);
        Check(session.Draft.Screens["wide"].Root.Picture.Dim == 33 && session.Draft.Screens["hp"].Root.Cut!.Second.Picture.Path == picked,
            "Unlinking a Discover span lost the previous draft.");
        Check(desk.Writes.Count == 0 && session.Data.Library.Single().Path == picked, "Preview made a desktop write or duplicate import.");
        window.Close();
    }
}
