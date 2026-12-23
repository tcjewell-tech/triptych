using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Triptych;

public partial class MainWindow
{
    private bool Discovering => Sections.SelectedItem == DiscoverTab;
    private DiscoverTarget CurrentTarget => Discovering && Discover.Target != null
        ? Discover.Target : DiscoverTarget.FromPiece(Selected, Desktop);

    private void SectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Discover == null || Map?.Selected == null || e.OriginalSource != Sections) return;
        bool browse = Discovering;
        EditorScroll.Visibility = FooterPanel.Visibility = ProfileTools.Visibility = browse ? Visibility.Collapsed : Visibility.Visible;
        Discover.Visibility = browse ? Visibility.Visible : Visibility.Collapsed;
        if (browse) Discover.ShowFor(_session, Scene, Selected, Map.Multi);
    }

    private void SelectSavedPhoto(DiscoverTarget target) => Guard(() =>
    {
        if (!target.CanUse) return;
        var file = PickFile();
        if (file != null) PreviewLocalFile(target, file);
    });

    private async void UseArtwork(DiscoverTarget target, Artwork work, ArtFile choice)
    {
        if (_busy || !target.CanUse) return;
        using var cancel = new CancellationTokenSource();
        _download = cancel;
        _busy = true;
        HeaderPanel.IsEnabled = false;
        Discover.SetDownloading(true);
        Discover.Say($"Getting {work.Title}…");
        string? file = null;
        Exception? error = null;
        try
        {
            // Reports are queued, so a late one must not replace the final message.
            file = await Artwork.GetAsync(work, choice, new Progress<string>(text => { if (_download == cancel) Discover.Say(text); }), cancel.Token);
        }
        catch (Exception ex) { error = ex; }
        _download = null;
        _busy = false;
        HeaderPanel.IsEnabled = true;
        Discover.SetDownloading(false);
        if (cancel.IsCancellationRequested) { Discover.Say("Download canceled."); return; }
        try
        {
            if (error != null) throw error;
            _session.Update(data => { data.RememberPhoto(file!); data.Photo(file!)!.Link ??= work.Url; });
            PreviewLocalFile(target, file!);
        }
        catch (Exception ex) { Discover.Say(ex.Message, true); }
    }

    internal void PreviewLocalFile(DiscoverTarget target, string file)
    {
        if (!target.CanUse) throw new InvalidOperationException("Reconnect the paused span or unlink it in the editor.");
        if (target.ProposedSpan is { } members)
        {
            _ = PhotoReader.Read(file, 1280);
            var changed = Draft.Copy();
            changed.Link(Desktop, members, new Picture { Path = file });
            _session.Update(data => data.RememberPhoto(file));
            _session.Load(changed);
            Map.Multi.Clear();
            Rebuild(true, "Panorama ready to frame. Apply when you're ready.", members[0]);
        }
        else
        {
            var piece = Scene.Pieces.Single(p => p.Key == target.Key);
            ChooseFile(file, piece);
        }
        Sections.SelectedItem = EditorTab;
        Map.Focus();
    }

    private static void LaunchLink(Window owner, string value)
    {
        try
        {
            string url = WebLinks.Parse(value, false);
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) { Prompt.Alert(owner, ex.Message, "Couldn’t open the link"); }
    }

    private void OpenSources(object sender, RoutedEventArgs e)
    {
        var target = CurrentTarget;
        var label = target.Name;
        var key = target.SourceKey;
        var modal = new Prompt(this, "Photo sources",
            "Open a community or photography site in your browser. Save the pictures you like, then choose the files in Triptych. No feeds or automatic downloads.",
            "Open in browser", 585);
        var sources = new ListBox { Height = 242 };
        var add = Ui.Button("Add shortcut…");
        var prefer = Ui.Button("Use as default");
        var remove = Ui.Button("Remove", "Quiet");
        var selected = Ui.Description("");
        selected.Margin = new Thickness(0, 9, 0, 0);
        selected.TextTrimming = TextTrimming.CharacterEllipsis;
        selected.TextWrapping = TextWrapping.NoWrap;
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        prefer.Margin = remove.Margin = new Thickness(6, 0, 0, 0);
        tools.Children.Add(add);
        tools.Children.Add(prefer);
        tools.Children.Add(remove);
        modal.Fields.Children.Add(Ui.Label($"Shortcuts for {label}"));
        modal.Fields.Children.Add(sources);
        modal.Fields.Children.Add(selected);
        modal.Fields.Children.Add(tools);
        string Default() => _session.Data.Favorites.GetValueOrDefault(key) ?? WebLinks.Suggested(target.Bounds, target.Members != null);
        string? Url() => (sources.SelectedItem as ListBoxItem)?.Tag as string;
        void Populate(string? focus)
        {
            sources.Items.Clear();
            foreach (var url in _session.Data.Shortcuts.OrderByDescending(u => u == Default()))
            {
                var text = _session.Data.Caption(url) + (url == Default() ? "    ·    Default" : "");
                var item = new ListBoxItem
                {
                    Tag = url,
                    ToolTip = url,
                    Content = new TextBlock { Text = text, MaxWidth = 460, TextTrimming = TextTrimming.CharacterEllipsis },
                    Padding = new Thickness(8, 6, 8, 6)
                };
                sources.Items.Add(item);
                if (url == focus) sources.SelectedItem = item;
            }
            if (sources.SelectedIndex < 0 && sources.Items.Count > 0) sources.SelectedIndex = 0;
            if (sources.SelectedItem != null) sources.ScrollIntoView(sources.SelectedItem);
            modal.Accept.IsEnabled = Url() != null;
        }
        sources.SelectionChanged += (_, _) =>
        {
            selected.Text = Url() ?? "Add a community name or an HTTPS bookmark.";
            prefer.IsEnabled = remove.IsEnabled = Url() != null;
            prefer.IsEnabled = prefer.IsEnabled && Url() != Default();
        };
        add.Click += (_, _) =>
        {
            var link = Prompt.Text(modal, "Add a shortcut", "Community name or HTTPS link", "", "Add",
                value => WebLinks.Parse(value), "For example, r/wallpaper or a photographer’s gallery.");
            if (link == null) return;
            try
            {
                _session.Update(data => data.SetShortcut(link, true));
                Populate(link);
            }
            catch (Exception ex) { modal.Error(ex.Message); }
        };
        prefer.Click += (_, _) =>
        {
            if (Url() is not { } url) return;
            try { _session.Update(data => data.Favorites[key] = url); Populate(url); }
            catch (Exception ex) { modal.Error(ex.Message); }
        };
        remove.Click += (_, _) =>
        {
            if (Url() is not { } url) return;
            try
            {
                _session.Update(data => data.SetShortcut(url, false));
                Populate(null);
            }
            catch (Exception ex) { modal.Error(ex.Message); }
        };
        Populate(null);
        modal.CancelAction.Content = "Close";
        if (modal.ShowDialog() == true && Url() is { } chosen) LaunchLink(this, chosen);
        if (Discovering) Discover.ShowFor(_session, Scene, Selected, Map.Multi);
    }

    private void EditSourceLink(object sender, RoutedEventArgs e)
    {
        EditLink(this, _session, Selected.Picture.Path);
        UpdateInspector();
    }

    internal static void EditLink(Window owner, EditorSession session, string path)
    {
        var existing = session.Data.Photo(path)?.Link;
        var dialog = new Prompt(owner, "Photo source", Path.GetFileName(path), "Save link", 540);
        var field = dialog.TextField("Original post or photographer’s HTTPS link", existing ?? "");
        var open = Ui.Button("Open link", "Quiet");
        open.Click += (_, _) => LaunchLink(dialog, field.Text);
        open.IsEnabled = !string.IsNullOrWhiteSpace(existing);
        field.TextChanged += (_, _) => open.IsEnabled = !string.IsNullOrWhiteSpace(field.Text);
        dialog.Extras.Children.Add(open);
        if (existing != null)
        {
            var clear = Ui.Button("Remove", "Quiet");
            clear.Click += (_, _) => { field.Clear(); field.Focus(); };
            dialog.Extras.Children.Add(clear);
        }
        dialog.Validate = () =>
        {
            var url = field.Text.Trim() == "" ? null : WebLinks.Parse(field.Text, false);
            session.Update(data =>
            {
                data.RememberPhoto(path);
                data.Photo(path)!.Link = url;
            });
            return true;
        };
        dialog.ShowDialog();
    }

    private void OpenLibrary(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var target = CurrentTarget;
        var library = new PhotoLibrary(this, _session, target);
        if (library.ShowDialog() == true && library.ChosenPath is { } path)
        {
            if (Discovering) PreviewLocalFile(target, path);
            else ChooseFile(path);
        }
        else UpdateInspector();
    });
}
