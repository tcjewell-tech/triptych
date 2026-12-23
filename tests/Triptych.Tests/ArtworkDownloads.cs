using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;

namespace Triptych.Tests;

internal static partial class Program
{
    // Answers requests in memory. The tests never contact a gallery.
    private sealed class FakeWeb(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public readonly List<string> Requests = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Requests.Add(request.RequestUri!.OriginalString);
            return answer(request, cancel);
        }
    }

    private static HttpResponseMessage Serve(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private static void CheckArtworkDownloads(FakeDesktop desk, string? folder)
    {
        Check(Catalog.Works.SelectMany(w => w.Files).All(f => WebLinks.Parse(f.Url, false) == f.Url && f.Bytes > 0), "Artwork files must be canonical HTTPS URLs.");
        Check(Catalog.Works.Select(w => w.Title).Distinct().Count() == Catalog.Works.Length &&
            Catalog.Works.All(w => w.Title.IndexOfAny(Path.GetInvalidFileNameChars()) < 0), "Titles name the saved files.");

        var session = new EditorSession(desk, new Storage(Path.Combine(Root, "artwork")));
        var window = new MainWindow(session, false);
        var view = window.Discover;
        var picture = File.ReadAllBytes(Sample("download", 3859, 2594, "#398697", "#FFE9BB", "#164959"));
        var old = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            window.Sections.SelectedItem = window.DiscoverTab;
            string[] Saved() => Directory.Exists(session.ArtworkFolder) ? Directory.GetFiles(session.ArtworkFolder) : [];
            void Use(FakeWeb web)
            {
                window.Artwork = new Downloads(session.ArtworkFolder, web);
                Click(view.UseWork);
            }
            void Finish() => PumpUntil(() => window.HeaderPanel.IsEnabled);
            void Unchanged(string because) => Check(Saved().Length == 0 && session.Data.Library.Count == 0 && !session.HasEdits &&
                window.Sections.SelectedItem == window.DiscoverTab && view.UseWork.IsEnabled && view.BrowseScroll.IsEnabled, because);

            Use(new FakeWeb((_, _) => throw new HttpRequestException("offline")));
            Finish();
            Check(view.Notice.Text.Contains("internet connection"), "Explain a failed download.");
            Unchanged("A failed download changed the workspace.");
            Use(new FakeWeb((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound))));
            Finish();
            Unchanged("A missing file changed the workspace.");
            Use(new FakeWeb((_, _) => Task.FromResult(Serve("<html>Not a picture</html>"u8.ToArray()))));
            Finish();
            Unchanged("A web page was accepted as a picture.");

            Use(new FakeWeb(async (_, cancel) => { await Task.Delay(Timeout.Infinite, cancel); return Serve(picture); }));
            Check(!view.BrowseScroll.IsEnabled && !window.HeaderPanel.IsEnabled && view.CancelDownload.Visibility == Visibility.Visible,
                "The target must stay fixed during a download.");
            view.Say("Downloading The Great Wave…  1 of 2 MB");
            Layout(window.Shell, 1160, 790);
            if (folder != null) Screenshot(window.Shell, Path.Combine(folder, "downloading.png"));
            Click(view.CancelDownload);
            Finish();
            Check(view.Notice.Text == "Download canceled." && view.CancelDownload.Visibility == Visibility.Collapsed, "Cancel a download.");
            Unchanged("A canceled download changed the workspace.");

            var direct = new FakeWeb((_, _) => Task.FromResult(Serve(picture)));
            Use(direct);
            Finish();
            var wave = Catalog.Works.Single(w => w.Key == "wave");
            var path = Saved().Single();
            Check(direct.Requests.SequenceEqual([wave.Files.Single().Url]) && Path.GetFileName(path) == "The Great Wave 3859x2594.jpg", "Download the featured artwork once.");
            Check(window.Sections.SelectedItem == window.EditorTab && session.Draft.Screens["acer"].Root.Picture.Path == path &&
                session.Dirty().SetEquals(["acer"]), "The artwork must open in the editor on the chosen display.");
            Check(session.Data.Library.Single().Link == wave.Url && desk.Writes.Count == 0, "Keep the source link and leave the desktop alone.");
            Layout(window.Shell, 1160, 790);
            if (folder != null) Screenshot(window.Shell, Path.Combine(folder, "artwork-in-editor.png"));

            window.Sections.SelectedItem = window.DiscoverTab;
            Use(new FakeWeb((_, _) => throw new HttpRequestException("offline")));
            Finish();
            Check(window.Sections.SelectedItem == window.EditorTab, "A saved artwork must open again without a connection.");

            window.Sections.SelectedItem = window.DiscoverTab;
            view.Targets.SelectedItem = view.Targets.Items.Cast<DiscoverTarget>().Single(t => t.Bounds.Width == 4480);
            view.Query.Text = "Deep Blue Cubism";
            using var archive = new MemoryStream();
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
            using (var entry = zip.CreateEntry("../deep-blue-cubism.jpg").Open()) entry.Write(picture);
            Use(new FakeWeb((_, _) => Task.FromResult(Serve(archive.ToArray()))));
            Finish();
            Check(Saved().Select(Path.GetFileName).Order().SequenceEqual(["Deep Blue Cubism 3900x4200.jpg", "The Great Wave 3859x2594.jpg"]), "Take only the picture from a ZIP file.");
            Check(session.Draft.Group("acer")?.Members.Length == 2 && window.Map.Selected?.Picture.Path == Path.Combine(session.ArtworkFolder, "Deep Blue Cubism 3900x4200.jpg"),
                "Using an artwork on a proposed span must link its screens.");
        }
        finally { SynchronizationContext.SetSynchronizationContext(old); }
        window.Close();
        Console.WriteLine("PASS   Artwork downloads, cancel, failures, reuse and spans");
    }

    // Only with --online: fetches every catalog file from its gallery and checks the listed size.
    private static void CheckLiveArtwork()
    {
        var downloads = new Downloads(Path.Combine(Root, "live-artwork"));
        Task.WhenAll(Catalog.Works.SelectMany(w => w.Files.Select(f => (w, f))).Select(async item =>
        {
            var (work, file) = item;
            var photo = PhotoReader.Read(await downloads.GetAsync(work, file, new Progress<string>(), default), 64);
            if (photo.Width != file.Width || photo.Height != file.Height)
                throw new InvalidOperationException($"{work.Title} is {photo.Width} × {photo.Height}, not {file.Label}.");
        })).GetAwaiter().GetResult();
        Check(true, "");
        Console.WriteLine($"PASS   {Catalog.Works.Sum(w => w.Files.Length)} live artwork downloads match their listed sizes");
    }
}
