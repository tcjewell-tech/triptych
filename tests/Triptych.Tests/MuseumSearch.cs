using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Triptych.Tests;

internal static partial class Program
{
    private static void CheckMuseumSearch(FakeDesktop desk, string? folder)
    {
        CheckFileChoice();
        byte[] Jpeg(int width, int height)
        {
            var encoder = new JpegBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(PhotoReader.Read(Sample($"museum-{width}x{height}", width, height, "#975A80", "#FFD29A", "#24335B")).Image));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        byte[] wide = Jpeg(2400, 1350), small = Jpeg(600, 338);
        Check(Museums.JpegSize(new MemoryStream(wide), default).Result == (2400, 1350), "JPEG size from the file header.");
        Check(Museums.JpegSize(new MemoryStream("not a jpeg"u8.ToArray()), default).Result == null, "Reject other data.");

        const string cma = "https://openaccess-cdn.clevelandart.org/";
        string Work(int id, string title, string type, string host = cma) => $$"""
            {"id":{{id}},"title":"{{title}}","type":"{{type}}","accession_number":"1.{{id}}","culture":["France"],"creators":[{"name":"Test Painter"}],
             "images":{"web":{"url":"{{host}}{{id}}_web.jpg","width":"600","height":"338","filesize":""},
             "print":{"url":"{{host}}{{id}}_print.jpg","width":"3400","height":"1912","filesize":"4000000"},
             "full":{"url":"{{host}}{{id}}_full.tif","width":"9000","height":"5061","filesize":"136000000"} } }
            """;
        var cleveland = $"{{\"data\":[{Work(1, "Harbor: <i>Dusk</i>/Dawn?", "Painting")},{Work(2, "A Vase", "Ceramic")},{Work(3, "Elsewhere", "Print", "https://example.com/")},{{\"id\":4,\"title\":null,\"type\":null,\"images\":null}}]}}";
        int metAnswers = 0;
        bool metBlocked = false, paging = false;
        TaskCompletionSource? hold = null;
        Task<HttpResponseMessage> Text(string body) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        var web = new FakeWeb(async (request, cancel) =>
        {
            var url = request.RequestUri!.AbsoluteUri;
            if (paging)
            {
                if (url.Contains("v1.1/search")) return await Text(url.Contains("offset=0&") ? "{\"total\":30,\"objectIDs\":[11]}" : "{\"total\":0,\"objectIDs\":null}");
                if (url.StartsWith("https://openaccess-api"))
                    return await Text($"{{\"info\":{{\"total\":70}},\"data\":[{(url.Contains("skip=0&") ? Work(1, "First", "Painting") : Work(1, "First", "Painting") + "," + Work(5, "Second", "Painting"))}]}}");
            }
            if (url.StartsWith("https://openaccess-api")) return await Text(cleveland);
            if (url.Contains("v1.1/search"))
            {
                if (hold != null) await hold.Task.WaitAsync(cancel);
                // The first answer imitates the timeout that The Met reports as an empty result.
                return await Text(metAnswers++ == 0 ? "{\"total\":0,\"objectIDs\":null}" : "{\"total\":4,\"objectIDs\":[11,12,13,45434]}");
            }
            if (url.Contains("/objects/"))
            {
                if (metBlocked) return new HttpResponseMessage(HttpStatusCode.Forbidden);
                if (url.EndsWith("/13")) return await Text("{\"isPublicDomain\":false,\"primaryImage\":\"\",\"classification\":\"Prints\"}");
                if (url.EndsWith("/12")) return new HttpResponseMessage(HttpStatusCode.NotFound);
                return await Text("{\"isPublicDomain\":true,\"title\":\"Quiet Harbor\",\"artistDisplayName\":\"\",\"culture\":\"Japan\",\"classification\":\"Prints\"," +
                    "\"primaryImage\":\"https://images.metmuseum.org/a/original/x 1.jpg\",\"primaryImageSmall\":\"https://images.metmuseum.org/a/web-large/x 1.jpg\"}");
            }
            Check(!url.Contains("example.com") && !url.Contains("/2_"), "Requested a picture that should have been skipped.");
            return Serve(url.Contains("original") ? wide : small);
        });

        var storage = new Storage(Path.Combine(Root, "museums"));
        var session = new EditorSession(desk, storage);
        var window = new MainWindow(session, false);
        var view = window.Discover;
        var old = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            view.Museums = new Museums(web);
            window.Sections.SelectedItem = window.DiscoverTab;
            Artwork[] Listed() => view.Works.Items.Cast<Recommendation>().Append(view.Selection).OfType<Recommendation>().Select(r => r.Work).ToArray();
            Check(view.SearchOnline.Visibility == Visibility.Collapsed, "Museum search needs a query.");
            view.Query.Text = "harbor";
            Check(web.Requests.Count == 0 && view.SearchOnline.Visibility == Visibility.Visible, "Typing must not contact a museum.");
            hold = new();
            Click(view.SearchOnline);
            PumpUntil(() => view.OnlineStatus.Text.Contains("1 found"));
            Check(view.OnlineStatus.Text.Contains("The Met: searching…") && Listed().Single(w => w.Online).Key == "cma-1", "Show the fast museum first, and only its flat pictures.");
            hold.SetResult();
            hold = null;
            PumpUntil(() => !view.OnlineStatus.Text.Contains("searching"));
            Check(metAnswers == 2 && Listed().Count(w => w.Online) == 2, "Try The Met again after an empty answer, and skip catalog works.");
            var print = Listed().Single(w => w.Key == "met-11");
            Check(print is { Width: 2400, Height: 1350, Title: "Quiet Harbor", Credit: "Japan" } && print.Files.Single().Bytes == wide.Length, "Met picture details.");
            var painting = Listed().Single(w => w.Key == "cma-1");
            Check(painting.Title == "Harbor: Dusk/Dawn?" && Downloads.FileName(painting, painting.Files[0]) == "Harbor DuskDawn (cma-1) 3400x1912", "Unsafe title in a file name.");
            Layout(window.Shell, 1160, 790);
            if (folder != null) Screenshot(window.Shell, Path.Combine(folder, "museum-search.png"));

            Check(view.MoreResults.Visibility == Visibility.Collapsed, "Offered more results after the last page.");

            void Feature(Artwork work)
            {
                if (view.Selection?.Work == work) return;
                Layout(window.Shell, 1160, 790);
                int index = view.Works.Items.Cast<Recommendation>().ToList().FindIndex(r => r.Work == work);
                Click((Button)System.Windows.Media.VisualTreeHelper.GetChild(view.Works.ItemContainerGenerator.ContainerFromIndex(index), 0));
            }
            Feature(painting);
            Check(view.Sizes.SelectedItem == (object)painting.Files[0] && view.LargeFile.Visibility == Visibility.Collapsed, "Start with the small file.");
            view.Sizes.SelectedIndex = 1;
            Check(view.LargeFile.Visibility == Visibility.Visible && view.LargeFile.Text.Contains("136 MB"), "Warn before a large download.");
            Layout(window.Shell, 894, 562);
            if (folder != null) Screenshot(window.Shell, Path.Combine(folder, "large-file.png"));
            view.Sizes.SelectedIndex = 0;

            Click(view.PinWork);
            Check(session.Data.Caption(painting.Url).StartsWith("Harbor: Dusk") &&
                new EditorSession(desk, storage).Data.Caption(painting.Url).StartsWith("Harbor: Dusk"), "A saved result must keep its name.");
            view.Places.Children.OfType<RadioButton>().Single(b => AutomationProperties.GetName(b) == "Saved links").IsChecked = true;
            Check(view.Links.Children.Count == 1 && view.SearchOnline.Visibility == Visibility.Collapsed, "Saved links must list a saved museum result.");
            session.Update(data => data.SetShortcut(painting.Url, false));
            Check(session.Data.LinkNames.Count == 0, "Removing a link must remove its name.");

            view.Places.Children.OfType<RadioButton>().Single(b => AutomationProperties.GetName(b) == "The Met").IsChecked = true;
            view.Query.Text = "harbor";
            Check(!Listed().Any(w => w.Online), "Old results stayed after a new choice.");
            metBlocked = true;
            view.SearchMuseums();
            PumpUntil(() => view.OnlineStatus.Text.Contains("no answer"));
            Check(!view.OnlineStatus.Text.Contains("Cleveland"), "Search only the chosen museum.");
            metBlocked = false;
            view.SearchMuseums();
            PumpUntil(() => view.OnlineStatus.Text.Contains("1 found"));
            Feature(Listed().Single(w => w.Online));
            window.Artwork = new Downloads(session.ArtworkFolder, web);
            Click(view.UseWork);
            PumpUntil(() => window.HeaderPanel.IsEnabled);
            Check(Path.GetFileName(session.Draft.Screens["acer"].Root.Picture.Path) == "Quiet Harbor (met-11) 2400x1350.jpg" &&
                session.Data.Library.Single().Link == "https://www.metmuseum.org/art/collection/search/11", "Use a museum result in the editor.");
            window.Sections.SelectedItem = window.DiscoverTab;
            view.Places.Children.OfType<RadioButton>().First().IsChecked = true;
            paging = true;
            view.Query.Text = "harbor";
            view.SearchMuseums();
            PumpUntil(() => view.MoreResults.Visibility == Visibility.Visible);
            Check(Listed().Count(w => w.Online) == 2, "First page of results.");
            var featured = view.Selection!.Work;
            Click(view.MoreResults);
            Click(view.MoreResults);
            PumpUntil(() => (string)view.MoreResults.Content == "More results");
            Check(view.Selection!.Work == featured && ((Recommendation)view.Works.Items[^1]).Work.Key == "cma-5" && Listed().Count(w => w.Online) == 3,
                "New results go last, without repeats, and leave the open picture alone.");
            Check(web.Requests.Count(r => r.Contains("skip=40&")) == 1, "A second click started another request.");
            Check(view.MoreResults.Visibility == Visibility.Visible && view.Notice.Text.Contains("try again") && web.Requests.Last(r => r.Contains("v1.1")).Contains("offset=24&"),
                "Keep the page that The Met did not answer.");
            Layout(window.Shell, 1160, 790);
            view.BrowseScroll.ScrollToEnd();
            Layout(window.Shell, 1160, 790);
            if (folder != null) Screenshot(window.Shell, Path.Combine(folder, "more-results.png"));
            Click(view.MoreResults);
            PumpUntil(() => (string)view.MoreResults.Content == "More results");
            Check(web.Requests.Last(r => r.Contains("v1.1")).Contains("offset=24&") && web.Requests.Count(r => r.Contains("skip=40&")) == 1,
                "Retry only the museum with records left.");
            paging = false;
            hold = new();
            view.SearchMuseums();
            view.Query.Text = "harbo";
            hold.SetResult();
            Layout(window.Shell, 1160, 790);
            Check(!Listed().Any(w => w.Online) && view.OnlineStatus.Visibility == Visibility.Collapsed, "A canceled search added results.");
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
        window.Close();
        Console.WriteLine("PASS   Museum search, retries, saved results and download sizes");
    }

    private static void CheckFileChoice()
    {
        var target = new DiscoverTarget("t", "Test", new Box(0, 0, 1920, 1080), [new Box(0, 0, 1920, 1080)]);
        ArtFile Pick(params ArtFile[] files) => Recommendation.BestFile(new("k", Catalog.Met, "T", "C", "u", "w", files), target);
        ArtFile tiny = new("a", 640, 360, 1_000_000), near = new("b", 1600, 900, 2_000_000), fits = new("c", 1920, 1080, 3_000_000), big = new("d", 9000, 5000, 90_000_000);
        Check(Pick(tiny, near, fits, big) == fits, "Choose the smallest file that fills the screen.");
        Check(Pick(near, big) == near, "A slight enlargement beats a large download.");
        Check(Pick(tiny, big) == big, "A blurry file must not be the default.");
        Check(Pick(tiny) == tiny && Pick(big) == big, "Use the only file.");
    }

    private static void CheckLiveMuseums()
    {
        foreach (var museum in Museums.Searchable)
        {
            var search = new Museums();
            var (works, more) = search.SearchAsync(museum, "mountain landscape", 0, default).GetAwaiter().GetResult();
            var next = search.SearchAsync(museum, "mountain landscape", 1, default).GetAwaiter().GetResult().Works;
            Check(more && next.Length > 0 && next.All(w => works.All(known => known.Key != w.Key)), $"{museum.Name} did not return a new second page.");
            Check(works.Length > 0 && works.All(w => w.Width > 0 && w.Files.All(f => f.Bytes > 0)), $"{museum.Name} returned no usable pictures.");
            Console.WriteLine($"PASS   {museum.Name} live search found {works.Length} and {next.Length} more, for example {works[0].Title}, {works[0].Files[^1].Label}");
        }
    }
}
