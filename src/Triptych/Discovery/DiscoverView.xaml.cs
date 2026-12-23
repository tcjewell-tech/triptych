using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
    private bool Saved => _saved.IsChecked == true;
    internal DiscoverTarget? Target => Targets.SelectedItem as DiscoverTarget;
    internal Recommendation? Selection => _featured;
    internal event Action<string>? Browse;
    internal event Action<DiscoverTarget>? Choose;
    internal event Action<DiscoverTarget, Artwork>? Use;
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
        RefreshResults();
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
        var choices = Catalog.Works.Where(w => (gallery == null || gallery == w.Gallery) && (!Saved || IsSaved(w.Url)));
        var matches = target == null ? [] : Recommendation.Find(target, choices, search, filter);
        _featured = matches.FirstOrDefault(r => r.Work == select) ?? matches.FirstOrDefault();
        var others = matches.Where(r => r != _featured).ToArray();
        Heading.Text = gallery?.Name ?? (Saved ? "Saved links" : search != "" ? "Search results" : "Recommended artwork");
        Placeholder.Text = Saved ? "Search saved links" : gallery == null ? "Search art and galleries" :
            gallery.Links.Length == 1 ? "Search these previews" : "Find a gallery link";
        Resolution.IsEnabled = gallery == null || gallery.Links.Length == 1;
        GalleryTools.Visibility = Shown(gallery?.Links.Length == 1);
        Intro.Text = gallery?.Description ?? "";
        Intro.Visibility = Shown(gallery != null);
        SizePreview(ActualHeight);
        if (gallery?.Links is [var link])
        {
            GalleryLink.ToolTip = link.Url;
            StylePin(PinGallery, link.Url);
        }
        Feature.Visibility = Shown(_featured != null);
        if (_featured is { } selection) ShowArtwork(selection);
        Works.ItemsSource = others;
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
        Say(target?.CanUse == false ? "Span paused. Reconnect the missing display or unlink the span in the editor." :
            target?.ProposedSpan != null ? "Using a picture creates this span in your draft. Unlink it to restore the separate layouts." :
            "Use this artwork opens the full-size picture in the editor. Your desktop changes only when you apply.");
        if (!preserveScroll) BrowseScroll.ScrollToTop();
    }

    private void ShowArtwork(Recommendation selection)
    {
        var work = selection.Work;
        SourceName.Text = work.Gallery.Name;
        WorkName.Text = work.Title;
        WorkCredit.Text = work.Attribution;
        WorkDimensions.Text = work.Dimensions + " px";
        WorkDimensions.ToolTip = work.SizeNote ?? "Source image size";
        SizeNote.Text = work.SizeNote ?? "";
        SizeNote.Visibility = Shown(work.SizeNote != null);
        WorkFit.Text = $"{selection.Fit} with Fill";
        WorkFit.Foreground = (Brush)FindResource(selection.Frame.Scale > 1 ? "Amber" : "Dim");
        ArtworkLink.ToolTip = work.Url;
        StylePin(PinWork, work.Url);
        if ((Ambient.ImageSource as BitmapImage)?.UriSource.AbsoluteUri != work.Preview)
            Ambient.ImageSource = new BitmapImage(new Uri(work.Preview));
        AutomationProperties.SetName(PreviewArea, selection.Caption);
        DrawPreview();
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
        AutomationProperties.SetName(button, $"{button.ToolTip} · {Catalog.Caption(url)}");
    }

    private void LinkRow(Gallery g, Destination entry)
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 7) };
        var name = Catalog.Caption(entry.Url);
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

    private void SaveLink(Button button, string url)
    {
        try
        {
            bool remove = IsSaved(url);
            _session!.Update(data => data.SetShortcut(url, !remove));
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
    private void SaveArtwork(object sender, RoutedEventArgs e) { if (_featured != null) SaveLink(PinWork, _featured.Work.Url); }
    private void OpenGallery(object sender, RoutedEventArgs e) { if (_gallery?.Links is [var link]) Browse?.Invoke(link.Url); }
    private void OpenArtwork(object sender, RoutedEventArgs e) { if (_featured != null) Browse?.Invoke(_featured.Work.Url); }
    private void UseArtwork(object sender, RoutedEventArgs e) { if (_featured != null && Target != null) Use?.Invoke(Target, _featured.Work); }
    private void CancelClicked(object sender, RoutedEventArgs e) => Cancel?.Invoke();
    private void ChooseLocalClicked(object sender, RoutedEventArgs e) { if (Target != null) Choose?.Invoke(Target); }
}
