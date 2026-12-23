using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Triptych;

public partial class DiscoverView : UserControl
{
    public static readonly DependencyProperty ColumnCountProperty =
        DependencyProperty.Register(nameof(ColumnCount), typeof(int), typeof(DiscoverView), new PropertyMetadata(3));
    public int ColumnCount { get => (int)GetValue(ColumnCountProperty); private set => SetValue(ColumnCountProperty, value); }

    private readonly RadioButton _recommended;
    private readonly RadioButton _saved;
    private EditorSession? _session;
    private Gallery? _gallery;
    private bool _updating;
    private string? _editorKey;
    private Recommendation? _featured;
    private bool _crop;
    private (Artwork, string, Box)? _sizedFor;
    private Artwork? _shown;
    // Search results with the number of the request that found them, so later results stay at the end.
    private readonly Dictionary<Artwork, int> _found = [];
    private readonly Dictionary<Gallery, int> _next = [];
    private readonly Dictionary<Gallery, string> _status = [];
    private int _batch;
    private string? _foundFor;
    private CancellationTokenSource? _search;
    internal Museums Museums { get; set; } = new();
    private Gallery[] Searchable => Saved ? [] : [.. Museums.Searchable.Where(m => _gallery == null || _gallery == m)];
    private bool Saved => _saved.IsChecked == true;
    internal DiscoverTarget? Target => Targets.SelectedItem as DiscoverTarget;
    internal Recommendation? Selection => _featured;
    internal event Action<string>? Browse;
    internal event Action<DiscoverTarget>? Choose;
    internal event Action<DiscoverTarget, Artwork, ArtFile>? Use;
    internal event Action? Cancel;

    public DiscoverView()
    {
        InitializeComponent();
        _recommended = Place("For your display", "\uE7F4");
        _recommended.IsChecked = true;
        _saved = Place("Saved links", "\uE734");
    }

    private void AddGalleries()
    {
        foreach (var section in Catalog.Galleries.GroupBy(g => g.Section))
        {
            Places.Children.Add(new TextBlock
            {
                Text = section.Key,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                Foreground = (Brush)FindResource("Dim"),
                Margin = new Thickness(11, 17, 0, 5)
            });
            foreach (var gallery in section)
                Place(gallery.Name, gallery == Catalog.Deviant ? "\uE790" :
                    gallery == Catalog.Fusion ? "\uE7F4" : gallery == Catalog.Eso ? "\uE774" : null, gallery);
        }
    }

    private RadioButton Place(string name, string? glyph, Gallery? gallery = null)
    {
        var row = new DockPanel();
        if (glyph != null)
            row.Children.Add(new TextBlock
            {
                Text = glyph,
                TextAlignment = TextAlignment.Center,
                Width = 22,
                Style = (Style)FindResource("Glyph")
            });
        else if (gallery?.Cover is { } cover)
        {
            var image = new BitmapImage(new Uri(Catalog.Preview(cover)));
            row.Children.Add(new Border
            {
                Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill },
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 0, 8, 0)
            });
        }
        row.Children.Add(new TextBlock
        {
            Text = name,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });
        var button = new RadioButton
        {
            Content = row,
            Style = (Style)FindResource("Place"),
            ToolTip = gallery?.Description ?? name
        };
        AutomationProperties.SetName(button, name);
        button.Checked += (_, _) =>
        {
            _gallery = gallery;
            StopSearch();
            if (_session == null || _updating) return;
            _updating = true;
            Query.Clear();
            _updating = false;
            RefreshResults();
        };
        Places.Children.Add(button);
        return button;
    }

    private void Resize(object sender, SizeChangedEventArgs e)
    {
        bool compact = e.NewSize.Width < 1010;
        double pad = compact ? 15 : 24;
        RailWidth.Width = new GridLength(compact ? 222 : 238);
        ColumnCount = Math.Clamp((int)((e.NewSize.Width - RailWidth.Width.Value) / 253), 2, 6);
        Filters.Margin = new Thickness(pad, compact ? 12 : 19, pad, 14);
        Results.Margin = new Thickness(pad, 0, pad, 12);
        FeatureText.Margin = new Thickness(compact ? 16 : 25, 16, compact ? 14 : 20, 16);
        WorkName.FontSize = compact ? 20 : 24;
        SizePreview(e.NewSize.Height);
        DiscoverFooter.Padding = new Thickness(pad, compact ? 8 : 12, pad, compact ? 8 : 12);
    }

    private void SizePreview(double height)
    {
        PreviewArea.MinHeight = Math.Clamp(height * .397 - (_gallery == null ? 0 : 35), 222, 390);
    }

    private void ClipPreview(object sender, SizeChangedEventArgs e)
    {
        // The preview is flush with the left corners of the details panel.
        PreviewArea.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width + 10, e.NewSize.Height), 9, 9);
    }

    internal void ShowFor(EditorSession session, Scene scene, Piece selected, IReadOnlySet<string>? multi = null)
    {
        if (_session == null) AddGalleries();
        _session = session;
        var possible = DiscoverTarget.Build(scene, session.Snapshot, multi);
        var editorKey = possible.FirstOrDefault(t => t.ProposedSpan != null && multi?.SetEquals(t.ProposedSpan) == true)?.Key
            ?? DiscoverTarget.ForSelection(selected);
        var sameSelection = editorKey == _editorKey;
        var desired = sameSelection ? Target?.Key : editorKey;
        var previous = Target;
        _editorKey = editorKey;
        _updating = true;
        Targets.ItemsSource = possible;
        Targets.SelectedItem = possible.FirstOrDefault(t => t.Key == desired)
            ?? possible.FirstOrDefault(t => t.Key == editorKey) ?? possible.FirstOrDefault();
        _updating = false;
        bool keep = sameSelection && Target != null && Target.Key == desired && previous != null &&
            previous.Visible.SequenceEqual(Target.Visible);
        RefreshResults(keep ? _featured?.Work : null, preserveScroll: keep);
    }

    private bool IsSaved(string url) => _session!.Data.Shortcuts.Contains(url);
    private static Visibility Shown(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    private void TargetChanged(object sender, SelectionChangedEventArgs e) => RefreshResults();
    private void SizeChangedFilter(object sender, SelectionChangedEventArgs e) => RefreshResults();
    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (Placeholder == null) return;
        Placeholder.Visibility = Shown(Query.Text.Length == 0);
        ClearSearch.Visibility = Shown(Query.Text.Length != 0);
        if (Query.Text.Trim() != _foundFor) StopSearch();
        RefreshResults();
    }

    private void QueryKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        SearchMuseums();
        e.Handled = true;
    }

    private void SearchOnlineClicked(object sender, RoutedEventArgs e) => SearchMuseums();

    private void StopSearch()
    {
        _search?.Cancel();
        _search = null;
        _foundFor = null;
        _found.Clear();
        _next.Clear();
        _status.Clear();
        _batch = 0;
    }

    internal void SearchMuseums()
    {
        string query = Query.Text.Trim();
        var museums = Searchable;
        if (_session == null || query.Length < 2 || museums.Length == 0) return;
        StopSearch();
        _foundFor = query;
        foreach (var museum in museums) _next[museum] = 0;
        FetchPages();
    }

    private void MoreClicked(object sender, RoutedEventArgs e) { if (_search == null) FetchPages(); }

    // Each museum reports on its own, so a slow one never holds back the other.
    private async void FetchPages()
    {
        string query = _foundFor!;
        var search = _search = new CancellationTokenSource();
        int batch = ++_batch, added = 0;
        bool first = batch == 1, failed = false;
        void Report()
        {
            OnlineStatus.Text = string.Join("     ", _status.Select(s => $"{s.Key.Name}: {s.Value}"));
            RefreshResults(_featured?.Work, preserveScroll: true);
        }
        var pages = _next.ToArray();
        foreach (var (museum, _) in pages) _status[museum] = "searching…";
        Report();
        await Task.WhenAll(pages.Select(async entry =>
        {
            var (museum, page) = entry;
            int Count() => _found.Keys.Count(w => w.Gallery == museum);
            try
            {
                var (works, more) = await Museums.SearchAsync(museum, query, page, search.Token);
                if (search.IsCancellationRequested) return;
                // The museum's order can shift between pages and repeat a work.
                foreach (var work in works.Where(w => _found.Keys.All(known => known.Key != w.Key)))
                {
                    _found[work] = batch;
                    added++;
                }
                if (more) _next[museum] = page + 1;
                else _next.Remove(museum);
                _status[museum] = Count() > 0 ? $"{Count()} found" : more ? "no free pictures yet. Select More results." :
                    museum == Catalog.Met ? "nothing found, or too busy to answer. Press Enter to try again." : "nothing found";
            }
            catch (Exception)
            {
                if (search.IsCancellationRequested) return;
                failed = true;
                // Keep a later page in line, so More results asks for the same one again.
                if (page == 0) _next.Remove(museum);
                _status[museum] = page == 0 ? "no answer. Press Enter to try again." : $"{Count()} found. No answer for more.";
            }
            Report();
        }));
        if (search.IsCancellationRequested) return;
        _search = null;
        Report();
        if (first || CancelDownload.Visibility == Visibility.Visible) return;
        if (failed) Say("A museum didn’t answer. Select More results to try again.", true);
        else Say(added > 0 ? $"Added {added} {(added == 1 ? "picture" : "pictures")} to the end of the list." :
            _next.Count > 0 ? "No free pictures in this part of the collection. Select More results to look further." : "There are no more pictures for this search.");
    }

    private void ClearClicked(object sender, RoutedEventArgs e) { Query.Clear(); Query.Focus(); }

    private void ResetClicked(object sender, RoutedEventArgs e)
    {
        _updating = true;
        bool browse = Saved && Query.Text == "" && Resolution.SelectedIndex == 0;
        Query.Clear();
        Resolution.SelectedIndex = 0;
        if (browse) _recommended.IsChecked = true;
        _updating = false;
        RefreshResults();
    }

    private void RefreshResults(Artwork? select = null, bool preserveScroll = false)
    {
        if (_updating || _session == null) return;
        var target = Target;
        var gallery = _gallery;
        string search = Query.Text.Trim();
        var filter = (SizeFilter)Resolution.SelectedIndex;
        var choices = Catalog.Works.Concat(_found.Keys).Where(w => (gallery == null || gallery == w.Gallery) && (!Saved || IsSaved(w.Url)));
        var matches = target == null ? [] : Recommendation.Find(target, choices, search, filter)
            .OrderBy(r => _found.GetValueOrDefault(r.Work, 1)).ToArray();
        _featured = matches.FirstOrDefault(r => r.Work == select) ?? matches.FirstOrDefault();
        var others = matches.Where(r => r != _featured).ToArray();
        Heading.Text = gallery?.Name ?? (Saved ? "Saved links" : search != "" ? "Search results" : "Recommended artwork");
        Placeholder.Text = Saved ? "Search saved links" : gallery == null ? "Search art and galleries" :
            Searchable.Length > 0 ? "Search this museum" : gallery.Links.Length == 1 ? "Search these previews" : "Find a gallery link";
        Resolution.IsEnabled = gallery == null || gallery.Links.Length == 1;
        GalleryTools.Visibility = Shown(gallery?.Links.Length == 1);
        Intro.Text = gallery?.Description ?? "";
        Intro.Visibility = Shown(gallery != null);
        bool searched = _foundFor != null;
        SearchOnline.Visibility = Shown(!searched && search.Length >= 2 && Searchable.Length > 0);
        SearchOnline.Content = "Search all of " + string.Join(" and ", Searchable.Select(m => m.Name));
        OnlineStatus.Visibility = Shown(searched);
        Online.Visibility = Shown(searched || SearchOnline.Visibility == Visibility.Visible);
        SizePreview(ActualHeight);
        if (gallery?.Links is [var link])
        {
            GalleryLink.ToolTip = link.Url;
            StylePin(PinGallery, link.Url);
        }
        Feature.Visibility = Shown(_featured != null);
        if (_featured is { } selection) ShowArtwork(selection);
        Works.ItemsSource = others;
        MoreResults.Visibility = Shown(searched && _next.Count > 0 && (_batch > 1 || _search == null));
        MoreResults.Content = _search == null ? "More results" : "Searching…";
        ListHeading.Visibility = Shown(others.Length > 0);
        Total.Text = $"{others.Length} {(others.Length == 1 ? "artwork" : "artworks")}";
        Links.Children.Clear();
        foreach (var g in Catalog.Galleries.Where(g => gallery == null || g == gallery))
        {
            if (!Saved && gallery == null && search.Length == 0) continue;
            if (gallery != null && g.Links.Length == 1) continue;
            foreach (var entry in g.Links)
            {
                if (Saved && !IsSaved(entry.Url)) continue;
                if (Recommendation.Matches(search, entry.Name, g.Name, g.Description, entry.Hint)) LinkRow(g, entry);
            }
        }
        if (Saved)
            foreach (var (url, name) in _session.Data.LinkNames.Where(l => IsSaved(l.Key) && Recommendation.Matches(search, l.Value)))
                LinkRow(null, new(name, url, "Saved from a museum search."));
        LinksHeading.Visibility = Shown(matches.Length > 0 && Links.Children.Count > 0);
        Empty.Visibility = Shown(matches.Length == 0 && Links.Children.Count == 0);
        bool emptySaved = Saved && search.Length == 0 && filter == SizeFilter.All;
        EmptyTitle.Text = target == null ? "No active display" : emptySaved ? "No saved links yet" :
            !Resolution.IsEnabled ? "No matching links" : "No matching artwork";
        EmptyHint.Text = target == null ? "Reconnect a display or unlink the paused span in the editor." :
            emptySaved ? "Save a gallery or an artwork to find it here and in Sources." :
            !Resolution.IsEnabled ? "Try a different search." : gallery != null ?
            "Try a different search or resolution, or open the full gallery in your browser." : "Try a different search or resolution.";
        Reset.Content = emptySaved ? "Browse artwork" : "Reset filters";
        ChooseLocal.IsEnabled = target?.CanUse == true;
        ChooseLocal.Content = target?.ProposedSpan != null ? "Span with saved photo…" : "Choose saved photo…";
        UseWork.IsEnabled = target?.CanUse == true;
        if (CancelDownload.Visibility != Visibility.Visible) Say(target?.CanUse == false ? "Span paused. Reconnect the missing display or unlink the span in the editor." :
            target?.ProposedSpan != null ? "Using a picture creates this span in your draft. Unlink it to restore the separate layouts." :
            "Use this artwork opens the picture in the editor. Your desktop changes only when you apply.");
        if (!preserveScroll) BrowseScroll.ScrollToTop();
    }

    private void ShowArtwork(Recommendation selection)
    {
        var work = selection.Work;
        SourceName.Text = work.Gallery.Name;
        WorkName.Text = work.Title;
        WorkCredit.Text = work.Attribution;
        WorkDimensions.Text = work.Files[^1].Label;
        WorkDimensions.Visibility = Shown(work.Files.Length == 1);
        Sizes.Visibility = Shown(work.Files.Length > 1);
        // Keep a size the user picked until the artwork or the screen changes.
        if (_sizedFor != (work, Target!.Key, Target.Bounds))
        {
            _sizedFor = (work, Target.Key, Target.Bounds);
            Sizes.ItemsSource = work.Files;
            Sizes.SelectedItem = Recommendation.BestFile(work, Target);
        }
        ShowFile();
        SizeNote.Text = work.SizeNote ?? "";
        SizeNote.Visibility = Shown(work.SizeNote != null);
        ArtworkLink.ToolTip = work.Url;
        StylePin(PinWork, work.Url);
        if (_shown != work) Ambient.ImageSource = work.Preview;
        _shown = work;
        AutomationProperties.SetName(PreviewArea, selection.Caption);
        DrawPreview();
    }

    private void FileChanged(object sender, SelectionChangedEventArgs e) => ShowFile();

    private void ShowFile()
    {
        if (Sizes.SelectedItem is not ArtFile file || Target == null) return;
        var frame = Framing.Calculate(new Picture(), file.Width, file.Height, Target.Bounds, Target.Visible);
        WorkFit.Text = $"{Recommendation.FitOf(frame)} with Fill";
        WorkFit.Foreground = (Brush)FindResource(frame.Scale > 1 ? "Amber" : "Dim");
        LargeFile.Text = $"Large download: {file.Megabytes}." + (Sizes.SelectedIndex > 0 ? " Smaller files are in the size list." : "");
        LargeFile.Visibility = Shown(file.Bytes > ArtFile.Large);
    }

    private void DrawPreview()
    {
        if (_featured == null || Target == null) return;
        ToggleCrop.Content = _crop ? "Show original" : "Preview crop";
        ToggleCrop.ToolTip = _crop ? "Show the entire artwork" : $"Preview a centered Fill on {Target.Label}";
        var image = (BitmapSource)Ambient.ImageSource;
        if (!_crop)
        {
            FeatureImage.ImageSource = image;
            return;
        }
        // Render one continuous image and clip it to the exact physical rectangles.
        // The same source coordinates are used to produce the final desktop PNGs.
        var drawing = new DrawingGroup();
        var work = _featured.Work;
        var photo = new Photo(image, work.Width, work.Height);
        var frame = new Picture();
        using (var dc = drawing.Open())
        {
            foreach (var screen in Target.Visible)
                Renderer.Paint(dc, frame, photo, Target.Bounds, screen, Target.Visible);
            if (Target.Visible.Length > 1)
            {
                var line = new Pen(Renderer.Brush("#161B22"), Math.Max(Target.Bounds.Width, Target.Bounds.Height) / 205d);
                foreach (var screen in Target.Visible)
                    dc.DrawRectangle(null, line, Framing.RectOf(screen));
            }
        }
        drawing.Freeze();
        FeatureImage.ImageSource = new DrawingImage(drawing);
    }

    private void ChangePreview(object sender, RoutedEventArgs e) { _crop = !_crop; DrawPreview(); }

    private void SelectArtwork(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is Recommendation pick)
        {
            RefreshResults(pick.Work);
            UseWork.Focus();
        }
    }

    private void StylePin(Button button, string url)
    {
        var saved = IsSaved(url);
        var glyph = saved ? "\uE735" : "\uE734";
        if (button == PinWork)
        {
            PinIcon.Text = glyph;
            PinText.Text = saved ? "Saved" : "Save link";
        }
        else button.Content = glyph;
        button.ToolTip = saved ? "Remove from saved links and Sources" : "Save link to Sources";
        AutomationProperties.SetName(button, $"{button.ToolTip} · {_session!.Data.Caption(url)}");
    }

    private void LinkRow(Gallery? g, Destination entry)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 7) };
        var name = _session!.Data.Caption(entry.Url);
        var pin = Ui.Button("", "IconButton");
        StylePin(pin, entry.Url);
        pin.VerticalAlignment = VerticalAlignment.Center;
        pin.Click += (_, _) => SaveLink(pin, entry.Url);
        var browse = Ui.Button("Open  ↗", "Subtle");
        browse.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(browse, $"Open {name}");
        browse.ToolTip = entry.Url;
        browse.Click += (_, _) => Browse?.Invoke(entry.Url);
        DockPanel.SetDock(pin, Dock.Right);
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(pin);
        row.Children.Add(browse);
        if (entry.Example != LayoutExample.None)
        {
            row.Children.Add(new LayoutDiagram(entry.Example)
            {
                Height = 71,
                Width = 146,
                Margin = new Thickness(0, 3, 17, 3),
                ToolTip = "Example display layout"
            });
        }
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 16, 5) };
        content.Children.Add(new TextBlock { Text = _gallery == g ? entry.Name : name, Style = (Style)FindResource("Heading"), TextWrapping = TextWrapping.Wrap });
        content.Children.Add(Ui.Description(entry.Hint));
        if (Target is { } target && entry.Example == target.BestLayout && target.Bounds.Width >= target.Bounds.Height)
            content.Children.Add(new TextBlock
            {
                Text = $"Suggested for {target.Bounds.Size}",
                Foreground = (Brush)FindResource("Sky"),
                Margin = new Thickness(0, 5, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
        row.Children.Add(content);
        Links.Children.Add(new Border
        {
            Child = row,
            Tag = entry,
            Background = (Brush)FindResource("Panel"),
            Padding = new Thickness(15, 6, 9, 4),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 0, 9)
        });
    }

    private void SaveLink(Button button, string url, string? name = null)
    {
        try
        {
            bool remove = IsSaved(url);
            _session!.Update(data => data.SetShortcut(url, !remove, name));
            // An unstarred item leaves Saved links. Elsewhere, keep the active button
            // and the scroll position intact when bookmarking several results.
            if (Saved) RefreshResults(_featured?.Work, preserveScroll: true);
            else StylePin(button, url);
            Say(remove ? "Link removed from Sources." : "Link saved to Sources. No photo was downloaded.");
        }
        catch (Exception error) { Say(error.Message, true); }
    }

    internal void Say(string text, bool warning = false)
    {
        Notice.Text = text;
        Notice.Foreground = (Brush)FindResource(warning ? "Amber" : "Dim");
    }

    // The target and artwork must stay put until the picture arrives, so only Cancel is active.
    internal void SetDownloading(bool active)
    {
        Rail.IsEnabled = Filters.IsEnabled = BrowseScroll.IsEnabled = !active;
        ChooseLocal.Visibility = Shown(!active);
        CancelDownload.Visibility = Shown(active);
        if (active) CancelDownload.Focus();
        else UseWork.Focus();
    }

    private void SaveGallery(object sender, RoutedEventArgs e) { if (_gallery?.Links is [var link]) SaveLink(PinGallery, link.Url); }
    private void SaveArtwork(object sender, RoutedEventArgs e) { if (_featured?.Work is { } work) SaveLink(PinWork, work.Url, work.Online ? $"{work.Title}  ·  {work.Gallery.Name}" : null); }
    private void OpenGallery(object sender, RoutedEventArgs e) { if (_gallery?.Links is [var link]) Browse?.Invoke(link.Url); }
    private void OpenArtwork(object sender, RoutedEventArgs e) { if (_featured != null) Browse?.Invoke(_featured.Work.Url); }
    private void UseArtwork(object sender, RoutedEventArgs e) { if (_featured != null && Target != null && Sizes.SelectedItem is ArtFile file) Use?.Invoke(Target, _featured.Work, file); }
    private void CancelClicked(object sender, RoutedEventArgs e) => Cancel?.Invoke();
    private void ChooseLocalClicked(object sender, RoutedEventArgs e) { if (Target != null) Choose?.Invoke(Target); }
}
